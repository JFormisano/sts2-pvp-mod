namespace Sts2Pvp.DuelCore
{
    /// <summary>Tunable rules. Defaults match the agreed design.</summary>
    public sealed class DuelRules
    {
        public const int TurnTimerSeconds = 120;
        /// <summary>The opponent always counts as intending to attack (cards that read intent).</summary>
        public const bool OpponentIntendsToAttack = true;

        public int SuddenDeathStartTurn { get; set; } = 15;
        public int SuddenDeathInterval { get; set; } = 3;
        /// <summary>Unblockable HP loss on the first sudden-death turn; grows by this much every interval (5, 10, 15, ...).</summary>
        public int SuddenDeathHpLossStep { get; set; } = 5;
        public int SuddenDeathDamageMultiplier { get; set; } = 2;
        /// <summary>PROPOSED default false: sudden death doubles card damage only, not Poison ticks.</summary>
        public bool SuddenDeathDoublesPoison { get; set; } = false;
        public double WeakMultiplier { get; set; } = 0.75;
        public double VulnerableMultiplier { get; set; } = 1.5;
        public double FrailMultiplier { get; set; } = 0.75;

        public bool IsSuddenDeath(int turn) => turn >= SuddenDeathStartTurn;

        /// <summary>HP loss dealt at the end of this turn, or 0 if not a sudden-death HP-loss turn.</summary>
        public int SuddenDeathHpLoss(int turn)
        {
            if (turn < SuddenDeathStartTurn) return 0;
            int since = turn - SuddenDeathStartTurn;
            if (since % SuddenDeathInterval != 0) return 0;
            return SuddenDeathHpLossStep * (since / SuddenDeathInterval + 1);
        }
    }

    public enum DuelOutcome { Ongoing, Player0Wins, Player1Wins, Draw }
}
