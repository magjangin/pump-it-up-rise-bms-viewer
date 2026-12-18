[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> This is a translation of the Korean README.

# pump-it-up-rise-bms-viewer

A standalone BMS viewer & exporter for **PUMP IT UP RISE**.

## Features
- Decrypts and parses the encrypted official **NX20** steps and **MP3** audio in `DataAssets\` (450 songs supported)
- Decodes cover art (`Texture2D`) from `preview_assets_<ID>\preview_*.bundle`
- Converts to `.bms` in the `#BMSEDITER_PROFILE pump_it_up_rise` format (`16, 11, 12, 13, 14` for 5 keys and `26~24` for 10 keys)
- Whole-folder export: `.bms` for every difficulty + `music.mp3` + `cover.png`

## Build & Run
```powershell
dotnet build PiuRiseBmsViewer.csproj -c Release
dotnet run --project PiuRiseBmsViewer.csproj -c Release
```
