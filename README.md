[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

# pump-it-up-rise-bms-viewer

**PUMP IT UP RISE** 전용 독립 BMS 뷰어 & 추출기입니다.

## 주요 기능
- `DataAssets\`의 암호화된 공식 **NX20** 스텝 및 **MP3** 오디오를 복호화·파싱 (450곡 지원)
- `preview_assets_<ID>\preview_*.bundle`에서 커버 이미지(`Texture2D`) 디코딩
- `#BMSEDITER_PROFILE pump_it_up_rise` (`16, 11, 12, 13, 14` 5키 및 `26~24` 10키) 규격 `.bms` 변환
- 폴더째 추출: 전 난이도 `.bms` + `music.mp3` + `cover.png`

## 빌드 및 실행
```powershell
dotnet build PiuRiseBmsViewer.csproj -c Release
dotnet run --project PiuRiseBmsViewer.csproj -c Release
```
