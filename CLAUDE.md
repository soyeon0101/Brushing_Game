# 양치 게임 개발 지침서

이 파일은 Unity 프로젝트 루트에 두고 작업 기준으로 삼는다. (Claude Code는 이 파일을 세션 시작 시 자동으로 읽는다.)

## 1. 프로젝트 개요

- 대상: 4~8세 아동용 양치 게임
- 설정: 외계인 치과의사가 양치로 환자를 치료하는 타이쿤풍 진행
- 입력: **칫솔을 쥔 손의 흔들림 하나뿐**. 얼굴 인식은 쓰지 않는다.
- 판정하는 것: (1) 지금 닦고 있는가 (2) 너무 빠르게 문지르는가
- 판정하지 않는 것: 닦는 위치(위/아래/좌/우), 꼼꼼함. 위치 판정·위치 안내 UI는 만들지 않는다.

## 2. 개발 환경

- Unity 6 (6000.0.58f2)
- homuler/MediaPipeUnityPlugin v0.16.3 — `MediaPipeUnityPlugin-all.zip`을 풀어서 **그 폴더 자체를 Unity 프로젝트로 연다**
- VS Code + MCP for Unity
- Windows 에디터는 **CPU 추론만 가능** (GPU 모드는 Windows/macOS 미지원)
- 에디터 테스트: Asset Loader Type = `Local` / 기기 빌드: `StreamingAssets`로 변경

## 3. 사용할 솔루션

| 샘플 | 사용 여부 | 이유 |
|---|---|---|
| Hand Landmark Detection | **사용** | 손 21개 점 제공. 손목(0번)과 손 크기 계산에 필요한 점이 다 있음 |
| Pose Landmark Detection | 미사용 | 몸 전체 단위라 손 움직임이 거칠게 잡힘 |
| Holistic | 미사용 | 얼굴·몸·손 모델을 전부 돌려서 무거움. 레거시 솔루션(지원 종료) |

- **Num Hands 기본값은 1**이다. 샘플에서 한 손만 잡히는 건 고정이 아니라 기본값 때문. **2로 바꾼다.** (샘플 설정 패널 또는 인스펙터에서 확인)
- 2로 두는 이유: 부모가 대신 닦아 주거나 아이 손을 잡고 같이 닦는 경우도 인정하기 위해.

## 4. AI 작업 규칙 (중요)

- **플러그인 API를 추측해서 쓰지 말 것.** 이 플러그인은 버전마다 API가 크게 바뀌었다. 반드시 `Assets/MediaPipeUnity/Samples/Scenes/` 안 Hand Landmark Detection 샘플의 실제 스크립트(Runner 계열)를 먼저 읽고, 결과 콜백과 결과 타입을 그대로 따른다.
- 샘플 원본 파일은 직접 수정하지 말고 복제해서 쓴다.
- 판정 로직(`BrushDetector`)은 플러그인에 의존하지 않는 순수 C#으로 작성한다. 플러그인과 맞닿는 코드는 좌표를 넘겨주는 얇은 층으로만 둔다.
- LiveStream 모드 결과 콜백은 메인 스레드가 아닐 수 있다. 콜백 안에서 Unity 오브젝트를 건드리지 말고, 좌표만 복사해 버퍼에 넣은 뒤 `Update()`에서 처리한다.
- Windows 에디터는 네이티브 오류 시 통째로 크래시할 수 있다. 자주 저장한다.

## 5. 구조

```
[MediaPipe 결과 콜백] → HandFrameBuffer (스레드 안전 복사)
        ↓ Update()
   BrushDetector (순수 C#)
        ↓
   IBrushInput  ←── KeyboardBrushInput (개발용: Space=닦기, Shift=과속)
        ↓
   게임 로직 (SessionManager / Patient)
```

```csharp
public interface IBrushInput
{
    bool IsBrushing { get; }   // 지금 닦는 중인가
    bool IsTooFast  { get; }   // 과속 상태인가
    float StrokeRate { get; }  // 초당 왕복 반전 횟수 (디버그용)
    bool HandVisible { get; }  // 손이 하나라도 보이는가
}
```

- 게임 로직은 `IBrushInput`만 본다. 카메라 판정이 완성되기 전에는 `KeyboardBrushInput`으로 게임을 먼저 만든다.

## 6. 흔들림 판정 (BrushDetector)

손마다 아래를 수행하고, **하나라도 닦는 중이면 닦는 중**으로 본다.

1. **손 크기**: `s = |점0(손목) - 점9(가운데 손가락 뿌리)|`
2. **먼 손 무시**: `s < minHandSize`이면 제외 (뒤에서 지나가는 사람 손 차단)
3. **손 짝짓기**: 이전 프레임 손목 위치와 가장 가까운 손을 같은 손으로 본다. 일정 시간 안 보이면 그 손 기록 폐기.
4. **떨림 제거**: 손목 좌표에 지수 평활(EMA) 적용
5. **정규화**: 이동량을 `s`로 나눠 카메라와의 거리 영향 제거
6. **방향 반전 카운트**: x, y 축 각각 속도 부호가 바뀔 때, 직전 반전 이후 이동 폭이 `minAmplitude` 이상이면 반전 1회. 최근 `windowSec` 동안의 반전 횟수 = `StrokeRate` (두 축 중 큰 값)
7. **닦는 중**: `StrokeRate >= minRate`. 조건이 깨져도 `holdSec` 동안은 유지 (잠깐 끊겨도 진행이 안 멈추게)
8. **과속**: `StrokeRate >= maxRate`가 `tooFastSustainSec` 이상 이어질 때만

### 파라미터 (전부 인스펙터 노출, 값은 측정 후 확정)

| 이름 | 의미 | 시작값(임시) |
|---|---|---|
| minHandSize | 이보다 작은 손 무시 | 측정 |
| emaAlpha | 평활 강도 | 0.5 |
| minAmplitude | 반전 인정 최소 폭 (손 크기 배수) | 0.1~0.2 |
| windowSec | 반전 집계 구간 | 1.0 |
| minRate | 닦는 중 기준 | 측정 |
| maxRate | 과속 기준 | 측정 |
| holdSec | 손 끊김 허용 | 0.5~1.0 |
| tooFastSustainSec | 과속 지속 조건 | 1.0 |

## 7. 튜닝 절차

1. 화면 구석에 디버그 텍스트: 손 개수, 손별 `s`, `StrokeRate`, IsBrushing, IsTooFast
2. **실제 칫솔을 쥐고 입에 댄 상태**로 측정 (손바닥 편 상태로 측정 금지)
3. 여러 사람이 "평소처럼 닦기" / "일부러 빨리 문지르기"를 각각 10초씩 하며 `StrokeRate` 기록
4. 평소 값 하한 아래에 `minRate`, 평소와 과속 사이에 `maxRate`를 둔다
5. 가만히 든 손, 칫솔 들고 입으로 가져가는 동작에서 오판정 없는지 확인

## 8. 게임 규칙 (현재안)

- 한 판 = 약 2분, 환자가 순서대로 들어와 치료받고 나간다
- **진행도는 "닦고 있는 시간"으로 차오른다** (왕복 횟수 기준 금지 — 빨리 문지를수록 빨리 끝나는 구조가 되면 안 됨)
- 과속 시: 환자가 "아얏! 너무 아파요!" + 점수 소폭 감점. 대사에는 수 초 쿨타임
- 손이 1~2초 이상 안 보이면: 진행만 멈추고 캐릭터가 "칫솔이 안 보여!" 안내. 실패·벌칙 없음
- 손 인식 뼈대(랜드마크 선)는 게임 화면에 표시하지 않는다

## 9. 작업 순서

1. Hand Landmark 샘플에서 Num Hands = 2 확인, 칫솔 쥔 손이 계속 잡히는지 확인
2. 결과 콜백에서 손목·점9 좌표를 로그로 출력
3. `HandFrameBuffer` + `BrushDetector` + 디버그 표시
4. 7장 절차로 튜닝
5. `KeyboardBrushInput`으로 게임 루프 제작 (3~4와 병행 가능)
6. 입력을 카메라 쪽으로 교체

## 10. 나중에 (기기 빌드 시)

- Asset Loader Type → `StreamingAssets`
- Android: `libstdc++_shared.so`를 APK에 포함 (없으면 `DllNotFoundException`). 가장 쉬운 방법은 `Assets/Plugins/Android`에 넣기. 자세한 건 저장소 README "For Android"

## 11. 바꾼 화면 되돌리기 (Unity 메뉴 한 번)

팀원이 기존 화면을 다른 기능으로 바꿀 때는 지우지 않고 꺼 두며, 아래 메뉴로 언제든 되돌린다.
MCP for Unity에서는 `execute_menu_item`으로 메뉴 경로를 그대로 실행하면 된다 (Main 씬이 열려 있어야 함, 실행하면 씬이 저장된다).
메뉴는 GameFlow의 "로비 버튼 자리" 스위치와 로비 버튼의 그림·글자를 함께 바꾼다.

| 바꾼 것 | 되돌리기 메뉴 | 다시 바꾸기 메뉴 | 되돌린 뒤 확인 |
|---|---|---|---|
| 로비 **반짝 배지** 버튼 → 우주 항해 지도 | `BrushGame/Restore/Badge Button - Badge Box` | `BrushGame/Lobby/Badge Button - Space Map` | 로비 버튼이 "반짝 배지"(메달 그림), 누르면 배지함 |
| 로비 **스티커판** 버튼 → 파트너 방 (로봇 "내 친구") | `BrushGame/Restore/Sticker Button - Sticker Board` | `BrushGame/Lobby/Sticker Button - Partner Room` | 로비 버튼이 "스티커판", 누르면 칭찬 스티커판 |
| 처음 치료 시작 때 **양치 동화(측정)** 추가 + 설정 "양치 기준 다시 재기" | `BrushGame/Restore/Brush Story - Off` | `BrushGame/Story/Brush Story - On` | 치료 시작 → 바로 환자 확인, 설정 게임 탭에 "양치 기준" 줄이 없음, 판정은 기본 기준만 (측정·갱신 안 함, `BrushInputHub._calibrationEnabled` 꺼짐) |
| **시연용** (구역별 양치 3·3·2·2초, 뒤 두 구역 연출 절반, 동화 게이지 ×0.5, 측정 조건 왕복 3번·1.5초) | `BrushGame/Restore/Demo Mode - Off` | `BrushGame/Demo/Demo Mode - On` | 빌드 표식(Player Settings → Scripting Define Symbols, Android·PC)에 `DEMO_BUILD`가 없음, 양치가 보호자 설정 시간(기본 20초)으로 돌아옴 |

- 시연용은 씬을 건드리지 않고 빌드 표식 `DEMO_BUILD`로 켠다. 켠 상태로 APK를 빌드하면 시연용 APK다. 시간 값은 `GameFlow`의 "시연용 값"(`_demoZoneSecondsByZone` 구역별 양치 시간, `_demoZoneFxScale` 구역별 연출 배율, `_demoStoryScale`, `_demoStoryVoice`, `_demoMinSwings`, `_demoMinMovingSec`)에서 바꾼다. 한계가 없어서 0이면 바로 넘어간다 (구역 0초 = 닦자마자 구역 끝, 게이지 배율 0 = 바로 참). 동화는 평소엔 음성이 끝나야 넘어가지만, 시연용은 기본으로 음성을 기다리지 않는다(`_demoStoryVoice` = 안 기다림, 다음 장 음성이 하던 말을 끊음). 끝까지 들려주려면 "끝까지"나 "힌트 빼고 이야기만"으로 바꾼다. 구역마다 확대·퇴치 연출(약 4초)은 시간과 상관없이 남는다.
- 시연용은 처음 가입할 때 입력 칸을 미리 채운다: 보호자 이름 "보호자", 이메일 `DCU@brushy.app`, 닉네임 "디쿠" (`_demoGuardianName`, `_demoEmail`, `_demoNickname`). 동의 체크, 나이·캐릭터 카드는 그대로 직접 누른다. 이미 가입한 저장 파일이면 저장된 값이 나온다. 저장 파일·보호자 설정 값은 바꾸지 않고 실행 중에만 덮어 쓴다. 메뉴를 누르면 다시 컴파일된다.
- 꺼 둔 화면(배지함, 스티커판)과 그 기록 계산은 그대로 남아 있어서, 되돌리면 그동안의 기록도 보인다.
- 치료 후 흐름(완료 → 스티커판 → 우주 항해 지도 → 로비)은 위 스위치와 상관없이 그대로다.
- 화면을 새로 만들 때: `BrushGame/Add Space Map To Scene`, `BrushGame/Add Partner Room To Scene` (이미 있으면 다시 만든다).

### 로비 화면 (시안 A)

- 위: 프로필 알약(닉네임, 연속 양치 일수 `BadgeRules.CurrentStreak`, 0일이면 숨김) + 오른쪽 위 **설정 톱니** · 오늘의 칭찬 도장 판(받은 끼니는 도장 그림, 지금 끼니는 분홍 테두리 + "지금!" + 통통)
- 가운데: 말풍선 대사 + 환자(배경 우주 창문 앞) + 이름표. 화면이 짧으면 `FitInParent`로 통째로 줄어든다
- 아래: 화면 높이 6% 위에 붙는다. 치료 시작(커졌다 작아짐 + 반짝 띠) + 메뉴 3개(환자 도감 / 스티커판 자리 / 배지 자리). 위 표의 메뉴 스위치는 그대로 쓴다
- 움직임은 `UiMotion`(인스펙터에서 종류·세기·속도 조절). 도장 쾅(로비를 다시 열 때 새로 생긴 도장), 환자 누르면 흔들기는 `LobbyScreen`
- **NEW 표시** (그 화면에 들어가면 꺼짐, `GameFlow`): 도감 = 마지막으로 연 뒤 새 환자 치료(`lastSeenCuredCount`) · 내 친구 = 로봇을 아직 안 데려옴 / 깨울 차례 / 줄 밥 있음 · 지도 = 켜지는 연출을 못 본 발판 있음(`lastSeenLitPads`) · 반짝 배지 = 새 배지(`lastSeenBadgeCount`) · 스티커판 = 표시 안 함
- 다시 만들기: `BrushGame/Rebuild Lobby Screen` (배경 위쪽 천장 자르기, 메뉴 버튼 그림·글자 스위치 맞추기까지 한다). 꾸밈 그림은 `LobbyArt`가 `Art/UI/Lobby`에 그려 두며, 같은 이름 PNG로 덮어쓰면 바꿀 수 있다

### 환자 추가

- 그림을 `Art/Patients/{Id}_Before`(이 아픈 모습) `_After`(평소) `_Bust`(없으면 Before) `_Face`(입 벌린 얼굴 1080x1920) `_MouthTop` `_MouthBottom` 이름으로 넣고, `GameCatalog.asset`의 patients에 항목을 추가한 뒤 `BrushGame/Link Art To Catalog`.
- 입 위치 값: `mouthScale` ≈ 얼굴 그림의 입 너비 ÷ 1080, `mouthTopPos.y` ≈ 960 − (입 윗변 + 137×scale), `mouthBottomPos.y` ≈ 960 − (입 아랫변 − 147×scale), x = 입 가운데 − 540 (얼굴 그림 픽셀, 위에서부터). `teethTopShift` −92, `teethBottomShift` 53. 양치 화면을 띄워 보고 맞춘다.
- 오는 순서 (`GameCatalog.PatientFor`): 처음(도장 0개)은 목록 첫 환자(지그), 그 뒤는 한 바퀴씩 섞어서 모두 한 번씩 만난 뒤 다시 섞는다 (첫 바퀴 = 지그 뺀 나머지, 바퀴 사이 연달아 같은 환자 없음). 순서는 닉네임 + 몇 번째 바퀴로 정해서 도장을 더 받기 전까지 같은 환자. 이미 도장 받은 끼니는 그때 환자가 다시 온다 (연습).
- 환자 도감 칸 수는 카탈로그 환자 수(최소 12, 3의 배수)를 따른다. 환자를 늘렸으면 `BrushGame/Rebuild Patient Book Screen`.

### 음성 안내 (TTS)와 효과음

- 대본: `Docs/tts_script.csv` (ID·파일명·화자·대사·연기 지시·재생 규칙), 화자별 목소리: `Docs/tts_voices.csv`, 효과음 목록: `Docs/sfx_list.csv`
- 파일: `Sound/Voice/{ID}.wav`(음성 90), `Sound/Sfx/{ID}.wav`(효과음 27). 파일 이름 = 코드에서 부르는 ID. 같은 이름으로 덮어쓰면 바뀌고, 더하거나 바꾼 뒤 `BrushGame/Link Sounds` (SoundManager 목록 연결 + 모노/압축 설정 + 환자·로봇·액자 버튼 소리)
- 코드: `SoundManager.Voice(id, Say.Interrupt/Queue/IfFree, 쿨타임)`, `SoundManager.Sfx(id)`, `SfxPitch`, `SetBrushLoop`. 말하는 동안 배경음을 30%로 낮추고, 화면이 바뀌면 `GameFlow.Show`가 하던 말을 끊는다
- 동화는 이야기를 다 들려준 뒤에 다음 장으로 넘어간다 (음성 안내를 끄면 바로)
- 양치 화면 배경음은 설정 사운드 탭 **"양치 음악"**에서 고른다 (통통 우주 산책 `Sound/Bgm/Brushing_A_Marimba` · 포근한 별빛 `Brushing_B_WarmPad` · 신나는 모험 `Sound/Game_play_Sound`, 기본 통통 우주 산책, `GuardianSettings.brushingMusic`). 누르면 미리 들려주고 창을 닫으면 로비 음악으로. 곡을 늘리려면 `SoundLinker.BrushingMusic`와 `MainSceneBuilder.MusicNames`에 같이 더하고 `BrushGame/Settings/Brushing Music Row`. 요청서 `Docs/bgm_brushing.csv`
- 안내는 **로봇 친구**가 한다 (양치 화면 안내창 그림도 로봇 친구, `BrushingScreen._guideSprite`). 동화는 내레이터, 부탁·고마워는 환자 본인
- 닉네임·로봇 이름은 녹음으로 읽을 수 없어서 음성에서는 빼거나 "우리 선생님"으로 바꾼다 (화면 글자는 그대로)
- 재생 규칙: 구역 시작·완료와 손 안 보임은 항상(구역 안내는 다른 말을 끊음) · 너무 빠름은 5초 쿨타임 · 멈춤은 멈출 때마다 1번 · 응원은 8~10초에 1번 · 말하는 중이면 끝난 뒤
- 설정 사운드 탭 "안내 음성" 줄: 게이지(`GuardianSettings.voiceVolume`) + 음소거(`voiceGuide`). 게이지를 움직이면 예시 대사가 나온다. 음성 기준 크기는 `SoundManager._voiceVolume`(0.9)이고 게이지가 여기에 곱해진다. 예전 씬에 켜짐/꺼짐 버튼만 있으면 `BrushGame/Settings/Voice Volume Row`

## 12. 보호자 동의·회원가입, 양치 사진 액자

- 첫 실행: 타이틀 → **보호자 동의**([필수] 개인정보, [필수] 카메라) → **회원가입**(보호자 이름·이메일) → 나이 → 캐릭터 → 닉네임. 동의 기록이 없는 예전 저장 파일은 동의·가입만 받고 로비로 간다.
- 가입 정보(보호자 이름·이메일, 닉네임)는 `save.json`, 사진은 `persistentDataPath/Photos/{날짜}_{끼니}/brush_1~4.png`에만 저장한다. **가입 정보와 사진을 서버로 보내는 코드를 넣지 않는다** (동의 화면에 그렇게 명시함). 설정의 초기화는 사진까지 지운다.
- 서버로 보내는 건 이름 없는 양치 기록뿐이다 (14장). 동의 화면에 "익명 번호로 서버에 보낸다, 초기화해도 서버 기록은 지워지지 않는다"고 적혀 있으므로, 보내는 항목을 바꾸면 동의 문구(`MainSceneBuilder.PrivacyTerms`와 씬의 `Consent` 화면)도 같이 고친다.
- 양치 중 구역마다 진행도 50%에서 한 장씩 찍는다 (`PhotoBooth`, 카메라 작은 창에 번쩍임). 카메라 없이 키보드로 하면 안 찍히고 액자 칸은 캐릭터 그림으로 채운다.
- 치료 후: 완료 → **사진 액자** → 스티커판 → 지도. 액자 4종은 사진 배치·모양까지 다르다: 딸기우유(하트 4), 반짝우주(크기 다른 동그라미 지그재그), 민트거품(큰 사진 1 + 방울 3), 무지개(테이프 붙인 폴라로이드 콜라주). 고른 액자는 기억한다.
- 씬에 넣기/다시 만들기: `BrushGame/Add Signup And Photo Frame To Scene` (양치 화면은 다시 만들지 않는다). 액자 추가·배치 수정은 `MainSceneBuilder.FrameThemes` (사진 칸 4개의 위치·크기·기울기·모양).

## 13. 아이별 양치 기준 (양치 동화 측정)

6장의 판정 기준(1.5, 10, 6% 등)은 아이마다 닦는 속도·폭이 달라 맞지 않는다 (잘게·느리게 닦으면 인식 안 됨). 그래서 아이마다 재서 기준을 정한다.

- **측정 방법**: 판정 카운터와 별도로 손마다 작은 폭(`measureAmplitude` 2.5%) 카운터를 하나 더 돌린다. 방향을 바꿀 때마다 "직전 극점까지의 거리(왕복 폭, 손 크기 배수)"를, 0.2초마다 "초당 방향 전환 수"를 기록하고 가운데값을 쓴다 (`BrushMeasureRecorder`). 측정이 지금 판정 기준에 끌려가지 않게 하려는 것.
- **언제 재나**:
  - 로비에서 **처음 치료 시작**을 누르면 환자 확인 전에 **양치 동화**(`BrushStoryScreen`)를 한 번 보여 주며 잰다 (로비 들어가기 전에 양치를 시키면 "게임 전에 또 양치?"가 돼서). 마지막 장 "아픈 친구들을 도와줄래요?" → 환자 확인으로 이어진다. 터치 대신 양치로 페이지를 넘긴다. 4장(4컷 그림): 1 이빨 행성 → 2 충치균 습격(측정 3.5초) → 3 우주 치과에 연락(측정 3.5초) → 4 출동(버튼). 동화를 안 본 예전 저장 파일도 다음 치료 시작 때 한 번 본다.
  - 그림은 고른 캐릭터별: 왕자 = `Art/Story/story_boy_1~4`, 공주 = `story_girl_1~4` (원본 `Story.png`, `Story2.png` 2×2 4컷을 칸마다 잘라 저장한 사본). 카메라 영상은 배경 그림(`Art/Loading/Loading_BG`)으로 가린다 (손 인식은 계속 돈다).
  - 설정 → 게임 설정 → **양치 기준 다시 재기**로 다시 잴 수 있다 (측정 페이지 3장 × 2.5초 + 결과).
  - 양치 한 판을 끝까지 하면 그 판 값을 20% 섞어 조금씩 갱신한다 (중간에 그만두면 버림). 아직 못 쟀으면 첫 판 값을 그대로 쓴다.
- **기준 정하기** (`BrushCalibrationRules`, `CameraBrushInput` 인스펙터에서 조정. 수치는 임시값):

  | 기준 | 계산 | 범위 |
  |---|---|---|
  | 최소 폭 | 아이 왕복 폭 × 0.4 | 3% ~ 기본값(6%) |
  | 닦는 중 | 아이 속도 × 0.5 | 0.8 ~ 기본값(1.5) |
  | 과속 | 아이 속도 × 1.5 (측정 카운터 속도로 비교) | 6 ~ 기본값(10) |

  기준은 기본값보다 느슨해지기만 한다. 과속은 10을 넘지 않는다 (원래 빨리 문지르는 아이도 과속 알림을 받게).
  주의: PC 웹캠 손 인식은 초당 약 21장이라 셀 수 있는 방향 전환은 초당 7~8번 정도가 한계다. 측정값이 이미 한계 근처면 과속이 거의 안 잡힌다 (해결 방법 미정).
- 측정을 쓰는 조건: 왕복 4번 이상, 움직인 시간 4초 이상. 모자라면 버리고 기본 기준을 쓴다. 동화에서 10초 동안 못 넘기면 "다음 장 보기" 버튼이 나온다.
- 동화 화면에서는 페이지가 막히지 않게 판정을 느슨하게 한다 (폭 2.5%, 초당 0.5번).
- 키보드 입력(F2)으로 하면 손 움직임이 아니라서 측정은 늘 버려진다.
- 저장: `save.json`의 `brushCalibration`(measured, swing, rate, measuredAt, updates), `brushStorySeen`.
- 디버그 표시(`BrushDebugOverlay`를 켜면)에 지금 기준과 측정 중인 값이 나온다.
- 동화 페이지 글·그림은 씬의 `BrushStory` 오브젝트 → `BrushStoryScreen`의 페이지 목록(페이지마다 캐릭터 id별 그림 `arts`)에서 바꾼다 (그림이 없으면 "그림 자리"). 씬에 넣기/다시 만들기: `BrushGame/Add Brush Story To Scene` (그림도 다시 넣는다).

## 14. 양치 기록 서버 (Supabase) + 관리자 페이지

- 양치 한 판이 끝나거나(끝까지) 중간에 그만두면 기록 한 줄을 Supabase 표 `brush_sessions`에 보낸다 (`BrushRecordUploader`, `BrushingScreen`의 "양치 기록" 부분).
- 보내는 값: 익명 번호(`SaveData.recordId`, 이름·이메일 없음), 나이, 캐릭터, 끼니, 날짜, 끝까지 했는지, 한 판 시간, 닦은 시간, 땡땡이 시간(손은 보이는데 안 닦음), 손 안 보인 시간, 너무 빠름 시간·횟수, 방향 전환 수, 구역당 설정 시간, 구역별 닦은 시간, 아이별 기준(폭·속도), 입력(camera/keyboard), 앱 버전.
- 시간은 구역을 닦는 단계에서만 센다 (구역 소개·줌 연출, 일시정지는 빼고). 한 판 시간(`session_sec`)만 연출 포함.
- 인터넷이 없으면 `save.json`의 `pendingRecords`에 남겨 두고 다음 판이 끝날 때 다시 보낸다 (최대 50개).
- 게임에 들어간 키는 공개용(publishable)이고, 서버 권한으로 "추가만" 가능하다 (읽기·수정·삭제 불가). **secret / service_role 키는 코드나 깃허브에 넣지 않는다.**
- 끄기: 씬의 `BrushingScreen` 인스펙터 → `_sendRecords` 체크 해제.
- 관리자 페이지: 저장소의 `Admin/index.html`을 브라우저로 연다. Supabase 관리자 계정(Authentication → Users)으로 로그인해야 기록이 보인다. 회원가입은 꺼 둔다(Allow new users to sign up 끔).
