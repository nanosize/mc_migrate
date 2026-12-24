using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;

internal static class WorldConverter
{
    private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    private static string[] Subfolders(string root, string pattern = "*")
    {
        try
        {
            return Directory.GetDirectories(root, pattern);
        }
        catch (UnauthorizedAccessException) { return new string[0]; }
        catch (IOException) { return new string[0]; }
    }

    private static bool IsArchive(string path)
    {
        string extension = Path.GetExtension(path);
        return PathComparer.Equals(extension, ".mcworld") || PathComparer.Equals(extension, ".mkworld");
    }

    private static bool HasArchives(string root)
    {
        try { return Directory.EnumerateFiles(root).Any(IsArchive); }
        catch (UnauthorizedAccessException) { return false; }
        catch (IOException) { return false; }
    }

    public static string[] EducationFolders(string roaming, string local, params string[] oneDriveRoots)
    {
        var roots = new List<string>();
        foreach (string parent in new[] { roaming, local })
        {
            roots.AddRange(Subfolders(parent, "Minecraft Education*"));
            roots.AddRange(Subfolders(parent, "MinecraftEducation*"));
        }
        roots.AddRange(Subfolders(Path.Combine(local, "Packages"), "Microsoft.MinecraftEducation*"));
        var localFolders = roots.SelectMany(root => LocateWorlds(root, 8, false));
        var backups = oneDriveRoots.Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => Path.Combine(path, "Minecraft Education"))
            .Distinct(PathComparer).Where(Directory.Exists)
            .SelectMany(path => LocateWorlds(path, 3, true, true));
        return localFolders.Concat(backups).Distinct(PathComparer).ToArray();
    }

    // Search only education app data, or the folder explicitly selected by the user.
    public static IEnumerable<string> LocateWorlds(string root, int depth, bool manualRoot = true, bool backup = false)
    {
        if (!Directory.Exists(root)) yield break;
        if (manualRoot && IsWorld(root, "db"))
        {
            yield return root;
            yield break;
        }
        string[] children = Subfolders(root);
        bool namedWorlds = PathComparer.Equals(new DirectoryInfo(root).Name, "minecraftWorlds");
        if ((manualRoot || namedWorlds || backup) && (children.Any(child => IsWorld(child, "db")) || HasArchives(root)))
        {
            yield return root;
            yield break;
        }
        if (depth == 0) yield break;

        foreach (string child in children)
        {
            try
            {
                if (IsLink(child)) continue;
            }
            catch (IOException) { continue; }
            catch (UnauthorizedAccessException) { continue; }
            foreach (string folder in LocateWorlds(child, depth - 1, false, backup || namedWorlds))
                yield return folder;
        }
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
        Func<string, string, Duplicate> decide = null)
    {
        source = Path.GetFullPath(source);
        if (!string.IsNullOrEmpty(selectedOutput))
        {
            selectedOutput = Path.GetFullPath(selectedOutput);
            string sourcePrefix = WithSeparator(source);
            if (education && WithSeparator(selectedOutput).StartsWith(sourcePrefix, StringComparison.OrdinalIgnoreCase))
                throw new IOException("保存先には、変換元のフォルダの外にある場所を選んでください。");
        }

        var worlds = FindWorlds(source, selectedOutput, version, documents, education).ToList();
        if (worlds.Count == 0)
        {
            progress.Report(education
                ? "変換できるワールドが見つかりません。教育版の minecraftWorlds フォルダを選んでください。"
                : "生徒のフォルダ内に .mcworld または .mkworld が見つかりません。生徒のフォルダが並ぶ場所を選んでください。");
            return;
        }

        var reserved = new HashSet<string>(worlds.Select(w => w.Output), PathComparer);
        var collisions = new HashSet<string>(worlds.GroupBy(world => world.Output, PathComparer)
            .Where(group => group.Count() > 1).Select(group => group.Key), PathComparer);
        int done = 0, skipped = 0, failed = 0;
        foreach (var world in worlds)
        {
            try
            {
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
                Convert(world, parent, chunker, replace, progress);
                done++;
                progress.Report("保存しました " + world.Output);
            }
            catch (Exception error)
            {
                failed++;
                progress.Report("失敗 " + world.Input + " — " + error.Message);
            }
        }
        progress.Report(string.Format("変換成功 {0} 件 / スキップ {1} 件 / 失敗 {2} 件", done, skipped, failed));
    }

    private static IEnumerable<World> FindWorlds(string source, string selectedOutput, string version,
        string documents, bool education)
    {
        if (education)
        {
            string parent = selectedOutput ?? Path.Combine(documents, version);
            if (IsWorld(source, "db"))
            {
                yield return new World { Input = source, Output = Path.Combine(parent, WorldName(source)) };
                yield break;
            }
            foreach (string folder in Directory.EnumerateDirectories(source))
            {
                if (!IsLink(folder) && IsWorld(folder, "db"))
                    yield return new World { Input = folder, Output = Path.Combine(parent, WorldName(folder)) };
            }
            foreach (string file in Directory.EnumerateFiles(source).Where(IsArchive))
                yield return new World { Input = file, Output = Path.Combine(parent, Path.GetFileNameWithoutExtension(file)), Archive = true };
            yield break;
        }

        foreach (string folder in Directory.EnumerateDirectories(source).Where(path => !IsLink(path)))
        {
            string output = selectedOutput ?? Path.Combine(folder, version);
            foreach (string file in Directory.EnumerateFiles(folder).Where(IsArchive))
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

    private static void Convert(World world, string parent, string chunker, bool replace, IProgress<string> progress)
    {
        string work = Path.Combine(parent, ".chunker-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            string input = Path.Combine(work, "input");
            if (world.Archive)
            {
                ZipFile.ExtractToDirectory(world.Input, input);
                var roots = Directory.EnumerateFiles(input, "level.dat", SearchOption.AllDirectories)
                    .Select(Path.GetDirectoryName).Where(path => IsWorld(path, "db")).Take(2).ToList();
                if (roots.Count != 1) throw new IOException("ファイルの中に教育版のワールドが1つ入っていることを確認してください。");
                input = roots[0];
            }
            else
            {
                CopyDirectory(world.Input, input);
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
            using (var process = Process.Start(start))
            {
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                process.WaitForExit();
                string details = stdout.GetAwaiter().GetResult() + Environment.NewLine + stderr.GetAwaiter().GetResult();
                if (process.ExitCode != 0 || !IsWorld(output, "region"))
                {
                    var lines = details.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    string tail = string.Join(Environment.NewLine, lines.Skip(Math.Max(0, lines.Length - 12)));
                    throw new IOException("変換エンジンで処理できませんでした（終了コード " + process.ExitCode + "）。"
                        + Environment.NewLine + tail);
                }
            }
            if (replace) progress.Report("バックアップ " + ReplaceWorld(output, world.Output));
            else Directory.Move(output, world.Output);
        }
        finally
        {
            try { Directory.Delete(work, true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (string entry in Directory.EnumerateFileSystemEntries(source))
        {
            if (IsLink(entry)) throw new IOException("ワールド内に別の場所へのリンクがあります。実体を含むワールドを選んでください。");
            string destination = Path.Combine(target, Path.GetFileName(entry));
            if (Directory.Exists(entry)) CopyDirectory(entry, destination);
            else File.Copy(entry, destination);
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
