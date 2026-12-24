using System.Xml.Linq;

namespace Sts2Pvp.Compare;

/// <summary>Runs every test project and compares the tests that ran, by name, with the starting list.</summary>
internal static class TestList
{
    private static readonly XNamespace Trx = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";

    public static bool Run(string repo, bool record)
    {
        var results = new List<(string Name, string Outcome)>();
        var work = Directory.CreateTempSubdirectory("sts2pvp-tests-").FullName;
        bool ok = true;
        foreach (var project in Directory.GetFiles(Path.Combine(repo, "tests"), "*.csproj", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            var name = Path.GetFileNameWithoutExtension(project);
            if (name == "CardTable") continue; // a library, not tests
            var (code, output) = Shell.Run("dotnet", repo, "test", project, "--logger", $"trx;LogFileName={name}.trx", "--results-directory", work);
            var trx = Path.Combine(work, name + ".trx");
            if (!File.Exists(trx)) { Console.WriteLine($"FAIL {name}: did not run\n{output}"); ok = false; continue; }
            var ran = XDocument.Load(trx).Descendants(Trx + "UnitTestResult")
                .Select(x => (name + " | " + x.Attribute("testName")!.Value.Replace("\r", "\\r").Replace("\n", "\\n"), x.Attribute("outcome")!.Value))
                .ToList();
            Console.WriteLine($"{(code == 0 ? "ok  " : "FAIL")} {name}: {ran.Count} tests");
            ok &= code == 0;
            results.AddRange(ran);
        }
        Directory.Delete(work, recursive: true);

        var list = Path.Combine(repo, "tools", "Compare", "baseline", "tests.txt");
        var failed = results.Where(r => r.Outcome != "Passed").ToList();
        foreach (var f in failed) Console.WriteLine($"  {f.Outcome}: {f.Name}");
        var names = results.Select(r => r.Name).Order(StringComparer.Ordinal).ToList();
        if (record)
        {
            if (!ok || failed.Count > 0) { Console.WriteLine("FAIL not recorded: the list is only taken from a run where everything passes"); return false; }
            Directory.CreateDirectory(Path.GetDirectoryName(list)!);
            File.WriteAllText(list, string.Concat(names.Select(n => n + "\n")));
            Console.WriteLine($"recorded {names.Count} tests in {list}");
            return true;
        }

        // Two tests can share a name, so names are counted, not only looked up.
        var accepted = Differences.Accepted(Path.Combine(repo, "tools", "Compare", "accepted"));
        var before = File.ReadAllLines(list).GroupBy(n => n).ToDictionary(g => g.Key, g => g.Count());
        var after = names.GroupBy(n => n).ToDictionary(g => g.Key, g => g.Count());
        var gone = before.Where(kv => after.GetValueOrDefault(kv.Key) < kv.Value).Select(kv => "test gone " + kv.Key).Order(StringComparer.Ordinal).ToList();
        int added = after.Sum(kv => Math.Max(0, kv.Value - before.GetValueOrDefault(kv.Key)));
        Console.WriteLine($"{names.Count} tests ran, {File.ReadAllLines(list).Length} in the starting list, {added} new");
        ok &= Differences.Report("test names", before.Values.Sum(), gone, accepted, null);
        return ok && failed.Count == 0;
    }
}
