// Compile with windows/WorldConverter.cs and pass the path of a test engine.
// The engine must create level.dat and region/ at the -o destination.
using System;
using System.IO;
using System.Linq;
using Choice = WorldConverter.Duplicate;

class Duplicates : IProgress<string>
{
    public void Report(string message) { Console.WriteLine(message); }
    static void Check(bool ok) { if (!ok) throw new Exception("Unexpected world state"); }

    static void Main(string[] args)
    {
        var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString())).FullName;
        try
        {
            string src = Path.Combine(root, "input"), saves = Path.Combine(root, "saves");
            string target = Path.Combine(saves, "学校"), level = Path.Combine(target, "level.dat");
            Directory.CreateDirectory(Path.Combine(src, "学校", "db"));
            File.WriteAllText(Path.Combine(src, "学校", "level.dat"), "source");
            Directory.CreateDirectory(Path.Combine(target, "region"));
            File.WriteAllText(level, "old");
            string backups = Path.Combine(root, "MC-Migrate-Backups");
            Action<Choice, string> run = (choice, engine) =>
                WorldConverter.Run(src, saves, "test", root, engine, true, new Duplicates(), (a, b) => choice);
            run(Choice.Skip, args[0]);
            run(Choice.Cancel, args[0]);
            Check(Directory.GetDirectories(saves).Length == 1 && File.ReadAllText(level) == "old");
            File.WriteAllText(target + " (2)", "keep");
            run(Choice.Number, args[0]);
            Check(File.Exists(Path.Combine(target + " (3)", "level.dat")) && File.ReadAllText(target + " (2)") == "keep");
            run(Choice.Backup, Path.Combine(root, "missing-engine"));
            Check(!Directory.Exists(backups) && File.ReadAllText(level) == "old");
            try { WorldConverter.ReplaceWorld(Path.Combine(root, "missing-output"), target); }
            catch (IOException) { }
            Check(File.ReadAllText(level) == "old" && !Directory.EnumerateDirectories(backups).Any());
            run(Choice.Backup, args[0]);
            Check(File.ReadAllText(level) != "old");
            Check(File.ReadAllText(Path.Combine(Directory.GetDirectories(backups).Single(), "level.dat")) == "old");
            Check(File.ReadAllText(Path.Combine(src, "学校", "level.dat")) == "source");
        }
        finally { Directory.Delete(root, true); }
    }
}
