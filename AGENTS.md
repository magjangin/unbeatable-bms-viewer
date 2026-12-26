# unbeatable-bms-viewer (`AGENTS.md`)

**UNBEATABLE (Steam App ID `2240620`)** 전용 독립 BMS 뷰어 & 추출기(`.NET 10.0` + `Avalonia 12.2.2` + `AssetsTools.NET 3.0.2` + `Fmod5Sharp 3.0.1`).

- **대상 경로:** `H:\steam\steamapps\common\UNBEATABLE` (Steam Build `27282936`, LastUpdated `2026-12-11`, `AutoUpdateBehavior=0` 미고정)
- **에셋 스캔:** `UNBEATABLE_Data\resources.assets`(Unity 6 TypeTree 미포함 TextAsset 직접 바이너리 리더 폴백 및 크기 경계 검사 포함) 및 `StreamingAssets\DLC\*.dlc` 번들에서 본편+DLC **157곡 / 836개** 공식 `osu file format v14` 비트맵을 스캔한다. `AssetsTools.NET`의 `LoadBundleFile(path)`/`LoadAssetsFile(path)`는 실패 시 내부 스트림이 누수되므로 호출 측 `using var fs = File.OpenRead(...)`로 스트림 수명을 관리한다.
- **BMS 규격:** `#BMSEDITER_PROFILE unbeatable` (`16/11/12` 우측 Top/Mid/Low, `13/14/15` 좌측 Top/Mid/Low, `18` Flip/Center, `Default`/`Dodge`/`Setpiece`/`Hold`/`Double`/`Spam`/`Brawl` 키음 매핑).
- **오디오 추출:** 게임의 곡 이름을 뱅크의 오디오 테이블에서 찾아(`Services/FmodSoundTable.cs`) 그 샘플 하나만 읽어 무손실 추출한다. 자세한 것은 아래 "음원 찾기".
- **테스트 & 패키징:** `UnbeatableBmsViewer.Tests` (xUnit, **59개 테스트**), `publish.bat`(win-x64 단일 EXE), `run.bat`(실행기).

```powershell
dotnet build "H:\source\repos\unbeatable-bms-viewer\UnbeatableBmsViewer.csproj" -c Release
dotnet test "H:\source\repos\unbeatable-bms-viewer\UnbeatableBmsViewer.Tests\UnbeatableBmsViewer.Tests.csproj" -c Release
dotnet run --project "H:\source\repos\unbeatable-bms-viewer\UnbeatableBmsViewer.csproj" -c Release
dotnet "H:\source\repos\unbeatable-bms-viewer\bin\Release\net10.0\UnbeatableBmsViewer.dll" --verify "H:\steam\steamapps\common\UNBEATABLE"
```

## 음원 찾기 (2026-12-24)

- **게임이 음원을 고르는 방법:** `RhythmTracker`가 FMOD `getSoundInfo(곡 이름)`을 부른다. 곡 이름은 곡 표의 `Song.name`이고(대소문자 가림), 뱅크의 `STBL` 조각에 "이름 해시 → 샘플 번호"가 있다. 해시는 Bob Jenkins lookup3(hashlittle2, 값 `b<<32|c`)이다. `STBL` = u32 1, u32 묶음 번호, u16 개수, u64 해시(오름차순), u16 개수, u24 샘플 번호. `SNDH` = u16 표시, u16 8, 묶음마다 u32 위치·크기.
- **DLC 음원**은 `.dlc` 번들 안 TextAsset에 뱅크째로 들어 있다(`chicago` 43MB, `deluxeedition` 32MB). 곡 이름은 본편과 겹치지 않는다.
- **실패했던 방법:** 비트맵의 `AudioFilename`은 대부분 `audio.mp3`이고 `Master.bank`에는 이름이 `audio`인 샘플이 65개다. 예전에는 그중 첫 번째를 골라 약 60곡(Call_Home, Stolen, HARM ASSAULT 등)에서 똑같은 엉뚱한 음원이 나왔다. **2026-12-24 전에 이 판으로 뽑은 UNBEATABLE 음원은 다시 뽑아야 한다**(채보는 그대로 써도 된다). **샘플 이름 비교를 앞세우지 말 것.** 이름 비교는 표에 없는 곡(`beat has a bad day`, `RETUNED`)에만 쓰고, `audio`·`song`·`music`·`bgm`은 이름으로 치지 않는다.
- **결과:** 157곡 중 155곡. 153곡은 표로, 2곡은 이름으로 찾는다. `Empty Diary ~acoustic ver~`와 `retuned_wip_moped`는 게임에도 음원이 없다. 게임의 `fmodstudio.dll`에 직접 물은 168개 이름과 모두 같고, 닷넷판과 Rust판이 고른 음원도 157곡 모두 같다.
- 한 제목에 다른 음원이 섞인 곡(Forever Now, Infinity Chase, PRONTO A MOLTO, PROPER RHYTHM)은 채보가 많은 쪽 음원을 꺼내고 나머지가 몇 개인지 경고한다.
- 300MB 뱅크를 통째로 메모리에 올리지 않는다. 테스트: `FmodSoundTableTests`.

## 동시 노트 처리 (2026-12-22)

- 같은 채널·같은 순간의 노트는 실제 채보에 있다(본편·DLC 21개 채보에 노트 393개). 예전에는 하나로 합쳐 버렸지만, 이제 Rust판과 같이 1/768마디 옆 빈 칸에 둔다(홀드 끝은 앞, 나머지는 뒤부터). 양옆까지 차 있을 때만 합치고 경고한다.
- 단노트는 `0, +1, -1, +2, -2, +3, -3`(1/768마디) 순으로 빈 칸을 찾는다. 한 순간에 같은 채널로 최대 5개까지 겹치기 때문이다.
- **채보 판별(2026-12-22):** 채보인지는 본문 전체에서 `[HitObjects]`를 찾아 판단한다. 141개 채보는 `osu file format` 줄 없이 `//output from TaroNuke's unity editor`로 시작하고 `[HitObjects]`가 1600바이트 뒤에도 있다. **실패했던 방법:** 앞 256바이트만 보던 예전 코드는 141개 채보(Waiting, NO SIGNAL 등)를 경고 없이 빠뜨렸다.
- **전곡 비교(2026-12-22):** 836개 채보에서 Rust판과 곡·채보 목록이 같다. 남은 차이는 위치 반올림(2026-12-23 768분할로 바꿔 해소)과 `ambush_unwinnable`(한 마디 500개가 넘는 노트, 양쪽 모두 경고 표시)뿐이다.

## 노트를 놓는 격자 (2026-12-23)

- 노트와 BPM 변경은 한 마디 **768분할**에 반올림해 놓고, 줄 길이는 최대공약수로 줄인다(`Services/BmsEventGrid.cs`의 `BasePos`). Rust판 `fine_tick`와 같은 규칙이며, 두 판을 함께 고친다.
- 예전에는 192분할에 먼저 반올림하고 칸이 겹칠 때만 768분할을 썼다. 그래서 5·7연음처럼 격자 밖에 놓인 노트가 최대 1/384마디(BPM 120에서 5.2ms) 어긋났다. **192분할로 되돌리지 말 것.**
- 전체 836개 채보를 모드 파서로 다시 읽은 비교: 3ms 넘게 어긋난 노트 315 → 0개(28개 채보 → 0개, 최대 2.49ms). 합쳐진 208개는 장난 채보 `ambush unwinnable`에서 한 순간에 8개 넘게 겹친 `Brawl`이다. **변속·스윙이 들어간 채보는 다시 뽑는 편이 좋다.**
- **왕복 대조(2026-12-24, 모드 v0.4.4. 2026-12-26 v0.5.1로 다시 대조하면 이 38개와, 같은 칸에 겹쳐 뷰어가 한 칸 3.4ms 옮긴 노트를 더해 204개):** 836개 채보 중 어긋난 노트는 `reflecting back. (seven years different remix)` 세 난이도의 38개뿐이다. 이 곡은 같은 레인에서 `Double` 노트가 끝나기 전에 다음 것이 시작하는데, 모드는 같은 레인·종류를 시작→끝 순서로 번갈아 짝지어 겹침을 표현하지 못한다(BMS 규격의 한계, 플립 채널 `18`은 따로 처리됨).
- 두 판 비교(2026-12-23): 829개 채보 중 827개가 두 판에서 완전히 같다. 나머지는 이웃 칸 하나와 `ambush unwinnable`이다.
- 테스트: `BmsEventGridPlacementTests` 포함 xUnit 45개 통과.

## 화면 모양 (2026-12-23)

- 시작 화면에 목록 안내(찾는 중·검색 결과 없음·곡 없음)와 미리보기 안내가 나온다. 안내·끌어다 놓기·단축키는 모두 `MainWindow.Guide.cs`에 있고, 곡을 읽고 내보내는 흐름(`MainWindow.axaml.cs`)은 건드리지 않는다. 뷰어 7곳이 같은 파일을 쓴다(이름공간과 목록 이름만 다름).
- 단축키: Ctrl+F 검색, Ctrl+E 폴더째 추출, Ctrl+S `.bms` 내보내기, F5 다시 스캔, 경로 칸에서 Enter.
- 스캔 중인지는 상태 문구가 `중...`으로 끝나는지로 판단한다. 문구를 바꿀 때 이 끝말을 지킨다.
- `Styles/Hwa.axaml`은 도구 31곳이 함께 쓰는 공통 모양이다(버튼·탭 크기, 카드, 순서 번호, 빈 목록 안내). **이 저장소에서만 고치지 말 것.** 이 도구에만 필요한 모양은 `App.axaml`이나 화면 파일에 둔다. 강조색과 바탕색은 `App.axaml`의 `FluentTheme.Palettes`에 있다.
- 빈 목록에는 다음에 할 일을 적는다(`StackPanel Classes="empty"`). 목록 항목 수 바인딩은 `IsVisible="{Binding !#목록이름.ItemCount}"`.
- 화면 확인은 Avalonia.Headless로 실제 앱을 창 없이 띄워 그림으로 뽑아서 했다(어두운 테마). 마우스로 직접 눌러 보는 실기는 하지 않았다.

## 곡 목록과 자켓 (2026-12-23)

- 왼쪽 목록은 리듬게임 곡 목록처럼 **맨 왼쪽에 자켓**이 온다. 자켓을 빼거나 글자만 있는 목록으로 되돌리지 말 것(사용자 요청).
- 자켓 출처: 곡 표가 가리키는 Sprite. 본편은 `resources.assets`의 `BeatmapIndex`, DLC는 각 `.dlc`의 `DlcSongIndex`이고 곡 한 개의 칸 순서가 같다(`UnbeatableCovers.Parse`). 비트맵 TextAsset의 PathId로 곡과 짝을 짓는다. 이야기에서만 나오는 26곡은 자켓이 없다.
- 제목 출처: 비트맵 머리말의 제목·아티스트(전과 같음).
- 상세 화면에도 커버가 나오고 폴더째 추출에 `cover.png`가 들어간다(전에는 커버를 아예 읽지 않았다).
- 화면에 보이는 제목·아티스트는 목록과 상세 제목에만 쓴다. BMS의 `#TITLE`과 추출 폴더 이름은 전과 같다.
- `Jackets/`와 `Styles/SongList.axaml`은 BMS 뷰어 8곳이 함께 쓰는 같은 파일이다. **한 곳만 고치지 말 것.** 게임마다 다른 것은 자켓 위치(`JacketRef`)와 제목을 정하는 부분뿐이다.
- 읽는 방식: 화면에 보이는 줄만 요청하고, 방금 보인 것부터 작업자 2개가 읽는다. 한 파일은 한 작업자만 연다. 번들은 풀지 않고 필요한 조각만 읽는다(`unpackIfPacked: false`).
- 줄인 그림(짧은 변 112px)은 `%LOCALAPPDATA%\hwa-bms-viewer\jackets\unbeatable`에 남아 다음 실행 때 바로 나온다. 게임 파일의 크기나 수정 시각이 바뀌면 새로 읽고, 4000장을 넘으면 오래된 것부터 지운다. 폴더를 통째로 지워도 된다.
- 자켓을 읽지 못하면 ♪ 칸으로 두고 목록·변환·추출은 그대로 돌아간다.
- 확인: 실제 게임 자료로 모든 곡의 자켓을 읽어 보고, 창 없이 띄운 앱에서 목록·선택·중간으로 바로 내리기를 그림으로 확인했다.
