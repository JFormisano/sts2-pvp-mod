using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Sts2Pvp.DuelCore
{
    /// <summary>One side of a duel: HP, block, powers and an optional Osty.</summary>
    public sealed class Fighter
    {
        public int Hp
        {
            get => _hp;
            set
            {
                if (value < _hp && Get(DuelCore.Powers.BeatingRemnant) > 0)
                {
                    value = Math.Max(value, _hp - Math.Max(0, 20 - LostThisTurn));
                    LostThisTurn += _hp - value;
                }
                _hp = value;
                Revive();
            }
        }
        private int _hp;
        internal int LostThisTurn { get; set; }
        /// <summary>Lizard Tail revived this fighter in this duel. The game side must mark the real relic used: it works once per run.</summary>
        public bool LizardTailUsed { get; private set; }

        /// <summary>
        /// Takes HP away and returns what the powers that answer lost HP go by: the amount, less what Beating Remnant stopped or, when Lizard Tail revives, what there was no HP for.
        /// </summary>
        internal int Lose(int amount)
        {
            int through = Get(DuelCore.Powers.BeatingRemnant) > 0 ? Math.Min(amount, Math.Max(0, 20 - LostThisTurn)) : amount;
            int before = _hp;
            bool tailBefore = LizardTailUsed;
            Hp = Math.Max(0, Hp - amount);
            // A revived fighter is healed by what answers this loss, so the overkill must not count.
            if (LizardTailUsed && !tailBefore) through = Math.Min(through, before);
            return through;
        }

        /// <summary>Dies outright (Doom, The Gambit): no damage cap, but Lizard Tail still answers.</summary>
        internal void Kill() { _hp = 0; Revive(); }

        private void Revive()
        {
            if (_hp > 0 || Get(DuelCore.Powers.LizardTail) <= 0) return;
            Powers.Remove(DuelCore.Powers.LizardTail);
            LizardTailUsed = true;
            _hp = Math.Max(1, MaxHp / 2);
        }
        public int MaxHp { get; set; }
        /// <summary>Damage aimed at this fighter before block, and HP the other side made them lose, since the copy was made. For the planning preview; not part of the state.</summary>
        internal int Incoming { get; set; }
        public int Block { get; set; }
        /// <summary>Osty's HP, or null if the fighter has no Osty (or it was never summoned).</summary>
        public int? OstyHp { get; set; }
        /// <summary>Osty's max HP: what he was summoned with, plus every summon since while alive.</summary>
        public int OstyMaxHp { get; set; }
        public SortedDictionary<string, int> Powers { get; } = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>Stacks of duration debuffs applied during the current turn; they don't count down until next turn.</summary>
        internal Dictionary<string, int> Fresh { get; } = new Dictionary<string, int>();

        public Fighter(int maxHp, int? ostyHp = null, int summonEachTurn = 0)
        {
            if (maxHp <= 0) throw new ArgumentOutOfRangeException(nameof(maxHp));
            MaxHp = maxHp; Hp = maxHp; OstyHp = ostyHp; OstyMaxHp = ostyHp ?? 0;
            if (ostyHp.HasValue) Powers[DuelCore.Powers.DieForYou] = 1; // Osty always soaks, as in the base game
            if (summonEachTurn > 0) Powers[DuelCore.Powers.SummonEachTurn] = summonEachTurn;
        }

        public bool IsDead => Hp <= 0;
        /// <summary>Osty HP lost but not yet answered by Necro Mastery. Always 0 between resolution steps.</summary>
        internal int OstyLost { get; set; }
        /// <summary>Inferno hits set off and not yet landed, one per HP loss. Always empty between resolution steps.</summary>
        internal List<int> InfernoDue { get; } = new List<int>();
        /// <summary>Demon Tongue has healed this turn.</summary>
        internal bool TongueUsed { get; set; }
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

        /// <summary>A debuff that was already there when the turn started, so it counts down at the end of it.</summary>
        internal void AddStartingPower(string power, int amount) => Set(power, Get(power) + amount);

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
            var c = new Fighter(MaxHp, OstyHp) { Hp = Hp, Block = Block, OstyMaxHp = OstyMaxHp, LostThisTurn = LostThisTurn, TongueUsed = TongueUsed, LizardTailUsed = LizardTailUsed };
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
}
