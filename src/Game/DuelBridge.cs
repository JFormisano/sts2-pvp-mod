using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.GameAdapter.Coverage;

namespace Sts2Pvp.Game;

/// <summary>
/// Glue between the game and the game-free adapter (<see cref="IAdapterSession"/>). All state that the Harmony patches share lives here.
/// Enabled with the environment variable STS2PVP_DUEL=1 (bot opponent), or STS2PVP_DUEL=host / STS2PVP_DUEL=join:&lt;ip&gt; (network).
/// </summary>
public static class DuelBridge
{
    public static string? ModeSetting => Environment.GetEnvironmentVariable("STS2PVP_DUEL");
    public static bool Enabled => !string.IsNullOrEmpty(ModeSetting) && ModeSetting != "0";
    public static int DuelMaxHp => int.TryParse(Environment.GetEnvironmentVariable("STS2PVP_HP"), out var hp) && hp > 0 ? hp : 80;

    public static IAdapterSession? Session { get; internal set; }
    public static ICommandMapper Mapper { get; } = new CommandMapper();
    public static Creature? Local { get; internal set; }
    public static Creature? Opponent { get; internal set; }
    public static int Me { get; internal set; }
    /// <summary>The opponent's plays in bot mode; null for network duels.</summary>
    public static BotOpponent? Bot { get; internal set; }
    /// <summary>Network duels: completes once the handshake is done and the duel session is running. Turn 1 waits for it.</summary>
    public static Task? Connecting { get; internal set; }

    // Commands issued by the card being played right now. Null outside a card play.
    public static List<GameCommand>? Recording { get; internal set; }
    public static CardModel? RecordingCard { get; internal set; }
    /// <summary>Set while a potion is being used (potions issue commands with no card source).</summary>
    public static PotionModel? RecordingPotion { get; internal set; }

    public static bool Active => Session != null && Local != null && Opponent != null && Session.Phase != AdapterPhase.Over;
    public static void Log(string msg) => ModEntry.Log.Info("[duel] " + msg);

    public static bool IsRecordingFor(CardModel? card) =>
        // Relic and power hooks that fire during a card or potion have no card source; they belong to that play.
        Recording != null && (card == null || ReferenceEquals(card, RecordingCard));

    /// <summary>Called when a card's OnPlay finished: turn what it issued into a DuelCore Play and queue it.</summary>
    internal static void CommitRecording(CardModel card)
    {
        var title = card.Title;
        var traits = PlayTraits.None;
        if (card.Type == CardType.Attack) traits |= PlayTraits.Attack;
        if (card.IsUpgraded) traits |= PlayTraits.Upgraded;
        if (card.Enchantment != null) traits |= PlayTraits.Enchanted;
        if (card.Tags.Contains(CardTag.Strike)) traits |= PlayTraits.Strike;
        if (card.Tags.Contains(CardTag.Defend)) traits |= PlayTraits.Defend;
        if (card.Tags.Contains(CardTag.Minion)) traits |= PlayTraits.Minion;
        if (card.Tags.Contains(CardTag.OstyAttack)) traits |= PlayTraits.OstyAttack;
        if (card.Tags.Contains(CardTag.Shiv)) traits |= PlayTraits.Shiv;
        Commit(card.Id.Entry, string.IsNullOrEmpty(title) ? card.Id.Entry : title, traits);
    }

    /// <summary>Potions cost no energy and queue in the chain at the point they were used, exactly like a card.</summary>
    internal static void CommitPotion(PotionModel potion) => Commit(potion.Id.Entry, potion.Id.Entry, PlayTraits.Potion);

    private static void Commit(string id, string label, PlayTraits traits)
    {
        var cmds = Recording; Recording = null; RecordingCard = null; RecordingPotion = null;
        if (cmds == null || Session == null || Session.Phase != AdapterPhase.Planning) return;
        var mapped = Mapper.Map(new CardInfo(id, label, cmds, Traits: traits));
        foreach (var w in mapped.Warnings) Log("mapper: " + w);
        Session.AddPlay(mapped.Play);
        Log($"queued {mapped.Play.Label}: {string.Join(", ", mapped.Play.Effects)}");
        _ = StateSync.ApplyPreviewAsync();
    }

    /// <summary>
    /// Runs as the opponent's move during the enemy phase, i.e. right after the local player ends their turn.
    /// Finishes planning (for both sides), waits for the opponent's plays in network duels, resolves the turn with DuelCore
    /// and shows the result on the board.
    /// </summary>
    public static async Task ResolveTurnAsync()
    {
        if (!Active) return;
        var s = Session!;
        try
        {
            if (s.Phase == AdapterPhase.Planning) s.EndPlanning();
            if (s is HotSeatSession) Bot!.PlayTurn(s);
            while (s.Phase is AdapterPhase.WaitingForOpponent or AdapterPhase.Planning)
            {
                s.Tick(TimeSpan.FromMilliseconds(50));
                await Task.Delay(50);
            }
            Log(ResolutionLog.Format(s.State, s.LastResult!));
            await StateSync.ApplyTruthAsync(s.State);
            if (s.Phase == AdapterPhase.Over) await EndDuelAsync(s.Outcome);
        }
        catch (Exception e) { ModEntry.Log.Error("[duel] resolve failed: " + e); }
    }

    private static async Task EndDuelAsync(DuelOutcome outcome)
    {
        Log("duel over: " + outcome);
        bool iWon = (outcome == DuelOutcome.Player0Wins && Me == 0) || (outcome == DuelOutcome.Player1Wins && Me == 1);
        if (outcome == DuelOutcome.Draw) await CreatureCmd.Kill(Local!, force: true);
        else if (iWon) await CreatureCmd.Kill(Opponent!, force: true);
        else await CreatureCmd.Kill(Local!, force: true);
    }

    /// <summary>Start of the player's next turn: begin the next DuelCore turn and show its (poison-ticked) state.</summary>
    internal static async Task BeginNextTurnAsync()
    {
        if (Connecting != null) await Connecting;
        if (!Active) return;
        var s = Session!;
        if (s.Phase == AdapterPhase.TurnResolved) s.Continue();
        if (s.Phase == AdapterPhase.Handoff && Bot != null) s.ConfirmHandoff(); // bot duel: no cover screen needed
        while (s.Phase == AdapterPhase.NotStarted || s.Phase == AdapterPhase.WaitingForOpponent) { s.Tick(TimeSpan.FromMilliseconds(50)); await Task.Delay(50); }
        await StateSync.ApplyTruthAsync(s.State);
        Log($"turn {s.Turn} planning (phase {s.Phase})");
        if (s.Phase == AdapterPhase.Planning && Local?.Player != null)
        {
            // Relic effects join the turn as plays, so the preview shows them and the opponent receives them.
            foreach (var play in RelicTriggers.For(Local.Player.Relics.Select(r => r.Id.Entry), s.Turn,
                id => Local.Player.Relics.FirstOrDefault(r => r.Id.Entry == id) is { } relic ? (relic.IsUsedUp ? -1 : relic.DisplayAmount) : 0, Local.Player.Potions.Count()))
            {
                s.AddPlay(play);
                Log($"relic {play.Label}");
            }
            await StateSync.ApplyPreviewAsync();
        }
        if (s.Phase == AdapterPhase.Over) await EndDuelAsync(s.Outcome);
    }

    /// <summary>Runs before the hand is discarded: relics that count the cards still in it.</summary>
    internal static void EndOfTurnRelics()
    {
        if (!Active || Session!.Phase != AdapterPhase.Planning || Local?.Player == null) return;
        int inHand = Local.Player.PlayerCombatState?.Hand.Cards.Count ?? 0;
        foreach (var play in RelicTriggers.ForTurnEnd(Local.Player.Relics.Select(r => r.Id.Entry), inHand))
        {
            Session.AddPlay(play);
            Log($"relic {play.Label}");
        }
    }

    /// <summary>Once per frame: advance timers, pump the network, end the turn automatically when the 120 s timer runs out.</summary>
    internal static void Frame(double delta)
    {
        var s = Session;
        if (s == null || !Active) return;
        var before = s.Phase;
        s.Tick(TimeSpan.FromSeconds(delta));
        if (before == AdapterPhase.Planning && s.Phase != AdapterPhase.Planning && Local?.Player != null)
        {
            Log("timer expired: ending the turn");
            PlayerCmd.EndTurn(Local.Player, canBackOut: false);
        }
    }
}

/// <summary>Opponent for a single-machine test: plays a Strike and a Defend every turn.</summary>
public sealed class BotOpponent
{
    public void PlayTurn(IAdapterSession s)
    {
        if (s.Phase == AdapterPhase.Handoff) s.ConfirmHandoff();
        if (s.Phase != AdapterPhase.Planning) return;
        s.AddPlay(Cards.Strike()); s.AddPlay(Cards.Defend());
        s.EndPlanning();
    }
}
