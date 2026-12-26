[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> 本文是韩文 README 的翻译。

# unbeatable-bms-viewer

**UNBEATABLE** 专用的独立 BMS 查看器与导出工具。

## 主要功能
- 曲目列表：像游戏里一样在最左侧显示封面，可按曲名、艺术家搜索。封面也显示在详情中，并在整个文件夹导出时保存为 `cover.png`。
- 从 `resources.assets` 和 `StreamingAssets\DLC\*.dlc` 扫描本体 + DLC 共 **157 首 / 836 个**官方谱面（`osu file format v14`，包括没有文件头、以 `//output from TaroNuke's unity editor` 开头的谱面）
- 解析 UNBEATABLE 的左右 Flip 切换和音符类型（`Default`、`Dodge`、`Setpiece`、`Hold`、`Double`、`Spam`、`Brawl`）
- 转换为 `#BMSEDITER_PROFILE unbeatable`（`16/11/12` 右侧，`13/14/15` 左侧，`18` 翻转）格式的 `.bms`
- 从 `BGM.bank` / `Master.bank` 提取 FMOD FSB5 音频，并支持整个文件夹导出

## 使用提示
- 用 **폴더 찾기…**（浏览）选择游戏文件夹，或直接把文件夹拖到窗口上。
- 快捷键：`Ctrl+F` 搜索，`Ctrl+E` 整个文件夹导出，`Ctrl+S` 导出 `.bms`，`F5` 重新扫描

## BMS 输出规则
- 通道和键音代码遵循上述 `#BMSEDITER_PROFILE` 格式。
- 音频偏移: 第 0 小节为第一个（非继承）时间点，更早的音符按整小节后移，并相应计入偏移。`#BMSEDITER_OFFSET <ms>` 以 `0.####` 格式写在 `#BMSEDITER_PROFILE` 正下方，为 0 时省略（编辑器规则: 谱面时间 = 音频时间 + ms/1000，限制 ±60000ms）。
- 冲突处理: 落在同一通道同一位置（每小节 768 分）的事件不会被覆盖。长按结尾优先，紧随其后的长按开头/音符后移 1/768 小节；因取整而重叠的不同时刻按时间顺序放到相邻位置。同时音符不会丢弃，而是放到相邻最多 3/768 小节的空位。只有这些位置也被占用时才会合并，状态栏显示“N 个音符重叠已合并”警告。
- BPM 表: BPM 值按输出精度（小数点后 3 位）取整后不重复地登记到 `#BPM01~FF`，超过 255 种时之后的变化无法输出并显示警告。
- 文件名: 资源包/资源名中的 Windows 非法字符（`<>:"/\|?*`、控制字符）替换为 `_`，去除末尾的点和空格，保留名（`CON`、`PRN`、`AUX`、`NUL`、`CONIN$`、`CONOUT$`、`COM1~9`、`LPT1~9`）前加 `_`；同一次文件夹导出中重名的文件保存为 `名称 (2).bms`。

## 已知限制
- 连续长按（结尾与下一个开头同一时刻）中，下一个开头会延后 1/768 小节记录。
- 带长按标志的 `Brawl` 音符因配置中没有 Brawl 长按结尾代码，按普通长按（`04`/`05`）输出（游戏内行为未确认）。
- 文件夹导出时同名难度会保存为 `Hard (2).bms` 等。

## 构建与运行
```powershell
dotnet build UnbeatableBmsViewer.csproj -c Release
dotnet run --project UnbeatableBmsViewer.csproj -c Release
```
