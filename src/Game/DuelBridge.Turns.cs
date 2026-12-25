using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Orbs;
using MegaCrit.Sts2.Core.Models.Relics;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.GameAdapter.Coverage;

namespace Sts2Pvp.Game;

public static partial class DuelBridge
{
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
            if (!await ShowResolvedAsync(s)) return;
            // The opponent's extra turns (Ambergris) happen while our game waits here, so we don't draw a hand for them.
            while (s.Phase == AdapterPhase.TurnResolved && s.State.ExtraNext(1 - Me) && !s.State.ExtraNext(Me))
            {
                if (!await ContinueAsync(s)) return;
                if (s is NetDuelSession { TiebreakerWaiting: true }) break; // it opens at our next turn start
                LostHpLastTurn |= s.LastTurnStart is { } start && DuelSignals.LostHp(start, Me);
                if (s.Phase != AdapterPhase.Over) await CombatFacts.LostHpAsync(Local!, _losses.TurnStart(s.LastTurnStart, Me));
                PublishMyOrbs(s); // the drinker still sees what we hold at the start of this (their) extra turn
                if (!await ShowResolvedAsync(s)) return;
            }
            if (s.Phase == AdapterPhase.Over) await EndDuelAsync(s.Outcome);
        }
        catch (Exception e)
        {
            FailDuel("resolving a duel turn", e);
        }
    }

    /// <summary>Goes on to the next turn. A dead link never does, so wait for the match to end. False: it ended or the run was left, so stop.</summary>
    private static async Task<bool> ContinueAsync(IAdapterSession s)
    {
        var shown = s.LastResult;
        s.Continue();
        while (s.Phase == AdapterPhase.TurnResolved && ReferenceEquals(s.LastResult, shown))
        {
            if (!StillRunning(s)) return false;
            await Task.Delay(50);
        }
        return true;
    }

    /// <summary>False: the match ended (the fight is ended here) or the run was left, so whoever is waiting must stop.</summary>
    private static bool StillRunning(IAdapterSession s)
    {
        if (Aborted) { AbortDuel(); return false; }
        return Session == s;
    }

    /// <summary>Waits for the turn's result and shows it. False: the match ended or the run was left, so stop.</summary>
    private static async Task<bool> ShowResolvedAsync(IAdapterSession s)
    {
        // The frame hook pumps the link; here we only wait.
        while (s.Phase is AdapterPhase.WaitingForOpponent or AdapterPhase.Planning or AdapterPhase.Handoff)
        {
            if (!StillRunning(s)) return false;
            if (s.Phase != AdapterPhase.WaitingForOpponent && s is HotSeatSession) Bot!.PlayTurn(s);
            await Task.Delay(50);
        }
        Log(ResolutionLog.Format(s.State, s.LastResult!));
        Log(ResolutionLog.Defenses(s.State, s.LastResult!));
        LostHpLastTurn |= DuelSignals.LostHp(s.LastResult!, Me);
        KillRewards.AddRange(DuelSignals.KillRewards(s.LastResult!, Me)); // before the fight ends, which is when the match reads it
        if (Autoplay.Enabled) Autoplay.OnResolved(s.State, s.LastResult!);
        await PlaybackView.PlayAsync(s);
        ReadoutDisplay.Watched(s.LastResult);
        if (!StillRunning(s)) return false;
        // The combat must already be ending when a fighter is shown at 0 HP.
        if (s.Phase == AdapterPhase.Over && MatchFlow.InDuel) CombatManager.Instance.LoseCombat();
        await StateSync.ApplyTruthAsync(s.State);
        ReadoutDisplay.Update(s); // the frame hook stops once the duel is over, so the last turn is shown from here
        // Told during the enemy's turn, as their hits are in the base game.
        if (s.Phase != AdapterPhase.Over) await CombatFacts.LostHpAsync(Local!, _losses.Resolved(s.LastResult!, Me));
        return await BothWatchedAsync(s);
    }

    /// <summary>
    /// The next turn and its timer start once both players have watched or skipped this one. A lost link ends the match, and an
    /// opponent who never says so is not waited for longer than a playback can run.
    /// </summary>
    private static async Task<bool> BothWatchedAsync(IAdapterSession s)
    {
        s.ReportWatched();
        if (s.Phase == AdapterPhase.Over || s.OpponentWatched) return true;
        const string waiting = "Waiting for your opponent to finish watching...";
        MatchUi.Notice(waiting);
        try
        {
            for (var until = Godot.Time.GetTicksMsec() + 45_000; !s.OpponentWatched && Godot.Time.GetTicksMsec() < until;)
            {
                if (!StillRunning(s)) return false;
                await Task.Delay(50);
            }
        }
        finally { MatchUi.ClearNotice(waiting); }
        if (!s.OpponentWatched) Log("opponent still watching: going on");
        return true;
    }

    private static async Task EndDuelAsync(DuelOutcome outcome)
    {
        Log("duel over: " + outcome);
        FrameTiming.Flush(); // the frames since the last full line, before a test run quits the game
        MarkUsedRelics();
        if (Autoplay.Enabled) Autoplay.OnDuelOver(outcome);
        if (MatchFlow.InDuel) { CombatManager.Instance.LoseCombat(); return; } // ends the fight with no death, rewards or win hooks
        bool iWon = (outcome == DuelOutcome.Player0Wins && Me == 0) || (outcome == DuelOutcome.Player1Wins && Me == 1);
        if (outcome == DuelOutcome.Draw) await CreatureCmd.Kill(Local!, force: true);
        else if (iWon) await CreatureCmd.Kill(Opponent!, force: true);
        else await CreatureCmd.Kill(Local!, force: true);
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
        if (s.Phase == AdapterPhase.TurnResolved)
        {
            if (!await ContinueAsync(s)) return;
            s.Charge(TurnStartChoices.Take(Local!.Player!.PlayerCombatState!.TurnNumber)); // planning has only just opened
        }
        if (s.Phase == AdapterPhase.Handoff && Bot != null) s.ConfirmHandoff(); // bot duel: no cover screen needed
        while (s.Phase == AdapterPhase.NotStarted || s.Phase == AdapterPhase.WaitingForOpponent)
        {
            if (!StillRunning(s)) return;
            await Task.Delay(50);
        }
        // Not "did it start just now": a tiebreaker that waited out the opponent's extra turn was already on when this turn began.
        if (Tiebreaker.Active && !_tiebreakerDealt)
        {
            _tiebreakerDealt = true;
            await Tiebreaker.DealDeckAsync(Local!.Player!);
        }
        if (s.Phase == AdapterPhase.Over && MatchFlow.InDuel) CombatManager.Instance.LoseCombat();
        await StateSync.ApplyTruthAsync(s.State);
        if (s.Phase == AdapterPhase.Over) ReadoutDisplay.Update(s); // a turn-start death
        // As in the base game, any extra turn of yours uses Pael's Eye up, whatever gave it.
        if (s.Phase == AdapterPhase.Planning && s.State.IsExtraTurn && s.State.Takes(Me) && MyPaelsEye is { } used)
            await used.AfterTakingExtraTurn(Local!.Player!);
        Log($"turn {s.Turn} planning (phase {s.Phase})");
        if (s.Phase != AdapterPhase.Over && Local != null) await CombatFacts.LostHpAsync(Local, _losses.TurnStart(s.LastTurnStart, Me));
        if (s.Phase == AdapterPhase.Planning && Local?.Player != null)
        {
            // Relic effects join the turn as plays, so the preview shows them and the opponent receives them.
            foreach (var play in RelicTriggers.For(Local.Player.Relics.Select(r => r.Id.Entry), s.State.OwnTurn(Me),
                id => Local.Player.Relics.FirstOrDefault(r => r.Id.Entry == id) is { } relic ? (relic.IsUsedUp ? -1 : relic.DisplayAmount) : 0, Local.Player.Potions.Count()))
            {
                s.AddPlay(play);
                Log($"relic {play.Label}");
            }
            await StateSync.ApplyPreviewAsync();
        }
        Flush();
        await NotePlannedLossesAsync(); // relic plays added above don't go through Flush
        // The game's turn-start relics have run by now. What this turn's start cost counts at the next one.
        LostHpLastTurn = s.LastTurnStart is { } start && DuelSignals.LostHp(start, Me);
        ReadyTurn = s.Turn; // after relic plays and the preview sync
        if (s.Phase == AdapterPhase.Over) await EndDuelAsync(s.Outcome);
    }

    /// <summary>Publishes the orbs held right now as this turn's start-of-turn snapshot (the session keeps only the first per turn).</summary>
    internal static void PublishMyOrbs(IAdapterSession s)
    {
        if (Local?.Player == null) return;
        var orbs = Local.Player.PlayerCombatState?.OrbQueue.Orbs.Select(o => o.Id.Entry).ToList() ?? new List<string>();
        s.PublishOrbs(Me, orbs);
        if (Autoplay.Enabled) Autoplay.NoteMyOrbs(s.Turn, orbs);
        if (orbs.Count > 0) Log($"my orbs at turn start: {string.Join(", ", orbs)}");
    }

    /// <summary>Lizard Tail works once per run: if it saved us in this duel, the real relic is used up.</summary>
    private static void MarkUsedRelics()
    {
        if (Session?.State[Me].LizardTailUsed != true) return;
        var tail = Local?.Player?.Relics.FirstOrDefault(r => r.Id.Entry == "LIZARD_TAIL");
        if (tail != null) AccessTools.Property(tail.GetType(), "WasUsed")?.SetValue(tail, true);
    }

    private static PaelsEye? MyPaelsEye => Local?.Player?.Relics.OfType<PaelsEye>().FirstOrDefault();

    /// <summary>
    /// Whether ending the turn now earns Pael's Eye's extra turn. The relic decides (no card played, not used this combat) and
    /// exhausts the hand itself; the duel gives the turn, because the game's own is off in a duel (see ExtraTurnPatch).
    /// </summary>
    private static bool PaelsEyeFires => MyPaelsEye?.ShouldTakeExtraTurn(Local!.Player!) == true;

    /// <summary>Runs before the hand is discarded: relics that count the cards still in it.</summary>
    internal static void EndOfTurnRelics()
    {
        if (!Active || Session!.Phase != AdapterPhase.Planning || Local?.Player == null) return;
        int inHand = Local.Player.PlayerCombatState?.Hand.Cards.Count ?? 0;
        foreach (var play in RelicTriggers.ForTurnEnd(Local.Player.Relics.Select(r => r.Id.Entry), inHand, PaelsEyeFires))
        {
            Session.AddPlay(play);
            Log($"relic {play.Label}");
        }
    }

    /// <summary>
    /// The end-of-turn plays ending the turn now would add: relics that count your hand, and Frost orbs' block. For the block
    /// number only; the real ones are recorded as they happen.
    /// </summary>
    internal static IReadOnlyList<Play> TurnEndForecast()
    {
        if (Local?.Player is not { PlayerCombatState: { } pcs } player) return Array.Empty<Play>();
        var relics = player.Relics.Select(r => r.Id.Entry).ToList();
        var plays = RelicTriggers.ForTurnEnd(relics, pcs.Hand.Cards.Count, PaelsEyeFires).ToList();
        var orbs = pcs.OrbQueue.Orbs;
        int frost = orbs.OfType<FrostOrb>().Sum(o => (int)o.PassiveVal);
        // Gold-Plated Cables: the first orb triggers once more.
        if (relics.Contains("GOLD_PLATED_CABLES") && orbs.FirstOrDefault() is FrostOrb first) frost += (int)first.PassiveVal;
        if (frost > 0) plays.Add(new Play(OrbTurnEndLabel, new GainBlock(frost, true)) { TurnEnd = true });
        return plays;
    }

    private const string OrbTurnEndLabel = "Orb passives (end of turn)";
}
