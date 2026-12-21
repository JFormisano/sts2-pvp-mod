using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Sts2Pvp.DuelCore
{
    /// <summary>Well-known power names. Powers are plain string-keyed stacks so the adapter can add more.</summary>
    public static class Powers
    {
        public const string Strength = "Strength";
        public const string Dexterity = "Dexterity";
        public const string Vulnerable = "Vulnerable";
        public const string Weak = "Weak";
        public const string Frail = "Frail";
        public const string Poison = "Poison";
        public const string Doom = "Doom";
        /// <summary>While &gt; 0 and Osty is alive, unblocked damage aimed at the owner goes to Osty (base game DieForYouPower).</summary>
        public const string DieForYou = "DieForYou";
        /// <summary>While &gt; 0, block is not cleared at the start of a turn.</summary>
        public const string Barricade = "Barricade";

        /// <summary>M3: start-of-turn block each turn (stands in for end-of-turn block, which the simultaneous model can't use).</summary>
        public const string Metallicize = "Metallicize";
        /// <summary>M3: like Metallicize, and loses 1 stack each turn.</summary>
        public const string Plating = "Plating";
        /// <summary>M3: block at the start of next turn, then gone.</summary>
        public const string BlockNextTurn = "BlockNextTurn";
        /// <summary>M3: attack damage and all HP loss (also unblockable and each Poison tick) are capped at 1; loses 1 stack at end of turn. Doom still kills.</summary>
        public const string Intangible = "Intangible";
        /// <summary>M3: negates the next hit that would reach HP, one stack per hit.</summary>
        public const string Buffer = "Buffer";
        /// <summary>M3: each time the owner is hit by a card attack, the attacker takes this much damage.</summary>
        public const string Thorns = "Thorns";
        /// <summary>M3: every hit of the owner's next powered card attack deals this much extra, then it is spent.</summary>
        public const string Vigor = "Vigor";

        /// <summary>M3 per-turn: the owner gains this much Strength at the start of each turn.</summary>
        public const string DemonForm = "DemonForm";
        /// <summary>M3 per-turn: like DemonForm.</summary>
        public const string Ritual = "Ritual";
        /// <summary>M3 per-turn: the opponent gains this much Poison at the start of each turn (after that turn's tick).</summary>
        public const string NoxiousFumes = "NoxiousFumes";
        /// <summary>M3 per-turn: the owner loses this much Dexterity at the start of each turn.</summary>
        public const string WraithForm = "WraithForm";
        /// <summary>M3: Strength that is taken away again at the end of the turn.</summary>
        public const string FlexPotion = "FlexPotion";

        /// <summary>M3: Dexterity that applies before this turn's block and is taken away at end of turn.</summary>
        public const string TempDexterity = "TempDexterity";
        /// <summary>M3: Strength the opponent takes from you for your next turn (Dark Shackles, Piercing Wail...).</summary>
        public const string StrengthSap = "StrengthSap";
        /// <summary>M3: block is not cleared for this many turn starts.</summary>
        public const string Blur = "Blur";
        /// <summary>M3: heal this much at end of turn, then one stack less.</summary>
        public const string Regen = "Regen";
        /// <summary>M3: Thorns for this turn only.</summary>
        public const string FlameBarrier = "FlameBarrier";
        /// <summary>M3: unblocked card attack damage you deal also applies this much Poison.</summary>
        public const string Envenom = "Envenom";
        /// <summary>M3: summon Osty with this much HP at the start of the next turn.</summary>
        public const string SummonNextTurn = "SummonNextTurn";

        /// <summary>M3: the opponent's Poison ticks up to this many extra times each turn start.</summary>
        public const string Accelerant = "Accelerant";

        /// <summary>Debuffs that count down by 1 at end of turn.</summary>
        public static bool IsDurationDebuff(string power) =>
            power == Vulnerable || power == Weak || power == Frail;
    }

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

    /// <summary>One side of a duel: HP, block, powers and an optional Osty.</summary>
    public sealed class Fighter
    {
        public int Hp { get; set; }
        public int MaxHp { get; set; }
        public int Block { get; set; }
        /// <summary>Osty's HP, or null if the fighter has no Osty (or it was never summoned).</summary>
        public int? OstyHp { get; set; }
        /// <summary>Osty's max HP: what he was summoned with, plus every summon since while alive.</summary>
        public int OstyMaxHp { get; set; }
        public SortedDictionary<string, int> Powers { get; } = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>Stacks of duration debuffs applied during the current turn; they don't count down until next turn.</summary>
        internal Dictionary<string, int> Fresh { get; } = new Dictionary<string, int>();

        public Fighter(int maxHp, int? ostyHp = null)
        {
            if (maxHp <= 0) throw new ArgumentOutOfRangeException(nameof(maxHp));
            MaxHp = maxHp; Hp = maxHp; OstyHp = ostyHp; OstyMaxHp = ostyHp ?? 0;
            if (ostyHp.HasValue) Powers[DuelCore.Powers.DieForYou] = 1; // Osty always soaks, as in the base game
        }

        public bool IsDead => Hp <= 0;
        public bool OstyAlive => OstyHp.HasValue && OstyHp.Value > 0;
        public int Get(string power) => Powers.TryGetValue(power, out var v) ? v : 0;
        public int Strength => Get(DuelCore.Powers.Strength);
        public int Dexterity => Get(DuelCore.Powers.Dexterity);
        public int Vulnerable => Get(DuelCore.Powers.Vulnerable);
        public int Weak => Get(DuelCore.Powers.Weak);
        public int Frail => Get(DuelCore.Powers.Frail);
        public int Poison => Get(DuelCore.Powers.Poison);
        public int Doom => Get(DuelCore.Powers.Doom);
        /// <summary>True if Doom would kill this fighter at end of turn (HP &lt;= Doom stacks, Doom &gt; 0). Block doesn't help.</summary>
        public bool DoomLethal => Doom > 0 && Hp <= Doom;

        /// <summary>Sets a power's stack; zero removes it. Negative stacks are only kept for Strength and Dexterity.</summary>
        public void Set(string power, int stacks)
        {
            if (stacks == 0 || (stacks < 0 && power != DuelCore.Powers.Strength && power != DuelCore.Powers.Dexterity))
                Powers.Remove(power);
            else Powers[power] = stacks;
        }

        public void AddPower(string power, int amount)
        {
            Set(power, Get(power) + amount);
            if (DuelCore.Powers.IsDurationDebuff(power) && amount > 0)
            {
                Fresh.TryGetValue(power, out var f);
                Fresh[power] = f + amount;
            }
        }

        public Fighter Clone()
        {
            var c = new Fighter(MaxHp, OstyHp) { Hp = Hp, Block = Block, OstyMaxHp = OstyMaxHp };
            foreach (var kv in Powers) c.Powers[kv.Key] = kv.Value;
            foreach (var kv in Fresh) c.Fresh[kv.Key] = kv.Value;
            return c;
        }

        internal void AppendCanonical(StringBuilder sb)
        {
            sb.Append("H=").Append(Hp).Append(",M=").Append(MaxHp).Append(",B=").Append(Block)
              .Append(",O=").Append(OstyHp.HasValue ? OstyHp.Value.ToString(CultureInfo.InvariantCulture) : "-").Append('/').Append(OstyMaxHp);
            foreach (var kv in Powers) sb.Append(',').Append(kv.Key).Append('=').Append(kv.Value);
            sb.Append(';');
        }
    }

    /// <summary>Whole duel state: two fighters (index 0 and 1), turn number and outcome.</summary>
    public sealed class DuelState
    {
        public Fighter[] Fighters { get; }
        /// <summary>0 before the first BeginTurn, then 1, 2, 3...</summary>
        public int Turn { get; set; }
        public DuelOutcome Outcome { get; set; } = DuelOutcome.Ongoing;

        public DuelState(Fighter p0, Fighter p1) { Fighters = new[] { p0, p1 }; }

        public Fighter this[int player] => Fighters[player];

        public DuelState Clone()
        {
            var s = new DuelState(Fighters[0].Clone(), Fighters[1].Clone()) { Turn = Turn, Outcome = Outcome };
            return s;
        }

        /// <summary>Deterministic 64-bit FNV-1a hash (16 hex chars) of the full state, for desync checks.</summary>
        public string ComputeHash()
        {
            var sb = new StringBuilder();
            sb.Append("T=").Append(Turn).Append(",R=").Append((int)Outcome).Append('|');
            foreach (var f in Fighters) f.AppendCanonical(sb);
            ulong h = 14695981039346656037UL;
            foreach (char ch in sb.ToString()) { h ^= (byte)(ch & 0xFF); h *= 1099511628211UL; h ^= (byte)(ch >> 8); h *= 1099511628211UL; }
            return h.ToString("x16", CultureInfo.InvariantCulture);
        }
    }
}
