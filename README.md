# MC-Migrate

Minecraft Education のワールドを **Minecraft Java版 1.21.4** 向けに一括変換する、Windows・macOS 用のポータブルアプリです。

教育版の保存フォルダから直接変換できるほか、生徒ごとに集めた `.mcworld` / `.mkworld` ファイルもまとめて処理できます。変換に必要な Java と Chunker を同梱しているので、ZIP を展開すればオフラインで使えます。

## ダウンロード

[最新リリース](https://github.com/nanosize/mc_migrate/releases/latest) の **Assets** から、使う端末に合う ZIP を選んでください。

| 端末 | ダウンロードするファイル |
| --- | --- |
| Windows 10 / 11（Intel・AMD） | `MC-Migrate-Windows-x64.zip` |
| Windows 10 / 11（Arm） | `MC-Migrate-Windows-arm64.zip` |
| Mac（Apple Silicon） | `MC-Migrate-macOS-arm64.zip` |
| Mac（Intel） | `MC-Migrate-macOS-x64.zip` |

**Windows** — ZIP をすべて展開し、`MC-Migrate.exe` を開きます。.NET Framework 4.8 が必要です。展開したフォルダの `README.html` には、オフラインで読める図解があります。

**Mac** — macOS 13 以降で ZIP を展開し、`MC-Migrate.app` を開きます。配布版は Apple の公証を受けていません。初回起動がブロックされた場合は、配布元を確認し、「システム設定」→「プライバシーとセキュリティ」で起動を許可できるか確認してください。

## 使い方

教育版でワールドを保存し、教育版を終了してから操作します。

![Windows版の画面。1が変換元、2が保存方法、3が変換ボタン](windows/README-annotated.png)

### 1. 変換元を選ぶ

| ワールドの場所 | 画面で選ぶ項目 |
| --- | --- |
| この端末の教育版に保存してある | **教育版のワールドを自動で探す** |
| バックアップ先にある、または自動で見つからない | **教育版の保存フォルダを選ぶ** → `minecraftWorlds` を指定 |
| 生徒別のフォルダに提出ファイルを集めてある | **生徒のフォルダが並ぶ場所を選ぶ** → 親フォルダを指定 |

### 2. 保存先を選ぶ

| 保存方法 | 変換後のワールドが入る場所 |
| --- | --- |
| **Java版の標準フォルダに保存**（初期設定） | この端末の Java版の `saves` |
| **保存フォルダを選ぶ** | USB メモリや、起動構成ごとに設定した `saves` など、指定したフォルダ |
| **変換元に応じて保存** | 教育版から直接変換する場合は「ドキュメント」内、提出ファイルの場合は各生徒のフォルダ内に作る `java-1.21.4` |

Java版の標準保存先は Windows では `%APPDATA%\.minecraft\saves`、Mac では `~/Library/Application Support/minecraft/saves` です。複数のバージョンで同じゲームディレクトリを使うと、ワールド一覧も共通になります。

### 3. 変換して開く

**「変換する」** を押すと、画面下にワールドごとの保存先と処理結果が表示されます。元のワールドは保持され、保存先に同名の変換済みワールドがある場合はスキップされます。

`saves` 以外に保存した場合は、変換後の `level.dat` が入ったフォルダをワールドごとに `saves` へコピーします。ランチャーで **Java版 1.21.4** を起動し、「シングルプレイ」から開いてください。

> 教育版固有のブロックやアイテム、モブなどは引き継がれない場合があります。授業で使う前に、代表的なワールドで建築やチェストの中身を確認してください。

## 教室での一括変換例

下の構成なら、変換元に **`教室` フォルダ** を指定します。各生徒のフォルダ直下に提出ファイルを置いてください。

```text
教室/
├── 生徒A/
│   ├── 1.mcworld
│   └── 2.mcworld
└── 生徒B/
    └── 1.mcworld
```

「変換元に応じて保存」を選ぶと、`生徒A/java-1.21.4/1/` と `生徒B/java-1.21.4/1/` のように分けて保存できます。共通の保存先を選ぶと、フォルダ名は `生徒A - 1`、`生徒B - 1` となり、同じファイル名でも区別できます。

## 開発者向け

<details>
<summary>配布用 ZIP のビルドとコマンドラインでの変換</summary>

リポジトリのルートで、対象 OS に対応するコマンドを実行します。初回は Chunker 1.21.0 を取得し、各 OS 用の ZIP を 2 種類ずつ `dist/` に作成します。

| ビルド環境 | コマンド |
| --- | --- |
| Windows、Python 3、.NET Framework 用 C# コンパイラ | `python windows/build_portable.py` |
| macOS、Python 3、Xcode Command Line Tools | `python3 macos/build_portable.py` |

提出ファイルを Python から一括変換する場合は、Java と Chunker CLI の JAR を用意します。引数は `python3 convert_worlds.py --help` で確認できます。

</details>

## ライセンス

MC-Migrate の自作コードとドキュメントには [MIT ライセンス](LICENSE) を適用しています。

変換エンジンの [Chunker](https://github.com/HiveGamesOSS/Chunker) は Hive Games が [MIT ライセンス](windows/Chunker-LICENSE.txt) で配布しています。同梱の Java ランタイムとその他の依存ライブラリには、それぞれのライセンスが適用されます。
