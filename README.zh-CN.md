[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> 本文是韩文 README 的翻译。

# pump-it-up-rise-bms-viewer

**PUMP IT UP RISE** 专用的独立 BMS 查看器与导出工具。

## 主要功能
- 曲目列表：像游戏里一样在最左侧显示封面，并列出曲名、艺术家和难度；可按曲名、艺术家或 ID 搜索。
- 解密并解析 `DataAssets\` 中加密的官方 **NX20** 步谱和 **MP3** 音频（已验证旧版本 450 首 / 最新 Steam 598 首）
- 从 `preview_assets_<ID>\preview_*.bundle` 解码封面图（`Texture2D`）
- 转换为 `#BMSEDITER_PROFILE pump_it_up_rise`（5 键 `16, 11, 12, 13, 14`，10 键 `26~24`）格式的 `.bms`
- 整个文件夹导出：所有难度的 `.bms` + `music.mp3` + `cover.png`

## 使用提示
- 用 **폴더 찾기…**（浏览）选择游戏文件夹，或直接把文件夹拖到窗口上。
- 快捷键：`Ctrl+F` 搜索，`Ctrl+E` 整个文件夹导出，`Ctrl+S` 导出 `.bms`，`F5` 重新扫描

## BMS 输出规则
- 通道和键音代码遵循上述 `#BMSEDITER_PROFILE` 格式。
- 音频偏移: 第 0 小节为第一个 BPM 块的 `msStart`，视其为音频时间并写入 `-msStart`。`#BMSEDITER_OFFSET <ms>` 以 `0.####` 格式写在 `#BMSEDITER_PROFILE` 正下方，为 0 时省略（编辑器规则: 谱面时间 = 音频时间 + ms/1000，限制 ±60000ms）。
- 冲突处理: 落在同一通道同一位置（每小节 768 分）的事件不会被覆盖。长按结尾优先，紧随其后的长按开头/音符后移 1/768 小节；因取整而重叠的不同时刻按时间顺序放到相邻位置。同时音符不会丢弃，而是放到相邻 1/768 小节的空位。只有相邻位置也被占用时才会合并，状态栏显示“N 个音符重叠已合并”警告。
- BPM 表: BPM 值按输出精度（小数点后 3 位）取整后不重复地登记到 `#BPM01~FF`，超过 255 种时之后的变化无法输出并显示警告。
- 文件名: 资源包/资源名中的 Windows 非法字符（`<>:"/\|?*`、控制字符）替换为 `_`，去除末尾的点和空格，保留名（`CON`、`PRN`、`AUX`、`NUL`、`CONIN$`、`CONOUT$`、`COM1~9`、`LPT1~9`）前加 `_`；同一次文件夹导出中重名的文件保存为 `名称 (2).bms`。

## 已知限制
- 连续长按（结尾与下一个开头同一时刻）中，下一个开头会延后 1/768 小节记录。
- 块之间的空白与重叠会转换为空拍和 BPM 变化，因此音符保持游戏内时间。但音符放在 1/768 小节的格子上，在很慢的段落可能偏差一格。
- 游戏不判定的装饰音符以及道具/特殊格不会写入 BMS，去掉的数量显示在原文预览末尾。
- 将 `msStart` 视为相对音频开头的解释尚未用实际游戏音频验证。

## 构建与运行
```powershell
dotnet build PiuRiseBmsViewer.csproj -c Release
dotnet test PiuRiseBmsViewer.Tests\PiuRiseBmsViewer.Tests.csproj -c Release
dotnet run --project PiuRiseBmsViewer.csproj -c Release
```
