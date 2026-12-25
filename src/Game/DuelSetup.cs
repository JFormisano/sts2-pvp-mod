using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.GameAdapter.Coverage;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace Sts2Pvp.Game;

internal static class DuelSetup
{
    /// <summary>A duel between the acts of a full match: <paramref name="match"/> is waiting for its duel to start.</summary>
    public static void RunMatch(IMatchSession match, bool host)
    {
        PlaceOpponent(match.OpponentCharacter, match.OpponentName);
        DuelBridge.Me = host ? 0 : 1;
        DuelBridge.Match = match;
        DuelBridge.Session = match.Duel;
        if (match.Duel is { } duel)
        {
            duel.Faulted += m => DuelBridge.Log("FAULT: " + m);
            // Both loadouts are already in the duel state: show them now, not the placeholder and your run HP until turn 1.
            StateSync.ShowAtStart(duel.State);
        }
        match.StartDuel(); // does nothing if the match ended while the room was loading
    }

    private static void PlaceOpponent(string? character, string? name)
    {
        DuelBridge.ResetForNewDuel(); // both the single duel and every duel of a match come through here
        var state = CombatManager.Instance.DebugOnlyGetState()!;
        var me = state.Players[0].Creature;
        DuelBridge.Local = me;

        ModelDb.Inject(typeof(DuelOpponentMonster));
        OpponentLook.Prepare(character, name);
        var slot = state.Enemies.FirstOrDefault()?.SlotName;
        var opp = state.CreateCreature(ModelDb.Monster<DuelOpponentMonster>().ToMutable(), CombatSide.Enemy, slot);
        var oldEnemies = state.Enemies.Where(e => e != opp).ToList();
        state.AddCreature(opp); // CreateCreature only attaches; the combat state must contain it before CombatManager sees it
        CombatManager.Instance.AddCreature(opp);
        NCombatRoom.Instance!.AddCreature(opp);
        var opponentNode = NCombatRoom.Instance.GetCreatureNode(opp)!;
        OpponentLook.FaceLeft(opponentNode.Visuals);
        OpponentLook.StandOpposite(opponentNode, NCombatRoom.Instance.GetCreatureNode(me)!);
        foreach (var e in oldEnemies)
        {
            var node = NCombatRoom.Instance.GetCreatureNode(e);
            state.RemoveCreature(e);
            CombatManager.Instance.RemoveCreature(e);
            if (node != null) { NCombatRoom.Instance.RemoveCreatureNode(node); node.Visible = false; }
        }
        DuelBridge.Opponent = opp;
        FrameHook.Install();
    }

    /// <summary>The Osty this player's relics give them at the start of a duel.</summary>
    internal static int? StartingOsty(Player player) => RelicTriggers.StartingOsty(player.Relics.Select(r => r.Id.Entry));

    /// <summary>What their relics summon at the start of each later turn.</summary>
    internal static int OstyEachTurn(Player player) => RelicTriggers.OstyEachTurn(player.Relics.Select(r => r.Id.Entry));

    /// <summary>STS2PVP_DUEL: a single duel in whatever fight was entered.</summary>
    public static void Run()
    {
        // TEST: these duels place the opponent before any link exists, so its look comes from the environment.
        var character = System.Environment.GetEnvironmentVariable("STS2PVP_OPPONENT_CHARACTER");
        PlaceOpponent(character, null);

        var mode = DuelBridge.ModeSetting!;
        int hp = DuelBridge.DuelMaxHp;
        if (mode == "host" || mode.StartsWith("join:"))
        {
            DuelBridge.Me = mode == "host" ? 0 : 1;
            DuelBridge.Connecting = ConnectAsync(mode == "host", mode == "host" ? "" : mode[5..], hp);
            DuelBridge.Log($"network duel as player {DuelBridge.Me}; connecting");
        }
        else
        {
            DuelBridge.Me = 0;
            DuelBridge.Bot = new BotOpponent();
            int? osty = string.Equals(character, "NECROBINDER", StringComparison.OrdinalIgnoreCase) ? 10 : null;
            var s = new HotSeatSession(new Fighter(hp, StartingOsty(DuelBridge.Local!.Player!), OstyEachTurn(DuelBridge.Local!.Player!)), new Fighter(hp, osty));
            DuelBridge.Session = s;
            s.Start();
            StateSync.ShowAtStart(s.State);
            DuelBridge.Log($"bot duel started, {hp} HP each");
        }
    }

    private static async Task ConnectAsync(bool host, string address, int hp)
    {
        var port = TcpTransport.DefaultPort;
        ITransport transport = host ? await TcpTransport.AcceptAsync(port) : await TcpTransport.ConnectAsync(address, port);
        var net = new NetSession(transport, host, new SessionOptions { GameVersion = "0.111.1", ModVersion = MatchFlow.ModVersion + Verify.GameVerify.VersionMark, Seed = "duel" });
        var match = new NetMatchSession(net);
        async Task Until(Func<bool> done)
        {
            while (!done())
            {
                if (match.Result is { } r) throw new InvalidOperationException($"no duel: {r.Reason} {r.Detail}");
                match.Tick();
                await Task.Delay(20);
            }
        }
        match.Start();
        await Until(() => match.CanReady);
        match.Ready();
        await Until(() => match.Phase == MatchPhase.InRun);
        match.BossDefeated(1, 16, new DuelLoadout(hp, StartingOsty(DuelBridge.Local!.Player!), OstyEachTurn: OstyEachTurn(DuelBridge.Local!.Player!)), hp); // straight to the act 1 duel
        await Until(() => match.Phase == MatchPhase.DuelStarting);
        var s = match.Duel!;
        s.Faulted += m => { DuelBridge.Log("FAULT: " + m); if (Autoplay.Enabled) Autoplay.NoteFault(m); };
        DuelBridge.Match = match;
        DuelBridge.Session = s;
        match.StartDuel();
        await Until(() => s.Phase != AdapterPhase.NotStarted);
        DuelBridge.Log("network duel connected");
    }
}
