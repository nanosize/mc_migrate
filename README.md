# MC-Migrate

Minecraft Education のワールドを **Java版 1.21.4** に一括変換します。
Java・Python の追加インストールは不要で、オフラインで使えます。

## ダウンロード

| 端末 | ZIP をダウンロード | 展開後に開くファイル |
| --- | --- | --- |
| Windows 10 / 11 | [Intel・AMD](https://github.com/nanosize/mc_migrate/releases/latest/download/MC-Migrate-Windows-x64.zip) · [Arm](https://github.com/nanosize/mc_migrate/releases/latest/download/MC-Migrate-Windows-arm64.zip) | `MC-Migrate.exe` |
| macOS 13 以降 | [Apple Silicon](https://github.com/nanosize/mc_migrate/releases/latest/download/MC-Migrate-macOS-arm64.zip) · [Intel](https://github.com/nanosize/mc_migrate/releases/latest/download/MC-Migrate-macOS-x64.zip) | `MC-Migrate.app` |

## 使い方

教育版でワールドを保存して終了し、MC-Migrate を開きます。

1. **変換元を選ぶ**　この端末のワールドは「教育版のワールドを自動で探す」で見つかります。
2. **保存先を選ぶ**　この端末で遊ぶなら「Java版の標準フォルダに保存」を選びます。
3. **「変換する」を押す**　完了したら、Java版 1.21.4 の「シングルプレイ」から開きます。

![Windows版の操作画面。変換元、保存方法、変換ボタンの順に番号を表示](windows/README-annotated.png)

**生徒ごとにまとめて変換する場合**
`教室/生徒A/1.mcworld` のようにファイルを並べ、「生徒のフォルダが並ぶ場所を選ぶ」で `教室` を指定します。「変換元に応じて保存」を選ぶと、各生徒のフォルダ内に `java-1.21.4` ができます。

> 元のワールドは残ります。教育版固有のブロックやモブなどは引き継がれない場合があります。

---

[リリース一覧](https://github.com/nanosize/mc_migrate/releases) · [MIT ライセンス](LICENSE) · [Chunker のライセンス](windows/Chunker-LICENSE.txt)
