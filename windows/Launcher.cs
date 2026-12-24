using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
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
        AddRow(layout, run, 4);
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
        FormClosing += (sender, args) => { args.Cancel = converting; };
        automaticSource.Checked = true;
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

    private void ChangeSource()
    {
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
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            source.Items.AddRange(WorldConverter.EducationFolders(appData, local,
                Environment.GetEnvironmentVariable("OneDrive"),
                Environment.GetEnvironmentVariable("OneDriveCommercial"),
                Environment.GetEnvironmentVariable("OneDriveConsumer")));
            if (source.Items.Count > 0)
            {
                source.SelectedIndex = 0;
                if (source.Items.Count > 1)
                    WriteLog("変換元が複数あります。一覧から使用するフォルダを選んでください。");
            }
            else WriteLog("このユーザーの教育版の保存先にワールドが見つかりません。「フォルダを選ぶ…」でワールドや .mcworld が入ったフォルダを指定してください。クラウドのみの場合は教育版で一度開いて保存してください。");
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
        if (educationSource.Checked)
            inputPath = Environment.ExpandEnvironmentVariables(inputPath.Trim().Trim('"'));
        if (!Directory.Exists(inputPath))
        {
            WriteLog(automaticSource.Checked
                ? "変換元が見つかりません。「" + educationSource.Text + "」に切り替えて、minecraftWorlds を選んでください。"
                : "変換元フォルダが見つかりません。パスを確認するか、「フォルダを選ぶ…」から選び直してください。");
            return;
        }
        if (manualDestination.Checked && !Directory.Exists(outputPath))
        {
            WriteLog("保存先のフォルダが見つかりません。パスを確認するか、「フォルダを選ぶ…」から選び直してください。");
            return;
        }
        if (!File.Exists(chunker))
        {
            WriteLog("変換に必要なファイルが見つかりません。ZIP の中身をすべて展開し、展開先の MC-Migrate.exe を開いてください。");
            return;
        }

        var controls = new Control[] { run, source, sourceBrowse, automaticSource.Parent,
            automaticDestination.Parent, destination, destinationBrowse };
        converting = true;
        foreach (var control in controls) control.Enabled = false;
        log.Clear();
        try
        {
            if (educationSource.Checked)
            {
                string[] folders = await Task.Run(() => WorldConverter.LocateWorlds(inputPath, 8).ToArray());
                if (folders.Length == 0)
                {
                    WriteLog("選択した場所にワールドがありません。教育版で保存したユーザーと保存場所を確認してください。");
                    return;
                }
                if (folders.Length > 1)
                {
                    source.Items.Clear();
                    source.Items.AddRange(folders);
                    WriteLog("保存先が複数あります。変換元フォルダの一覧から選んでください。");
                    source.Enabled = true;
                    source.DroppedDown = true;
                    return;
                }
                inputPath = folders[0];
                source.Text = inputPath;
            }
            var progress = new Progress<string>(WriteLog);
            WorldConverter.Duplicate? remembered = null;
            Func<string, string, WorldConverter.Duplicate> decide = (path, numbered) => {
                if (remembered.HasValue) return remembered.Value;
                return (WorldConverter.Duplicate)Invoke(new Func<WorldConverter.Duplicate>(() => {
                    bool apply;
                    var choice = AskDuplicate(path, numbered, out apply);
                    if (apply) remembered = choice;
                    return choice;
                }));
            };
            await Task.Run(() => WorldConverter.Run(inputPath, outputPath, Version, documents, chunker, isEducation, progress, decide));
        }
        catch (Exception error)
        {
            WriteLog(error.Message);
        }
        finally
        {
            converting = false;
            foreach (var control in controls) control.Enabled = true;
            ChangeDestination();
        }
    }
}
