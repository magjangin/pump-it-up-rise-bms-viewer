[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> この文書は韓国語 README の翻訳です。

# pump-it-up-rise-bms-viewer

**PUMP IT UP RISE** 専用のスタンドアロン BMS ビューア & エクスポーターです。

## 主な機能
- `DataAssets\` 内の暗号化された公式 **NX20** ステップと **MP3** オーディオを復号・解析（450 曲に対応）
- `preview_assets_<ID>\preview_*.bundle` からカバー画像（`Texture2D`）をデコード
- `#BMSEDITER_PROFILE pump_it_up_rise`（5 キーは `16, 11, 12, 13, 14`、10 キーは `26~24`）形式の `.bms` へ変換
- フォルダごとの抽出：全難易度の `.bms` + `music.mp3` + `cover.png`

## ビルドと実行
```powershell
dotnet build PiuRiseBmsViewer.csproj -c Release
dotnet run --project PiuRiseBmsViewer.csproj -c Release
```
