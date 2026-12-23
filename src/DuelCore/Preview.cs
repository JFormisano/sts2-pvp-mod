using System.Collections.Generic;
using System.Linq;

namespace Sts2Pvp.DuelCore
{
    /// <summary>
    /// The "preview opponent" for one client during planning. Starts from the start-of-turn state, applies only YOUR queued plays,
    /// and never sees the real opponent's plays. Lets play-time checks work (Doom thresholds, "if target has X", Poison, arrows).
    /// </summary>
    public sealed class OpponentPreview
    {
        private readonly DuelState _start;
        private readonly DuelRules _rules;
        private readonly int _me;
        private readonly List<Play> _plays = new List<Play>();
        private DuelState _preview;

        /// <param name="startOfTurn">State right after BeginTurn(); cloned, never modified.</param>
        /// <param name="me">Which player this client is (0 or 1).</param>
        public OpponentPreview(DuelState startOfTurn, int me, DuelRules? rules = null)
        {
            _start = startOfTurn.Clone(); _me = me; _rules = rules ?? new DuelRules(); _preview = _start.Clone();
        }

        public IReadOnlyList<Play> Plays => _plays;
        /// <summary>The opponent as it will look after your plays (chain effects applied; end-of-turn kills like Doom are not applied, check DoomLethal).</summary>
        public Fighter Opponent => _preview[1 - _me];
        /// <summary>You, as you will look after your own plays.</summary>
        public Fighter Self => _preview[_me];
        public DuelState State => _preview;
        /// <summary>How many times your own plays make you lose HP (self damage, their Thorns).</summary>
        public int SelfHpLosses { get; private set; }
        /// <summary>The damage your plays send at the opponent: one total before their block, Osty hits included.</summary>
        public int DamageDealt => _preview[1 - _me].Incoming;

        /// <summary>Your block when the attacks start: card block, then end-of-turn block and Plating.</summary>
        /// <param name="turnEnd">End-of-turn plays that will be queued when you end the turn but aren't yet.</param>
        public int BlockWhenAttacksStart(IEnumerable<Play> turnEnd)
        {
            var plays = new IReadOnlyList<Play>[2];
            plays[_me] = _plays.Concat(turnEnd.Where(t => !_plays.Any(p => p.TurnEnd && p.Label == t.Label))).ToArray();
            plays[1 - _me] = System.Array.Empty<Play>();
            var block = new int[2];
            Duel.ResolveCore(_start.Clone(), _rules, plays, new List<DuelEvent>(), stopOnDeath: false, endOfTurn: false, atAttacks: block);
            return block[_me];
        }

        /// <summary>The opponent always counts as intending to attack.</summary>
        public bool OpponentIntendsToAttack => DuelRules.OpponentIntendsToAttack;

        public void Add(Play play) { _plays.Add(play); Recompute(); }
        public bool RemoveLast() { if (_plays.Count == 0) return false; _plays.RemoveAt(_plays.Count - 1); Recompute(); return true; }
        public void Clear() { _plays.Clear(); Recompute(); }

        private void Recompute()
        {
            _preview = _start.Clone();
            var mine = _plays.ToArray();
            var plays = new IReadOnlyList<Play>[2];
            plays[_me] = mine; plays[1 - _me] = System.Array.Empty<Play>();
            var events = new List<DuelEvent>();
            Duel.ResolveCore(_preview, _rules, plays, events, stopOnDeath: false, endOfTurn: false);
            SelfHpLosses = events.Count(e => e.Player == _me && e.Amount > 0 && e.Kind is EventKind.DamageToHp or EventKind.LoseHp);
        }
    }

    /// <summary>Death-in-the-run rule from the match design.</summary>
    public readonly record struct RunProgress(int Act, int Floor) : System.IComparable<RunProgress>
    {
        public int CompareTo(RunProgress o) => Act != o.Act ? Act.CompareTo(o.Act) : Floor.CompareTo(o.Floor);
    }

    public static class MatchRules
    {
        /// <summary>Both players died: further (act, then floor) wins; same spot is a draw.</summary>
        public static DuelOutcome BothDied(RunProgress deathOf0, RunProgress deathOf1)
        {
            int c = deathOf0.CompareTo(deathOf1);
            return c > 0 ? DuelOutcome.Player0Wins : c < 0 ? DuelOutcome.Player1Wins : DuelOutcome.Draw;
        }

        /// <summary>One player died at <paramref name="deadAt"/>; the survivor is now at <paramref name="survivor"/>. The survivor wins once strictly past the dead player's spot.</summary>
        public static bool SurvivorHasWon(RunProgress deadAt, RunProgress survivor) => survivor.CompareTo(deadAt) > 0;
    }
}
