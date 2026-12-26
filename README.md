[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# unbeatable-bms-viewer

**UNBEATABLE** 전용 독립 BMS 뷰어 & 추출기입니다.

## 주요 기능
- 곡 목록: 게임 화면처럼 맨 왼쪽에 자켓이 보이고 제목·아티스트로 검색됩니다. 커버는 상세 화면에도 나오고 폴더째 추출에 `cover.png`로 들어갑니다.
- `resources.assets` 및 `StreamingAssets\DLC\*.dlc`에서 본편+DLC **157곡 / 836개** 공식 비트맵(`osu file format v14` 및 헤더 줄 없는 `//output from TaroNuke's unity editor` 형식) 스캔
- UNBEATABLE 좌/우 Flip 토글 및 노트 타입(`Default`, `Dodge`, `Setpiece`, `Hold`, `Double`, `Spam`, `Brawl`) 파싱
- `#BMSEDITER_PROFILE unbeatable` (`16/11/12` 우측, `13/14/15` 좌측, `18` 플립) 규격 `.bms` 변환
- `BGM.bank` / `Master.bank`에서 FMOD FSB5 오디오 추출 및 폴더째 추출 지원

## 사용 팁
- 게임 폴더는 **폴더 찾기…**로 고르거나 창에 끌어다 놓으면 됩니다.
- 단축키: `Ctrl+F` 검색, `Ctrl+E` 폴더째 추출, `Ctrl+S` `.bms` 내보내기, `F5` 다시 스캔

## BMS 출력 규칙
- 채널·키음 코드는 위 `#BMSEDITER_PROFILE` 규격을 따릅니다.
- 오디오 오프셋: 0마디는 첫 (상속되지 않은) 타이밍 포인트이며, 그보다 앞선 노트는 마디 단위로 밀어 담고 그만큼 오프셋에 반영합니다. `#BMSEDITER_OFFSET <ms>`는 `#BMSEDITER_PROFILE` 바로 아래에 `0.####` 형식으로 쓰며, 0이면 생략합니다 (에디터 규칙: 차트 시각 = 오디오 시각 + ms/1000, ±60000ms 제한).
- 충돌 처리: 같은 채널·같은 칸(한 마디 768분할)에 이벤트가 겹치면 덮어쓰지 않습니다. 홀드 끝이 우선이며 바로 이어지는 홀드 시작/노트는 1/768마디 뒤로 밀고, 서로 다른 시각이 반올림으로 겹친 경우 시각 순서대로 옆 칸에 놓습니다. 같은 순간의 동시 노트는 버리지 않고 1/768마디 간격의 옆 빈 칸(최대 3칸)에 놓습니다. 그 칸들까지 차 있을 때만 하나로 합쳐지고 상태 표시줄에 `N개 노트가 겹쳐 합쳐졌습니다` 경고가 표시됩니다.
- BPM 테이블: BPM 값은 출력 자릿수(소수 셋째 자리)로 반올림해 중복 없이 `#BPM01~FF`에 등록하며, 255종을 넘으면 이후 변경은 출력하지 못하고 경고를 표시합니다.
- 파일 이름: 번들/에셋 이름의 Windows 금지 문자(`<>:"/\|?*`, 제어 문자)는 `_`로 바꾸고 끝의 점·공백을 지우며, 예약어(`CON`, `PRN`, `AUX`, `NUL`, `CONIN$`, `CONOUT$`, `COM1~9`, `LPT1~9`)는 앞에 `_`를 붙입니다. 한 번의 폴더째 추출 안에서 같은 이름은 `이름 (2).bms`처럼 번호를 붙입니다.

## 알려진 한계
- 연속 홀드(끝과 다음 시작이 같은 순간)는 다음 시작이 1/768마디 늦게 기록됩니다.
- 홀드 비트가 있는 `Brawl` 노트는 프로필에 Brawl 홀드 끝 코드가 없어 일반 홀드(`04`/`05`)로 출력됩니다 (게임 내 동작 미확인).
- 폴더째 추출에서 같은 난이도 이름이 여러 개면 `Hard (2).bms`처럼 저장됩니다.

## 빌드 및 실행
```powershell
dotnet build UnbeatableBmsViewer.csproj -c Release
dotnet run --project UnbeatableBmsViewer.csproj -c Release
```
