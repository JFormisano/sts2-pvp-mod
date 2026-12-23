using System.Text;

namespace Sts2Pvp.Verify;

/// <summary>report.md in the run's folder: the verdict, the exact code, every check, pictures, films, logs and shortcuts.</summary>
internal static class Report
{
    public static bool Passed(Run run) => run.Steps.Any(s => s.Kind == StepKind.Check) && run.Steps.All(s => s.Ok || !s.Counts);

    public static string Text(Run run)
    {
        var checks = run.Steps.Where(s => s.Kind == StepKind.Check || s.Counts && !s.Ok).ToList();
        var b = new StringBuilder();
        b.AppendLine(checks.Count == 0 ? "# NOTHING CHECKED"
            : Passed(run) ? $"# PASS: all {checks.Count} checks" : $"# FAIL: {checks.Count(s => !s.Ok)} of {checks.Count} checks failed");
        b.AppendLine().AppendLine($"- Commit: {run.Commit}").AppendLine($"- Build in the game: {run.Build}")
            .AppendLine($"- Run: {run.Started:yyyy-MM-dd HH:mm}, {run.Copies.Count} cop{(run.Copies.Count == 1 ? "y" : "ies")} of the game");
        if (checks.Count > 0)
        {
            b.AppendLine().AppendLine("## Checks").AppendLine().AppendLine("| | Copy | Check | Found |").AppendLine("|---|---|---|---|");
            foreach (var s in checks) b.AppendLine($"| {(s.Ok ? "pass" : "**FAIL**")} | {s.Copy} | {Cell(s.Command)} | {Cell(s.Detail)} |");
        }
        List(b, "Screenshots", run.Steps.Where(s => s.Kind == StepKind.Picture && s.Ok).Select(s => $"![{s.Command}]({s.Detail})"));
        List(b, "Videos", run.Steps.Where(s => s.Kind == StepKind.Film && s.Ok).Select(s => s.Detail));
        List(b, "Logs", run.Copies.Where(c => File.Exists(c.Log)).Select(c => $"[{c.Name}, match and duel](logs/{Path.GetFileName(c.Log)})").Concat(
            run.Copies.Where(c => File.Exists(c.GameLog)).Select(c => $"[{c.Name}, everything the game wrote](logs/{Path.GetFileName(c.GameLog)})")));
        foreach (var c in run.Copies)
        {
            if (!File.Exists(c.GameLog)) b.AppendLine().AppendLine($"**The {c.Name} wrote no game log, so its errors are not known.**");
            var errors = Sight.GameErrors(c).ToList();
            List(b, $"Errors in the {c.Name}'s game log: {errors.Count} (they do not decide the verdict; judge them)", errors.Distinct().Take(20).Select(e => "`" + e.Trim().Replace('`', '\'') + "`"));
        }
        List(b, "Shortcuts taken to get there", run.Switches.Concat(run.Steps.Where(s => s.Kind == StepKind.Shortcut && s.Ok).Select(s => $"{s.Copy}: {s.Command}")));
        List(b, "Steps that did not go through", run.Steps.Where(s => !s.Ok && !s.Counts).Select(s => $"{s.Copy}: {s.Command} ({s.Detail.ReplaceLineEndings(" ")})"));
        b.AppendLine().AppendLine("## Every step").AppendLine().AppendLine("```");
        foreach (var s in run.Steps) b.AppendLine($"{s.At:HH:mm:ss} {(s.Ok ? "    " : "FAIL")} {s.Copy} {s.Command}");
        return b.AppendLine("```").ToString();
    }

    private static void List(StringBuilder b, string title, IEnumerable<string> lines)
    {
        var all = lines.ToList();
        if (all.Count == 0) return;
        b.AppendLine().AppendLine("## " + title).AppendLine();
        foreach (var l in all) b.AppendLine("- " + l);
    }

    private static string Cell(string s) => s.ReplaceLineEndings(" ").Replace("|", "\\|");
}
