$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
[Windows.Forms.Application]::EnableVisualStyles()

$architecture = if ($env:PROCESSOR_ARCHITEW6432) {
    $env:PROCESSOR_ARCHITEW6432
} else { $env:PROCESSOR_ARCHITECTURE }
$engineFolder = if ($architecture -eq 'ARM64') { 'arm64' } else { 'x86' }
$chunker = Join-Path $PSScriptRoot "engine\$engineFolder\chunker-cli.exe"
$worker = Join-Path $PSScriptRoot 'Convert.ps1'
$documents = [Environment]::GetFolderPath('MyDocuments')
$javaSaves = Join-Path $env:APPDATA '.minecraft\saves'
$candidates = @(
    (Join-Path $env:APPDATA 'Minecraft Education Edition\games\com.mojang\minecraftWorlds')
    (Join-Path $env:LOCALAPPDATA 'Packages\Microsoft.MinecraftEducationEdition_8wekyb3d8bbwe\LocalState\games\com.mojang\minecraftWorlds')
)

$form = New-Object Windows.Forms.Form
$form.Text = 'Minecraft ワールド変換 | Java 1.21.4'
$form.ClientSize = New-Object Drawing.Size(760, 525)
$form.FormBorderStyle = 'FixedDialog'
$form.MaximizeBox = $false
$form.StartPosition = 'CenterScreen'
$form.Font = New-Object Drawing.Font('Segoe UI', 10)

function Add-Control($Kind, $Text, $X, $Y, $Width, $Height) {
    $control = New-Object "Windows.Forms.$Kind"
    $control.Text = $Text
    $control.SetBounds($X, $Y, $Width, $Height)
    $form.Controls.Add($control)
    return $control
}

$education = Add-Control RadioButton '教育版の保存フォルダ' 16 12 220 28
$classroom = Add-Control RadioButton '生徒ごとの親フォルダ' 246 12 240 28
$source = Add-Control ComboBox '' 16 50 610 30
$browse = Add-Control Button '参照' 636 48 108 30
$destinationMode = Add-Control ComboBox '' 16 90 610 30
$destinationMode.DropDownStyle = 'DropDownList'
$destinationMode.Items.AddRange(@('従来の保存先', 'Java版の標準 saves', '任意のフォルダ'))
$destination = Add-Control TextBox '' 16 128 610 30
$destinationBrowse = Add-Control Button '参照' 636 125 108 30
$run = Add-Control Button '変換開始' 16 172 122 33
$log = Add-Control TextBox '' 16 221 728 286
$log.Multiline = $true
$log.ReadOnly = $true
$log.ScrollBars = 'Both'
$log.WordWrap = $false
$script:job = $null

$script:customOutput = ''
function Show-Output {
    $custom = $destinationMode.SelectedIndex -eq 2
    $destination.ReadOnly = -not $custom
    $destinationBrowse.Enabled = $custom
    $destination.Text = switch ($destinationMode.SelectedIndex) {
        1 { $javaSaves }
        2 { $script:customOutput }
        default {
            if ($education.Checked) { Join-Path $documents 'java-1.21.4' }
            else { '各生徒フォルダ内の java-1.21.4' }
        }
    }
}

function Show-Mode {
    $log.Clear()
    $source.Items.Clear()
    $source.Text = ''
    if ($education.Checked) {
        foreach ($candidate in $candidates) {
            if (Test-Path -LiteralPath $candidate -PathType Container) {
                [void]$source.Items.Add($candidate)
            }
        }
        if ($source.Items.Count) { $source.SelectedIndex = 0 }
        if (-not $source.Items.Count) {
            $log.Text = '教育版の既定の保存先が見つかりません。「参照」で minecraftWorlds を選んでください。'
        }
    }
    Show-Output
}

$education.Add_CheckedChanged({ if ($education.Checked) { Show-Mode } })
$classroom.Add_CheckedChanged({ if ($classroom.Checked) { Show-Mode } })
$destinationMode.Add_SelectedIndexChanged({ Show-Output })
$destination.Add_TextChanged({
    if ($destinationMode.SelectedIndex -eq 2) { $script:customOutput = $destination.Text }
})
$destinationMode.SelectedIndex = 0
$education.Checked = $true
if (-not $source.Items.Count) { $classroom.Checked = $true }

$browse.Add_Click({
    $dialog = New-Object Windows.Forms.FolderBrowserDialog
    try {
        $dialog.ShowNewFolderButton = $false
        if (Test-Path -LiteralPath $source.Text -PathType Container) { $dialog.SelectedPath = $source.Text }
        if ($dialog.ShowDialog($form) -eq 'OK') { $source.Text = $dialog.SelectedPath }
    } finally { $dialog.Dispose() }
})

$destinationBrowse.Add_Click({
    $dialog = New-Object Windows.Forms.FolderBrowserDialog
    try {
        if (Test-Path -LiteralPath $destination.Text -PathType Container) {
            $dialog.SelectedPath = $destination.Text
        }
        if ($dialog.ShowDialog($form) -eq 'OK') { $destination.Text = $dialog.SelectedPath }
    } finally { $dialog.Dispose() }
})
$controls = @($run, $browse, $source, $education, $classroom, $destinationMode, $destination, $destinationBrowse)
$timer = New-Object Windows.Forms.Timer
$timer.Interval = 400
$timer.Add_Tick({
    foreach ($line in @(Receive-Job -Job $script:job -ErrorAction Continue 2>&1)) {
        $log.AppendText([string]$line + [Environment]::NewLine)
    }
    if ($script:job.State -in 'Completed', 'Failed', 'Stopped' -and -not $script:job.HasMoreData) {
        $timer.Stop()
        Remove-Job -Job $script:job
        $script:job = $null
        foreach ($control in $controls) { $control.Enabled = $true }
        Show-Output
    }
})
$run.Add_Click({
    try {
        if (-not (Test-Path -LiteralPath $source.Text -PathType Container)) {
            throw '入力フォルダを指定してください。'
        }
        if (-not (Test-Path -LiteralPath $chunker -PathType Leaf)) {
            throw '同梱のChunkerが見つかりません。ZIP全体を展開してください。'
        }
        $mode = if ($education.Checked) { 'Education' } else { 'Classroom' }
        $inputPath = (Get-Item -LiteralPath $source.Text).FullName
        $selectedOutput = ''
        if ($destinationMode.SelectedIndex -eq 1) {
            $selectedOutput = $javaSaves
        } elseif ($destinationMode.SelectedIndex -eq 2) {
            if (-not (Test-Path -LiteralPath $destination.Text -PathType Container)) {
                throw '保存先のフォルダを指定してください。'
            }
            $selectedOutput = (Get-Item -LiteralPath $destination.Text).FullName
        }
        $script:job = Start-Job -FilePath $worker -ArgumentList $inputPath, $mode, $chunker, $documents, $selectedOutput
        $log.Clear()
        foreach ($control in $controls) { $control.Enabled = $false }
        $timer.Start()
    } catch { $log.AppendText($_.Exception.Message + [Environment]::NewLine) }
})
$form.Add_FormClosing({ param($sender, $eventArgs) if ($script:job) { $eventArgs.Cancel = $true } })
[void]$form.ShowDialog()
$timer.Dispose()
$form.Dispose()
