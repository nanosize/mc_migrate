// Run with tests/run-duplicates.sh. All fixtures live under its temporary folder.
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Diagnostics;
using System.Collections.Generic;

class Recovery : IProgress<string>
{
    readonly List<string> log = new List<string>();
    public void Report(string line) { log.Add(line); }
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    static void Main(string[] args)
    {
        string root = args[0], engine = args[1];
        string classroom = Path.Combine(root, "教室");
        string output = Path.Combine(root, "成果");
        var progress = new Recovery();
        WorldConverter.Run(classroom, output, "java-1.21.4", root, engine, false, progress);
        Check(File.Exists(Path.Combine(output, "A - 提出物", "level.dat")), "nested archive");
        Check(progress.log.Any(x => x.Contains("読み取り失敗")), "unreadable student");
        Check(!Directory.Exists(Path.Combine(output, "D - broken")), "broken archive");
        Check(!Directory.Exists(Path.Combine(output, "E - link")), "link skipped");
        string school = Path.Combine(root, "教育版");
        string parent = WorldConverter.LocateWorlds(school, 8).Single();
        Check(parent == Path.Combine(school, "生徒"), "manual discovery");
        progress.log.Clear();
        WorldConverter.Run(parent, output, "java-1.21.4", root, engine, true, progress);
        Check(progress.log.Any(x => x.Contains("読み取り失敗")), "unreadable title");
        Check(File.Exists(Path.Combine(output, "学校", "level.dat")), "valid sibling");
        string input = Path.Combine(parent, "学校");
        var clock = Stopwatch.StartNew();
        string slow = Path.Combine(root, "slow");
        progress.log.Clear();
        WorldConverter.Run(input, slow, "test", root, engine, true, progress, timeoutSeconds: 1);
        Check(progress.log.Any(x => x.Contains("時間の上限")), "timeout");
        using (var cancel = new CancellationTokenSource())
        {
            cancel.CancelAfter(500);
            try {
                WorldConverter.Run(input, slow, "test", root, engine, true, progress, token: cancel.Token);
                throw new Exception("cancel not observed");
            }
            catch (OperationCanceledException) { }
        }
        Check(clock.Elapsed.TotalSeconds < 10, "bounded stop");
        Check(!Directory.EnumerateFileSystemEntries(slow).Any(), "temporary folder cleanup");
        string archive = Path.Combine(classroom, "A", "提出", "提出物.mcworld");
        WorldConverter.Run(archive, output, "test", root, engine, true, progress);
        Check(File.Exists(Path.Combine(output, "提出物", "level.dat")), "retry single archive");
        Check(File.ReadAllText(Path.Combine(input, "level.dat")) == "source", "original intact");
        Console.WriteLine("Recovery tests passed");
    }
}
