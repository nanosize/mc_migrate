param([string]$Source, [string]$Mode, [string]$Chunker, [string]$LocalOutput, [string]$SelectedOutput)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Test-BedrockWorld($Path) {
    (Test-Path -LiteralPath (Join-Path $Path 'level.dat') -PathType Leaf) -and
    (Test-Path -LiteralPath (Join-Path $Path 'db') -PathType Container)
}

function Test-JavaWorld($Path) {
    (Test-Path -LiteralPath (Join-Path $Path 'level.dat') -PathType Leaf) -and
    (Test-Path -LiteralPath (Join-Path $Path 'region') -PathType Container)
}

function Get-WorldName($World) {
    $nameFile = Join-Path $World.FullName 'levelname.txt'
    $name = ''
    if (Test-Path -LiteralPath $nameFile -PathType Leaf) {
        $name = Get-Content -LiteralPath $nameFile -Encoding UTF8 -TotalCount 1
    }
    $name = ([string]$name -replace '[<>:"/\\|?*\x00-\x1f]', '_').Trim().TrimEnd('.')
    if ($name.Length -gt 48) { $name = $name.Substring(0, 48).TrimEnd(' ', '.') }
    if ($name.Length) { return "$name [$($World.Name)]" }
    return $World.Name
}

if ($SelectedOutput -and $Mode -eq 'Education') {
    $separator = [IO.Path]::DirectorySeparatorChar
    $sourceRoot = [IO.Path]::GetFullPath($Source).TrimEnd($separator)
    $outputRoot = [IO.Path]::GetFullPath($SelectedOutput).TrimEnd($separator)
    if ($outputRoot.Equals($sourceRoot, [StringComparison]::OrdinalIgnoreCase) -or
        $outputRoot.StartsWith($sourceRoot + $separator, [StringComparison]::OrdinalIgnoreCase)) {
        throw '教育版の保存フォルダの外に出力先を指定してください。'
    }
}

$worlds = @(
    if ($Mode -eq 'Education') {
        Get-ChildItem -LiteralPath $Source -Directory | Where-Object {
            -not ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -and (Test-BedrockWorld $_.FullName)
        } | ForEach-Object {
            $editionFolder = if ($SelectedOutput) { $SelectedOutput } else { Join-Path $LocalOutput 'java-1.21.4' }
            [pscustomobject]@{ Input = $_.FullName; Output = (Join-Path $editionFolder (Get-WorldName $_)); Archive = $false }
        }
    } else {
        foreach ($student in (Get-ChildItem -LiteralPath $Source -Directory)) {
            if ($student.Attributes -band [IO.FileAttributes]::ReparsePoint) { continue }
            $editionFolder = if ($SelectedOutput) { $SelectedOutput } else { Join-Path $student.FullName 'java-1.21.4' }
            Get-ChildItem -LiteralPath $student.FullName -File | Where-Object {
                $_.Extension -in '.mcworld', '.mkworld'
            } | ForEach-Object {
                $name = if ($SelectedOutput) { "$($student.Name) - $($_.BaseName)" } else { $_.BaseName }
                [pscustomobject]@{ Input = $_.FullName; Output = (Join-Path $editionFolder $name); Archive = $true }
            }
        }
    }
)
if (-not $worlds.Count) { Write-Output '対象のワールドが見つかりません。'; return }
$collisions = @{}
$worlds | Group-Object Output | Where-Object Count -gt 1 | ForEach-Object { $collisions[$_.Name] = $true }
$done = $skipped = $failed = 0
foreach ($world in $worlds) {
    $work = $null
    try {
        if ($collisions.ContainsKey($world.Output)) { throw '同じ出力名のワールドがあります。' }
        $editionFolder = Split-Path -LiteralPath $world.Output
        if ((Test-Path -LiteralPath $editionFolder) -and
            ((Get-Item -LiteralPath $editionFolder).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw '出力先がリンクになっています。'
        }
        if (Test-Path -LiteralPath $world.Output) {
            $existing = Get-Item -LiteralPath $world.Output
            if (($existing.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                -not (Test-JavaWorld $world.Output)) { throw '既存の出力先と衝突しています。' }
            $skipped++
            Write-Output "スキップ（既存） $($world.Output)"
            continue
        }
        Write-Output "変換中 $($world.Input)"
        [void][IO.Directory]::CreateDirectory($editionFolder)
        $work = Join-Path $editionFolder ('.chunker-' + [guid]::NewGuid().ToString('N'))
        [void][IO.Directory]::CreateDirectory($work)
        $inputWorld = $world.Input
        if ($world.Archive) {
            $expanded = Join-Path $work 'input'
            [IO.Compression.ZipFile]::ExtractToDirectory($world.Input, $expanded)
            $roots = @(Get-ChildItem -LiteralPath $expanded -Filter level.dat -File -Recurse |
                Where-Object { Test-BedrockWorld $_.DirectoryName } |
                ForEach-Object DirectoryName)
            if ($roots.Count -ne 1) { throw 'level.dat と db を含むワールドが1個必要です。' }
            $inputWorld = $roots[0]
        } else {
            $inputWorld = Join-Path $work 'input'
            Copy-Item -LiteralPath $world.Input -Destination $inputWorld -Recurse
        }
        $output = Join-Path $work 'output'
        $logPath = Join-Path $work 'chunker.log'
        # Windows PowerShell can emit native stderr as error records.
        try {
            $ErrorActionPreference = 'Continue'
            & $Chunker -i $inputWorld -f JAVA_1_21_4 -o $output *> $logPath
            $code = $LASTEXITCODE
        } finally {
            $ErrorActionPreference = 'Stop'
        }
        if ($code -ne 0 -or -not (Test-JavaWorld $output)) {
            $details = @(Get-Content -LiteralPath $logPath -Tail 12) -join [Environment]::NewLine
            throw "Chunkerの変換に失敗しました（終了コード $code）。`n$details"
        }
        [IO.Directory]::Move($output, $world.Output)
        $done++
        Write-Output "完了 $($world.Output)"
    } catch {
        $failed++
        Write-Output "失敗 $($world.Input) — $($_.Exception.Message)"
    } finally {
        if ($work -and (Test-Path -LiteralPath $work)) {
            Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue
        }
    }
}
Write-Output "変換 $done 件 / スキップ $skipped 件 / 失敗 $failed 件"
