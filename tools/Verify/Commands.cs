using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Sts2Pvp.GameAdapter.Verify;

namespace Sts2Pvp.Verify;

/// <summary>Everything that can be done or checked while a run is open. The same words work on the command line and in a steps file.</summary>
internal sealed class Commands(Run run, Action<string> say) : IDisposable
{
    public static readonly IReadOnlyDictionary<string, string> Pads = new Dictionary<string, string>
    {
        ["up"] = "controller_d_pad_up", ["down"] = "controller_d_pad_down", ["left"] = "controller_d_pad_left", ["right"] = "controller_d_pad_right",
        ["a"] = "controller_face_button_south", ["b"] = "controller_face_button_east", ["x"] = "controller_face_button_west", ["y"] = "controller_face_button_north",
        ["lb"] = "controller_left_bumper", ["rb"] = "controller_right_bumper", ["lt"] = "controller_left_trigger", ["rt"] = "controller_right_trigger",
        ["start"] = "controller_start_button", ["select"] = "controller_select_button",
    };

    private const int CheckSeconds = 5, WaitSeconds = 60;
    private int _depth;

    /// <summary>Runs one command and writes down how it went. False if it failed.</summary>
    /// <param name="inFile">A steps file knows what it wants, so any step in it that fails fails the run.</param>
    public bool Do(IReadOnlyList<string> words, bool inFile = false)
    {
        var copy = "host";
        var w = words.ToList();
        if (w.Count > 0 && w[0] is "host" or "guest") { copy = w[0]; w.RemoveAt(0); }
        if (w.Count == 0) throw new VerifyException("No command. Try help.");
        if (w[0] is "run" or "go") return RunFile(w);
        run.Touch();

        var kind = w[0] switch
        {
            "check" => StepKind.Check, "skip" or "give" => StepKind.Shortcut, "shot" => StepKind.Picture, "cut" => StepKind.Film, _ => StepKind.Action,
        };
        bool ok;
        string detail;
        try { (ok, detail) = One(run.Copy(copy), w); }
        catch (Exception e) when (e is VerifyException or DoorClosedException or LocatorException or FormatException) { (ok, detail) = (false, e.Message); }
        bool looking = w[0] is "look" or "state";
        say(looking ? detail : $"{(ok ? "ok  " : "FAIL")} {copy} {Quote(w)}{(detail.Length > 0 ? "  (" + detail + ")" : "")}");
        if (!looking || !ok)
        {
            run.Steps.Add(new(DateTime.Now, copy, Quote(w), kind, ok, Counts: inFile || w[0] is "check" or "wait", detail));
            run.Save();
        }
        return ok;
    }

    private (bool, string) One(GameCopy copy, List<string> w)
    {
        JsonElement Ask(params string[] args) => Door.Ask(copy.Port, run.Token, w[0], args);
        string Arg(int i) => i < w.Count ? w[i] : throw new VerifyException($"'{w[0]}' needs more after it. Try help.");
        (bool, string) Done(JsonElement e) => (true, e.ValueKind == JsonValueKind.String ? e.GetString()! : "");
        if (!run.PcIsFree && w[0] is not ("look" or "state") && Pc.IdleSeconds() < 3)
            return (false, "someone is using the PC; stop, or start with --pc-is-free if they know");
        switch (w[0])
        {
            case "look":
                var filter = w.Count > 1 ? w[1] : "";
                return (true, string.Join("\n", new Sight(run, copy).Screen().Select(Locator.Describe).Where(l => l.Contains(filter, StringComparison.OrdinalIgnoreCase))));
            case "state":
                return (true, string.Join("\n", new Sight(run, copy).State().Select(f => $"{f.Key}={f.Value}")));
            case "hover" or "click" or "rightclick" or "type" or "key": return Done(Ask(Arg(1)));
            case "drag": return Done(Ask(Arg(1), Arg(2)));
            case "scroll":
                if (!int.TryParse(Arg(2), out _)) throw new VerifyException("Write it like: scroll \"Host\" 3 (down) or -3 (up).");
                return Done(Ask(Arg(1), Arg(2)));
            case "pad":
                return Done(Ask(Pads.GetValueOrDefault(Arg(1)) ?? throw new VerifyException("Controller buttons: " + string.Join(" ", Pads.Keys))));
            case "skip" or "give": return Done(Ask(w.Skip(1).ToArray()));
            case "shot":
                var picture = Path.Combine(run.Sub("pictures"), $"{run.Steps.Count(s => s.Kind == StepKind.Picture) + 1:00}-{copy.Name}-{FileName(Arg(1))}.png");
                Ask(picture);
                return (true, "pictures/" + Path.GetFileName(picture));
            case "film":
                var folder = Path.Combine(run.Sub("films"), $"{copy.Name}-{FileName(Arg(1))}");
                if (Directory.Exists(folder)) throw new VerifyException($"There already is a film called {Arg(1)}.");
                Ask(folder);
                copy.Filming = folder;
                return (true, "filming; end it with cut (2 minutes at most)");
            case "cut":
                if (copy.Filming is not { } film) throw new VerifyException("Nothing is being filmed.");
                copy.Filming = null;
                int frames = Ask().GetInt32();
                return frames == 0 ? (false, "the film is empty") : (true, Film.Make(film));
            case "check": return Until(copy, w.Skip(1).ToList(), CheckSeconds);
            case "wait": return Until(copy, w.Skip(1).ToList(), WaitSeconds);
            case "pause":
                if (!double.TryParse(Arg(1), System.Globalization.CultureInfo.InvariantCulture, out var seconds) || seconds is < 0 or > 600) throw new VerifyException("Write it like: pause 2");
                Thread.Sleep(TimeSpan.FromSeconds(seconds));
                return (true, "");
            case "close":
                if (Pc.Process(copy) is not { } window || !window.CloseMainWindow()) throw new VerifyException("This copy has no window to close.");
                copy.MeantToQuit = true;
                return (true, "closed its window, as a player quitting would");
            case "kill":
                if (Pc.Process(copy) is not { } game) throw new VerifyException("This copy is not running.");
                game.Kill();
                copy.MeantToQuit = true;
                return (true, "stopped it dead, like a crash");
            default: throw new VerifyException($"No command '{w[0]}'. Try help.");
        }
    }

    /// <summary>Looks again and again until it is so. "--within 90" changes how long.</summary>
    private (bool, string) Until(GameCopy copy, List<string> condition, double seconds)
    {
        int at = condition.IndexOf("--within");
        if (at >= 0)
        {
            if (at + 1 >= condition.Count || !double.TryParse(condition[at + 1], System.Globalization.CultureInfo.InvariantCulture, out seconds)) throw new VerifyException("Write it like: --within 90");
            condition.RemoveRange(at, 2);
        }
        // What must not be there is true at once, so it is looked at for a moment, not until it first holds.
        bool absent = condition.FirstOrDefault() is "no-text" or "no-log";
        var clock = Stopwatch.StartNew();
        while (true)
        {
            var (ok, found) = Look(copy, condition);
            if (ok && condition[0] == "closed") copy.MeantToQuit = true;
            if (ok && (!absent || clock.Elapsed.TotalSeconds > 1)) return (true, found);
            if (!ok && clock.Elapsed.TotalSeconds > seconds) return (false, $"after {seconds:0.#} s: {found}");
            run.Touch();
            Thread.Sleep(200);
        }
    }

    private (bool, string) Look(GameCopy copy, List<string> condition)
    {
        try { return Conditions.Look(new Sight(run, copy), condition); }
        catch (LocatorException e) { return (false, e.Message); }
        catch (DoorClosedException e) when (Pc.Process(copy) != null) { return (false, e.Message); } // busy loading
    }

    /// <summary>go takes a file from tools/Verify/routes; run takes any. Stops at the first step that fails.</summary>
    private bool RunFile(List<string> w)
    {
        if (w.Count < 2) throw new VerifyException($"{w[0]} needs a name.");
        var file = w[0] == "go" ? Path.Combine(Repo.Root(), "tools", "Verify", "routes", w[1] + ".steps") : w[1];
        if (!File.Exists(file)) throw new VerifyException($"No steps at {file}."
            + (w[0] == "go" ? " Routes: " + string.Join(", ", Directory.GetFiles(Path.GetDirectoryName(file)!, "*.steps").Select(Path.GetFileNameWithoutExtension).Order()) : ""));
        if (_depth > 5) throw new VerifyException("These steps files call each other in a circle.");
        _depth++;
        try
        {
            int number = 0;
            foreach (var line in File.ReadAllLines(file))
            {
                number++;
                var words = Words.Split(line);
                if (words.Count > 0 && !Do(words, inFile: true)) { say($"stopped at {Path.GetFileName(file)}, line {number}"); return false; }
            }
        }
        finally { _depth--; }
        return true;
    }

    private static string FileName(string s) => string.Concat(s.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '-'));
    private static string Quote(IEnumerable<string> words) => string.Join(' ', words.Select(x => x.Contains(' ') || x.Length == 0 ? $"\"{x}\"" : x));

    public void Dispose() => run.Save();
}

internal static class Words
{
    /// <summary>Splits a line of a steps file: spaces part words, double quotes keep them together, # after a space starts a comment.</summary>
    public static List<string> Split(string line)
    {
        var words = new List<string>();
        var word = new System.Text.StringBuilder();
        bool quoted = false, any = false;
        foreach (var c in line)
        {
            if (c == '"') { quoted = !quoted; any = true; }
            else if (!quoted && c == '#' && !any && word.Length == 0) break;
            else if (!quoted && char.IsWhiteSpace(c)) { if (any || word.Length > 0) words.Add(word.ToString()); word.Clear(); any = false; }
            else word.Append(c);
        }
        if (quoted) throw new VerifyException("A quote is not closed: " + line);
        if (any || word.Length > 0) words.Add(word.ToString());
        return words;
    }
}

/// <summary>What the conditions look at, from the running game and its log file.</summary>
internal sealed class Sight(Run run, GameCopy copy) : ISight
{
    public IReadOnlyList<ScreenItem> Screen() => Door.Ask(copy.Port, run.Token, "look").Deserialize<List<ScreenItem>>()!;
    public IReadOnlyDictionary<string, JsonElement> State() => Door.Ask(copy.Port, run.Token, "state").Deserialize<Dictionary<string, JsonElement>>()!;
    public IReadOnlyList<string> Log() => Lines(copy.Log).Concat(GameErrors(copy)).ToList();
    public IReadOnlyList<IReadOnlyList<string>> AllLogs() => run.Copies.Select(c => Lines(c.Log)).ToList();
    public bool Running() => Pc.Process(copy) != null;

    /// <summary>Lines in the game's own log that report an error, from the engine, the game or the mod.</summary>
    public static IEnumerable<string> GameErrors(GameCopy c) => Lines(c.GameLog).Where(IsError);
    public static bool IsError(string line) => Regex.IsMatch(line, @"\[ERROR\]|^\s*(SCRIPT |USER |SHADER )?ERROR:|^(Unhandled exception|(System|MegaCrit|Godot|HarmonyLib)\.[\w.]*Exception)");

    private static IReadOnlyList<string> Lines(string log)
    {
        if (!File.Exists(log)) return Array.Empty<string>();
        using var file = new StreamReader(new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return file.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.TrimEnd('\r')).ToList();
    }
}
