using System;
using System.Collections.Generic;
using System.Linq;

namespace Sts2Pvp.DuelCore
{
    public sealed partial class Duel
    {
        /// <summary>One resolution of a turn's plays. The steps are in the order they run.</summary>
        private sealed partial class Resolution
        {
            private readonly DuelState s;
            private readonly DuelRules rules;
            private readonly IReadOnlyList<Play>[] plays;
            private readonly List<DuelEvent> ev;
            private readonly bool stopOnDeath, endOfTurn;
            /// <summary>Set only inside a dry run, which fills it with the damage each rider card dealt.</summary>
            private readonly Dictionary<(int Player, int Play), int>? measure;
            private readonly int[]? atAttacks;
            private readonly Dictionary<(int Player, int Play), int> dealtBy = new Dictionary<(int Player, int Play), int>();

            public Resolution(DuelState state, DuelRules duelRules, IReadOnlyList<Play>[] turnPlays, List<DuelEvent> events, bool stopOnDeath, bool endOfTurn,
                Dictionary<(int Player, int Play), int>? measure, int[]? atAttacks)
            {
                s = state; rules = duelRules; ev = events; this.stopOnDeath = stopOnDeath; this.endOfTurn = endOfTurn;
                this.measure = measure; this.atAttacks = atAttacks;
                plays = s.IsExtraTurn ? new[] { s.Takes(0) ? turnPlays[0] : Array.Empty<Play>(), s.Takes(1) ? turnPlays[1] : Array.Empty<Play>() } : turnPlays;
            }

            public void Run()
            {
                MeasureRiders();
                TurnStartTriggers();
                BlockStep();
                SelfStep();
                // Step 3: attack chains. Juggernaut goes first, once all block is in, so the order between players doesn't matter.
                // Offense (Strength, Weak) and Body Slam block are read once, now: debuffs the opponent applies this turn only bite
                // from next turn, and the two chains don't affect each other, so they can run one after the other.
                ReadOffense();
                EndOfTurnBlock();
                HitsBeforeAttacks();
                if (atAttacks != null) { atAttacks[0] = s[0].Block; atAttacks[1] = s[1].Block; return; }
                AttackChains();

                // Step 4: death check.
                var outcome = CheckDeaths(s, ev);
                var deadAfterChains = new[] { s[0].IsDead, s[1].IsDead };
                if (outcome != DuelOutcome.Ongoing && stopOnDeath) { s.Outcome = outcome; return; }
                if (endOfTurn) EndOfTurnStep(deadAfterChains);
            }

            /// <summary>
            /// Some cards turn the damage they deal into block or Doom, and block (and Undying Sigil) must know the number before
            /// the chains run. A dry run on a copy of the board measures it.
            /// </summary>
            private void MeasureRiders()
            {
                if (measure == null && plays.Any(side => side.Any(x => x.Effects.Any(e => e is Damage { Then: not DamageRider.None }))))
                    ResolveCore(s.Clone(), rules, plays, new List<DuelEvent>(), stopOnDeath: false, endOfTurn: false, dealtBy);
            }

            private int Measured(int p, int i, DamageRider rider) =>
                plays[p][i].Effects.Any(e => e is Damage d && d.Then == rider) && dealtBy.TryGetValue((p, i), out var n) ? n : 0;
        }
    }
}
