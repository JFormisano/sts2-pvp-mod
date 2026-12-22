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
    /// <summary>The match a network duel belongs to; null for bot duels. The frame hook pumps it.</summary>
    public static IMatchSession? Match { get; internal set; }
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

    /// <summary>The duel turn whose start-of-turn work (draw, relic plays, state sync) is finished; test drivers wait for it.</summary>
    public static int ReadyTurn { get; internal set; }

    public static bool Active => Session != null && Local != null && Opponent != null && Session.Phase != AdapterPhase.Over && !Aborted;
    /// <summary>The match ended under a running duel (lost link, quit, desync): nothing will resolve it any more.</summary>
    public static bool Aborted => Match is { Phase: MatchPhase.Over } && Session is { Phase: not AdapterPhase.Over };

    /// <summary>Forget the finished duel, so the next fight is a normal one.</summary>
    internal static void ResetDuel()
    {
        Session = null; Match = null; Local = null; Opponent = null; Bot = null; Connecting = null;
        Recording = null; RecordingCard = null; RecordingPotion = null; ReadyTurn = 0;
    }

    public static void Log(string msg) { ModEntry.Log.Info("[duel] " + msg); TestLog.Write("[duel] " + msg); }

    public static bool IsRecordingFor(CardModel? card) =>
        Recording != null && (RecordingPotion != null ? card == null : card != null && ReferenceEquals(card, RecordingCard));

    /// <summary>Called when a card's OnPlay finished: turn what it issued into a DuelCore Play and queue it.</summary>
    internal static void CommitRecording(CardModel card)
    {
        var title = card.Title;
        Commit(card.Id.Entry, string.IsNullOrEmpty(title) ? card.Id.Entry : title);
    }

    /// <summary>Potions cost no energy and queue in the chain at the point they were used, exactly like a card.</summary>
    internal static void CommitPotion(PotionModel potion) => Commit(potion.Id.Entry, potion.Id.Entry);

    private static void Commit(string id, string label)
    {
        var cmds = Recording; Recording = null; RecordingCard = null; RecordingPotion = null;
        if (cmds == null || Session == null || Session.Phase != AdapterPhase.Planning) return;
        var mapped = Mapper.Map(new CardInfo(id, label, cmds));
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
        if (Aborted) { AbortDuel(); return; }
        if (!Active) return;
        var s = Session!;
        try
        {
            if (s.Phase == AdapterPhase.Planning) s.EndPlanning();
            if (s is HotSeatSession) Bot!.PlayTurn(s);
            // The frame hook pumps the link; here we only wait.
            while (s.Phase is AdapterPhase.WaitingForOpponent or AdapterPhase.Planning)
            {
                if (Aborted) { AbortDuel(); return; }
                if (Session != s) return; // the run was left
                await Task.Delay(50);
            }
            Log(ResolutionLog.Format(s.State, s.LastResult!));
            if (Autoplay.Enabled) Autoplay.OnResolved(s.State);
            // The combat must already be ending when a fighter is shown at 0 HP.
            if (s.Phase == AdapterPhase.Over && MatchFlow.InDuel) CombatManager.Instance.LoseCombat();
            await StateSync.ApplyTruthAsync(s.State);
            if (s.Phase == AdapterPhase.Over) await EndDuelAsync(s.Outcome);
        }
        catch (Exception e)
        {
            FailDuel("resolving a duel turn", e);
        }
    }

    private static async Task EndDuelAsync(DuelOutcome outcome)
    {
        Log("duel over: " + outcome);
        if (Autoplay.Enabled) Autoplay.OnDuelOver(outcome);
        if (MatchFlow.InDuel) { CombatManager.Instance.LoseCombat(); return; } // ends the fight with no death, rewards or win hooks
        bool iWon = (outcome == DuelOutcome.Player0Wins && Me == 0) || (outcome == DuelOutcome.Player1Wins && Me == 1);
        if (outcome == DuelOutcome.Draw) await CreatureCmd.Kill(Local!, force: true);
        else if (iWon) await CreatureCmd.Kill(Opponent!, force: true);
        else await CreatureCmd.Kill(Local!, force: true);
    }

    /// <summary>The mod broke in a duel. In a match nobody wins and the fight ends, so neither player is left stuck.</summary>
    internal static void FailDuel(string what, Exception e)
    {
        ModEntry.Log.Error($"[duel] {what} failed: {e}");
        if (!MatchFlow.InDuel) return;
        MatchFlow.Current?.Fail(what, e);
        AbortDuel();
    }

    private static void AbortDuel()
    {
        Log("duel aborted: the match is over");
        CombatManager.Instance.LoseCombat();
    }

    /// <summary>Start of the player's next turn: begin the next DuelCore turn and show its (poison-ticked) state.</summary>
    internal static async Task BeginNextTurnAsync()
    {
        try { await BeginTurnAsync(); }
        catch (Exception e) { FailDuel("starting a duel turn", e); }
    }

    private static async Task BeginTurnAsync()
    {
        if (Connecting != null) await Connecting;
        if (!Active) return;
        var s = Session!;
        bool wasTiebreaker = Tiebreaker.Active;
        if (s.Phase == AdapterPhase.TurnResolved) s.Continue();
        if (s.Phase == AdapterPhase.Handoff && Bot != null) s.ConfirmHandoff(); // bot duel: no cover screen needed
        while (s.Phase == AdapterPhase.NotStarted || s.Phase == AdapterPhase.WaitingForOpponent)
        {
            if (Aborted) { AbortDuel(); return; }
            if (Session != s) return;
            await Task.Delay(50);
        }
        if (Tiebreaker.Active && !wasTiebreaker) await Tiebreaker.DealWholeDeckAsync(Local!.Player!);
        if (s.Phase == AdapterPhase.Over && MatchFlow.InDuel) CombatManager.Instance.LoseCombat();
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
            await StateSync.ApplyPreviewAsync();
        }
        ReadyTurn = s.Turn;
        if (s.Phase == AdapterPhase.Over) await EndDuelAsync(s.Outcome);
    }

    /// <summary>Once per frame: advance timers, pump the network, end the turn automatically when the 120 s timer runs out.</summary>
    internal static void Frame(double delta)
    {
        var s = Session;
        var before = s?.Phase;
        if (MatchFlow.Current is { } match) match.Tick(delta);
        else if (Active) s!.Tick(TimeSpan.FromSeconds(delta));
        if (s == null || s != Session || !Active) return;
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
