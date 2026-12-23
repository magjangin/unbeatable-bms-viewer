[한국어](README.md) · [English](README.en.md) · [日本語](README.ja.md) · [简体中文](README.zh-CN.md)

> この文書は韓国語 README の翻訳です。

# unbeatable-bms-viewer

**UNBEATABLE** 専用のスタンドアロン BMS ビューア & エクスポーターです。

## 主な機能
- `resources.assets` および `StreamingAssets\DLC\*.dlc` から本編 + DLC の **157 曲 / 836 個**の公式ビートマップ（`osu file format v14`。ヘッダー行がなく `//output from TaroNuke's unity editor` で始まるものを含む）をスキャン
- UNBEATABLE の左右 Flip 切り替えとノーツタイプ（`Default`、`Dodge`、`Setpiece`、`Hold`、`Double`、`Spam`、`Brawl`）を解析
- `#BMSEDITER_PROFILE unbeatable`（`16/11/12` 右、`13/14/15` 左、`18` フリップ）形式の `.bms` へ変換
- `BGM.bank` / `Master.bank` から FMOD FSB5 オーディオを抽出、フォルダごとの抽出にも対応

## 使い方のヒント
- ゲームフォルダーは **폴더 찾기…**（参照）で選ぶか、ウィンドウにドロップします。
- ショートカット: `Ctrl+F` 検索、`Ctrl+E` フォルダーごと抽出、`Ctrl+S` `.bms` 書き出し、`F5` 再スキャン

## BMS 出力ルール
- チャンネルとキー音コードは上記の `#BMSEDITER_PROFILE` 形式に従います。
- オーディオオフセット: 0 小節目は最初の（継承されない）タイミングポイントで、それより前のノートは小節単位で後ろへずらし、その分をオフセットに反映します。`#BMSEDITER_OFFSET <ms>` は `#BMSEDITER_PROFILE` の直下に `0.####` 形式で書き、0 の場合は省略します（エディタの規則: 譜面時刻 = 音声時刻 + ms/1000、±60000ms 制限）。
- 衝突処理: 同じチャンネル・同じ位置（1 小節 192 分割）に重なったイベントは上書きしません。ホールド終端を優先し、直後のホールド始点/ノートは 1/768 小節後ろへずらし、丸めで重なった別時刻のイベントは 768 分割の本来の位置に置きます。同時ノートは捨てずに最大 3/768 小節隣までの空き位置に置きます。そこも埋まっている場合だけ 1 つにまとめられ、ステータスバーに「N個のノートが重なってまとめられました」という警告が表示されます。
- BPM テーブル: BPM 値は出力桁（小数第 3 位）で丸めて重複なく `#BPM01〜FF` に登録し、255 種類を超えると以降の変更は出力できず警告を表示します。
- ファイル名: バンドル/アセット名の Windows 禁止文字（`<>:"/\|?*`、制御文字）は `_` に置換し、末尾のドット・空白を削除、予約名（`CON`、`PRN`、`AUX`、`NUL`、`COM1〜9`、`LPT1〜9`）には先頭に `_` を付けます。1 回のフォルダ抽出内で同名の場合は `名前 (2).bms` のように番号を付けます。

## 既知の制限
- 連続ホールド（終端と次の始点が同時刻）では、次の始点が 1/768 小節遅れて記録されます。
- ホールドビット付きの `Brawl` ノートは、プロファイルに Brawl ホールド終端コードがないため通常ホールド（`04`/`05`）として出力されます（ゲーム内の挙動は未確認）。
- フォルダ抽出で同じ難易度名が複数ある場合は `Hard (2).bms` のように保存されます。

## ビルドと実行
```powershell
dotnet build UnbeatableBmsViewer.csproj -c Release
dotnet run --project UnbeatableBmsViewer.csproj -c Release
```
