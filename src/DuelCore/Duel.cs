using System;
using System.Collections.Generic;
using System.Linq;

namespace Sts2Pvp.DuelCore
{
    /// <summary>
    /// A duel between player 0 and player 1. Turn loop: BeginTurn() -> (planning, outside the engine) -> ResolveTurn(plays0, plays1).
    /// Pure and deterministic: same state + same plays always gives the same result and hash.
    /// </summary>
    public sealed partial class Duel
    {
        public DuelRules Rules { get; }
        public DuelState State { get; }

        public Duel(Fighter player0, Fighter player1, DuelRules? rules = null)
            : this(new DuelState(player0, player1), rules) { }

        public Duel(DuelState state, DuelRules? rules = null) { State = state; Rules = rules ?? new DuelRules(); }

        public DuelOutcome Outcome => State.Outcome;
        public string StateHash => State.ComputeHash();

        /// <summary>
        /// Resolves one simultaneous turn: (1) block, (2) self powers and self HP changes, (3) attack chains, (4) death check,
        /// (5) end of turn: Doom, sudden-death HP loss, debuff countdown, final death check.
        /// Each list is that player's plays in play order. "Now" effects in plays are ignored here (already applied by the game).
        /// </summary>
        public TurnResult ResolveTurn(IReadOnlyList<Play> plays0, IReadOnlyList<Play> plays1)
        {
            if (State.Outcome != DuelOutcome.Ongoing) throw new InvalidOperationException("Duel is over.");
            if (State.Turn < 1) throw new InvalidOperationException("Call BeginTurn() first.");
            var ev = new List<DuelEvent>();
            var start = State.Clone();
            var plays = new[] { plays0 ?? Array.Empty<Play>(), plays1 ?? Array.Empty<Play>() };
            ResolveCore(State, Rules, plays, ev, stopOnDeath: true, endOfTurn: true);
            // Max HP from a kill is the killer's at once, as in the base game: it counts if a drawn duel goes to the tiebreaker.
            // Done here and not in ResolveCore, so a planning preview never raises it.
            foreach (var kill in ev.Where(x => x.Kind == EventKind.KillReward && x.Detail == KillReward.MaxHp.ToString()).ToList())
                State[kill.Player].MaxHp += kill.Amount;
            var r = Finish(ev);
            return new TurnResult(r.Events, r.Outcome, r.StateHash) { Start = start, Plays = plays };
        }

        /// <summary>
        /// Act 3 tiebreaker: both fighters reset to max HP, no block or powers (Osty and max HP kept), one turn with the whole deck as plays;
        /// more HP afterwards wins, equal HP is a draw. Does not touch this duel's state.
        /// </summary>
        public static TiebreakResult RunTiebreaker(Fighter player0, Fighter player1, IReadOnlyList<Play> plays0, IReadOnlyList<Play> plays1, DuelRules? rules = null)
        {
            rules ??= new DuelRules();
            var s = new DuelState(ResetForTiebreak(player0), ResetForTiebreak(player1)) { Turn = 1 };
            var ev = new List<DuelEvent>();
            ResolveCore(s, rules, new[] { plays0 ?? Array.Empty<Play>(), plays1 ?? Array.Empty<Play>() }, ev, stopOnDeath: false, endOfTurn: true);
            int h0 = s[0].Hp, h1 = s[1].Hp;
            var o = h0 > h1 ? DuelOutcome.Player0Wins : h1 > h0 ? DuelOutcome.Player1Wins : DuelOutcome.Draw;
            return new TiebreakResult(o, h0, h1, ev);
        }

        private static Fighter ResetForTiebreak(Fighter f)
        {
            var c = new Fighter(f.MaxHp, f.OstyHp.HasValue ? Math.Max(f.OstyHp.Value, 0) : (int?)null);
            return c;
        }

        /// <summary>
        /// Shared resolution used by real turns, the tiebreaker and the preview.
        /// stopOnDeath: step 4 ends the duel immediately if someone is dead. endOfTurn: run step 5.
        /// atAttacks: stop just before the attack chains and report each side's block there (the planning preview's block number).
        /// </summary>
        internal static void ResolveCore(DuelState s, DuelRules rules, IReadOnlyList<Play>[] plays, List<DuelEvent> ev, bool stopOnDeath, bool endOfTurn,
            Dictionary<(int Player, int Play), int>? measure = null, int[]? atAttacks = null) =>
            new Resolution(s, rules, plays, ev, stopOnDeath, endOfTurn, measure, atAttacks).Run();

        private TurnResult Finish(List<DuelEvent> ev)
        {
            if (State.Outcome != DuelOutcome.Ongoing) ev.Add(new DuelEvent(EventKind.DuelEnded, -1, (int)State.Outcome));
            return new TurnResult(ev, State.Outcome, State.ComputeHash());
        }

        private void DeathCheck(List<DuelEvent> ev) => State.Outcome = CheckDeaths(State, ev);

        /// <summary>Reports whoever is dead and says what that makes of the duel.</summary>
        private static DuelOutcome CheckDeaths(DuelState s, List<DuelEvent> ev)
        {
            for (int p = 0; p < 2; p++)
                if (s[p].IsDead) ev.Add(new DuelEvent(EventKind.Death, p));
            return Verdict(s);
        }

        private static DuelOutcome Verdict(DuelState s)
        {
            bool d0 = s[0].IsDead, d1 = s[1].IsDead;
            if (d0 && d1) return DuelOutcome.Draw;
            if (d0) return DuelOutcome.Player1Wins;
            if (d1) return DuelOutcome.Player0Wins;
            return DuelOutcome.Ongoing;
        }
    }
}
