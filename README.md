# MC-Migrate

Minecraft Education のワールドを **Java版 1.21.4** に一括変換します。
Java・Python の追加インストールは不要で、オフラインで使えます。

## ダウンロード

| 端末 | ZIP をダウンロード | 展開後に開くファイル |
| --- | --- | --- |
| Windows 10 / 11 | [Intel・AMD](https://github.com/nanosize/mc_migrate/releases/latest/download/MC-Migrate-Windows-x64.zip) · [Arm](https://github.com/nanosize/mc_migrate/releases/latest/download/MC-Migrate-Windows-arm64.zip) | `MC-Migrate.exe` |
| macOS 13 以降 | [Apple Silicon](https://github.com/nanosize/mc_migrate/releases/latest/download/MC-Migrate-macOS-arm64.zip) · [Intel](https://github.com/nanosize/mc_migrate/releases/latest/download/MC-Migrate-macOS-x64.zip) | `MC-Migrate.app` |

Windows版・macOS版ともに **MC-Migrate → License…** から、Chunkerと本体のライセンス全文をオフラインで確認できます。

## 使い方

教育版でワールドを保存して終了し、MC-Migrate を開きます。

1. **変換元を選ぶ**　この端末のワールドは「教育版のワールドを自動で探す」で見つかります。
2. **保存先を選ぶ**　この端末で遊ぶなら「Java版の標準フォルダに保存」を選びます。
3. **「変換する」を押す**　完了したら、Java版 1.21.4 の「シングルプレイ」から開きます。

### 同名のワールドがあるとき

Windows版とmacOS版では、保存先に同名のJava版ワールドがあると、次の処理を選べます。プレイ中のワールドは閉じてから操作してください。

- **スキップ（初期選択）**　既存のワールドを残し、次に進みます。
- **連番を付けて保存**　「学校 (2)」「学校 (3)」のように空いている名前で保存します。
- **バックアップして再変換**　変換に成功した後で、既存のワールドを日時付きで退避し、新しいワールドを元の名前で保存します。退避先の `MC-Migrate-Backups` は、保存先が `saves` の場合はその隣、それ以外では保存先の中に作ります。入れ替えに失敗すると復元を試みます。復元できないときはログに表示される退避先を確認してください。

「以降の重複にも同じ処理を適用する」は今回の一括変換だけに有効です。「変換を中止」を選んでも、保存済みの結果は残ります。同名の無関係なファイルや、複数の入力から同じ出力先になるものはエラーとして扱います。

![Windows版の操作画面。変換元、保存方法、変換ボタンの順に番号を表示](windows/README-annotated.png)

**生徒ごとにまとめて変換する場合**
`教室/生徒A/1.mcworld` のようにファイルを並べ、「生徒のフォルダが並ぶ場所を選ぶ」で `教室` を指定します。「変換元に応じて保存」を選ぶと、各生徒のフォルダ内に `java-1.21.4` ができます。

> 元のワールドは残ります。教育版固有のブロックやモブなどは引き継がれない場合があります。

---

[リリース一覧](https://github.com/nanosize/mc_migrate/releases) · [MIT ライセンス](LICENSE) · [Chunker のライセンス](windows/Chunker-LICENSE.txt)
