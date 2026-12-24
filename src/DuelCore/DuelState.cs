using System.Globalization;
using System.Text;

namespace Sts2Pvp.DuelCore
{
    /// <summary>Whole duel state: two fighters (index 0 and 1), turn number and outcome.</summary>
    public sealed class DuelState
    {
        public Fighter[] Fighters { get; }
        /// <summary>0 before the first BeginTurn, then 1, 2, 3...</summary>
        public int Turn { get; set; }
        public DuelOutcome Outcome { get; set; } = DuelOutcome.Ongoing;

        public DuelState(Fighter p0, Fighter p1) { Fighters = new[] { p0, p1 }; }

        public Fighter this[int player] => Fighters[player];

        /// <summary>Set when a turn resolves: who plays an extra turn next. Both false = the next turn is a normal one.</summary>
        private readonly bool[] _next = new bool[2];
        private readonly bool[] _now = new bool[2];
        /// <summary>Extra turns so far. They don't move the sudden-death clock.</summary>
        public int ExtraTurns { get; private set; }
        public int ClockTurn => Turn - ExtraTurns;
        private readonly int[] _own = new int[2];
        /// <summary>This player's own turn number: extra turns count for whoever plays them. Turn-numbered relics go by it.</summary>
        public int OwnTurn(int player) => _own[player] > 0 ? _own[player] : Turn;
        /// <summary>The current turn is an extra one (only some players, or both, play it).</summary>
        public bool IsExtraTurn => _now[0] || _now[1];
        /// <summary>Whether this player plays the current turn. In an extra turn the other side waits, keeping its block.</summary>
        public bool Takes(int player) => !IsExtraTurn || _now[player];
        /// <summary>Whether this player has an extra turn coming next.</summary>
        public bool ExtraNext(int player) => _next[player];
        internal void OweExtraTurn(int player) => _next[player] = true;

        internal void StartTurn()
        {
            Turn++;
            for (int p = 0; p < 2; p++) { _now[p] = _next[p]; _next[p] = false; }
            if (IsExtraTurn) ExtraTurns++;
            for (int p = 0; p < 2; p++) if (Takes(p)) _own[p]++;
        }

        public DuelState Clone()
        {
            var s = new DuelState(Fighters[0].Clone(), Fighters[1].Clone()) { Turn = Turn, Outcome = Outcome, ExtraTurns = ExtraTurns };
            for (int p = 0; p < 2; p++) { s._now[p] = _now[p]; s._next[p] = _next[p]; s._own[p] = _own[p]; }
            return s;
        }

        /// <summary>Deterministic 64-bit FNV-1a hash (16 hex chars) of the full state, for desync checks.</summary>
        public string ComputeHash()
        {
            var sb = new StringBuilder();
            sb.Append("T=").Append(Turn).Append(",R=").Append((int)Outcome)
              .Append(",X=").Append(ExtraTurns).Append(_now[0] ? '1' : '0').Append(_now[1] ? '1' : '0').Append(_next[0] ? '1' : '0').Append(_next[1] ? '1' : '0').Append(',').Append(_own[0]).Append(',').Append(_own[1]).Append('|');
            foreach (var f in Fighters) f.AppendCanonical(sb);
            ulong h = 14695981039346656037UL;
            foreach (char ch in sb.ToString()) { h ^= (byte)(ch & 0xFF); h *= 1099511628211UL; h ^= (byte)(ch >> 8); h *= 1099511628211UL; }
            return h.ToString("x16", CultureInfo.InvariantCulture);
        }
    }
}
