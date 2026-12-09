using System;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;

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
        Text = "Minecraft ワールド変換（Java版 1.21.4 向け）";
        Font = new Font("Segoe UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(760, 510);
        MinimumSize = new Size(600, 420);
        StartPosition = FormStartPosition.CenterScreen;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), ColumnCount = 3, RowCount = 6 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 144));
        for (int row = 0; row < 5; row++)
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);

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
        sourceBrowse.Click += (sender, args) => Browse(source, false);
        destinationBrowse.Click += (sender, args) => Browse(destination, true);
        run.Click += Convert;
        FormClosing += (sender, args) => { args.Cancel = converting; };
        var initialSource = EducationFolders().Length > 0 ? automaticSource : classroomSource;
        initialSource.Checked = true;
        javaDestination.Checked = true;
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

    private string[] EducationFolders()
    {
        return Array.FindAll(new[]
        {
            Path.Combine(appData, @"Minecraft Education Edition\games\com.mojang\minecraftWorlds"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Packages\Microsoft.MinecraftEducationEdition_8wekyb3d8bbwe\LocalState\games\com.mojang\minecraftWorlds")
        }, Directory.Exists);
    }

    private void ChangeSource()
    {
        source.TextChanged -= SaveManualSource;
        source.Items.Clear();
        log.Clear();
        sourceBrowse.Enabled = !automaticSource.Checked;
        if (!automaticSource.Checked)
        {
            source.DropDownStyle = ComboBoxStyle.DropDown;
            source.Text = classroomSource.Checked ? classroomSourcePath : educationSourcePath;
        }
        else
        {
            source.DropDownStyle = ComboBoxStyle.DropDownList;
            source.Items.AddRange(EducationFolders());
            if (source.Items.Count > 0) source.SelectedIndex = 0;
            else WriteLog("教育版の保存フォルダが見つかりません。「" + educationSource.Text + "」に切り替えて、minecraftWorlds を選んでください。");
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

    private async void Convert(object sender, EventArgs args)
    {
        bool isEducation = !classroomSource.Checked;
        string inputPath = source.Text;
        string outputPath = automaticDestination.Checked ? null : destination.Text;
        string packagePath = AppDomain.CurrentDomain.BaseDirectory;
        string chunker = Path.Combine(packagePath, "engine", "chunker-cli.exe");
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
            var progress = new Progress<string>(WriteLog);
            await Task.Run(() => WorldConverter.Run(inputPath, outputPath, Version, documents, chunker, isEducation, progress));
        }
        catch (Exception error)
        {
            WriteLog(error.Message);
        }
        finally
        {
            converting = false;
            foreach (var control in controls) control.Enabled = true;
            sourceBrowse.Enabled = !automaticSource.Checked;
            ChangeDestination();
        }
    }
}
