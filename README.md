[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# unbeatable-bms-viewer

**UNBEATABLE** 전용 독립 BMS 뷰어 & 추출기입니다.

## 주요 기능
- `resources.assets` 및 `StreamingAssets\DLC\*.dlc`에서 본편+DLC **134곡 / 695개** 공식 비트맵(`osu file format v14`) 스캔
- UNBEATABLE 좌/우 Flip 토글 및 노트 타입(`Default`, `Dodge`, `Setpiece`, `Hold`, `Double`, `Spam`, `Brawl`) 파싱
- `#BMSEDITER_PROFILE unbeatable` (`16/11/12` 우측, `13/14/15` 좌측, `18` 플립) 규격 `.bms` 변환
- `BGM.bank` / `Master.bank`에서 FMOD FSB5 오디오 추출 및 폴더째 추출 지원

## 빌드 및 실행
```powershell
dotnet build UnbeatableBmsViewer.csproj -c Release
dotnet run --project UnbeatableBmsViewer.csproj -c Release
```
