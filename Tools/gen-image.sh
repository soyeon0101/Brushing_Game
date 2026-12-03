#!/usr/bin/env bash
# 그림 생성 (Mindlogic API Gateway)
#   사용: Tools/gen-image.sh "<프롬프트>" <저장할 png> [크기 WxH 또는 비율 9:16] [모델] [기준 그림]
#   기준 그림을 주면 편집이 된다 (Tools/edit-image.sh가 이걸 쓴다)
#   키: ~/.mindlogic_key (저장소에 넣지 않는다)
#   모델 목록: GET /models/?type=image, 남은 크레딧: GET /credits/
#   투명 배경이 필요하면 프롬프트에 "plain solid bright green background"를 넣고
#   ArtDrafts/Raw에 저장한 뒤 BrushGame 메뉴의 초록 배경 처리 도구로 지운다.
set -euo pipefail

api=https://factchat-cloud.mindlogic.ai/v1/gateway
prompt="$1"
out="$2"
model="${4:-gpt-image-2.6-sunburst}"
size="${3:-1024x1024}"
ref="${5:-}"
key=$(tr -d '\r\n ' < "$HOME/.mindlogic_key")

winpath() { cygpath -w "$1" 2>/dev/null || echo "$1"; }
# 키가 프로세스 목록에 보이지 않게 표준 입력으로 넘긴다
call() { printf 'header = "Authorization: Bearer %s"\n' "$key" | curl -sS -m 300 -K - "$@"; }

body=$(mktemp)
resp=$(mktemp)
trap 'rm -f "$body" "$resp"' EXIT

# 크기를 적는 이름이 모델마다 다르다: 비율은 aspect_ratio, GPT는 size, 나머지는 image_size
# gemini는 픽셀 크기를 못 받아서 가장 가까운 비율로 바꾼다
REF="${ref:+$(winpath "$ref")}" PROMPT="$prompt" MODEL="$model" SIZE="$size" OUT="$(winpath "$body")" \
  powershell -NoProfile -Command '
    $ErrorActionPreference = "Stop"
    $b = @{ model = $env:MODEL; prompt = $env:PROMPT; number_of_images = 1 }
    $size = $env:SIZE
    if ($env:MODEL -like "gemini*" -and $size -match "^(\d+)x(\d+)$") {
      $want = [Math]::Log([double]$Matches[1] / [double]$Matches[2])
      $size = "1:1","16:9","9:16","4:3","3:4","3:2","2:3" |
        Sort-Object { $w, $h = $_ -split ":"; [Math]::Abs([Math]::Log([double]$w / [double]$h) - $want) } | Select-Object -First 1
    }
    if ($size -match ":") { $b.aspect_ratio = $size }
    elseif ($env:MODEL -like "gpt-*") { $b.size = $size }
    else { $b.image_size = $size }
    if ($env:REF) {
      $mime = if ($env:REF -match "\.jpe?g$") { "image/jpeg" } else { "image/png" }
      $b.input_images = @("data:$mime;base64," + [Convert]::ToBase64String([IO.File]::ReadAllBytes($env:REF)))
    }
    [IO.File]::WriteAllText($env:OUT, ($b | ConvertTo-Json -Compress))'

call -H "Content-Type: application/json; charset=utf-8" --data-binary @"$body" "$api/images/generate/" -o "$resp"

# 오래 걸리는 모델은 결과 대신 operation_id를 준다
op=$(head -c 2000 "$resp" | sed -n 's/.*"operation_id": *"\([^"]*\)".*/\1/p')
for _ in $(seq 60); do
  { [ -n "$op" ] && head -c 2000 "$resp" | grep -q '"status": *"processing"'; } || break
  sleep 5
  call -G --data-urlencode "model=$model" "$api/images/generate/$op/" -o "$resp"
done

# 결과는 data URL, 웹 주소, b64_json 중 하나로 온다
mkdir -p "$(dirname "$out")"
url=$(RESP="$(winpath "$resp")" OUT="$(winpath "$body")" powershell -NoProfile -Command '
  try { $d = @(([IO.File]::ReadAllText($env:RESP) | ConvertFrom-Json).data)[0] } catch { exit 0 }
  $b64 = if ($d.b64_json) { $d.b64_json } elseif ($d.url -like "data:*") { $d.url.Substring($d.url.IndexOf(",") + 1) }
  if ($b64) { [IO.File]::WriteAllBytes($env:OUT, [Convert]::FromBase64String($b64)); "saved" } else { $d.url }' | tr -d '\r\n')

case "$url" in
  saved) cp "$body" "$out" ;;
  https://*) curl -fsSL -m 120 "$url" -o "$out" ;;
  *) echo "생성 실패: $(head -c 500 "$resp")" >&2; exit 1 ;;
esac
echo "$out"
