using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyVersion("0.3.3.0")]

internal sealed class Launcher : Form
{
    private const string Version = "java-1.21.4";
    private readonly RadioButton automaticSource = new RadioButton { Text = "教育版のワールドを自動で探す", AutoSize = true };
    private readonly RadioButton educationSource = new RadioButton { Text = "教育版の保存フォルダを選ぶ", AutoSize = true };
    private readonly RadioButton classroomSource = new RadioButton { Text = "生徒のフォルダが並ぶ場所を選ぶ", AutoSize = true };
    private readonly ComboBox source = new ComboBox { Dock = DockStyle.Fill };
    private readonly RadioButton automaticDestination = new RadioButton { Text = "変換元に応じて保存", AutoSize = true };
    private readonly RadioButton manualDestination = new RadioButton { Text = "保存フォルダを選ぶ", AutoSize = true };
    private readonly RadioButton javaDestination = new RadioButton { Text = "Java版の標準フォルダに保存", AutoSize = true };
    private readonly TextBox destination = new TextBox { Dock = DockStyle.Fill };
    private readonly Button sourceBrowse = new Button { Text = "フォルダを選ぶ…", Dock = DockStyle.Fill };
    private readonly Button destinationBrowse = new Button { Text = "フォルダを選ぶ…", Dock = DockStyle.Fill };
    private readonly Button run = new Button { Text = "変換する", AutoSize = true };
    private readonly TextBox log = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false };
    private readonly string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
    private readonly string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
    private string educationSourcePath = "";
    private string classroomSourcePath = "";
    private string destinationText = "";
    private bool converting;
    private bool closeRequested;
    private CancellationTokenSource search;
    private CancellationTokenSource job;
    private readonly Button cancel = new Button { Text = "中止", Enabled = false, AutoSize = true };
    private readonly Button openFolder = new Button { Text = "保存先を開く", AutoSize = true };
    private readonly Button pickFile = new Button { Text = "ファイルを選ぶ…", AutoSize = true };
    private readonly Label elapsed = new Label { AutoSize = true, Margin = new Padding(8) };

    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new Launcher());
    }

    private Launcher()
    {
        string appVersion = typeof(Launcher).Assembly.GetName().Version.ToString(3);
        Text = "MC-Migrate v" + appVersion + "（Java版 1.21.4 向け）";
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(760, 538);
        MinimumSize = new Size(600, 448);
        StartPosition = FormStartPosition.CenterScreen;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 3, RowCount = 6 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 144));
        for (int row = 0; row < 5; row++)
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);

        var menu = new MenuStrip();
        var appMenu = new ToolStripMenuItem("MC-Migrate");
        appMenu.DropDownItems.Add("License…", null, (sender, args) => ShowLicense());
        menu.Items.Add(appMenu);
        MainMenuStrip = menu;
        Controls.Add(menu);

        AddField(layout, "変換元", Options(automaticSource, educationSource, classroomSource), null, 0);
        AddField(layout, "変換元フォルダ", source, sourceBrowse, 1);
        AddField(layout, "保存方法", Options(javaDestination, manualDestination, automaticDestination), null, 2);
        AddField(layout, "保存先", destination, destinationBrowse, 3);
        AddRow(layout, Options(run, cancel, pickFile, openFolder, elapsed), 4);
        cancel.Click += (sender, args) => CancelJob();
        pickFile.Click += (sender, args) => {
            using (var picker = new OpenFileDialog { Filter = "Minecraft|*.mcworld;*.mkworld" })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return;
                educationSource.Checked = true;
                source.Items.Clear();
                source.Text = picker.FileName;
            }
        };
        openFolder.Click += (sender, args) => {
            string path = automaticDestination.Checked && classroomSource.Checked ? source.Text : destination.Text;
            try
            {
                path = Normalize(path);
                if (!Directory.Exists(path)) { WriteLog("保存先はまだ作成されていません。"); return; }
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
                    "\"" + Path.GetFullPath(path) + "\"") { UseShellExecute = false });
            }
            catch (Exception error) { WriteLog(error.Message); }
        };
        AddRow(layout, log, 5);

        foreach (var option in new[] { automaticSource, educationSource, classroomSource })
        {
            option.CheckedChanged += (sender, args) =>
            {
                if (!option.Checked) return;
                ChangeSource();
                ChangeDestination();
            };
        }
        foreach (var option in new[] { automaticDestination, javaDestination, manualDestination })
        {
            option.CheckedChanged += (sender, args) => { if (option.Checked) ChangeDestination(); };
        }
        destination.TextChanged += (sender, args) =>
        {
            if (!destination.ReadOnly) destinationText = destination.Text;
        };
        sourceBrowse.Click += (sender, args) => BrowseSource();
        destinationBrowse.Click += (sender, args) => Browse(destination, true);
        run.Click += Convert;
        FormClosing += (sender, args) => {
            if (search != null) search.Cancel();
            if (!converting) return;
            args.Cancel = true;
            if (closeRequested || MessageBox.Show(this, "変換を中止して終了しますか？", "MC-Migrate",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            if (!converting) { args.Cancel = false; return; }
            closeRequested = true;
            CancelJob();
        };
        Shown += (sender, args) => { automaticSource.Checked = true; };
        javaDestination.Checked = true;
    }

    private static string LicenseText(string filename)
    {
        try
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, filename);
            return File.ReadAllText(path).Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        }
        catch (IOException) { return filename + " を読み込めません。ZIPをすべて展開してください。"; }
        catch (UnauthorizedAccessException)
        {
            return filename + " を読み取る権限がありません。";
        }
    }

    private void ShowLicense()
    {
        using (var dialog = new Form {
            Text = "License — MC-Migrate", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(660, 500), MinimumSize = new Size(360, 300),
            ShowInTaskbar = false, Padding = new Padding(12), Font = Font
        })
        {
            string gap = Environment.NewLine + Environment.NewLine;
            var body = new TextBox {
                Multiline = true, ReadOnly = true, Dock = DockStyle.Fill, ScrollBars = ScrollBars.Vertical,
                Text = "Chunker" + gap + LicenseText("Chunker-LICENSE.txt") + gap +
                       "MC-Migrate" + gap + LicenseText("LICENSE.txt")
            };
            var close = new Button { Text = "閉じる", Dock = DockStyle.Bottom, Height = 36, DialogResult = DialogResult.Cancel };
            dialog.Controls.Add(body);
            dialog.Controls.Add(close);
            dialog.CancelButton = close;
            dialog.Shown += (sender, args) => body.Select(0, 0);
            dialog.ShowDialog(this);
        }
    }

    private static FlowLayoutPanel Options(params Control[] items)
    {
        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };
        panel.Controls.AddRange(items);
        return panel;
    }

    private static void AddRow(TableLayoutPanel layout, Control control, int row)
    {
        layout.Controls.Add(control, 0, row);
        layout.SetColumnSpan(control, 3);
    }

    private static void AddField(TableLayoutPanel layout, string name, Control field, Control button, int row)
    {
        layout.Controls.Add(new Label { Text = name, AutoSize = true, Anchor = AnchorStyles.Left }, 0, row);
        layout.Controls.Add(field, 1, row);
        if (button != null) layout.Controls.Add(button, 2, row);
        else layout.SetColumnSpan(field, 2);
    }

    private void BrowseSource()
    {
        if (classroomSource.Checked)
        {
            Browse(source, false);
            return;
        }
        using (var dialog = new FolderBrowserDialog {
            ShowNewFolderButton = false,
            Description = "教育版のデータフォルダ、個別のワールド、または .mcworld が入ったフォルダを選んでください。"
        })
        {
            if (Directory.Exists(source.Text)) dialog.SelectedPath = source.Text;
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            educationSource.Checked = true;
            source.Items.Clear();
            source.Text = dialog.SelectedPath;
        }
    }

    private static string Normalize(string path)
    {
        return Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
    }

    private void CancelJob()
    {
        if (job == null || job.IsCancellationRequested) return;
        cancel.Enabled = false;
        WriteLog("中止しています。処理中のファイルを片付けています…");
        job.Cancel();
    }

    private async void ChangeSource()
    {
        if (search != null) search.Cancel();
        run.Enabled = true;
        source.TextChanged -= SaveManualSource;
        source.Items.Clear();
        log.Clear();
        sourceBrowse.Enabled = true;
        if (!automaticSource.Checked)
        {
            source.DropDownStyle = ComboBoxStyle.DropDown;
            source.Text = classroomSource.Checked ? classroomSourcePath : educationSourcePath;
        }
        else
        {
            source.DropDownStyle = ComboBoxStyle.DropDownList;
            source.TextChanged += SaveManualSource;
            run.Enabled = false;
            WriteLog("教育版のワールドを検索中…");
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            using (var pending = new CancellationTokenSource())
            {
                search = pending;
                var progress = new Progress<string>(line => { if (search == pending && !pending.IsCancellationRequested) WriteLog(line); });
                try
                {
                    var roots = new[] { Environment.GetEnvironmentVariable("OneDrive"),
                        Environment.GetEnvironmentVariable("OneDriveCommercial"), Environment.GetEnvironmentVariable("OneDriveConsumer") };
                    var folders = await Task.Run(() => WorldConverter.EducationFolders(appData, local, roots, pending.Token, progress));
                    if (pending.IsCancellationRequested || IsDisposed) return;
                    source.Items.AddRange(folders);
                }
                catch (OperationCanceledException) { return; }
                catch (Exception error) { if (!pending.IsCancellationRequested) WriteLog(error.Message); return; }
                finally
                {
                    if (search == pending) search = null;
                    if (!pending.IsCancellationRequested && !IsDisposed) run.Enabled = true;
                }
            }
            if (source.Items.Count > 0)
            {
                source.SelectedIndex = 0;
                if (source.Items.Count > 1)
                    WriteLog("変換元が複数あります。一覧から使用するフォルダを選んでください。");
            }
            else WriteLog("このユーザーの教育版の保存先にワールドが見つかりません。「フォルダを選ぶ…」でワールドや .mcworld が入ったフォルダを指定してください。クラウドのみの場合は教育版で一度開いて保存してください。");
            return;
        }
        source.TextChanged += SaveManualSource;
    }

    private void SaveManualSource(object sender, EventArgs args)
    {
        if (classroomSource.Checked) classroomSourcePath = source.Text;
        else if (educationSource.Checked) educationSourcePath = source.Text;
    }

    private void ChangeDestination()
    {
        destination.ReadOnly = !manualDestination.Checked;
        destinationBrowse.Enabled = manualDestination.Checked;
        if (manualDestination.Checked) destination.Text = destinationText;
        else if (javaDestination.Checked) destination.Text = Path.Combine(appData, @".minecraft\saves");
        else if (classroomSource.Checked) destination.Text = "生徒ごとのフォルダに " + Version + " を作成";
        else destination.Text = Path.Combine(documents, Version);
    }

    private void Browse(Control field, bool allowNewFolder)
    {
        using (var dialog = new FolderBrowserDialog { ShowNewFolderButton = allowNewFolder })
        {
            if (Directory.Exists(field.Text)) dialog.SelectedPath = field.Text;
            if (dialog.ShowDialog(this) == DialogResult.OK) field.Text = dialog.SelectedPath;
        }
    }

    private void WriteLog(string line)
    {
        log.AppendText(line + Environment.NewLine);
    }

    private WorldConverter.Duplicate AskDuplicate(string path, string numbered, out bool remember)
    {
        using (var dialog = new Form {
            Text = "同じ名前のワールドがあります", StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MinimizeBox = false, MaximizeBox = false,
            AutoScaleMode = AutoScaleMode.Font, Font = Font, ClientSize = new Size(510, 283)
        })
        {
            var title = new Label { Text = Path.GetFileName(path), Left = 16, Top = 14, Width = 475, AutoEllipsis = true, UseMnemonic = false };
            var location = new TextBox { Text = path, Left = 16, Top = 40, Width = 475, ReadOnly = true };
            var skip = new RadioButton { Text = "スキップ（推奨）", Checked = true, Left = 16, Top = 76, Width = 475 };
            var number = new RadioButton { Text = "連番を付けて保存　" + Path.GetFileName(numbered),
                Left = 16, Top = 107, Width = 475, AutoEllipsis = true, UseMnemonic = false };
            var backup = new RadioButton { Text = "既存ワールドをバックアップして再変換", Left = 16, Top = 138, Width = 475 };
            var apply = new CheckBox { Text = "今回の変換で、以降の重複にも同じ処理を適用する", Left = 16, Top = 186, Width = 475 };
            var cancel = new Button { Text = "変換を中止", DialogResult = DialogResult.Cancel, Left = 276, Top = 232, Size = new Size(108, 34) };
            var ok = new Button { Text = "決定", DialogResult = DialogResult.OK, Left = 394, Top = 232, Size = new Size(98, 34) };
            dialog.Controls.AddRange(new Control[] { title, location, skip, number, backup, apply, cancel, ok });
            dialog.AcceptButton = ok;
            dialog.CancelButton = cancel;
            remember = false;
            if (dialog.ShowDialog(this) != DialogResult.OK) return WorldConverter.Duplicate.Cancel;
            remember = apply.Checked;
            return backup.Checked ? WorldConverter.Duplicate.Backup :
                number.Checked ? WorldConverter.Duplicate.Number : WorldConverter.Duplicate.Skip;
        }
    }

    private async void Convert(object sender, EventArgs args)
    {
        bool isEducation = !classroomSource.Checked;
        string inputPath = source.Text;
        string outputPath = automaticDestination.Checked ? null : destination.Text;
        string packagePath = AppDomain.CurrentDomain.BaseDirectory;
        string chunker = Path.Combine(packagePath, "engine", "chunker-cli.exe");
        if (!automaticSource.Checked) inputPath = Normalize(inputPath);
        if (outputPath != null) outputPath = Normalize(outputPath);
        bool manual = manualDestination.Checked;
        bool selected = source.SelectedIndex >= 0 && source.Text == (string)source.SelectedItem;
        if (!File.Exists(chunker))
        {
            WriteLog("変換に必要なファイルが見つかりません。ZIP の中身をすべて展開し、展開先の MC-Migrate.exe を開いてください。");
            return;
        }

        var controls = new Control[] { run, pickFile, openFolder, source, sourceBrowse, automaticSource.Parent,
            automaticDestination.Parent, destination, destinationBrowse };
        job = new CancellationTokenSource();
        var token = job.Token;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (s, e) => elapsed.Text = clock.Elapsed.ToString(@"hh\:mm\:ss");
        timer.Start();
        cancel.Enabled = true;
        converting = true;
        foreach (var control in controls) control.Enabled = false;
        log.Clear();
        try
        {
            var progress = new Progress<string>(WriteLog);
            WriteLog("変換元と保存先を確認中…");
            await Task.Run(() => {
                if (!(isEducation && WorldConverter.IsArchive(inputPath) && File.Exists(inputPath)))
                    CheckFolder(inputPath, "変換元");
                if (manual) CheckFolder(outputPath, "保存先");
            });
            token.ThrowIfCancellationRequested();
            if (educationSource.Checked && !selected)
            {
                string[] folders = await Task.Run(() => WorldConverter.LocateWorlds(inputPath, 8, token, progress).ToArray());
                if (folders.Length == 0)
                {
                    WriteLog("選択した場所にワールドがありません。教育版で保存したユーザーと保存場所を確認してください。");
                    return;
                }
                if (folders.Length > 1)
                {
                    source.Items.Clear();
                    source.Items.AddRange(folders);
                    WriteLog("変換元が複数あります。変換元フォルダの一覧から選んでください。");
                    source.Enabled = true;
                    source.DroppedDown = true;
                    return;
                }
                inputPath = folders[0];
                source.Text = inputPath;
            }
            WorldConverter.Duplicate? remembered = null;
            Func<string, string, WorldConverter.Duplicate> decide = (path, numbered) => {
                token.ThrowIfCancellationRequested();
                if (remembered.HasValue) return remembered.Value;
                return (WorldConverter.Duplicate)Invoke(new Func<WorldConverter.Duplicate>(() => {
                    if (token.IsCancellationRequested) return WorldConverter.Duplicate.Cancel;
                    bool apply;
                    var choice = AskDuplicate(path, numbered, out apply);
                    if (apply) remembered = choice;
                    return choice;
                }));
            };
            await Task.Run(() => WorldConverter.Run(inputPath, outputPath, Version, documents, chunker, isEducation, progress, decide, token));
        }
        catch (OperationCanceledException) {
            WriteLog("変換を中止しました。保存済みの結果は残っています。");
        }
        catch (Exception error)
        {
            WriteLog(error.Message);
        }
        finally
        {
            timer.Dispose();
            elapsed.Text = clock.Elapsed.ToString(@"hh\:mm\:ss");
            cancel.Enabled = false;
            job.Dispose();
            job = null;
            converting = false;
            foreach (var control in controls) control.Enabled = true;
            ChangeDestination();
            if (closeRequested) Close();
        }
    }

    private static void CheckFolder(string path, string label)
    {
        if (string.IsNullOrWhiteSpace(path)) throw new IOException(label + "フォルダを選んでください。");
        try
        {
            if ((File.GetAttributes(path) & FileAttributes.Directory) != 0) return;
        }
        catch (UnauthorizedAccessException) { throw new IOException(label + "にアクセスできません。 " + path); }
        catch (FileNotFoundException) { }
        catch (DirectoryNotFoundException) { }
        throw new IOException(label + "フォルダが見つかりません。 " + path);
    }
}
