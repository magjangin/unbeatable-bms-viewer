[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> This is a translation of the Korean README.

# unbeatable-bms-viewer

A standalone BMS viewer & exporter for **UNBEATABLE**.

## Features
- Song list: jackets on the left like the in-game list, with title and artist; the cover is also shown in the detail view and saved as `cover.png` when extracting a folder
- Scans **157 songs / 836** official beatmaps (`osu file format v14`, including headerless ones that start with `//output from TaroNuke's unity editor`) from the base game + DLC in `resources.assets` and `StreamingAssets\DLC\*.dlc`
- Parses UNBEATABLE's left/right Flip toggle and note types (`Default`, `Dodge`, `Setpiece`, `Hold`, `Double`, `Spam`, `Brawl`)
- Converts to `.bms` in the `#BMSEDITER_PROFILE unbeatable` format (`16/11/12` right, `13/14/15` left, `18` flip)
- Extracts FMOD FSB5 audio from `BGM.bank` / `Master.bank`, and supports whole-folder export

## Tips
- Pick the game folder with **폴더 찾기…** (Browse) or drop it onto the window.
- Shortcuts: `Ctrl+F` search, `Ctrl+E` extract to a folder, `Ctrl+S` export `.bms`, `F5` rescan

## BMS Output Rules
- Channels and keysound codes follow the `#BMSEDITER_PROFILE` format above.
- Audio offset: measure 0 is the first (uninherited) timing point; earlier notes are shifted by whole measures and the offset accounts for it. `#BMSEDITER_OFFSET <ms>` is written right below `#BMSEDITER_PROFILE` in `0.####` format and omitted when 0 (editor rule: chart time = audio time + ms/1000, limited to ±60000 ms).
- Collisions: events that land on the same channel and slot (768 per measure) are never overwritten. A hold end wins and the following hold start/note is moved 1/768 measure later; distinct times that round to the same slot go to neighboring slots in time order. Simultaneous notes are kept by moving them to free slots up to 3/768 measure away. Only when those slots are also taken are they merged, and the status bar shows a "N notes overlapped and were merged" warning.
- BPM table: BPM values are rounded to the printed precision (3 decimals) and registered once in `#BPM01-FF`; beyond 255 distinct values the remaining changes cannot be written and a warning is shown.
- File names: Windows-invalid characters in bundle/asset names (`<>:"/\|?*`, control characters) become `_`, trailing dots/spaces are removed, reserved names (`CON`, `PRN`, `AUX`, `NUL`, `CONIN$`, `CONOUT$`, `COM1-9`, `LPT1-9`) get a `_` prefix, and duplicates within one folder export become `name (2).bms`.

## Known Limitations
- In chained holds (end and next start at the same instant) the next start is written 1/768 measure late.
- `Brawl` notes with the hold bit are written as regular holds (`04`/`05`) because the profile has no Brawl hold-end code (in-game behaviour unverified).
- In a folder export, repeated difficulty names are saved as `Hard (2).bms` and so on.

## Build & Run
```powershell
dotnet build UnbeatableBmsViewer.csproj -c Release
dotnet run --project UnbeatableBmsViewer.csproj -c Release
```
