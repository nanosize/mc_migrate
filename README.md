# MC-Migrate

Minecraft 教育版のワールドを、Java版 1.21.4 で開けるように一括変換する Windows・macOS 向けアプリです。

## Windowsでの使い方

教育版が開いていたら終了します。Windows ポータブル版の ZIP をすべて展開し、**`MC-Migrate.exe`** を開きます。

![MC-Migrate の画面例。赤枠の 1 は変換元、2 は保存方法、3 は変換するボタン。](windows/README-annotated.png)

1. **変換元を選ぶ**

   この PC の教育版にあるワールドは「教育版のワールドを自動で探す」を選びます。別の場所にある教育版のワールドは「教育版の保存フォルダを選ぶ」で `minecraftWorlds` を指定します。

   生徒の提出ファイルをまとめて変換する場合は「生徒のフォルダが並ぶ場所を選ぶ」を使います。たとえば `教室\生徒A\1.mcworld` がある場合は、**「教室」フォルダ**を選びます。`.mcworld` と `.mkworld` に対応しています。
2. **保存先を決める**

   この PC の Java版を標準設定で使っている場合は、初期設定の「Java版の標準フォルダに保存」のまま進みます。USB などに保存する場合は「保存フォルダを選ぶ」を選びます。「変換元に応じて保存」では、ドキュメントまたは各生徒のフォルダに `java-1.21.4` を作ります。
3. **変換して Java版で開く**

   「変換する」を押すと、画面下に保存先と結果が表示されます。標準フォルダに保存した場合は、**Java版 1.21.4 → シングルプレイ**からワールドを開けます。

ZIP に入っている `README.html` は、展開後にオフラインで開けます。

## macOSでの使い方

リリースから Apple Silicon 用の `MC-Migrate-macOS-arm64.zip` または Intel 用の
`MC-Migrate-macOS-x64.zip` を選びます。ZIP を展開し、`MC-Migrate.app` を開きます。
macOS 13 以降が必要です。Chunker と変換用の Java を同梱し、オフラインで動きます。

教育版を終了してから、変換元と保存先を選びます。Windows版と同じく、教育版のワールド
フォルダの直接変換と、提出された `.mcworld` / `.mkworld` の一括変換に対応します。
Java版の標準保存先は `~/Library/Application Support/minecraft/saves` です。

配布版は Apple の公証を受けていません。初回起動がブロックされた場合は、
ダウンロード元を確認のうえ、macOS が許可する環境で「システム設定」の
「プライバシーとセキュリティ」から開きます。

### macOS ポータブル版を作る

Mac のコマンドライン開発ツールと Python 3 を使います。

```sh
python3 macos/build_portable.py
```

`dist` に Apple Silicon 版と Intel 版の ZIP が作られます。

## Windows ポータブル版を作る

Windows でリポジトリを取得し、Python 3 と .NET Framework の C# コンパイラが使える環境で実行します。

```powershell
python windows/build_portable.py
```

`dist` に x64 版と ARM64 版の ZIP が作られます。Intel・AMD の PC は x64 版、Windows on Arm の PC は ARM64 版を使ってください。初回ビルドでは Chunker 1.21.0 を取得します。

実行環境は Windows 10 / 11 と .NET Framework 4.8 です。ZIP に変換用の Chunker と Java ランタイムが入っているため、使う PC に Java や Python を別途入れる必要はありません。変換はオフラインで行えます。

## 変換前に確認すること

元のワールドはそのまま残り、保存先にあるワールドも上書きしません。教育版固有のブロックやアイテムなどが引き継がれないことがあるため、授業で使う前に変換したワールドを Java版で開いて確認してください。

Windows の画面を使わず、提出ファイルをコマンドラインで一括変換する場合は、`python convert_worlds.py --help` で引数を確認できます。この方法では Chunker CLI の JAR と Java が必要です。
