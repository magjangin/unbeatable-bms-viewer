# unbeatable-bms-viewer (`AGENTS.md`)

**UNBEATABLE (Steam App ID `2240620`)** 전용 독립 BMS 뷰어 & 추출기(`.NET 10.0` + `Avalonia 12.2.1` + `AssetsTools.NET 3.0.2` + `Fmod5Sharp 3.0.1`).

- **대상 경로:** `H:\steam\steamapps\common\UNBEATABLE` (Steam Build `27282936`, LastUpdated `2026-12-11`, `AutoUpdateBehavior=0` 미고정)
- **에셋 스캔:** `UNBEATABLE_Data\resources.assets`(Unity 6 TypeTree 미포함 TextAsset 직접 바이너리 리더 폴백 및 크기 경계 검사 포함) 및 `StreamingAssets\DLC\*.dlc` 번들에서 본편+DLC **134곡 / 695개** 공식 `osu file format v14` 비트맵을 스캔한다. `AssetsTools.NET`의 `LoadBundleFile(path)`/`LoadAssetsFile(path)`는 실패 시 내부 스트림이 누수되므로 호출 측 `using var fs = File.OpenRead(...)`로 스트림 수명을 관리한다.
- **BMS 규격:** `#BMSEDITER_PROFILE unbeatable` (`16/11/12` 우측 Top/Mid/Low, `13/14/15` 좌측 Top/Mid/Low, `18` Flip/Center, `Default`/`Dodge`/`Setpiece`/`Hold`/`Double`/`Spam`/`Brawl` 키음 매핑).
- **오디오 추출:** `StreamingAssets\BGM.bank` / `Master.bank`를 스트림으로 스캔해 `FSB5` 헤더 경계를 검증한 뒤 해당 블록만 읽어 매칭하고(정확 일치 우선, 부분 일치 폴백), 무손실 추출한다.
- **테스트 & 패키징:** `UnbeatableBmsViewer.Tests` (xUnit, **27개 테스트**), `publish.bat`(win-x64 단일 EXE), `run.bat`(실행기).

```powershell
dotnet build "H:\source\repos\unbeatable-bms-viewer\UnbeatableBmsViewer.csproj" -c Release
dotnet test "H:\source\repos\unbeatable-bms-viewer\UnbeatableBmsViewer.Tests\UnbeatableBmsViewer.Tests.csproj" -c Release
dotnet run --project "H:\source\repos\unbeatable-bms-viewer\UnbeatableBmsViewer.csproj" -c Release
dotnet "H:\source\repos\unbeatable-bms-viewer\bin\Release\net10.0\UnbeatableBmsViewer.dll" --verify "H:\steam\steamapps\common\UNBEATABLE"
```
