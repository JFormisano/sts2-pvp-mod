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
public static partial class DuelBridge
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

    public static void Log(string msg) { ModEntry.Log.Info("[duel] " + msg); TestLog.Write("[duel] " + msg); }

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
}
