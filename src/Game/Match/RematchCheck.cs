using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.Game;

/// <summary>
/// TEST-ONLY. Off unless STS2PVP_REMATCHCHECK=1 on top of <see cref="MatchAutoplay"/>. Three custom duels in a row
/// (tests/autoplay/run-rematch.ps1): each copy builds a loadout in the first lobby, and every rematch lobby writes down
/// and pictures what it was left with. The second lobby also edits it, and the host
/// lowers a limit under each side's loadout.
/// </summary>
internal static class RematchCheck
{
    public static bool Enabled { get; } = MatchAutoplay.Enabled && System.Environment.GetEnvironmentVariable("STS2PVP_REMATCHCHECK") == "1";

    private static MatchFlow? _flow;
    private static int _match, _step;
    private static double _for;
    private static bool _release;

    /// <summary>Holds back the copy's own Ready until this lobby's steps are over.</summary>
    public static bool HoldReady => !_release;

    public static void Frame(MatchFlow flow, double dt, bool host)
    {
        if (!ReferenceEquals(flow, _flow)) { _flow = flow; _match++; _step = 0; _for = 0; _release = false; }
        var m = flow.Match;
        if (m.Phase != MatchPhase.Lobby || !m.CanReady || m.Mode != MatchMode.CustomDuel || MatchUi.Lobby is not { } lobby) return;
        if ((_for += dt) < 1.5) return;
        _for = 0;
        var steps = new List<Action>();
        if (_match == 1) steps.AddRange(host ? BuildHost(lobby) : BuildGuest(lobby));
        else
        {
            steps.AddRange(Look(lobby, "kept"));
            if (_match == 2) steps.AddRange(host ? ShortenDeck(lobby, m).Concat(EditHost(lobby)) : EditGuest(lobby).Concat(SeeShortened(lobby, m)));
        }
        steps.Add(() => _release = true);
        if (_step < steps.Count) steps[_step++]();
    }

    private static Action[] BuildHost(LobbyScreen lobby) => new Action[]
    {
        lobby.OpenBuilder,
        () =>
        {
            for (int i = 0; i < 2; i++) Press(lobby, "ANGER");
            BuilderCheck.Press(lobby.Builder?.UpgradeButton("BASH"), "upgrade BASH");
            BuilderCheck.Press(lobby.Builder?.RemoveButton("DEFEND_IRONCLAD"), "remove DEFEND");
        },
        () => BuilderCheck.Tab(lobby, 1),
        // Dusty Tome adds a card, Whetstone upgrades, Pear adds max HP: none of it may come back.
        () => { foreach (var id in new[] { "DUSTY_TOME", "WHETSTONE", "PEAR" }) BuilderCheck.Press(lobby.Builder?.ItemButton(id), id); },
        () => BuilderCheck.Tab(lobby, 2),
        () => { foreach (var id in new[] { "FIRE_POTION", "BLOCK_POTION" }) BuilderCheck.Press(lobby.Builder?.ItemButton(id), id); },
        lobby.CloseBuilder,
    }.Concat(Look(lobby, "built")).ToArray();

    private static Action[] BuildGuest(LobbyScreen lobby) => new Action[]
    {
        lobby.OpenBuilder,
        () =>
        {
            for (int i = 0; i < 2; i++) Press(lobby, "BACKFLIP");
            BuilderCheck.Press(lobby.Builder?.UpgradeButton("NEUTRALIZE"), "upgrade NEUTRALIZE");
        },
        lobby.CloseBuilder,
    }.Concat(Look(lobby, "built")).ToArray();

    /// <summary>The lobby as it stands and each tab of the builder, without touching anything.</summary>
    private static Action[] Look(LobbyScreen lobby, string when) => new Action[]
    {
        () =>
        {
            MatchFlow.Log($"rematchcheck: match {_match}: picked {PortraitRow.Picked.Id.Entry}");
            Report(lobby, $"{when}, lobby", "lobby");
        },
        lobby.OpenBuilder,
        () => Report(lobby, $"{when}, cards", "cards"),
        () => BuilderCheck.Tab(lobby, 1),
        () => Report(lobby, $"{when}, relics", "relics"),
        () => BuilderCheck.Tab(lobby, 2),
        () => Report(lobby, $"{when}, potions", "potions"),
        lobby.CloseBuilder,
    };

    /// <summary>The host lowers a limit under the kept loadout and puts it back, and looks at another character.</summary>
    private static Action[] EditHost(LobbyScreen lobby) => new Action[]
    {
        () => { for (int i = 0; i < 3; i++) BuilderCheck.Press(lobby.Rules?.Button(RuleId.MaxRelics, -1), "MaxRelics -1"); },
        () => Report(lobby, "lowered", "lowered-lobby"),
        lobby.OpenBuilder,
        () => BuilderCheck.Tab(lobby, 1),
        () => Report(lobby, "lowered, relics", "lowered-relics"),
        lobby.CloseBuilder,
        () => { for (int i = 0; i < 3; i++) BuilderCheck.Press(lobby.Rules?.Button(RuleId.MaxRelics, 1), "MaxRelics +1"); },
        () => Report(lobby, "raised", null),
        () => BuilderCheck.Pick("SILENT"),
        () => Report(lobby, "other character", "other-character"),
        () => BuilderCheck.Pick("IRONCLAD"),
        () => Report(lobby, "back to first", null),
    };

    private static Action[] EditGuest(LobbyScreen lobby) => new Action[]
    {
        lobby.OpenBuilder,
        () => Press(lobby, "BACKFLIP"),
        () => Report(lobby, "edited", "edited"),
        lobby.CloseBuilder,
    };

    /// <summary>With the guest ready, the host's deck limit goes under the guest's 15 cards (the host has 11) and back.</summary>
    private static IEnumerable<Action> ShortenDeck(LobbyScreen lobby, IMatchSession m) => new Action[]
    {
        Until(() => m.OpponentReady),
        () => { for (int i = 0; i < 8; i++) BuilderCheck.Press(lobby.Rules?.Button(RuleId.MaxDeck, -1), "MaxDeck -1"); },
        () => { }, () => { }, () => { }, () => { }, // long enough for the guest to see it
        () => { for (int i = 0; i < 8; i++) BuilderCheck.Press(lobby.Rules?.Button(RuleId.MaxDeck, 1), "MaxDeck +1"); },
        Until(() => m.OpponentReady),
    };

    private static IEnumerable<Action> SeeShortened(LobbyScreen lobby, IMatchSession m) => new Action[]
    {
        () => _release = true,
        Until(() => m.Rules.MaxDeck == 12),
        () => _release = false, // the next step reports the lobby as the change left it
        () =>
        {
            MatchFlow.Log($"rematchcheck: match {_match}: ready taken back: {!m.LocalReady}");
            Report(lobby, "over the limit", "over-limit");
        },
        Until(() => m.Rules.MaxDeck == 20),
        () => Report(lobby, "limit back", null),
    };

    /// <summary>A step that is run again until this holds.</summary>
    private static Action Until(Func<bool> done) => () => { if (!done()) _step--; };

    private static void Press(LobbyScreen lobby, string card) => BuilderCheck.Press(lobby.Builder?.CardButton(card), card);

    private static void Report(LobbyScreen lobby, string when, string? shot) =>
        BuilderCheck.Report(lobby, $"match {_match}, {when}", shot == null ? null : $"rematch{_match}-{shot}");
}
