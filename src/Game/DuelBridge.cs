using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Orbs;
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

    /// <summary>HP was lost during our previous turn: its start (Poison) or a resolution since (Emotion Chip).</summary>
    public static bool LostHpLastTurn { get; private set; }

    private static HpLossTracker _losses = new();

    /// <summary>The duel turn whose start-of-turn work (draw, relic plays, state sync) is finished; test drivers wait for it.</summary>
    public static int ReadyTurn { get; internal set; }

    public static bool Active => Session != null && Local != null && Opponent != null && Session.Phase != AdapterPhase.Over && !Aborted;
    /// <summary>The match ended under a running duel (lost link, quit, desync): nothing will resolve it any more.</summary>
    public static bool Aborted => Match is { Phase: MatchPhase.Over } && Session is { Phase: not AdapterPhase.Over };

    /// <summary>Forget the finished duel, so the next fight is a normal one.</summary>
    internal static void ResetDuel()
    {
        Session = null; Match = null; Local = null; Opponent = null; Bot = null; Connecting = null; ReadyTurn = 0;
        Open.Clear(); Started.Clear(); Pending.Clear();
        HeldDisplay.Reset();
    }

    /// <summary>One card, potion or relic/power hook whose commands are being recorded.</summary>
    internal sealed class RecordFrame
    {
        public List<GameCommand> Commands { get; } = new();
        public CardModel? Card { get; init; }
        public PotionModel? Potion { get; init; }
        /// <summary>The player chose the opponent's Osty as the target of this card or potion.</summary>
        public bool AimedAtOsty { get; init; }
        /// <summary>Set for Defect orb passives: they have no card or potion. True = end of turn, false = turn start.</summary>
        public bool? OrbTurnEnd { get; init; }
    }

    /// <summary>What our cards earned by killing in this duel, until the match pays it to the run.</summary>
    internal static readonly List<(KillReward Kind, int Amount)> KillRewards = new();

    private static int _endIssuedTurn;
    private static bool _tiebreakerDealt;
    /// <summary>The game turn whose planning timer ran out or is about to; card choices in it are answered for the player.</summary>
    private static int _lateGameTurn;
    /// <summary>The game turn in which a card choice took the local player's end turn back.</summary>
    private static int _takenBackTurn;
    private static readonly TurnStartClock TurnStartChoices = new();
    /// <summary>The game finished its start-of-turn orbs; publish them once the duel is on that turn.</summary>
    internal static bool OrbsToPublish { get; set; }

    // Cards can play other cards, so recording is a stack. Plays join the duel in the order they started.
    private static readonly List<RecordFrame> Open = new();
    private static readonly List<RecordFrame> Started = new();
    private static readonly List<Play> Pending = new();

    /// <summary>Clears everything a previous duel left behind (statics): recording stacks, pending plays, the ready and early-end-turn markers.</summary>
    internal static void ResetForNewDuel()
    {
        Open.Clear(); Started.Clear(); Pending.Clear(); KillRewards.Clear();
        _tiebreakerDealt = false; _endIssuedTurn = 0; _lateGameTurn = 0; _takenBackTurn = 0; TurnStartChoices.Reset(); ReadyTurn = 0; LostHpLastTurn = false; OrbsToPublish = false;
        _losses = new HpLossTracker();
        OrbDisplay.Reset();
        OpponentLook.Reset();
        ReadoutDisplay.Reset();
        HeldDisplay.Reset();
    }

    public static List<GameCommand>? Recording => Open.Count > 0 && !StateSync.Syncing.Value ? Open[^1].Commands : null;
    public static void Log(string msg) { ModEntry.Log.Info("[duel] " + msg); TestLog.Write("[duel] " + msg); }

    /// <summary>
    /// Whether this damage was aimed at the opponent's Osty. A random hit (or an orb) can also pick him in the game;
    /// those go to the opponent, so only a deliberate choice counts.
    /// </summary>
    internal static bool AimedAtOsty(CardModel? card) =>
        Open.Count > 0 && Open[^1] is { AimedAtOsty: true } frame && (frame.Potion != null || (card != null && ReferenceEquals(frame.Card, card)));

    public static bool IsRecordingFor(CardModel? card) =>
        // Relic and power hooks that fire during a card or potion have no card source; they belong to that play.
        Recording != null && (card == null || Open.Any(f => ReferenceEquals(f.Card, card)));

    internal static RecordFrame Begin(CardModel? card = null, PotionModel? potion = null, bool? orbTurnEnd = null, bool aimedAtOsty = false)
    {
        var frame = new RecordFrame { Card = card, Potion = potion, OrbTurnEnd = orbTurnEnd, AimedAtOsty = aimedAtOsty };
        Open.Add(frame);
        Started.Add(frame);
        return frame;
    }

    /// <summary>Called when the card, potion or hook finished. Once nothing is left open, everything recorded becomes plays.</summary>
    internal static void End(RecordFrame frame)
    {
        if (!Open.Remove(frame) || Open.Count > 0) return;
        foreach (var f in Started)
        {
            if (f.Card is { } card) Commit(card.Id.Entry, string.IsNullOrEmpty(card.Title) ? card.Id.Entry : card.Title, Traits(card),
                f.Commands,
                Var(card, "CalculationBase"), Var(card, "ExtraDamage") ?? Var(card, "CalculationExtra"), killAmount: KillAmount(card));
            else if (f.Potion is { } potion)
            {
                var player = Local?.Player;
                var cmds = player == null ? f.Commands : CommandFilters.WithoutBeltBuckle(potion.Id.Entry, f.Commands,
                    player.Relics.Any(r => r.Id.Entry == "BELT_BUCKLE"), player.Potions.Count());
                Commit(potion.Id.Entry, potion.Id.Entry, PlayTraits.Potion, cmds);
            }
            else if (f.OrbTurnEnd is { } end)
            {
                // Orb passives: end of turn = one TurnEnd play (block protects this turn, damage last); turn start = a TurnStart play. Empty ones queue nothing.
                if (f.Commands.Count > 0) Commit(end ? "ORB_PASSIVES_END" : "ORB_PASSIVES_START", end ? OrbTurnEndLabel : "Orb passives (turn start)", PlayTraits.None, f.Commands, turnEnd: end, turnStart: !end);
            }
            else if (f.Commands.Count > 0) Commit("TRIGGER", "Trigger", PlayTraits.Trigger, f.Commands); // not a card: no per-card effects
        }
        Started.Clear();
        Flush();
    }

    /// <summary>A calculated card's base or per-stack value, with its upgrade.</summary>
    private static int? Var(CardModel card, string name) =>
        CommandMapper.IsCalculated(card.Id.Entry) && card.DynamicVars.TryGetValue(name, out var v) ? (int)v.BaseValue : null;

    /// <summary>What a kill with this card pays, with its upgrade.</summary>
    private static int? KillAmount(CardModel card) =>
        CommandMapper.KillAmountVar(card.Id.Entry) is { } name && card.DynamicVars.TryGetValue(name, out var v) ? (int)v.BaseValue : null;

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

    private static void Commit(string id, string label, PlayTraits traits, IReadOnlyList<GameCommand> cmds, int? formulaBase = null, int? formulaPer = null, bool turnEnd = false, bool turnStart = false, int? killAmount = null)
    {
        var mapped = Mapper.Map(new CardInfo(id, label, cmds, turnEnd, traits, formulaBase, formulaPer, turnStart, killAmount));
        foreach (var w in mapped.Warnings)
        {
            Log("mapper: " + w);
            if (Autoplay.Enabled && Autoplay.Scenario!.Script != null) Autoplay.NoteFault("mapper: " + w);
        }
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
            if (Autoplay.Enabled) Autoplay.NotePlay(play);
        }
        Pending.Clear();
        _ = StateSync.ApplyPreviewAsync();
        _ = NotePlannedLossesAsync();
    }

    private static Task NotePlannedLossesAsync() =>
        Session is { Phase: AdapterPhase.Planning, Preview: { } preview } s && s.ActivePlayer == Me
            ? CombatFacts.LostHpAsync(Local!, _losses.Planned(preview.SelfHpLosses)) : Task.CompletedTask;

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
            if (Aborted) { AbortDuel(); return false; }
            if (Session != s) return false;
            await Task.Delay(50);
        }
        return true;
    }

    /// <summary>Waits for the turn's result and shows it. False: the match ended or the run was left, so stop.</summary>
    private static async Task<bool> ShowResolvedAsync(IAdapterSession s)
    {
        // The frame hook pumps the link; here we only wait.
        while (s.Phase is AdapterPhase.WaitingForOpponent or AdapterPhase.Planning or AdapterPhase.Handoff)
        {
            if (Aborted) { AbortDuel(); return false; }
            if (Session != s) return false;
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
        if (Aborted) { AbortDuel(); return false; }
        if (Session != s) return false;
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
                if (Aborted) { AbortDuel(); return false; }
                if (Session != s) return false;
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
        HeldDisplay.Release(); // a playback cut short must not keep the result screen waiting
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
        if (s.Phase == AdapterPhase.TurnResolved)
        {
            if (!await ContinueAsync(s)) return;
            s.Charge(TurnStartChoices.Take(Local!.Player!.PlayerCombatState!.TurnNumber)); // planning has only just opened
        }
        if (s.Phase == AdapterPhase.Handoff && Bot != null) s.ConfirmHandoff(); // bot duel: no cover screen needed
        while (s.Phase == AdapterPhase.NotStarted || s.Phase == AdapterPhase.WaitingForOpponent)
        {
            if (Aborted) { AbortDuel(); return; }
            if (Session != s) return;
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

    /// <summary>
    /// The end-of-turn plays ending the turn now would add: relics that count your hand, and Frost orbs' block. For the block
    /// number only; the real ones are recorded as they happen.
    /// </summary>
    internal static IReadOnlyList<Play> TurnEndForecast()
    {
        if (Local?.Player is not { PlayerCombatState: { } pcs } player) return Array.Empty<Play>();
        var relics = player.Relics.Select(r => r.Id.Entry).ToList();
        var plays = RelicTriggers.ForTurnEnd(relics, pcs.Hand.Cards.Count).ToList();
        var orbs = pcs.OrbQueue.Orbs;
        int frost = orbs.OfType<FrostOrb>().Sum(o => (int)o.PassiveVal);
        // Gold-Plated Cables: the first orb triggers once more.
        if (relics.Contains("GOLD_PLATED_CABLES") && orbs.FirstOrDefault() is FrostOrb first) frost += (int)first.PassiveVal;
        if (frost > 0) plays.Add(new Play(OrbTurnEndLabel, new GainBlock(frost, true)) { TurnEnd = true });
        return plays;
    }

    private const string OrbTurnEndLabel = "Orb passives (end of turn)";

    /// <summary>Once per frame: advance timers, pump the network, end the turn automatically when the 120 s timer runs out.</summary>
    internal static void Frame(double delta)
    {
        var s = Session;
        var before = s?.Phase;
        if (s != null && Active) AnswerLateChoices(s, TimeSpan.FromSeconds(delta));
        // End the game's turn a moment BEFORE the planning timer runs out, so end-of-turn effects (orb passives) are still recorded
        // while planning is open; the resolve step then closes planning. (The session would otherwise close it itself on expiry.)
        if (s != null && Active && before == AdapterPhase.Planning && s.Turn == ReadyTurn && s.Turn != _endIssuedTurn && s.TimeRemaining <= TimeSpan.FromSeconds(2) && Local?.Player != null)
        {
            _endIssuedTurn = s.Turn;
            Log("planning timer almost out: ending the game turn first");
            if (Autoplay.Enabled) Autoplay.NoteTimer();
            PlayerCmd.EndTurn(Local.Player, canBackOut: false);
        }
        if (MatchFlow.Current is { } match) match.Tick(delta);
        else if (Active) s!.Tick(TimeSpan.FromSeconds(delta));
        if (s == null || s != Session || !Active) return;
        // A turn-start card choice lets the game finish its turn start before the duel has advanced, so this waits for it.
        if (OrbsToPublish && s.Phase == AdapterPhase.Planning && s.Turn == ReadyTurn) { OrbsToPublish = false; PublishMyOrbs(s); }
        OrbDisplay.Update(s);
        ReadoutDisplay.Update(s);
        if (before == AdapterPhase.Planning && s.Phase != AdapterPhase.Planning && Local?.Player != null)
        {
            Log("timer expired: ending the turn");
            if (Autoplay.Enabled) Autoplay.NoteTimer();
            PlayerCmd.EndTurn(Local.Player, canBackOut: false);
        }
    }

    internal static void NoteEndTurnTakenBack(Player player)
    {
        if (Active && player == Local?.Player) _takenBackTurn = player.PlayerCombatState?.TurnNumber ?? 0;
    }

    /// <summary>Near and past expiry, answers any open card choice, then ends the game turn again if a late choice took the end turn back.</summary>
    private static void AnswerLateChoices(IAdapterSession s, TimeSpan elapsed)
    {
        if (Local?.Player is not { PlayerCombatState: { } pcs } player) return;
        // A choice during the turn start holds the duel's turn back, so its time is counted here instead.
        bool starting = pcs.Phase == PlayerTurnPhase.Start;
        if (s.Phase == AdapterPhase.Planning && (starting || s.Turn == ReadyTurn) && ChoiceTimeout.Due(s.TimeRemaining)) _lateGameTurn = pcs.TurnNumber;
        if (starting && CardChoices.IsOpen && TurnStartChoices.Spend(pcs.TurnNumber, elapsed)) _lateGameTurn = pcs.TurnNumber;
        if (_lateGameTurn != pcs.TurnNumber) return;
        try
        {
            CardChoices.AnswerOpen(player);
            if (_takenBackTurn == pcs.TurnNumber && s.Phase != AdapterPhase.Planning && Open.Count == 0 && Local.CombatState?.CurrentSide == CombatSide.Player
                && !CombatManager.Instance.IsPlayerReadyToEndTurn(player))
                PlayerCmd.EndTurn(player, canBackOut: false);
        }
        catch (Exception e) { FailDuel("answering a card choice at the timer", e); }
    }
}

/// <summary>Opponent for a single-machine test: plays a Strike and a Defend every turn.</summary>
public sealed class BotOpponent
{
    public void PlayTurn(IAdapterSession s)
    {
        if (s.Phase == AdapterPhase.Handoff) s.ConfirmHandoff();
        if (s.Phase != AdapterPhase.Planning) return;
        s.AddPlay(Cards.Strike() with { CardId = "STRIKE_DEFECT" }); s.AddPlay(Cards.Defend() with { CardId = "DEFEND_DEFECT" });
        if (Autoplay.Scenario is { } scenario && scenario.BotSummonsOnTurn == s.Turn) s.AddPlay(new Play("Bodyguard", new SummonOsty(5)));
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
