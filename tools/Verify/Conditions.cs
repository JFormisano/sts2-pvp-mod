using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Sts2Pvp.GameAdapter.Verify;

namespace Sts2Pvp.Verify;

/// <summary>What one copy of the game looks like right now, read only as far as a condition needs.</summary>
internal interface ISight
{
    IReadOnlyList<ScreenItem> Screen();
    IReadOnlyDictionary<string, JsonElement> State();
    /// <summary>The match log, then the errors in the game's own log.</summary>
    IReadOnlyList<string> Log();
    /// <summary>Both copies' match logs, host first.</summary>
    IReadOnlyList<IReadOnlyList<string>> AllLogs();
    bool Running();
}

/// <summary>The things check and wait can look for. The answer says what was found, so a report shows more than pass or fail.</summary>
internal static class Conditions
{
    public const string Help = """
          text "Victory!"         this text is on the screen           no-text "Rematch"    and this is not
          on "Ready"              a button that can be pressed         off "Ready"          one that is switched off
          focus "Host"            the controller is on it
          state duel.turn=2       a fact from state; also != > < and ~ (a pattern)
          log "phase Over"        a line in the match log (a pattern)  log "RESOLVED" =3    exactly 3 lines
          no-log "ERROR"          no such line; the game's own errors count too
          same-turns              both copies resolved every duel turn to the same state
          closed                  the game has quit
        """;

    public static (bool Ok, string Found) Look(ISight game, IReadOnlyList<string> c)
    {
        string Arg(int i) => i < c.Count ? c[i] : throw new VerifyException($"'{c[0]}' needs more after it.");
        switch (c.Count > 0 ? c[0] : "")
        {
            case "text": return Text(game, Arg(1), wanted: true);
            case "no-text": return Text(game, Arg(1), wanted: false);
            case "on": return Switched(game, Arg(1), on: true);
            case "off": return Switched(game, Arg(1), on: false);
            case "focus":
                var focused = game.Screen().Where(i => i.Focused).ToList();
                return (Locator.Parse(Arg(1)).Matches(focused).Count > 0, focused.Count == 0 ? "nothing has focus" : "focus is on " + Locator.Describe(focused[0]));
            case "state": return Fact(game.State(), Arg(1));
            case "log": return Lines(game.Log(), Arg(1), c.Count > 2 ? Count(c[2]) : null);
            case "no-log": return Lines(game.Log(), Arg(1), 0);
            case "same-turns": return SameTurns(game.AllLogs());
            case "closed": return game.Running() ? (false, "the game is still running") : (true, "the game has quit");
            default: throw new VerifyException($"Can't check '{string.Join(' ', c)}'. What can be checked:\n{Help}");
        }
    }

    private static (bool, string) Text(ISight game, string name, bool wanted)
    {
        var found = Locator.Parse(name).Matches(game.Screen());
        return (found.Count > 0 == wanted, found.Count == 0 ? "not on the screen" : "on the screen: " + Locator.Describe(found[0]));
    }

    private static (bool, string) Switched(ISight game, string name, bool on)
    {
        var locator = Locator.Parse(name);
        var buttons = game.Screen().Where(i => i.Clickable).ToList();
        if (locator.Matches(buttons).Count == 0) return (false, "no such button on the screen");
        var button = locator.Pick(buttons);
        return (button.Enabled == on, Locator.Describe(button));
    }

    private static (bool, string) Fact(IReadOnlyDictionary<string, JsonElement> state, string test)
    {
        var m = Regex.Match(test, @"^([\w.]+)(!=|=|>|<|~)(.*)$", RegexOptions.Singleline);
        if (!m.Success) throw new VerifyException($"'{test}' is not a test of a fact. Write it like duel.turn=2.");
        var (name, how, want) = (m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value);
        if (!state.TryGetValue(name, out var value)) return (false, $"{name} is not known right now");
        var have = value.ToString();
        bool ok = how switch
        {
            "=" => have.Equals(want, StringComparison.OrdinalIgnoreCase),
            "!=" => !have.Equals(want, StringComparison.OrdinalIgnoreCase),
            "~" => Regex.IsMatch(have, want),
            _ => Number(have) is var a && Number(want) is var b && (how == ">" ? a > b : a < b),
        };
        return (ok, $"{name} is {have}");
    }

    private static double Number(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n
        : throw new VerifyException($"'{s}' is not a number.");

    private static int Count(string s) => s.StartsWith('=') && int.TryParse(s[1..], out var n) ? n
        : throw new VerifyException($"'{s}' is not a count. Write it like =3.");

    private static (bool, string) Lines(IReadOnlyList<string> log, string pattern, int? count)
    {
        var found = log.Where(l => Regex.IsMatch(l, pattern)).ToList();
        return (count is { } n ? found.Count == n : found.Count > 0, $"{found.Count} line(s)" + (found.Count > 0 ? ", last: " + found[^1] : ""));
    }

    private static (bool, string) SameTurns(IReadOnlyList<IReadOnlyList<string>> logs)
    {
        if (logs.Count < 2) throw new VerifyException("same-turns needs two copies.");
        var turns = logs.Select(l => l.Select(x => Regex.Match(x, @"RESOLVED.*hash=(\S+)")).Where(m => m.Success).Select(m => m.Groups[1].Value).ToList()).ToList();
        bool same = turns[0].Count > 0 && turns[0].SequenceEqual(turns[1]);
        return (same, $"duel turns: host {turns[0].Count}, guest {turns[1].Count}; {(same ? "all the same" : "not the same")}");
    }
}
