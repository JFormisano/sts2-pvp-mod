using Sts2Pvp.GameAdapter.Coverage;
// Usage: dotnet run --project tools/CoverageGen -- docs/data/v0.111.1-effects.json docs/coverage-table.md
var rows = EffectsTable.Parse(File.ReadAllText(args[0]));
var sb = new System.Text.StringBuilder();
sb.AppendLine("| Id | Kind | Character | Status | Notes | Duel |\n|---|---|---|---|---|---|");
foreach (var r in rows.OrderBy(r => r.Kind).ThenBy(r => r.Character).ThenBy(r => r.Id))
    sb.AppendLine($"| {r.Id} | {r.Kind} | {r.Character} | {r.Status} | {r.Notes.Replace("|", "/")} | {r.Disposition} |");
File.WriteAllText(args[1], sb.ToString());
foreach (var g in rows.GroupBy(r => r.Kind))
    Console.WriteLine($"{g.Key}: {g.Count()} total, Full {g.Count(r => r.Status == CoverageStatus.Full)}, Partial {g.Count(r => r.Status == CoverageStatus.Partial)}, Unsupported {g.Count(r => r.Status == CoverageStatus.Unsupported)}");
var missing = rows.SelectMany(r => r.Commands ?? Array.Empty<Sts2Pvp.GameAdapter.GameCommand>()).Where(c => c.Kind == Sts2Pvp.GameAdapter.CommandKind.ApplyPower && new Sts2Pvp.GameAdapter.CommandMapper().MapPower(c.PowerId ?? "") == null)
    .GroupBy(c => c.PowerId).OrderByDescending(g => g.Count()).Take(25);
Console.WriteLine("Unmapped powers: " + string.Join(", ", missing.Select(g => $"{g.Key}x{g.Count()}")));
foreach (var g in rows.GroupBy(r => r.Kind))
    Console.WriteLine($"disposition {g.Key}: " + string.Join(", ", g.GroupBy(r => r.Disposition).OrderBy(x => x.Key).Select(x => $"{x.Key} {x.Count()}")));
File.WriteAllLines("docs/needs-rule.txt", rows.Where(r => r.Disposition == Disposition.NeedsRule).Select(r => $"{r.Kind} {r.Id}"));
