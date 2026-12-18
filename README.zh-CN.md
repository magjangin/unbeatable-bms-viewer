[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> 本文是韩文 README 的翻译。

# unbeatable-bms-viewer

**UNBEATABLE** 专用的独立 BMS 查看器与导出工具。

## 主要功能
- 从 `resources.assets` 和 `StreamingAssets\DLC\*.dlc` 扫描本体 + DLC 共 **134 首 / 695 个**官方谱面（`osu file format v14`）
- 解析 UNBEATABLE 的左右 Flip 切换和音符类型（`Default`、`Dodge`、`Setpiece`、`Hold`、`Double`、`Spam`、`Brawl`）
- 转换为 `#BMSEDITER_PROFILE unbeatable`（`16/11/12` 右侧，`13/14/15` 左侧，`18` 翻转）格式的 `.bms`
- 从 `BGM.bank` / `Master.bank` 提取 FMOD FSB5 音频，并支持整个文件夹导出

## 构建与运行
```powershell
dotnet build UnbeatableBmsViewer.csproj -c Release
dotnet run --project UnbeatableBmsViewer.csproj -c Release
```
