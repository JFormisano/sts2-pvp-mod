using Sts2Pvp.Verify;

const string Help = """
    Drives the real game the way a player does, and keeps the proof. docs/features.md says what to test and how to get there.

    A run
      build --to DIR                    build the mod into DIR, without installing it
      start --out DIR (--mod DIR | --installed) [--copies 2] [--pc-is-free] [--env NAME=VALUE] [--guest-env NAME=VALUE] [--game DIR]
            [--idle MINUTES]            close it all after this long without a command (30)
      stop                              close the game, put the player's mod back, compare the saves, write DIR/report.md.
                                        The latest 10 runs are kept, older ones deleted
      status                            the open run, and whether its copies answer

    While a run is open (put "guest" in front for the second copy)
      look [FILTER]                     what is on the screen          state               facts to check
      click X   rightclick X   hover X   drag X Y   scroll X 3   type TEXT   key Enter   pad up
      check CONDITION [--within 5]      goes into the report           wait CONDITION [--within 60]
      shot NAME                         a picture                      film NAME ... cut   a video
      skip boss|enemies|hp N            shortcuts, only to reach       give relic|potion|card ID, give energy N
      close                             quit as a player would         kill                a crash
      go ROUTE                          steps in tools/Verify/routes   run FILE            your own steps, one to a line
      pause SECONDS

    X is a text on the screen, .Class, /NodePath or @960,400. "Twin#2" is the second match.

    Conditions
    """;

try
{
    var say = (string s) => Console.WriteLine(s);
    switch (args.FirstOrDefault())
    {
        case null or "help" or "--help" or "-h":
            say(Help + "\n" + Conditions.Help);
            return 0;
        case "build":
            StartStop.Build(new Flags(args[1..], "--to").One("--to") ?? throw new VerifyException("Say where with --to."), say);
            return 0;
        case "start":
            StartStop.Start(Options(args[1..]), say);
            return 0;
        case "guard": // started by start, not by hand
            StartStop.Guard();
            return 0;
        case "stop":
            return StartStop.Stop(Open(), say) ? 0 : 1;
        case "status":
            var run = Open();
            say($"open since {run.Started:HH:mm} in {run.Folder}, build {run.Build}, {run.Steps.Count} steps so far");
            bool all = true;
            foreach (var c in run.Copies)
            {
                string how;
                try { Door.Ask(c.Port, run.Token, TimeSpan.FromSeconds(10), "hello"); how = "answers"; }
                catch (DoorClosedException e) { how = Pc.Process(c) == null ? "has quit" : e.Message; all = false; }
                say($"{c.Name}: {how}");
            }
            return all ? 0 : 1;
        default:
            using (var commands = new Commands(Open(), say)) return commands.Do(args) ? 0 : 1;
    }
}
catch (VerifyException e) { Console.Error.WriteLine(e.Message); return 2; }

static Run Open() => Run.Open() ?? throw new VerifyException("No run is open. Open one with: verify start");

static StartOptions Options(string[] args)
{
    var f = new Flags(args, "--out", "--mod", "--copies", "--env", "--guest-env", "--game", "--exe", "--exe-arg", "--idle", "--installed!", "--pc-is-free!");
    if (f.Has("--installed") == (f.One("--mod") != null)) throw new VerifyException("Say which build: --mod DIR, or --installed for the one in the game.");
    var o = new StartOptions
    {
        Out = f.One("--out"), Mod = f.One("--mod"), PcIsFree = f.Has("--pc-is-free"),
        Copies = f.One("--copies") switch { null or "1" => 1, "2" => 2, _ => throw new VerifyException("--copies is 1 or 2.") },
        HostEnv = Pairs(f.All("--env")), GuestEnv = Pairs(f.All("--guest-env")), ExeArgs = f.All("--exe-arg").ToArray(),
    };
    if (f.One("--idle") is { } idle)
        o = o with { IdleMinutes = double.TryParse(idle, System.Globalization.CultureInfo.InvariantCulture, out var m) && m > 0 ? m : throw new VerifyException("Write it like: --idle 30") };
    if (f.One("--game") is { } game) o = o with { GameFolder = game };
    if (f.One("--exe") is { } exe) o = o with { Exe = exe };
    return o;
}

static Dictionary<string, string> Pairs(IEnumerable<string> all) => all.Select(p => p.Split('=', 2)).ToDictionary(
    p => p[0].StartsWith("STS2PVP_") ? p[0] : throw new VerifyException($"Only the mod's own switches can be set, and {p[0]} is not one."),
    p => p.Length == 2 ? p[1] : throw new VerifyException($"Write it like {p[0]}=value."));

/// <summary>--name value pairs. A name listed with "!" takes no value. Anything else is an error, not ignored.</summary>
internal sealed class Flags
{
    private readonly List<(string Name, string Value)> _given = new();

    public Flags(string[] args, params string[] known)
    {
        for (int i = 0; i < args.Length; i++)
        {
            if (known.Contains(args[i] + "!")) _given.Add((args[i], ""));
            else if (known.Contains(args[i]) && i + 1 < args.Length) _given.Add((args[i], args[++i]));
            else throw new VerifyException($"'{args[i]}' is not understood here. Try help.");
        }
    }

    public bool Has(string name) => _given.Any(g => g.Name == name);
    public string? One(string name) => _given.LastOrDefault(g => g.Name == name).Value;
    public IEnumerable<string> All(string name) => _given.Where(g => g.Name == name).Select(g => g.Value);
}
