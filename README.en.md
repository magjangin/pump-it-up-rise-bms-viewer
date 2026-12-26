[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> This is a translation of the Korean README.

# pump-it-up-rise-bms-viewer

A standalone BMS viewer & exporter for **PUMP IT UP RISE**.

## Features
- Song list: jackets on the left like the in-game list, with song title, artist and levels; search by title, artist or ID
- Decrypts and parses the encrypted official **NX20** steps and **MP3** audio in `DataAssets\` (verified on 450 songs / latest Steam 598 songs)
- Decodes cover art (`Texture2D`) from `preview_assets_<ID>\preview_*.bundle`
- Converts to `.bms` in the `#BMSEDITER_PROFILE pump_it_up_rise` format (`16, 11, 12, 13, 14` for 5 keys and `26~24` for 10 keys)
- Whole-folder export: `.bms` for every difficulty + `music.mp3` + `cover.png`

## Tips
- Pick the game folder with **폴더 찾기…** (Browse) or drop it onto the window.
- Shortcuts: `Ctrl+F` search, `Ctrl+E` extract to a folder, `Ctrl+S` export `.bms`, `F5` rescan

## BMS Output Rules
- Channels and keysound codes follow the `#BMSEDITER_PROFILE` format above.
- Audio offset: measure 0 is the `msStart` of the first BPM block, treated as audio time, so `-msStart` is written. `#BMSEDITER_OFFSET <ms>` is written right below `#BMSEDITER_PROFILE` in `0.####` format and omitted when 0 (editor rule: chart time = audio time + ms/1000, limited to ±60000 ms).
- Collisions: events that land on the same channel and slot (768 per measure) are never overwritten. A hold end wins and the following hold start/note is moved 1/768 measure later; distinct times that round to the same slot go to neighboring slots in time order. Simultaneous notes are kept by moving one to a free slot 1/768 measure away. Only when the neighboring slots are also taken are they merged, and the status bar shows a "N notes overlapped and were merged" warning.
- BPM table: BPM values are rounded to the printed precision (3 decimals) and registered once in `#BPM01-FF`; beyond 255 distinct values the remaining changes cannot be written and a warning is shown.
- File names: Windows-invalid characters in bundle/asset names (`<>:"/\|?*`, control characters) become `_`, trailing dots/spaces are removed, reserved names (`CON`, `PRN`, `AUX`, `NUL`, `CONIN$`, `CONOUT$`, `COM1-9`, `LPT1-9`) get a `_` prefix, and duplicates within one folder export become `name (2).bms`.

## Known Limitations
- In chained holds (end and next start at the same instant) the next start is written 1/768 measure late.
- Rests and overlaps between blocks are written as empty beats and BPM changes, so notes keep their in-game time. Notes sit on 1/768-measure slots, so in very slow sections they can be off by one slot.
- Decoration notes that the game does not judge, and item/special cells, are not written to the BMS. The raw preview ends with how many were left out.
- Treating `msStart` as relative to the start of the audio is not yet verified against the real game audio.

## Build & Run
```powershell
dotnet build PiuRiseBmsViewer.csproj -c Release
dotnet test PiuRiseBmsViewer.Tests\PiuRiseBmsViewer.Tests.csproj -c Release
dotnet run --project PiuRiseBmsViewer.csproj -c Release
```
