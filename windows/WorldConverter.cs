using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

internal static class WorldConverter
{
    private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    public static bool IsArchive(string path)
    {
        string extension = Path.GetExtension(path);
        return PathComparer.Equals(extension, ".mcworld") || PathComparer.Equals(extension, ".mkworld");
    }

    private static bool FileError(Exception e)
    {
        return e is IOException || e is UnauthorizedAccessException || e is System.Security.SecurityException;
    }

    // An inaccessible entry must not discard results from other students.
    private sealed class Scan
    {
        public CancellationToken Token;
        public IProgress<string> Progress;
        public int Failures;

        public void Failure(string path, Exception e)
        {
            if (!FileError(e)) throw e;
            Failures++;
            if (Progress != null) Progress.Report("読み取り失敗 " + path + " — " + e.Message);
        }

        public string[] Entries(string path, string pattern = "*")
        {
            Token.ThrowIfCancellationRequested();
            try { return Directory.GetFileSystemEntries(path, pattern); }
            catch (Exception e) { Failure(path, e); return new string[0]; }
        }

        public bool Folder(string path)
        {
            try
            {
                var name = Path.GetFileName(path);
                return Directory.Exists(path) && !IsLink(path) &&
                    !name.StartsWith(".chunker-", StringComparison.OrdinalIgnoreCase) &&
                    !PathComparer.Equals(name, "MC-Migrate-Backups") && !IsWorld(path, "region");
            }
            catch (Exception e) { Failure(path, e); return false; }
        }

        public bool Archive(string path)
        {
            try
            {
                if (!IsArchive(path) || !File.Exists(path)) return false;
                var attrs = File.GetAttributes(path);
                if ((attrs & FileAttributes.Offline) != 0)
                    throw new IOException("クラウドのファイルを端末にダウンロードしてください。");
                return (attrs & FileAttributes.ReparsePoint) == 0;
            }
            catch (Exception e) { Failure(path, e); return false; }
        }

        public IEnumerable<string> Locate(string root, int depth, bool manual, bool insideWorlds)
        {
            Token.ThrowIfCancellationRequested();
            if (manual && File.Exists(root))
            {
                if (Archive(root)) yield return root;
                yield break;
            }
            if (manual && IsWorld(root, "db")) { yield return root; yield break; }
            bool eligible = manual || insideWorlds || PathComparer.Equals(new DirectoryInfo(root).Name, "minecraftWorlds");
            var entries = Entries(root);
            var children = entries.Where(Folder).ToArray();
            if (eligible && (children.Any(c => IsWorld(c, "db")) || entries.Any(Archive))) yield return root;
            if (depth <= 0) yield break;
            foreach (string child in children)
            {
                if (IsWorld(child, "db")) continue;
                foreach (string folder in Locate(child, depth - 1, manual, eligible)) yield return folder;
            }
        }

        public IEnumerable<string> Archives(string root, int depth, string excluded)
        {
            foreach (string path in Entries(root))
            {
                Token.ThrowIfCancellationRequested();
                if (Archive(path)) yield return path;
                else if (depth > 0 && !PathComparer.Equals(WithSeparator(path), WithSeparator(excluded)) &&
                         Folder(path) && !IsWorld(path, "db"))
                    foreach (string nested in Archives(path, depth - 1, excluded)) yield return nested;
            }
        }
    }

    public static string[] EducationFolders(string roaming, string local, string[] oneDriveRoots,
        CancellationToken token, IProgress<string> progress)
    {
        var scan = new Scan { Token = token, Progress = progress };
        var roots = new List<string>();
        foreach (string parent in new[] { roaming, local }.Where(Directory.Exists))
        {
            roots.AddRange(scan.Entries(parent, "Minecraft Education*"));
            roots.AddRange(scan.Entries(parent, "MinecraftEducation*"));
        }
        string packages = Path.Combine(local, "Packages");
        if (!string.IsNullOrEmpty(local) && Directory.Exists(packages)) roots.AddRange(scan.Entries(packages, "Microsoft.MinecraftEducation*"));
        var folders = roots.Where(scan.Folder).SelectMany(root => scan.Locate(root, 8, false, false));
        var backups = oneDriveRoots.Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => Path.Combine(path, "Minecraft Education"))
            .Distinct(PathComparer).Where(Directory.Exists)
            .SelectMany(path => scan.Locate(path, 8, true, true));
        return folders.Concat(backups).Distinct(PathComparer).ToArray();
    }

    public static IEnumerable<string> LocateWorlds(string root, int depth,
        CancellationToken token = default(CancellationToken), IProgress<string> progress = null)
    {
        return new Scan { Token = token, Progress = progress }.Locate(root, depth, true, false);
    }

    private sealed class World
    {
        public string Input;
        public string Output;
        public bool Archive;
    }

    internal enum Duplicate { Skip, Number, Backup, Cancel }

    public static void Run(string source, string selectedOutput, string version, string documents,
        string chunker, bool education, IProgress<string> progress,
        Func<string, string, Duplicate> decide = null,
        CancellationToken token = default(CancellationToken), int timeoutSeconds = 1800)
    {
        source = Path.GetFullPath(source);
        if (education && selectedOutput == null) selectedOutput = Path.Combine(documents, version);
        if (!string.IsNullOrEmpty(selectedOutput))
        {
            selectedOutput = Path.GetFullPath(selectedOutput);
            string sourcePrefix = WithSeparator(source);
            if (education && WithSeparator(selectedOutput).StartsWith(sourcePrefix, StringComparison.OrdinalIgnoreCase))
                throw new IOException("保存先には、変換元のフォルダの外にある場所を選んでください。");
        }

        var scan = new Scan { Token = token, Progress = progress };
        var worlds = FindWorlds(source, selectedOutput, version, education, scan).ToList();
        if (worlds.Count == 0)
        {
            if (scan.Failures > 0)
            {
                progress.Report("読み取り失敗 " + scan.Failures + " 件。権限とダウンロード状態を確認してください。");
                return;
            }
            progress.Report(education
                ? "変換できるワールドが見つかりません。教育版の minecraftWorlds フォルダを選んでください。"
                : "生徒のフォルダ内に .mcworld または .mkworld が見つかりません。生徒のフォルダが並ぶ場所を選んでください。");
            return;
        }

        var reserved = new HashSet<string>(worlds.Select(w => w.Output), PathComparer);
        var collisions = new HashSet<string>(worlds.GroupBy(world => world.Output, PathComparer)
            .Where(group => group.Count() > 1).Select(group => group.Key), PathComparer);
        int done = 0, skipped = 0, failed = scan.Failures, index = 0;
        foreach (var world in worlds)
        {
            try
            {
                token.ThrowIfCancellationRequested();
                progress.Report(string.Format("[{0}/{1}] {2}", ++index, worlds.Count, world.Input));
                if (collisions.Contains(world.Output))
                    throw new IOException("同じ名前で保存されるワールドが複数あります。変換元の名前を確認してください。");
                string parent = Path.GetDirectoryName(world.Output);
                if (Directory.Exists(parent) && IsLink(parent))
                    throw new IOException("保存先がリンクになっています。実体のフォルダを選んでください。");
                bool replace = false;
                if (Exists(world.Output))
                {
                    CheckWorld(world.Output);
                    string numbered = AvailableName(world.Output, reserved);
                    var choice = decide == null ? Duplicate.Skip : decide(world.Output, numbered);
                    if (choice == Duplicate.Cancel)
                    {
                        progress.Report("変換を中止しました。");
                        break;
                    }
                    if (choice == Duplicate.Skip)
                    {
                        skipped++;
                        progress.Report("スキップ（変換済み） " + world.Output);
                        continue;
                    }
                    if (choice == Duplicate.Number) world.Output = numbered;
                    else
                    {
                        if (worlds.Any(w => WithSeparator(w.Input).StartsWith(WithSeparator(world.Output), StringComparison.OrdinalIgnoreCase)))
                            throw new IOException("変換元を含むワールドは入れ替えできません。");
                        replace = true;
                    }
                }

                progress.Report("変換中 " + world.Input);
                Convert(world, parent, chunker, replace, progress, token, timeoutSeconds);
                done++;
                progress.Report("保存しました " + world.Output);
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception error)
            {
                failed++;
                progress.Report("失敗 " + world.Input + " — " + error.Message);
            }
        }
        progress.Report(string.Format("変換成功 {0} 件 / スキップ {1} 件 / 失敗 {2} 件", done, skipped, failed));
    }

    private static IEnumerable<World> FindWorlds(string source, string selectedOutput, string version,
        bool education, Scan scan)
    {
        if (education)
        {
            bool single = File.Exists(source) || IsWorld(source, "db");
            foreach (string path in single ? new[] { source } : scan.Entries(source))
            {
                scan.Token.ThrowIfCancellationRequested();
                bool archive = scan.Archive(path);
                if (!archive && !(scan.Folder(path) && IsWorld(path, "db"))) continue;
                string name;
                try { name = archive ? Path.GetFileNameWithoutExtension(path) : WorldName(path); }
                catch (Exception e) { scan.Failure(path, e); continue; }
                yield return new World { Input = path, Output = Path.Combine(selectedOutput, name), Archive = archive };
            }
            yield break;
        }

        foreach (string folder in scan.Entries(source).Where(scan.Folder))
        {
            string output = selectedOutput ?? Path.Combine(folder, version);
            if (PathComparer.Equals(WithSeparator(folder), WithSeparator(output))) continue;
            foreach (string file in scan.Archives(folder, 8, output))
            {
                string name = Path.GetFileNameWithoutExtension(file);
                if (selectedOutput != null) name = Path.GetFileName(folder) + " - " + name;
                yield return new World { Input = file, Output = Path.Combine(output, name), Archive = true };
            }
        }
    }

    private static string WorldName(string folder)
    {
        string id = Path.GetFileName(folder);
        string nameFile = Path.Combine(folder, "levelname.txt");
        if (!File.Exists(nameFile)) return id;
        string raw = File.ReadLines(nameFile).FirstOrDefault() ?? "";
        var invalid = Path.GetInvalidFileNameChars();
        string name = new string(raw.Select(character => invalid.Contains(character) ? '_' : character).ToArray())
            .Trim().TrimEnd('.');
        if (name.Length > 48) name = name.Substring(0, 48).TrimEnd(' ', '.');
        return name.Length == 0 ? id : name + " [" + id + "]";
    }

    private static bool Exists(string path)
    {
        try { File.GetAttributes(path); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    private static void CheckWorld(string path)
    {
        if (IsLink(path) || !IsWorld(path, "region") ||
            IsLink(Path.Combine(path, "level.dat")) || IsLink(Path.Combine(path, "region")))
            throw new IOException("保存先が通常のJava版ワールドではありません。 " + path);
    }

    private static string AvailableName(string path, HashSet<string> reserved)
    {
        for (int n = 2; ; n++)
        {
            string next = path + " (" + n + ")";
            if (!reserved.Contains(next) && !Exists(next)) return next;
        }
    }

    internal static string ReplaceWorld(string output, string target)
    {
        CheckWorld(target);
        var parent = Directory.GetParent(target);
        if (IsLink(parent.FullName)) throw new IOException("保存先がリンクです。");
        var root = parent.Name.Equals("saves", StringComparison.OrdinalIgnoreCase) ? parent.Parent : parent;
        string folder = Path.Combine(root.FullName, "MC-Migrate-Backups");
        Directory.CreateDirectory(folder);
        if (IsLink(folder)) throw new IOException("バックアップ先がリンクです。");
        string backup = Path.Combine(folder, Path.GetFileName(target) + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
        if (Exists(backup)) backup += "_" + Guid.NewGuid().ToString("N");
        Directory.Move(target, backup);
        try { Directory.Move(output, target); }
        catch (Exception install)
        {
            try { Directory.Move(backup, target); }
            catch (Exception restore)
            {
                throw new IOException("復元できません。元のワールドは " + backup + " にあります。 " + restore.Message, install);
            }
            throw new IOException("入れ替えに失敗し、元のワールドを復元しました。 " + install.Message, install);
        }
        return backup;
    }

    private const long Reserve = 256L * 1024 * 1024;

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern bool GetDiskFreeSpaceEx(string path, out ulong available, out ulong total, out ulong free);

    private static void CheckSpace(string folder, long needed)
    {
        ulong available, total, free;
        if (Environment.OSVersion.Platform == PlatformID.Win32NT)
        {
            if (!GetDiskFreeSpaceEx(WithSeparator(folder), out available, out total, out free))
                throw new IOException("空き容量を確認できません。 " + folder);
        }
        else available = (ulong)new DriveInfo(Path.GetPathRoot(folder)).AvailableFreeSpace;
        if (available < (ulong)needed + Reserve)
            throw new IOException("保存先の空き容量が不足しています（256 MiB以上の余裕が必要です）。 " + folder);
    }

    private static void CopyStream(Stream input, string path, CancellationToken token)
    {
        using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
        {
            byte[] buffer = new byte[65536];
            int count;
            long checkedBytes = 0;
            while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                token.ThrowIfCancellationRequested();
                if (checkedBytes <= 0)
                {
                    CheckSpace(Path.GetDirectoryName(path), count);
                    checkedBytes = 8388608;
                }
                output.Write(buffer, 0, count);
                checkedBytes -= count;
            }
        }
    }

    private static void Unpack(string archive, string input, CancellationToken token)
    {
        Directory.CreateDirectory(input);
        using (var zip = ZipFile.OpenRead(archive))
        {
            CheckSpace(input, zip.Entries.Sum(entry => entry.Length));
            foreach (var entry in zip.Entries)
            {
                token.ThrowIfCancellationRequested();
                string relative = entry.FullName.Replace('\\', '/');
                string path = Path.GetFullPath(Path.Combine(input, relative));
                if (!path.StartsWith(WithSeparator(input), StringComparison.OrdinalIgnoreCase) ||
                    relative.Contains(":") || relative.Split('/').Contains(".."))
                    throw new InvalidDataException("アーカイブのパスが不正です。");
                if (relative.EndsWith("/")) { Directory.CreateDirectory(path); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var stream = entry.Open()) CopyStream(stream, path, token);
            }
        }
    }

    private static void Stop(Process engine)
    {
        if (engine.HasExited) return;
        if (Environment.OSVersion.Platform == PlatformID.Win32NT)
        {
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"),
                "/PID " + engine.Id + " /T /F") { UseShellExecute = false, CreateNoWindow = true };
            try { using (var killer = Process.Start(info)) killer.WaitForExit(3000); }
            catch (System.ComponentModel.Win32Exception) { /* Fall back to the direct process. */ }
        }
        try { if (!engine.HasExited) engine.Kill(); }
        catch (InvalidOperationException) { }
        if (!engine.WaitForExit(5000)) throw new IOException("変換エンジンを停止できませんでした。");
    }

    private static async Task<string> Tail(StreamReader reader)
    {
        var buffer = new char[4096];
        string tail = "";
        int n;
        while ((n = await reader.ReadAsync(buffer, 0, buffer.Length).ConfigureAwait(false)) > 0)
        {
            tail += new string(buffer, 0, n);
            if (tail.Length > 4096) tail = tail.Substring(tail.Length - 4096);
        }
        return tail;
    }

    private static void Convert(World world, string parent, string chunker, bool replace, IProgress<string> progress, CancellationToken token, int timeoutSeconds)
    {
        string work = Path.Combine(parent, ".chunker-" + Guid.NewGuid().ToString("N"));
        token.ThrowIfCancellationRequested();
        Directory.CreateDirectory(parent);
        CheckSpace(parent, 0);
        Directory.CreateDirectory(work);
        try
        {
            // Probe inside our own unique staging folder before reading the world.
            File.WriteAllText(Path.Combine(work, "write-test"), "ok");
            string input = Path.Combine(work, "input");
            if (world.Archive)
            {
                Unpack(world.Input, input, token);
                var roots = Directory.EnumerateFiles(input, "level.dat", SearchOption.AllDirectories)
                    .Select(Path.GetDirectoryName).Where(path => IsWorld(path, "db")).Take(2).ToList();
                if (roots.Count != 1) throw new IOException("ファイルの中に教育版のワールドが1つ入っていることを確認してください。");
                input = roots[0];
            }
            else
            {
                CopyDirectory(world.Input, input, token);
            }

            string output = Path.Combine(work, "output");
            var start = new ProcessStartInfo
            {
                FileName = chunker,
                Arguments = string.Format("-i \"{0}\" -f JAVA_1_21_4 -o \"{1}\"", input, output),
                WorkingDirectory = Path.GetDirectoryName(chunker),
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            token.ThrowIfCancellationRequested();
            CheckSpace(work, 0);
            progress.Report("Java版へ変換中…");
            using (var process = Process.Start(start))
            {
                var stdout = Tail(process.StandardOutput);
                var stderr = Tail(process.StandardError);
                var timer = Stopwatch.StartNew();
                long nextCheck = 1000;
                try
                {
                    while (!process.WaitForExit(200))
                    {
                        token.ThrowIfCancellationRequested();
                        if (timer.Elapsed.TotalSeconds >= timeoutSeconds)
                            throw new TimeoutException("変換時間の上限を超えました。");
                        if (timer.ElapsedMilliseconds >= nextCheck)
                        {
                            CheckSpace(work, 0);
                            nextCheck += 1000;
                        }
                    }
                }
                catch { Stop(process); throw; }
                token.ThrowIfCancellationRequested();
                string details = Task.WaitAll(new Task[] { stdout, stderr }, 2000)
                    ? stdout.Result + Environment.NewLine + stderr.Result : "ログを取得できませんでした。";
                if (process.ExitCode != 0 || !IsWorld(output, "region"))
                {
                    var lines = details.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    string tail = string.Join(Environment.NewLine, lines.Skip(Math.Max(0, lines.Length - 12)));
                    throw new IOException("変換エンジンで処理できませんでした（終了コード " + process.ExitCode + "）。"
                        + Environment.NewLine + tail);
                }
            }
            token.ThrowIfCancellationRequested();
            if (replace) progress.Report("バックアップ " + ReplaceWorld(output, world.Output));
            else Directory.Move(output, world.Output);
        }
        finally
        {
            try { Directory.Delete(work, true); }
            catch (IOException) { progress.Report("一時フォルダが残っています。 " + work); }
            catch (UnauthorizedAccessException) { progress.Report("一時フォルダを削除できません。 " + work); }
        }
    }

    private static void CopyDirectory(string source, string target, CancellationToken token)
    {
        Directory.CreateDirectory(target);
        foreach (string entry in Directory.EnumerateFileSystemEntries(source))
        {
            token.ThrowIfCancellationRequested();
            if (IsLink(entry)) throw new IOException("ワールド内に別の場所へのリンクがあります。実体を含むワールドを選んでください。");
            string destination = Path.Combine(target, Path.GetFileName(entry));
            if (Directory.Exists(entry)) CopyDirectory(entry, destination, token);
            else
            {
                if ((File.GetAttributes(entry) & FileAttributes.Offline) != 0)
                    throw new IOException("クラウドのファイルを端末にダウンロードしてください。 " + entry);
                using (var file = File.OpenRead(entry))
                {
                    if (file.Length > 8388608) CheckSpace(target, file.Length);
                    CopyStream(file, destination, token);
                }
            }
        }
    }

    private static string WithSeparator(string path)
    {
        char separator = Path.DirectorySeparatorChar;
        return path.TrimEnd(separator) + separator;
    }

    private static bool IsWorld(string path, string dataFolder)
    {
        return File.Exists(Path.Combine(path, "level.dat")) && Directory.Exists(Path.Combine(path, dataFolder));
    }

    private static bool IsLink(string path)
    {
        return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
    }
}
