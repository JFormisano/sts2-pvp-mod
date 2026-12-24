namespace Sts2Pvp.Compare;

/// <summary>Builds this tool a second time inside a checkout of an older commit, and compares what the two builds record.</summary>
internal static class Against
{
    public static bool Run(string repo, string oldRef, int duels)
    {
        var work = Path.Combine(Path.GetTempPath(), "sts2pvp-compare-" + Guid.NewGuid().ToString("n")[..8]);
        var tree = Path.Combine(work, "old");
        var records = Path.Combine(work, "records");
        Directory.CreateDirectory(records);
        Shell.Must("git", repo, "worktree", "add", "--detach", "--quiet", tree, oldRef);
        try
        {
            if (!File.Exists(Path.Combine(tree, "tests", "CardTable", "CardTable.csproj")))
                throw new InvalidOperationException($"{oldRef} is older than the cleanup groundwork, so this tool can't build against it.");
            // Both sides run today's tool, so only the code under it differs.
            var tool = Path.Combine(tree, "tools", "Compare");
            if (Directory.Exists(tool)) Directory.Delete(tool, recursive: true);
            Directory.CreateDirectory(tool);
            foreach (var file in Directory.GetFiles(Path.Combine(repo, "tools", "Compare")).Where(f => f.EndsWith(".cs") || f.EndsWith(".csproj")))
                File.Copy(file, Path.Combine(tool, Path.GetFileName(file)));

            Console.WriteLine($"old = {oldRef} ({Shell.Must("git", tree, "rev-parse", "--short", "HEAD").Trim()}), new = the files in {repo}");
            var recorded = Path.Combine(records, "old.txt");
            var output = Shell.Must("dotnet", tree, "run", "-c", "Release", "--project", "tools/Compare", "--", "record", recorded, duels.ToString());
            var old = File.ReadAllLines(recorded);
            var now = EngineRecord.Lines(duels).Concat(CardRecord.Lines()).ToList();

            var folder = Path.Combine(repo, "tools", "Compare", "accepted");
            var accepted = Differences.Accepted(folder);
            var propose = Path.Combine(repo, "tools", "Compare", "proposed.txt");
            File.Delete(propose);
            bool ok = true;
            foreach (var area in new[] { "engine", "cards" })
            {
                var a = Differences.Read(old.Where(l => l.StartsWith(area + " ")));
                var b = Differences.Read(now.Where(l => l.StartsWith(area + " ")));
                ok &= Differences.Report(area, a.Keys.Union(b.Keys).Count(), Differences.Between(a, b), accepted, propose);
            }
            Console.WriteLine("speed old: " + output.Split('\n').Last(l => l.StartsWith("speed: "))[7..].Trim());
            Console.WriteLine("speed new: " + EngineRecord.Speed());
            return ok;
        }
        finally
        {
            Shell.Run("git", repo, "worktree", "remove", "--force", tree);
            if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
        }
    }
}
