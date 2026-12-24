using System.Collections.Generic;

namespace Sts2Pvp.DuelCore
{
    public enum EventKind
    {
        TurnStart, BlockCleared, PoisonTick, GainBlock, PowerChanged, LoseHp, Heal, OstySummoned,
        DamageBlocked, DamageToHp, DamageToOsty, DoomKill, SuddenDeathHpLoss, PowerExpired, Death, DuelEnded, KillReward,
        /// <summary>Died without damage saying so: Sacrifice on Osty (Detail "Osty"), or The Gambit. Amount is the HP left, above 0 after Lizard Tail.</summary>
        Felled
        }

    /// <summary>One thing that happened during resolution, in order. For animation and for tests.</summary>
    public sealed record DuelEvent(EventKind Kind, int Player, int Amount = 0, string? Detail = null, Phase Phase = Phase.None)
    {
        /// <summary>The resolution step it happened in, for playing a turn back: block, self powers or attacks; None for the rest.</summary>
        public Phase Stage { get; init; }
        /// <summary>Whose play caused it, or -1 if none in particular.</summary>
        public int By { get; init; } = -1;
        /// <summary>That play's place in <see cref="TurnResult.Plays"/>.</summary>
        public int PlayIndex { get; init; } = -1;
    }

    public sealed class TurnResult
    {
        public IReadOnlyList<DuelEvent> Events { get; }
        public DuelOutcome Outcome { get; }
        public string StateHash { get; }
        /// <summary>The state the turn was resolved from, and both players' plays; null for a turn start.</summary>
        public DuelState? Start { get; init; }
        public IReadOnlyList<Play>[]? Plays { get; init; }
        public TurnResult(IReadOnlyList<DuelEvent> events, DuelOutcome outcome, string hash) { Events = events; Outcome = outcome; StateHash = hash; }
    }

    public sealed class TiebreakResult
    {
        public DuelOutcome Outcome { get; }
        public int Hp0 { get; }
        public int Hp1 { get; }
        public IReadOnlyList<DuelEvent> Events { get; }
        public TiebreakResult(DuelOutcome o, int hp0, int hp1, IReadOnlyList<DuelEvent> ev) { Outcome = o; Hp0 = hp0; Hp1 = hp1; Events = ev; }
    }
}
