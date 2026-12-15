# unbeatable-bms-viewer (`AGENTS.md`)

**UNBEATABLE (Steam App ID `2240620`)** 전용 독립 BMS 뷰어 & 추출기(`.NET 10.0` + `Avalonia 12.2.1` + `AssetsTools.NET 3.0.2` + `Fmod5Sharp 3.0.1`).

- **대상 경로:** `H:\steam\steamapps\common\UNBEATABLE`
- **에셋 스캔:** `UNBEATABLE_Data\resources.assets`(Unity 6 TypeTree 미포함 TextAsset 직접 바이너리 리더 폴백 포함) 및 `StreamingAssets\DLC\*.dlc` 번들에서 본편+DLC **134곡 / 695개** 공식 `osu file format v14` 비트맵을 스캔한다.
- **BMS 규격:** `#BMSEDITER_PROFILE unbeatable` (`16/11/12` 우측 Top/Mid/Low, `13/14/15` 좌측 Top/Mid/Low, `18` Flip/Center, `Default`/`Dodge`/`Setpiece`/`Hold`/`Double`/`Spam`/`Brawl` 키음 매핑).
- **오디오 추출:** `StreamingAssets\BGM.bank` / `Master.bank`에서 FMOD FSB5 샘플을 매칭해 무손실 추출한다.

```powershell
dotnet build "H:\source\repos\unbeatable-bms-viewer\UnbeatableBmsViewer.csproj" -c Release
dotnet run --project "H:\source\repos\unbeatable-bms-viewer\UnbeatableBmsViewer.csproj" -c Release
dotnet "H:\source\repos\unbeatable-bms-viewer\bin\Release\net10.0\UnbeatableBmsViewer.dll" --verify "H:\steam\steamapps\common\UNBEATABLE"
```
