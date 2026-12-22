[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> この文書は韓国語 README の翻訳です。

# pump-it-up-rise-bms-viewer

**PUMP IT UP RISE** 専用のスタンドアロン BMS ビューア & エクスポーターです。

## 主な機能
- `DataAssets\` 内の暗号化された公式 **NX20** ステップと **MP3** オーディオを復号・解析（旧環境 450 曲 / 最新 Steam 598 曲で確認）
- `preview_assets_<ID>\preview_*.bundle` からカバー画像（`Texture2D`）をデコード
- `#BMSEDITER_PROFILE pump_it_up_rise`（5 キーは `16, 11, 12, 13, 14`、10 キーは `26~24`）形式の `.bms` へ変換
- フォルダごとの抽出：全難易度の `.bms` + `music.mp3` + `cover.png`

## BMS 出力ルール
- チャンネルとキー音コードは上記の `#BMSEDITER_PROFILE` 形式に従います。
- オーディオオフセット: 0 小節目は最初の BPM ブロックの `msStart` で、これを音源基準の時刻とみなして `-msStart` を書き込みます。`#BMSEDITER_OFFSET <ms>` は `#BMSEDITER_PROFILE` の直下に `0.####` 形式で書き、0 の場合は省略します（エディタの規則: 譜面時刻 = 音声時刻 + ms/1000、±60000ms 制限）。
- 衝突処理: 同じチャンネル・同じ位置（1 小節 192 分割）に重なったイベントは上書きしません。ホールド終端を優先し、直後のホールド始点/ノートは 1/768 小節後ろへずらし、丸めで重なった別時刻のイベントは 768 分割の本来の位置に置きます。同時ノートは捨てずに 1/768 小節隣の空き位置に置きます。両隣も埋まっている場合だけ 1 つにまとめられ、ステータスバーに「N個のノートが重なってまとめられました」という警告が表示されます。
- BPM テーブル: BPM 値は出力桁（小数第 3 位）で丸めて重複なく `#BPM01〜FF` に登録し、255 種類を超えると以降の変更は出力できず警告を表示します。
- ファイル名: バンドル/アセット名の Windows 禁止文字（`<>:"/\|?*`、制御文字）は `_` に置換し、末尾のドット・空白を削除、予約名（`CON`、`PRN`、`AUX`、`NUL`、`COM1〜9`、`LPT1〜9`）には先頭に `_` を付けます。1 回のフォルダ抽出内で同名の場合は `名前 (2).bms` のように番号を付けます。

## 既知の制限
- 連続ホールド（終端と次の始点が同時刻）では、次の始点が 1/768 小節遅れて記録されます。
- ブロック間の休み・重なりは空拍と BPM 変更に置き換えるため、ノートのゲーム内時刻は保たれます。ただしノートは 1/768 小節のマスに置くため、とても遅い区間では 1 マス分ずれることがあります。
- ゲームが判定しない装飾ノートとアイテム・特殊マスは BMS に書き込みません。除いた数は原文プレビューの最後に表示します。
- `msStart` を音源先頭基準とする解釈は、実際のゲーム音源では未検証です。

## ビルドと実行
```powershell
dotnet build PiuRiseBmsViewer.csproj -c Release
dotnet test PiuRiseBmsViewer.Tests\PiuRiseBmsViewer.Tests.csproj -c Release
dotnet run --project PiuRiseBmsViewer.csproj -c Release
```
