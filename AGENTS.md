# unbeatable-bms-viewer (`AGENTS.md`)

**UNBEATABLE (Steam App ID `2240620`)** 전용 독립 BMS 뷰어 & 추출기(`.NET 10.0` + `Avalonia 12.2.1` + `AssetsTools.NET 3.0.2` + `Fmod5Sharp 3.0.1`).

- **대상 경로:** `H:\steam\steamapps\common\UNBEATABLE` (Steam Build `27282936`, LastUpdated `2026-12-11`, `AutoUpdateBehavior=0` 미고정)
- **에셋 스캔:** `UNBEATABLE_Data\resources.assets`(Unity 6 TypeTree 미포함 TextAsset 직접 바이너리 리더 폴백 및 크기 경계 검사 포함) 및 `StreamingAssets\DLC\*.dlc` 번들에서 본편+DLC **157곡 / 836개** 공식 `osu file format v14` 비트맵을 스캔한다. `AssetsTools.NET`의 `LoadBundleFile(path)`/`LoadAssetsFile(path)`는 실패 시 내부 스트림이 누수되므로 호출 측 `using var fs = File.OpenRead(...)`로 스트림 수명을 관리한다.
- **BMS 규격:** `#BMSEDITER_PROFILE unbeatable` (`16/11/12` 우측 Top/Mid/Low, `13/14/15` 좌측 Top/Mid/Low, `18` Flip/Center, `Default`/`Dodge`/`Setpiece`/`Hold`/`Double`/`Spam`/`Brawl` 키음 매핑).
- **오디오 추출:** `StreamingAssets\BGM.bank` / `Master.bank`를 스트림으로 스캔해 `FSB5` 헤더 경계를 검증한 뒤 해당 블록만 읽어 매칭하고(정확 일치 우선, 부분 일치 폴백), 무손실 추출한다.
- **테스트 & 패키징:** `UnbeatableBmsViewer.Tests` (xUnit, **28개 테스트**), `publish.bat`(win-x64 단일 EXE), `run.bat`(실행기).

```powershell
dotnet build "H:\source\repos\unbeatable-bms-viewer\UnbeatableBmsViewer.csproj" -c Release
dotnet test "H:\source\repos\unbeatable-bms-viewer\UnbeatableBmsViewer.Tests\UnbeatableBmsViewer.Tests.csproj" -c Release
dotnet run --project "H:\source\repos\unbeatable-bms-viewer\UnbeatableBmsViewer.csproj" -c Release
dotnet "H:\source\repos\unbeatable-bms-viewer\bin\Release\net10.0\UnbeatableBmsViewer.dll" --verify "H:\steam\steamapps\common\UNBEATABLE"
```

## 동시 노트 처리 (2026-12-22)

- 같은 채널·같은 순간의 노트는 실제 채보에 있다(본편·DLC 21개 채보에 노트 393개). 예전에는 하나로 합쳐 버렸지만, 이제 Rust판과 같이 1/768마디 옆 빈 칸에 둔다(홀드 끝은 앞, 나머지는 뒤부터). 양옆까지 차 있을 때만 합치고 경고한다.
- 단노트는 `0, +1, -1, +2, -2, +3, -3`(1/768마디) 순으로 빈 칸을 찾는다. 한 순간에 같은 채널로 최대 5개까지 겹치기 때문이다.
- **채보 판별(2026-12-22):** 채보인지는 본문 전체에서 `[HitObjects]`를 찾아 판단한다. 141개 채보는 `osu file format` 줄 없이 `//output from TaroNuke's unity editor`로 시작하고 `[HitObjects]`가 1600바이트 뒤에도 있다. **실패했던 방법:** 앞 256바이트만 보던 예전 코드는 141개 채보(Waiting, NO SIGNAL 등)를 경고 없이 빠뜨렸다.
- **전곡 비교(2026-12-22):** 836개 채보에서 Rust판과 곡·채보 목록이 같다. 남은 차이는 1/384마디 이내의 위치와 `ambush_unwinnable`(한 마디 500개가 넘는 노트, 양쪽 모두 경고 표시)뿐이다.
