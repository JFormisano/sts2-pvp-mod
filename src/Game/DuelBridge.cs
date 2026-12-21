using MegaCrit.Sts2.Core.Combat;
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

    private static int _endIssuedTurn;
    /// <summary>The duel turn whose start-of-turn work (draw, relic plays, state sync) is finished; test drivers wait for it.</summary>
    public static int ReadyTurn { get; internal set; }

    public static bool Active => Session != null && Local != null && Opponent != null && Session.Phase != AdapterPhase.Over;
    public static void Log(string msg) { ModEntry.Log.Info("[duel] " + msg); TestLog.Write("[duel] " + msg); }

    public static bool IsRecordingFor(CardModel? card) =>
        // Relic and power hooks that fire during a card or potion have no card source; they belong to that play.
        Recording != null && (card == null || ReferenceEquals(card, RecordingCard));

    /// <summary>Called when a card's OnPlay finished: turn what it issued into a DuelCore Play and queue it.</summary>
    internal static void CommitRecording(CardModel card)
    {
        var title = card.Title;
        Commit(card.Id.Entry, string.IsNullOrEmpty(title) ? card.Id.Entry : title);
    }

    /// <summary>Potions cost no energy and queue in the chain at the point they were used, exactly like a card.</summary>
    internal static void CommitPotion(PotionModel potion) => Commit(potion.Id.Entry, potion.Id.Entry);

    /// <summary>Orb passives have no card or potion: this opens a recording for them (end of turn, or start of turn).</summary>
    internal static void BeginAmbient()
    {
        if (!Active || Recording != null) return;
        Recording = new List<GameCommand>(); RecordingCard = null; RecordingPotion = null;
    }

    internal static void CommitOrbPassives(bool turnEnd)
    {
        if (Recording == null || RecordingCard != null || RecordingPotion != null) return;
        Commit(turnEnd ? "ORB_PASSIVES_END" : "ORB_PASSIVES_START", turnEnd ? "Orb passives (end of turn)" : "Orb passives (turn start)", turnEnd, !turnEnd);
    }

    // Turn-start orb effects can fire before BeginNextTurnAsync opens planning; they wait here and join the turn when it opens.
    private static readonly List<Play> PendingTurnStart = new();

    private static void Commit(string id, string label, bool turnEnd = false, bool turnStart = false)
    {
        var cmds = Recording; Recording = null; RecordingCard = null; RecordingPotion = null;
        if (cmds == null || Session == null) return;
        if (cmds.Count == 0 && (turnEnd || turnStart)) return; // empty passives: nothing to queue
        var mapped = Mapper.Map(new CardInfo(id, label, cmds, turnEnd, turnStart));
        foreach (var w in mapped.Warnings) Log("mapper: " + w);
        if (turnStart && !(Session.Phase == AdapterPhase.Planning && Session.Turn == ReadyTurn)) { PendingTurnStart.Add(mapped.Play); Log($"buffered {mapped.Play.Label} until planning opens"); return; }
        if (Session.Phase != AdapterPhase.Planning) { Log($"LOST {mapped.Play.Label}: planning was already closed"); return; }
        Session.AddPlay(mapped.Play);
        Log($"queued {mapped.Play.Label}: {string.Join(", ", mapped.Play.Effects)}");
        if (Autoplay.Enabled) Autoplay.NotePlay(id, mapped.Play);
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
            if (Autoplay.Enabled) Autoplay.OnResolved(s.State);
            await StateSync.ApplyTruthAsync(s.State);
            if (s.Phase == AdapterPhase.Over) await EndDuelAsync(s.Outcome);
        }
        catch (Exception e) { ModEntry.Log.Error("[duel] resolve failed: " + e); }
    }

    private static async Task EndDuelAsync(DuelOutcome outcome)
    {
        Log("duel over: " + outcome);
        if (Autoplay.Enabled) Autoplay.OnDuelOver(outcome);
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
            foreach (var play in RelicTriggers.For(Local.Player.Relics.Select(r => r.Id.Entry), s.Turn))
            {
                s.AddPlay(play);
                Log($"relic {play.Label}");
            }
            foreach (var play in PendingTurnStart) { s.AddPlay(play); Log($"queued {play.Label} (from turn start)"); if (Autoplay.Enabled) Autoplay.NotePlay("ORB_PASSIVES_START", play); }
            PendingTurnStart.Clear();
            // The opponent sees the orbs we hold now, at the start of the turn; later changes stay hidden until it resolves.
            var orbs = Local.Player.PlayerCombatState?.OrbQueue.Orbs.Select(o => o.Id.Entry).ToList() ?? new List<string>();
            s.PublishOrbs(Me, orbs);
            if (orbs.Count > 0) Log($"my orbs at turn start: {string.Join(", ", orbs)}");
            await StateSync.ApplyPreviewAsync();
        }
        ReadyTurn = s.Turn;
        if (s.Phase == AdapterPhase.Over) await EndDuelAsync(s.Outcome);
    }

    /// <summary>Once per frame: advance timers, pump the network, end the turn automatically when the 120 s timer runs out.</summary>
    internal static void Frame(double delta)
    {
        var s = Session;
        if (s == null || !Active) return;
        var before = s.Phase;
        // End the game's turn a moment BEFORE the planning timer runs out, so end-of-turn effects (orb passives) are still recorded
        // while planning is open; the resolve step then closes planning. (The session would otherwise close it itself on expiry.)
        if (before == AdapterPhase.Planning && s.Turn == ReadyTurn && s.Turn != _endIssuedTurn && s.TimeRemaining <= TimeSpan.FromSeconds(2) && Local?.Player != null)
        {
            _endIssuedTurn = s.Turn;
            Log("planning timer almost out: ending the game turn first");
            if (Autoplay.Enabled) Autoplay.NoteTimer();
            PlayerCmd.EndTurn(Local.Player, canBackOut: false);
        }
        s.Tick(TimeSpan.FromSeconds(delta));
        OrbDisplay.Update(s);
        if (before == AdapterPhase.Planning && s.Phase != AdapterPhase.Planning && Local?.Player != null)
        {
            Log("timer expired: ending the turn");
            if (Autoplay.Enabled) Autoplay.NoteTimer();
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

/// <summary>Optional second log: when STS2PVP_LOGFILE is set, [duel] and [autoplay] lines are also appended there. Two game instances share godot.log, so this keeps their logs apart.</summary>
internal static class TestLog
{
    private static readonly string? Path = System.Environment.GetEnvironmentVariable("STS2PVP_LOGFILE");
    private static readonly object Gate = new();
    public static void Write(string line)
    {
        if (string.IsNullOrEmpty(Path)) return;
        try { lock (Gate) File.AppendAllText(Path, line + "\n"); } catch { }
    }
}
