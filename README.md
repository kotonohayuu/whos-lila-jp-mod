# 『Who's Lila?』非公式日本語化 MOD (WhosLilaJP)

Windows PC 版『Who's Lila?』を日本語でプレイするための非公式日本語化 MOD（BepInEx プラグイン）です。  
ゲーム内の UI・本編会話・ドキュメント・チャット・エンディング・隠し要素等を日本語化しています。

## ダウンロード

最新の配布ZIP（`WhosLilaJP_v*.zip`）は、以下の Releases ページからダウンロードできます。

👉 **[Releases ページ（最新版）](https://github.com/kotonohayuu/whos-lila-jp-mod/releases/latest)**

## 動作環境・前提条件

- **対象ゲーム**：Windows PC 版『Who's Lila?』
- **必須ツール**：**BepInEx 5.x**（64bit / Unity Mono 用）  
  ※本配布物には BepInEx 本体およびゲーム本体のファイルは含まれません。未導入の場合は [BepInEx 公式 Releases](https://github.com/BepInEx/BepInEx/releases) から `BepInEx_win_x64_5.4.xx.x.zip` 等を入手し、先にゲームフォルダへ導入してください。

## 導入手順

1. 念のため、既存のセーブデータのバックアップを推奨します。
2. [Releases](https://github.com/kotonohayuu/whos-lila-jp-mod/releases/latest) から最新の配布ZIP（`WhosLilaJP_v*.zip`）をダウンロードし、解凍します。
3. 解凍した中にある `BepInEx` フォルダを、『Who's Lila?』のインストールフォルダ（`WhosLila.exe` がある場所）へそのままコピーして統合します。

   配置後の構成例：
   ```text
   <ゲームフォルダ>/
   └─ BepInEx/
      └─ plugins/
         └─ WhosLilaJP/
            ├─ WhosLilaJP.dll
            ├─ Script_JA.txt
            └─ LICENSE-BudouX.txt
   ```

4. ゲームを起動します。  
   ※本 MOD はゲーム内言語設定が **`English`** のときに日本語へ差し替える仕様です。他言語になっている場合は、タイトル画面の言語設定から `English` を選択してください。

## アンインストール手順

ゲームフォルダ内の `BepInEx/plugins/WhosLilaJP` フォルダを削除してください。

## 仕様・注意事項

- **フォント**：ゲーム内蔵の日本語対応フォント（`GnuUnifontFull-Pm9P`）を優先して使用し、見つからない環境では Windows 標準フォント（`Yu Gothic` / `Meiryo` / `MS Gothic`）をフォールバックとして使用します。
- **住所表記**：ゲーム内のアドレス検索欄は英語の住所文字列を照合キーとしているため、場所の名前（「自宅」「学校」など）のみを日本語化し、通り名・番地の表記（`12740 Birthwood St` など）は仕様上、英語表記のまま維持しています。
- **書類・ポスター画像上の表記**：ターニャの行方不明ポスターや基本感情メモなど、低解像度の書類画像上に直接文字を重ねる箇所は、文字潰れ防止のためあえて英語表記のまま維持しています。
- **文節改行・文字はみ出し防止**：Google BudouX に基づく文節改行（禁則処理・固有名詞の分割保護を含む）を適用し、さらに会話枠や確認ダイアログなどで枠からはみ出しそうな場合はプラグイン側でフォントサイズを自動調整して収める仕様です（`BepInEx/config/com.whoslila.jp.cfg` の `Typography` から文節改行の有効/無効や許容空白文字数を調整できます）。
- ゲーム本体のアップデート等により、正常に動作しなくなる場合があります。

## ソースコード構成

- `plugin/Plugin.cs` / `plugin/BudouxWrapper.cs` / `plugin/WhosLilaJP.csproj`：BepInEx + Harmony プラグイン本体（フォント適用・スクリプト差し替え・BudouX 文節改行・文字サイズ自動調整・`CorruptedManager` 入力応答対応）
- `plugin/Resources/budoux-ja.model` / `plugin/Resources/no-break-words.txt`：Google BudouX 日本語モデルおよび分割保護語リスト
- `plugin/LICENSE-BudouX.txt`：Google BudouX のライセンス文書（Apache License 2.0）
- `Script_JA.txt`：日本語化スクリプトデータ

## 免責事項・著作権

- 本 MOD は非公式のファンメイドプロジェクトであり、開発元（Garage Heathen）とは無関係です。
- 本 MOD の日本語翻訳およびプラグインコードの作成には、生成 AI ツールを使用しています（開発者である Garage Heathen 氏より、非公式ファンプロジェクトであることおよび AI 利用を明記する条件のもと公開許可をいただいています）。
- 『Who's Lila?』の著作権および知的財産権は原著作者（Garage Heathen）に帰属します。プレイにはゲーム本編の購入が必要です（[Steam ストアページ](https://store.steampowered.com/app/1697700/Whos_Lila/)）。
- 本 MOD の文節改行機能には Google BudouX（Apache License 2.0、`LICENSE-BudouX.txt` 同梱）の日本語モデルおよび実装を利用しています。
- 本 MOD の導入・利用によって生じたいかなる損害についても、制作者は責任を負いかねます。すべて自己責任にてご利用ください。
