[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> 本文是韩文 README 的翻译。

# pump-it-up-rise-bms-viewer

**PUMP IT UP RISE** 专用的独立 BMS 查看器与导出工具。

## 主要功能
- 解密并解析 `DataAssets\` 中加密的官方 **NX20** 步谱和 **MP3** 音频（支持 450 首曲目）
- 从 `preview_assets_<ID>\preview_*.bundle` 解码封面图（`Texture2D`）
- 转换为 `#BMSEDITER_PROFILE pump_it_up_rise`（5 键 `16, 11, 12, 13, 14`，10 键 `26~24`）格式的 `.bms`
- 整个文件夹导出：所有难度的 `.bms` + `music.mp3` + `cover.png`

## 构建与运行
```powershell
dotnet build PiuRiseBmsViewer.csproj -c Release
dotnet run --project PiuRiseBmsViewer.csproj -c Release
```
