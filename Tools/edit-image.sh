#!/usr/bin/env bash
# 그림 편집 (Mindlogic API Gateway): 기준 그림의 캐릭터를 유지한 채 자세·방향·배경을 바꾼다
#   사용: Tools/edit-image.sh <기준 그림> "<프롬프트>" <저장할 png> [크기] [모델]
#   키와 모델 설명은 gen-image.sh 참고
set -euo pipefail
exec "$(dirname "$0")/gen-image.sh" "$2" "$3" "${4:-}" "${5:-}" "$1"
