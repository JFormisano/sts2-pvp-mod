using System.Text.RegularExpressions;

namespace Sts2Pvp.Compare;

/// <summary>
/// Compares two records of "area key value" lines. A difference passes only if accepted/*.txt lists that exact change, under a
/// comment line that says why. Everything else fails.
/// </summary>
internal static class Differences
{
    private const string Missing = "-";

    public static Dictionary<string, string> Read(IEnumerable<string> lines)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in lines)
        {
            int cut = line.LastIndexOf(' ');
            map[line[..cut]] = line[(cut + 1)..];
        }
        return map;
    }

    /// <summary>"area key old new" for everything that differs, in a stable order.</summary>
    public static List<string> Between(Dictionary<string, string> old, Dictionary<string, string> now) =>
        old.Keys.Union(now.Keys).Order(StringComparer.Ordinal)
            .Select(k => (Key: k, Old: old.GetValueOrDefault(k, Missing), New: now.GetValueOrDefault(k, Missing)))
            .Where(x => x.Old != x.New)
            .Select(x => $"{x.Key} {x.Old} {x.New}")
            .ToList();

    public static HashSet<string> Accepted(string folder)
    {
        var accepted = new HashSet<string>(StringComparer.Ordinal);
        if (!Directory.Exists(folder)) return accepted;
        foreach (var file in Directory.GetFiles(folder, "*.txt"))
        {
            bool explained = false;
            foreach (var raw in File.ReadLines(file))
            {
                var line = raw.TrimEnd();
                if (line.Length == 0) { explained = false; continue; }
                if (line.StartsWith('#')) { explained |= line.Length > 3; continue; }
                if (!explained) throw new InvalidDataException($"{file}: '{line}' has no '# reason' line above it (a blank line ends a reason)");
                accepted.Add(line);
            }
        }
        return accepted;
    }

    /// <summary>Prints the outcome for one area and returns whether it passed.</summary>
    public static bool Report(string area, int compared, List<string> differences, HashSet<string> accepted, string? proposeTo)
    {
        var unexplained = differences.Where(d => !accepted.Contains(d)).ToList();
        Console.WriteLine($"{(unexplained.Count == 0 ? "PASS" : "FAIL")} {area}: {compared} compared, {differences.Count} differ, {unexplained.Count} not accepted");
        foreach (var d in unexplained.Take(10)) Console.WriteLine("  " + d);
        if (unexplained.Count > 10) Console.WriteLine($"  and {unexplained.Count - 10} more");
        if (unexplained.Count > 0 && proposeTo != null)
        {
            File.AppendAllLines(proposeTo, unexplained);
            Console.WriteLine($"  all of them added to {proposeTo}; to accept them, move it into tools/Compare/accepted and write the reason above them");
        }
        return unexplained.Count == 0;
    }

    private static readonly Regex Resolved = new(@"RESOLVED (turn=\S+ hp0=\S+ hp1=\S+ hash=\S+ outcome=\S+)");

    /// <summary>One "logs file#n result" line per resolved turn in the game logs under a folder.</summary>
    public static List<string> Turns(string folder) =>
        Directory.GetFiles(folder, "*.log", SearchOption.AllDirectories)
            .SelectMany(file => File.ReadLines(file).Select(l => Resolved.Match(l)).Where(m => m.Success)
                .Select((m, n) => $"logs {Path.GetRelativePath(folder, file).Replace('\\', '/').Replace(' ', '_')}#{n + 1:D3} {m.Groups[1].Value.Replace(' ', ',')}"))
            .ToList();
}
