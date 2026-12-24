using Sts2Pvp.Compare;

const string Usage = """
    Run from anywhere inside the repository: dotnet run -c Release --project tools/Compare -- <command>
      against <commit> [duels]   the duel engine and card translation of <commit> against the files here (100000 duels)
      tests [record]             every test project, and the names of the tests against the starting list
      logs <old> <new>           every resolved turn in the game logs of two folders
      speed                      time and memory of the duel engine
      show engine <seed>         everything one random duel did
      show cards <key>           everything one table entry turns into (key like Card:BASH)
      record <file> [duels]      used by "against"
    """;

string repo = Shell.Must("git", Directory.GetCurrentDirectory(), "rev-parse", "--show-toplevel").Trim();
int Duels(int at) => args.Length > at ? int.Parse(args[at]) : 100_000;

switch (args.FirstOrDefault())
{
    case "against" when args.Length >= 2:
        return Against.Run(repo, args[1], Duels(2)) ? 0 : 1;
    case "tests":
        return TestList.Run(repo, record: args.Length > 1 && args[1] == "record") ? 0 : 1;
    case "logs" when args.Length == 3:
        var (old, now) = (Differences.Turns(args[1]), Differences.Turns(args[2]));
        if (old.Count == 0 || now.Count == 0) { Console.WriteLine($"FAIL logs: {old.Count} resolved turns in the old folder, {now.Count} in the new"); return 1; }
        var accepted = Differences.Accepted(Path.Combine(repo, "tools", "Compare", "accepted"));
        var (a, b) = (Differences.Read(old), Differences.Read(now));
        return Differences.Report("logs", a.Keys.Union(b.Keys).Count(), Differences.Between(a, b), accepted, null) ? 0 : 1;
    case "speed":
        Console.WriteLine("speed: " + EngineRecord.Speed());
        return 0;
    case "show" when args.Length == 3 && args[1] == "engine":
        Console.WriteLine(EngineRecord.Trace(int.Parse(args[2])));
        return 0;
    case "show" when args.Length == 3 && args[1] == "cards":
        Console.WriteLine(CardRecord.All()[args[2]]);
        return 0;
    case "record" when args.Length >= 2:
        File.WriteAllLines(args[1], EngineRecord.Lines(Duels(2)).Concat(CardRecord.Lines()));
        Console.WriteLine("speed: " + EngineRecord.Speed());
        return 0;
    default:
        Console.WriteLine(Usage);
        return 2;
}
