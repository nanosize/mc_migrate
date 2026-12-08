Minecraft ワールド一括変換 — Windows ポータブル版

ZIPの中身をすべて展開し、Start.cmd をダブルクリックします。
Windows PowerShell と、同梱の Chunker 1.21.0 / Java ランタイムを使います。
Python や Java の事前インストール、変換時のネット接続は不要です。
学校の端末で PowerShell や外部 EXE の実行が制限されている場合は、
端末の管理者に実行可否を確認してください。

教育版の保存フォルダ
  教育版を終了してから起動してください。現ユーザーの Desktop 版と
  Microsoft Store 版の既定保存先を検索します。見つからない場合は
  「参照」で minecraftWorlds を選びます。出力はドキュメントの
  java-1.21.4 に保存されます。元のワールドは編集しません。

生徒ごとの親フォルダ
  生徒別のフォルダが並んでいる親フォルダを指定します。
  例  教室\生徒A\1.mcworld → 教室\生徒A\java-1.21.4\1
  .mcworld と .mkworld を受け付けます。

保存先の切り替え
  「従来の保存先」「Java版の標準 saves」「任意のフォルダ」を切り替えられます。
  標準 saves は現ユーザーの %APPDATA%\.minecraft\saves です。
  起動構成専用の saves を使う場合は「任意のフォルダ」でその saves を指定します。
  生徒別のアーカイブを共通フォルダに出すときは「生徒名 - ファイル名」になります。
  既存のワールドフォルダは上書きしません。
  saves へ直接出したワールドは、Java版 1.21.4 のシングルプレイから開けます。
  ゲームディレクトリを共有している場合は、新しいバージョンにも表示されます。
教育版固有のブロックやアイテム、エンティティなどは変換で欠落することが
あります。授業で使う前に生徒のコピー1件で確認してください。

Chunker の配布元
https://github.com/HiveGamesOSS/Chunker/releases/tag/1.21.0
教育版の保存場所
https://edusupport.minecraft.net/hc/en-us/articles/4404785703316-Location-of-World-Files
