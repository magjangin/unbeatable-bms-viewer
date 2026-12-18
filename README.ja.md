[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> この文書は韓国語 README の翻訳です。

# unbeatable-bms-viewer

**UNBEATABLE** 専用のスタンドアロン BMS ビューア & エクスポーターです。

## 主な機能
- `resources.assets` および `StreamingAssets\DLC\*.dlc` から本編 + DLC の **134 曲 / 695 個**の公式ビートマップ（`osu file format v14`）をスキャン
- UNBEATABLE の左右 Flip 切り替えとノーツタイプ（`Default`、`Dodge`、`Setpiece`、`Hold`、`Double`、`Spam`、`Brawl`）を解析
- `#BMSEDITER_PROFILE unbeatable`（`16/11/12` 右、`13/14/15` 左、`18` フリップ）形式の `.bms` へ変換
- `BGM.bank` / `Master.bank` から FMOD FSB5 オーディオを抽出、フォルダごとの抽出にも対応

## ビルドと実行
```powershell
dotnet build UnbeatableBmsViewer.csproj -c Release
dotnet run --project UnbeatableBmsViewer.csproj -c Release
```
