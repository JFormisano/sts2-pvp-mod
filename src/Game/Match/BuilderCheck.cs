using Godot;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.Game;

/// <summary>
/// TEST-ONLY. Off unless STS2PVP_BUILDERCHECK=1 on top of <see cref="MatchAutoplay"/>. Works the deck builder with no
/// clicks (tests/autoplay/run-builder.ps1) by pressing its real buttons, writes down what it shows and takes a picture of
/// each state. The host also lowers limits under its own loadout, and puts them back before readying.
/// </summary>
internal static class BuilderCheck
{
    public static bool Enabled { get; } = MatchAutoplay.Enabled && System.Environment.GetEnvironmentVariable("STS2PVP_BUILDERCHECK") == "1";

    private static MatchFlow? _flow;
    private static int _step;
    private static double _for;
    private static bool _release;

    /// <summary>Holds back the copy's own Ready until the check is over.</summary>
    public static bool HoldReady => !_release;

    public static void Frame(MatchFlow flow, double dt, bool host)
    {
        if (!ReferenceEquals(flow, _flow)) { _flow = flow; _step = 0; _for = 0; _release = false; }
        var m = flow.Match;
        if (m.Phase != MatchPhase.Lobby || !m.CanReady || m.Mode != MatchMode.CustomDuel || MatchUi.Lobby is not { } lobby) return;
        if ((_for += dt) < 1.5) return;
        _for = 0;
        var steps = host ? Host(lobby) : Guest(lobby);
        if (_step < steps.Length) steps[_step++]();
    }

    private static Action[] Host(LobbyScreen lobby) => new Action[]
    {
        () => Report(lobby, "lobby", "builder-lobby"),
        lobby.OpenBuilder,
        () => { Report(lobby, "starter", "builder-starter"); ReportFocus(lobby); },
        () =>
        {
            // Four presses of a card the limit holds at three, and one of a Strike that is already at the starter's count.
            for (int i = 0; i < 4; i++) Press(lobby.Builder?.CardButton("ANGER"), "ANGER");
            Press(lobby.Builder?.CardButton("STRIKE_IRONCLAD"), "STRIKE");
            Press(lobby.Builder?.UpgradeButton("BASH"), "upgrade BASH");
            Press(lobby.Builder?.UpgradeButton("STRIKE_IRONCLAD"), "upgrade STRIKE");
            Press(lobby.Builder?.RemoveButton("DEFEND_IRONCLAD"), "remove DEFEND");
        },
        () => Report(lobby, "edited", "builder-edited"),
        () => lobby.Builder?.ScrollTo(100000),
        () => Report(lobby, "scrolled", "builder-scrolled"),
        () => { if (lobby.Builder is { } b) TypeIn(b, "strike"); },
        () => Report(lobby, "search", "builder-search"),
        () =>
        {
            if (lobby.Builder is not { } b) return;
            TypeIn(b, "");
            if (b.CostFilter(0) is { } zero) zero.ButtonPressed = true;
        },
        () => Report(lobby, "cost 0", "builder-cost"),
        lobby.CloseBuilder,
        () => Report(lobby, "back", "builder-back"),
        () => { for (int i = 0; i < 9; i++) Press(lobby.Rules?.Button(RuleId.MaxDeck, -1), "MaxDeck -1"); },
        () => Report(lobby, "lowered", "builder-toomany-lobby"),
        lobby.OpenBuilder,
        () => Report(lobby, "lowered, builder", "builder-toomany"),
        lobby.CloseBuilder,
        () => { for (int i = 0; i < 9; i++) Press(lobby.Rules?.Button(RuleId.MaxDeck, 1), "MaxDeck +1"); },
        () => Report(lobby, "raised", null),
        () => { Pick("SILENT"); ReportDown(lobby); },
        lobby.OpenBuilder,
        () => Report(lobby, "other character", "builder-silent"),
        lobby.CloseBuilder,
        // Many warning boxes at once, on a third character so the deck taken into the duel is left alone.
        () => Pick("DEFECT"),
        () => { ReportDown(lobby); for (int i = 0; i < 10; i++) Press(lobby.Rules?.Button(RuleId.MaxDeck, 1), "MaxDeck +1"); },
        lobby.OpenBuilder,
        () =>
        {
            if (lobby.Builder is not { } b || GameLoadouts.Draft("DEFECT") is not { } draft) return;
            foreach (var id in b.ShownCards.Where(id => !draft.Pool.StarterDeck.Contains(id)).Take(9).ToList())
                for (int i = 0; i < 2; i++) Press(b.CardButton(id), id);
        },
        lobby.CloseBuilder,
        () => { for (int i = 0; i < 2; i++) Press(lobby.Rules?.Button(RuleId.MaxCopies, -1), "MaxCopies -1"); },
        lobby.OpenBuilder,
        () => { Report(lobby, "many warnings", "builder-warnings"); ReportFocus(lobby); ReportWarnings(lobby, "top"); },
        () => lobby.Builder?.FocusLastRow(),
        () => { ReportWarnings(lobby, "last row"); MatchAutoplay.Shot("builder-warnings-rows"); },
        lobby.CloseBuilder,
        () =>
        {
            for (int i = 0; i < 2; i++) Press(lobby.Rules?.Button(RuleId.MaxCopies, 1), "MaxCopies +1");
            for (int i = 0; i < 10; i++) Press(lobby.Rules?.Button(RuleId.MaxDeck, -1), "MaxDeck -1");
        },
        () => Pick("IRONCLAD"),
        () => Report(lobby, "back to first", null),
    }.Concat(Items(lobby)).ToArray();

    /// <summary>The Relics and Potions tabs. What is picked here goes into the duel.</summary>
    private static Action[] Items(LobbyScreen lobby) => new Action[]
    {
        lobby.OpenBuilder,
        () => Tab(lobby, 1),
        () => { Report(lobby, "relics", "builder-relics"); ReportFocus(lobby); ReportTabsDown(lobby); },
        () =>
        {
            // Anchor is picked, dropped and picked again, so it ends up last.
            foreach (var id in new[] { "ANCHOR", "VAJRA", "PEAR", "ANCHOR", "ANCHOR" }) Press(lobby.Builder?.ItemButton(id), id);
        },
        () => Report(lobby, "relics picked", "builder-relics-picked"),
        // Show a tip on a relic with a pick-up effect; the picture is taken on the next step.
        () => lobby.Builder?.ItemButton("PEAR")?.GrabFocus(),
        () => MatchAutoplay.Shot("builder-relics-tip"),
        () => { lobby.Builder?.TabButton(1).GrabFocus(); lobby.Builder?.ScrollTo(100000); },
        () => Report(lobby, "relics scrolled", "builder-relics-scrolled"),
        () => Flip(lobby, "Ironclad", own: true),
        () => Report(lobby, "relics own", "builder-relics-own"),
        () => Flip(lobby, "Every character", own: false),
        () => Tab(lobby, 2),
        () => Report(lobby, "potions", "builder-potions"),
        () => { foreach (var id in new[] { "FIRE_POTION", "FIRE_POTION", "BLOCK_POTION" }) Press(lobby.Builder?.ItemButton(id), id); },
        () => Report(lobby, "potions picked", "builder-potions-picked"),
        () => { Press(lobby.Builder?.ItemRemoveButton("FIRE_POTION"), "remove FIRE_POTION"); },
        () => { Press(lobby.Builder?.ItemButton("BLOCK_POTION"), "BLOCK_POTION"); Report(lobby, "potion swapped", null); },
        lobby.CloseBuilder,
        () => Report(lobby, "items back", "builder-items-lobby"),
        () =>
        {
            for (int i = 0; i < 3; i++) Press(lobby.Rules?.Button(RuleId.MaxRelics, -1), "MaxRelics -1");
            Press(lobby.Rules?.Button(RuleId.MaxPotions, -1), "MaxPotions -1");
        },
        () => Report(lobby, "items lowered", "builder-items-toomany-lobby"),
        lobby.OpenBuilder,
        () => Tab(lobby, 1),
        () => { Report(lobby, "relics over", "builder-relics-toomany"); ReportFocus(lobby); },
        () => Tab(lobby, 2),
        () => Report(lobby, "potions over", "builder-potions-toomany"),
        () => { Press(lobby.Builder?.BottomButton, "Remove all"); Report(lobby, "potions cleared", null); },
        lobby.CloseBuilder,
        () =>
        {
            for (int i = 0; i < 3; i++) Press(lobby.Rules?.Button(RuleId.MaxRelics, 1), "MaxRelics +1");
            Press(lobby.Rules?.Button(RuleId.MaxPotions, 1), "MaxPotions +1");
        },
        lobby.OpenBuilder,
        () => Tab(lobby, 2),
        () => { foreach (var id in new[] { "FIRE_POTION", "BLOCK_POTION" }) Press(lobby.Builder?.ItemButton(id), id); },
        lobby.CloseBuilder,
        () => { Report(lobby, "items done", null); _release = true; },
    };

    private static Action[] Guest(LobbyScreen lobby) => new Action[]
    {
        lobby.OpenBuilder,
        () =>
        {
            Press(lobby.Builder?.CardButton("BACKFLIP"), "BACKFLIP");
            Press(lobby.Builder?.CardButton("BACKFLIP"), "BACKFLIP");
            Press(lobby.Builder?.UpgradeButton("NEUTRALIZE"), "upgrade NEUTRALIZE");
        },
        () => Report(lobby, "guest edited", "builder-guest"),
        lobby.CloseBuilder,
        () => { Report(lobby, "guest back", "builder-guest-lobby"); _release = true; },
    };

    internal static void Tab(LobbyScreen lobby, int index) => Press(lobby.Builder?.TabButton(index), $"tab {index}");

    /// <summary>Presses the "From" filter: the last is your character's own, the one before it every character.</summary>
    private static void Flip(LobbyScreen lobby, string what, bool own)
    {
        if (lobby.Builder is not { } b) return;
        int last = 0;
        while (b.Filter(last + 1) != null) last++;
        if (b.Filter(own ? last : last - 1) is { } button) button.ButtonPressed = true;
        else MatchFlow.Log($"buildercheck: FAIL no filter for {what}");
    }

    private static void TypeIn(DeckBuilder builder, string text)
    {
        if (builder.Search is not { } search) return;
        search.Text = text;
        search.EmitSignal(LineEdit.SignalName.TextChanged, text);
    }

    internal static void Pick(string id)
    {
        var character = PortraitRow.ById(id);
        var button = MatchUi.Lobby?.Root.FindChildren("*", "", true, false)
            .OfType<MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect.NCharacterSelectButton>().FirstOrDefault(b => b.Character.Id == character.Id);
        if (button == null) MatchFlow.Log($"buildercheck: FAIL no portrait for {id}");
        else button.Select();
    }

    private static void ReportDown(LobbyScreen lobby)
    {
        var to = lobby.BuildButton?.FindValidFocusNeighbor(Side.Bottom) as MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect.NCharacterSelectButton;
        MatchFlow.Log($"buildercheck: down from build goes to {to?.Character.Id.Entry}, picked {PortraitRow.Picked.Id.Entry}");
    }

    /// <summary>Down from every tab, selected or not, must land in the page on screen.</summary>
    private static void ReportTabsDown(LobbyScreen lobby)
    {
        if (lobby.Builder is not { } b) return;
        int landing = Enumerable.Range(0, 3).Count(i => b.TabButton(i).FindValidFocusNeighbor(Side.Bottom) == b.FirstControl);
        MatchFlow.Log($"buildercheck: down from the tabs lands on the page for {landing} of 3");
    }

    private static void ReportWarnings(LobbyScreen lobby, string when)
    {
        if (lobby.Builder is { } b) MatchFlow.Log($"buildercheck: warnings, {when}: {b.Warnings}");
    }

    internal static void Press(Button? button, string what)
    {
        if (button == null) MatchFlow.Log($"buildercheck: FAIL no button for {what}");
        else if (!button.Disabled) button.EmitSignal(BaseButton.SignalName.Pressed);
        else MatchFlow.Log($"buildercheck: {what} is disabled");
    }

    internal static void Report(LobbyScreen lobby, string when, string? shot)
    {
        var b = lobby.Builder;
        MatchFlow.Log(b != null
            ? $"buildercheck: {when}: {b.Counts}, cards listed {b.ShownCards.Count}, drawn {b.DrawnCards}, items listed {b.ShownItems.Count}"
            : $"buildercheck: {when}: summary '{lobby.Summary}', ready {(lobby.ReadyEnabled ? "on" : "off")}, status '{lobby.Status}', {lobby.Look}");
        if (b != null) MatchFlow.Log($"buildercheck: {when}, rows in order: {b.RowNames}");
        if (shot != null) MatchAutoplay.Shot(shot);
    }

    /// <summary>Which of the builder's buttons a controller's directions can get to from the first card, going by the
    /// neighbors Godot itself would move to. A stand-in for trying it with a controller.</summary>
    private static void ReportFocus(LobbyScreen lobby)
    {
        if (lobby.Builder is not { } builder) return;
        var all = builder.Buttons.ToList();
        var seen = new HashSet<Control>();
        var next = new Queue<Control>(builder.FirstControl is { } first ? new[] { first } : Array.Empty<Control>());
        while (next.Count > 0)
        {
            var from = next.Dequeue();
            if (!seen.Add(from)) continue;
            foreach (var side in new[] { Side.Left, Side.Top, Side.Right, Side.Bottom })
                if (from.FindValidFocusNeighbor(side) is { } to) next.Enqueue(to);
        }
        MatchFlow.Log($"buildercheck: controller can reach {all.Count(seen.Contains)} of {all.Count} builder buttons");
    }
}
