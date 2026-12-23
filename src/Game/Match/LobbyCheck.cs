using Godot;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.Game;

/// <summary>
/// TEST-ONLY. Off unless STS2PVP_LOBBYCHECK=1 on top of <see cref="MatchAutoplay"/>. Works the custom duel's rules panel
/// with no clicks (tests/autoplay/run-duel-rules.ps1): the host presses its real buttons before and after the guest joins and
/// again once the guest is ready, both write down what their lobby shows, and each takes a picture at every step. In a
/// rematch nothing is pressed, so the pictures and lines show what was kept.
/// </summary>
internal static class LobbyCheck
{
    public static bool Enabled { get; } = MatchAutoplay.Enabled && System.Environment.GetEnvironmentVariable("STS2PVP_LOBBYCHECK") == "1";

    private static MatchFlow? _flow;
    private static int _matches, _step;
    private static double _for;
    private static bool _release;

    /// <summary>Holds back the copy's own Ready until this step of the check is over.</summary>
    public static bool HoldReady => !_release;

    /// <summary>STS2PVP_LOBBYHEALTH: the starting health the host types.</summary>
    private static readonly string Health = System.Environment.GetEnvironmentVariable("STS2PVP_LOBBYHEALTH") is { Length: > 0 } h ? h : "150";

    /// <summary>Host, before anyone has joined.</summary>
    public static async Task Alone()
    {
        if (MatchUi.Lobby?.Rules is not { Root.Visible: true }) { Report("alone"); return; }
        Press(RuleId.MaxDeck, 1);
        Press(RuleId.MaxDeck, -1);
        Press(RuleId.MaxRelics, 1);
        // Held until each is at the end of its range and stops by itself.
        await Hold(RuleId.MaxRelics);
        await Hold(RuleId.MaxUpgrades);
        Report("alone");
        MatchAutoplay.Shot("rules-alone");
    }

    public static void Frame(MatchFlow flow, double dt, bool host)
    {
        if (!ReferenceEquals(flow, _flow)) { _flow = flow; _matches++; Next(0); _release = false; }
        var m = flow.Match;
        if (m.Phase != MatchPhase.Lobby || !m.CanReady) return;
        _for += dt;
        if (m.Mode != MatchMode.CustomDuel) // a full match has nothing to press: show that there is no panel
        {
            if (_step == 0 && _for > 3) { Report("full match"); MatchAutoplay.Shot("rules-none"); Next(1); _release = true; }
        }
        else if (host) Host(m);
        else Guest(m);
    }

    private static void Host(IMatchSession m)
    {
        if (_matches > 1)
        {
            if (_step == 0 && _for > 3) { Report("rematch"); MatchAutoplay.Shot("rules-rematch"); Next(1); _release = true; }
            return;
        }
        switch (_step)
        {
            case 0 when _for > 2:
                Report("joined");
                ReportFocus();
                MatchAutoplay.Shot("rules-joined");
                Next(1);
                break;
            case 1 when m.OpponentReady && _for > 1:
                Press(RuleId.MaxPotions, 1);
                TypeHealth();
                MatchFlow.Log($"lobbycheck: changed with the guest ready; guest still ready: {m.OpponentReady}");
                Next(2);
                break;
            case 2 when _for > 2:
                Report("changed");
                MatchAutoplay.Shot("rules-changed");
                Next(3);
                break;
            case 3 when m.OpponentReady:
                MatchFlow.Log("lobbycheck: guest ready again");
                Next(4);
                _release = true;
                break;
        }
    }

    private static void Guest(IMatchSession m)
    {
        switch (_step)
        {
            case 0 when _for > 3:
                Report(_matches > 1 ? "rematch" : "joined");
                MatchAutoplay.Shot(_matches > 1 ? "rules-rematch" : "rules-joined");
                Next(1);
                _release = true;
                break;
            case 1 when m.ReadyWithdrawn:
                _release = false;
                Next(2);
                break;
            case 2 when _for > 3:
                MatchFlow.Log($"lobbycheck: ready taken back: {!m.LocalReady}");
                Report("changed");
                MatchAutoplay.Shot("rules-changed");
                Next(3);
                break;
            case 3 when _for > 2:
                Next(4);
                _release = true;
                break;
        }
    }

    private static void Next(int step) { _step = step; _for = 0; }

    private static void Press(RuleId id, int direction)
    {
        var button = MatchUi.Lobby?.Rules?.Button(id, direction);
        if (button == null || button.Disabled) { MatchFlow.Log($"lobbycheck: FAIL cannot press {id} {direction}"); return; }
        button.EmitSignal(BaseButton.SignalName.Pressed);
    }

    private static async Task Hold(RuleId id)
    {
        var button = MatchUi.Lobby?.Rules?.Button(id, 1);
        button?.EmitSignal(BaseButton.SignalName.ButtonDown);
        await Task.Delay(4000);
        button?.EmitSignal(BaseButton.SignalName.ButtonUp);
    }

    private static void TypeHealth()
    {
        var field = MatchUi.Lobby?.Rules?.Health;
        if (field == null) { MatchFlow.Log("lobbycheck: FAIL no health field"); return; }
        field.Text = Health; // setting the text from code raises nothing
        field.EmitSignal(LineEdit.SignalName.TextChanged, Health);
    }

    private static void Report(string when)
    {
        var lobby = MatchUi.Lobby;
        var panel = lobby?.Rules;
        bool shown = panel is { Root.Visible: true };
        MatchFlow.Log($"lobbycheck: {when}: panel {(shown ? "shown" : "not shown")}, buttons {panel?.ButtonCount ?? 0}, values [{(shown ? panel!.Values : "")}], status '{lobby?.Status}'");
    }

    /// <summary>
    /// Which of the panel's buttons a controller's directions can get to from the portraits, going by the neighbors Godot
    /// itself would move to. A stand-in for trying it with a controller.
    /// </summary>
    private static void ReportFocus()
    {
        if (MatchUi.Lobby is not { Rules: { } panel } lobby) return;
        var seen = new HashSet<Control>();
        var next = new Queue<Control>(lobby.Root.FindChildren("*", "", true, false).OfType<NCharacterSelectButton>());
        while (next.Count > 0)
        {
            var from = next.Dequeue();
            if (!seen.Add(from)) continue;
            foreach (var side in new[] { Side.Left, Side.Top, Side.Right, Side.Bottom })
                if (from.FindValidFocusNeighbor(side) is { } to) next.Enqueue(to);
        }
        var buttons = Enum.GetValues<RuleId>().SelectMany(id => new[] { panel.Button(id, -1), panel.Button(id, 1) }).ToList();
        MatchFlow.Log($"lobbycheck: controller can reach {buttons.Count(b => b != null && seen.Contains(b))} of {buttons.Count} panel buttons");
    }
}
