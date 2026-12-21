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

    /// <summary>One card, potion or relic/power hook whose commands are being recorded.</summary>
    internal sealed class Frame
    {
        public List<GameCommand> Commands { get; } = new();
        public CardModel? Card { get; init; }
        public PotionModel? Potion { get; init; }
    }

    // Cards can play other cards, so recording is a stack. Plays join the duel in the order they started.
    private static readonly List<Frame> Open = new();
    private static readonly List<Frame> Started = new();
    private static readonly List<Play> Pending = new();

    public static List<GameCommand>? Recording => Open.Count > 0 ? Open[^1].Commands : null;
    public static void Log(string msg) => ModEntry.Log.Info("[duel] " + msg);
    public static bool Active => Session != null && Local != null && Opponent != null && Session.Phase != AdapterPhase.Over;

    public static bool IsRecordingFor(CardModel? card) =>
        // Relic and power hooks that fire during a card or potion have no card source; they belong to that play.
        Open.Count > 0 && (card == null || Open.Any(f => ReferenceEquals(f.Card, card)));

    internal static Frame Begin(CardModel? card = null, PotionModel? potion = null)
    {
        var frame = new Frame { Card = card, Potion = potion };
        Open.Add(frame);
        Started.Add(frame);
        return frame;
    }

    /// <summary>Called when the card, potion or hook finished. Once nothing is left open, everything recorded becomes plays.</summary>
    internal static void End(Frame frame)
    {
        if (!Open.Remove(frame) || Open.Count > 0) return;
        foreach (var f in Started)
        {
            if (f.Card is { } card) Commit(card.Id.Entry, string.IsNullOrEmpty(card.Title) ? card.Id.Entry : card.Title, Traits(card), f.Commands,
                Var(card, "CalculationBase"), Var(card, "ExtraDamage") ?? Var(card, "CalculationExtra"));
            else if (f.Potion is { } potion)
            {
                var player = Local?.Player;
                var cmds = player == null ? f.Commands : CommandFilters.WithoutBeltBuckle(potion.Id.Entry, f.Commands,
                    player.Relics.Any(r => r.Id.Entry == "BELT_BUCKLE"), player.Potions.Count());
                Commit(potion.Id.Entry, potion.Id.Entry, PlayTraits.Potion, cmds);
            }
            else if (f.Commands.Count > 0) Commit("TRIGGER", "Trigger", PlayTraits.Potion, f.Commands); // not a card: no per-card effects
        }
        Started.Clear();
        Flush();
    }

    /// <summary>A calculated card's base or per-stack value, with its upgrade.</summary>
    private static int? Var(CardModel card, string name) =>
        CommandMapper.IsCalculated(card.Id.Entry) && card.DynamicVars.TryGetValue(name, out var v) ? (int)v.BaseValue : null;

    private static PlayTraits Traits(CardModel card)
    {
        var traits = PlayTraits.None;
        if (card.Type == CardType.Attack) traits |= PlayTraits.Attack;
        if (card.IsUpgraded) traits |= PlayTraits.Upgraded;
        if (card.Enchantment != null) traits |= PlayTraits.Enchanted;
        if (card.Tags.Contains(CardTag.Strike)) traits |= PlayTraits.Strike;
        if (card.Tags.Contains(CardTag.Defend)) traits |= PlayTraits.Defend;
        if (card.Tags.Contains(CardTag.Minion)) traits |= PlayTraits.Minion;
        if (card.Tags.Contains(CardTag.OstyAttack)) traits |= PlayTraits.OstyAttack;
        if (card.Tags.Contains(CardTag.Shiv)) traits |= PlayTraits.Shiv;
        return traits;
    }

    private static void Commit(string id, string label, PlayTraits traits, IReadOnlyList<GameCommand> cmds, int? formulaBase = null, int? formulaPer = null)
    {
        var mapped = Mapper.Map(new CardInfo(id, label, cmds, Traits: traits, FormulaBase: formulaBase, FormulaPer: formulaPer));
        foreach (var w in mapped.Warnings) Log("mapper: " + w);
        Pending.Add(mapped.Play);
    }

    /// <summary>Adds recorded plays to the duel. Triggers that fire before planning opens (a turn-start shuffle) wait for it.</summary>
    private static void Flush()
    {
        if (Session == null || Session.Phase != AdapterPhase.Planning || Pending.Count == 0) return;
        foreach (var play in Pending)
        {
            Session.AddPlay(play);
            Log($"queued {play.Label}: {string.Join(", ", play.Effects)}");
        }
        Pending.Clear();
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
            // The opponent's extra turns (Ambergris) happen while our game waits here, so we don't draw a hand for them.
            while (s.Phase == AdapterPhase.TurnResolved && s.State.ExtraNext(1 - Me) && !s.State.ExtraNext(Me))
            {
                s.Continue();
                while (s.Phase is AdapterPhase.WaitingForOpponent or AdapterPhase.Planning or AdapterPhase.Handoff)
                {
                    if (s.Phase == AdapterPhase.Handoff) s.ConfirmHandoff();
                    if (s is HotSeatSession) Bot!.PlayTurn(s);
                    s.Tick(TimeSpan.FromMilliseconds(50));
                    await Task.Delay(50);
                }
                Log(ResolutionLog.Format(s.State, s.LastResult!));
                await StateSync.ApplyTruthAsync(s.State);
            }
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
                id => Local.Player.Relics.FirstOrDefault(r => r.Id.Entry == id) is { } relic ? (relic.IsUsedUp ? -1 : relic.DisplayAmount) : 0, Local.Player.Potions.Count(), s.State.IsExtraTurn))
            {
                s.AddPlay(play);
                Log($"relic {play.Label}");
            }
            await StateSync.ApplyPreviewAsync();
        }
        Flush();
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
