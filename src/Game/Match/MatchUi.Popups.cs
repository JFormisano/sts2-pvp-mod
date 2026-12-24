using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.Game;

internal static partial class MatchUi
{
    /// <summary>Puts a popup up in place of whatever popup or lobby was there.</summary>
    private static Popup Open(string title, string body, Popup.Choice? red = null, Popup.Choice? green = null)
    {
        CloseModal();
        return _popup = new Popup(Layer(), title, body, red, green);
    }

    /// <summary>Hosting or joining failed before there was a link.</summary>
    public static void ShowConnectFailed(string error)
    {
        var a = _attempt;
        if (a == null) return;
        var (title, text) = a.Host ? ("Could not host", error)
            : a.Friend != null ? ($"Couldn't join {a.Friend}", $"Ask them to invite you again.\n{error}")
            : ("Can't reach the host", $"No answer from {a.Address}.\nCheck the address, and that the host is still waiting.\n{error}");
        ShowError(title, text, "Try again", a.Again);
    }

    /// <summary>The link was up, but the match never started.</summary>
    public static void ShowNotStarted(string? detail, string? opponent)
    {
        var a = _attempt;
        bool host = a?.Host == true;
        var name = opponent ?? a?.Friend ?? "Your opponent";
        if (VersionMismatch.TryParse(detail) is { } m)
        {
            Open(
                m.Mod ? "Your mod builds don't match" : "Your game versions don't match",
                m.Mod ? "You both need to install the same zip." : "You both need the same version of Slay the Spire 2.",
                red: new("Back", CloseModal));
            string Named(string version) => m.Mod ? "Build " + version : version;
            _popup!.Compare("You", Named(host ? m.Host : m.Guest), name, Named(host ? m.Guest : m.Host));
        }
        else if (detail?.StartsWith("opponent left") == true)
            ShowError($"{name} left the lobby",
                host ? "The match did not start.\nHost again to wait for a new opponent." : "The match did not start.",
                host ? "Host again" : null, a?.Again);
        else ShowError("The match did not start", detail ?? "The connection was lost.", a != null ? "Try again" : null, a?.Again);
    }

    private static void ShowError(string title, string text, string? againText, Action? again)
    {
        Open(title, text, red: new("Back", CloseModal),
            green: againText != null && again != null ? new(againText, () => { CloseModal(); again(); }) : null);
    }

    public static void ShowWaiting(MatchFlow f)
    {
        if (f.Match.Mode == MatchMode.CustomDuel) ShowInRun(f, "Custom Duel", "Your duel starts as soon as your opponent is in.", progress: false);
        else ShowInRun(f, "Act boss beaten", "Your duel starts as soon as your opponent beats theirs.");
    }

    public static void ShowSpectating(MatchFlow f) => ShowInRun(f, "You died", "Your opponent is still climbing. They win if they get further than you did.");

    private static void ShowInRun(MatchFlow f, string title, string text, bool progress = true)
    {
        bool armed = false;
        string Body() => text + (armed ? "\n\nPress Forfeit again to give up the match." : progress ? "\n\n" + Opponent(f.Match) : "");
        // No key presses it: two taps of Esc must not lose the match.
        Open(title, Body(), red: new("Forfeit", () => { if (armed) f.Match.Forfeit(); else armed = true; }, Hotkey: false));
        _popup!.LetControllerFocus(_popup.Red!);
        _liveText = Body;
    }

    public static void ShowDuelResult(MatchFlow f, DuelReport r, Action onContinue)
    {
        var (title, text) = r.Verdict switch
        {
            MatchVerdict.Win => ("You won the duel", "You get an elite reward: gold, a relic and a card."),
            MatchVerdict.Loss => ("You lost the duel", "Your run goes on."),
            _ => ("The duel is a draw", "Nobody gets a reward. Your run goes on."),
        };
        Open(title, text + "\nYour HP is back to what it was before the duel.", green: new("Continue", onContinue));
    }

    public static void ShowMatchResult(MatchFlow f, MatchResult r, Action toMenu, Action rematch)
    {
        var title = r.Verdict switch
        {
            MatchVerdict.Win => "Victory!", MatchVerdict.Loss => "Defeat", MatchVerdict.Draw => "Draw", _ => "No result",
        };
        bool won = r.Verdict == MatchVerdict.Win, draw = r.Verdict == MatchVerdict.Draw;
        var why = r.Reason switch
        {
            MatchEndReason.FinalDuel when f.Match.Mode == MatchMode.CustomDuel => draw ? "Neither of you won the duel." : won ? "You won the duel." : "Your opponent won the duel.",
            MatchEndReason.FinalDuel => won ? "You won the final duel." : "Your opponent won the final duel.",
            MatchEndReason.Tiebreaker => draw ? "Even the tiebreaker was a tie." : won ? "You won the tiebreaker." : "Your opponent won the tiebreaker.",
            MatchEndReason.RunDeath => draw ? "You both died on the same floor." : won ? "You got further than your opponent." : "Your opponent got further than you.",
            MatchEndReason.Forfeit => won ? "Your opponent quit." : "You quit the match.",
            MatchEndReason.ConnectionLost => "The connection was lost, so nobody wins.",
            MatchEndReason.Error => "The mod hit an error, so nobody wins.",
            MatchEndReason.BadLoadout => "A loadout broke the duel rules, so nobody wins.",
            MatchEndReason.Desync => "The two games no longer agreed, so nobody wins.",
            _ => "The match did not start.",
        };
        HideSigns();
        var menu = new Popup.Choice("Main menu", () => { CloseModal(); toMenu(); });
        if (!f.Match.CanRematch) { Open(title, why, red: menu); return; }
        Open(title, why + "\n\nA rematch takes you both back to the lobby.",
            red: menu, green: new("Rematch", () => { CloseModal(); rematch(); }));
        _watch = () =>
        {
            if (f.Match.CanRematch) return;
            Open(title, $"{why}\n\n{f.FriendName ?? "Your opponent"} left.", red: menu);
        };
    }
}
