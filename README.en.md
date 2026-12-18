[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> This is a translation of the Korean README.

# unbeatable-bms-viewer

A standalone BMS viewer & exporter for **UNBEATABLE**.

## Features
- Scans **134 songs / 695** official beatmaps (`osu file format v14`) from the base game + DLC in `resources.assets` and `StreamingAssets\DLC\*.dlc`
- Parses UNBEATABLE's left/right Flip toggle and note types (`Default`, `Dodge`, `Setpiece`, `Hold`, `Double`, `Spam`, `Brawl`)
- Converts to `.bms` in the `#BMSEDITER_PROFILE unbeatable` format (`16/11/12` right, `13/14/15` left, `18` flip)
- Extracts FMOD FSB5 audio from `BGM.bank` / `Master.bank`, and supports whole-folder export

## Build & Run
```powershell
dotnet build UnbeatableBmsViewer.csproj -c Release
dotnet run --project UnbeatableBmsViewer.csproj -c Release
```
