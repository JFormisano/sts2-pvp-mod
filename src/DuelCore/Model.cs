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

        /// <summary>M3: block at the end of each of your turns, before the attacks land.</summary>
        public const string Metallicize = "Metallicize";
        /// <summary>M3: like Metallicize, and loses 1 stack after giving block.</summary>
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
        /// <summary>Belt Buckle's Dexterity for this turn (no potions). Unlike TempDexterity it never stacks: one Buckle gives it once a turn.</summary>
        public const string BeltBuckle = "BeltBuckle";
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

        /// <summary>M3: opponent gains this much Doom each turn start.</summary>
        public const string Countdown = "Countdown";
        /// <summary>M3: gain this much Vigor each turn start.</summary>
        public const string PrepTime = "PrepTime";
        /// <summary>M3: gain this much Doom each turn start.</summary>
        public const string Neurosurge = "Neurosurge";
        /// <summary>M3: each turn start lose 1 HP and gain this much block.</summary>
        public const string CrimsonMantle = "CrimsonMantle";
        /// <summary>M3: each turn start lose 1 HP and deal this much to the opponent.</summary>
        public const string Inferno = "Inferno";
        /// <summary>M3: each turn start deal this much, then it grows by 5.</summary>
        public const string RollingBoulder = "RollingBoulder";
        /// <summary>M3: next turn start becomes DoubleDamage.</summary>
        public const string ShadowStep = "ShadowStep";
        /// <summary>M3: next attack card deals double.</summary>
        public const string DoubleDamage = "DoubleDamage";
        /// <summary>M3: next attack card deals triple.</summary>
        public const string Gigantification = "Gigantification";
        /// <summary>M3: first attack card each turn deals this percent more.</summary>
        public const string Lethality = "Lethality";
        /// <summary>M3: the opponent's Vulnerable is this many percent stronger for you.</summary>
        public const string Cruelty = "Cruelty";
        /// <summary>M3: this percent more damage to a Weak target.</summary>
        public const string Tracking = "Tracking";
        /// <summary>M3: owner's attacks deal 30% less.</summary>
        public const string Shrink = "Shrink";
        /// <summary>M3: Vulnerable and Weak on the owner count double.</summary>
        public const string Debilitate = "Debilitate";
        /// <summary>M3: halves damage from Vulnerable attackers.</summary>
        public const string Colossus = "Colossus";
        /// <summary>M3: card block is 0.</summary>
        public const string NoBlock = "NoBlock";
        /// <summary>M3: block gained is doubled per stack this turn.</summary>
        public const string Shadowmeld = "Shadowmeld";
        /// <summary>M3: blocked attack damage goes back to the attacker.</summary>
        public const string Reflect = "Reflect";
        /// <summary>M3: die on the first unblocked attack damage.</summary>
        public const string TheGambit = "TheGambit";
        /// <summary>M3: attack damage also applies Doom.</summary>
        public const string ReaperForm = "ReaperForm";
        /// <summary>M3: attack damage also saps Strength.</summary>
        public const string MonarchsGaze = "MonarchsGaze";
        /// <summary>M3: breaking block applies 2 Vulnerable.</summary>
        public const string HandDrill = "HandDrill";
        /// <summary>M3: taking unblocked damage gives 3 block next turn.</summary>
        public const string SelfFormingClay = "SelfFormingClay";
        /// <summary>M3: 3 extra Strength at half HP or less.</summary>
        public const string RedSkull = "RedSkull";
        /// <summary>M3: owner takes this much for each later card the applier plays this turn.</summary>
        public const string Strangle = "Strangle";
        /// <summary>M3: owner gains this much Doom for each later card the applier plays this turn.</summary>
        public const string Oblivion = "Oblivion";
        /// <summary>M3: applying a debuff deals this much damage.</summary>
        public const string SleightOfFlesh = "SleightOfFlesh";
        /// <summary>M3: applying Doom gives this much block.</summary>
        public const string Shroud = "Shroud";
        /// <summary>M3: losing HP to your own card gives this much Strength.</summary>
        public const string Rupture = "Rupture";
        /// <summary>M3: each block gain deals this much damage.</summary>
        public const string Juggernaut = "Juggernaut";
        /// <summary>M3: owner loses this much HP at end of turn.</summary>
        public const string Demise = "Demise";
        /// <summary>M3: turns left; deals 40 to the opponent when it runs out.</summary>
        public const string TheBomb = "TheBomb";

        /// <summary>M3: Strike cards hit this much harder.</summary>
        public const string StrikeDummy = "StrikeDummy";
        /// <summary>M3: upgraded cards hit this much harder.</summary>
        public const string MiniatureCannon = "MiniatureCannon";
        /// <summary>M3: enchanted cards hit this much harder.</summary>
        public const string MysticLighter = "MysticLighter";
        /// <summary>M3: Minion cards deal double damage and give double block.</summary>
        public const string Vitruvian = "Vitruvian";
        /// <summary>M3: Defend cards give this much more block.</summary>
        public const string Fasten = "Fasten";
        /// <summary>M3: the first N card block gains each turn are doubled.</summary>
        public const string Unmovable = "Unmovable";
        /// <summary>M3: the first card block of the duel is doubled.</summary>
        public const string Vambrace = "Vambrace";
        /// <summary>M3: 1 + attacks played; every 10th attack deals double.</summary>
        public const string PenNib = "PenNib";
        /// <summary>M3: the first card that debuffs the opponent applies double.</summary>
        public const string UnsettlingLamp = "UnsettlingLamp";
        /// <summary>M3: the first Shiv each turn hits this much harder.</summary>
        public const string PhantomBlades = "PhantomBlades";
        /// <summary>M3: Osty attack cards hit this much harder.</summary>
        public const string Calcify = "Calcify";
        /// <summary>M3: Hang cards deal this many times damage to the owner.</summary>
        public const string Hang = "Hang";
        /// <summary>M3: Sovereign Blade deals double damage to the owner.</summary>
        public const string Conqueror = "Conqueror";
        /// <summary>M3: Sovereign Blade also gives this much block.</summary>
        public const string Parry = "Parry";
        /// <summary>M3: the opponent's Osty hits on the owner summon this much Osty.</summary>
        public const string SicEm = "SicEm";
        /// <summary>M3: when Osty loses HP the opponent loses this many times as much.</summary>
        public const string NecroMastery = "NecroMastery";
        /// <summary>M3: using a potion gives this much Strength for the turn.</summary>
        public const string ReptileTrinket = "ReptileTrinket";
        /// <summary>M3: the first HP lost to your own side each turn is healed back.</summary>
        public const string DemonTongue = "DemonTongue";
        /// <summary>M3: each later card this turn gives this much Strength for the turn.</summary>
        public const string Monologue = "Monologue";
        /// <summary>M3: block gained at the next turn start.</summary>
        public const string ToricToughness = "ToricToughness";
        /// <summary>M3: block gained at the turn start after that.</summary>
        public const string ToricToughnessLater = "ToricToughnessLater";

        /// <summary>M3: the first time the owner would die, they are at half max HP instead (Lizard Tail).</summary>
        public const string LizardTail = "LizardTail";
        /// <summary>M3: the owner can't lose more than 20 HP in one turn (Beating Remnant). Doom still kills.</summary>
        public const string BeatingRemnant = "BeatingRemnant";
        /// <summary>M3: 1 = the next card block is doubled; higher values are the cooldown (Pael's Legion).</summary>
        public const string PaelsLegion = "PaelsLegion";
        /// <summary>M3: a doomed opponent's attacks on the owner (not on Osty) do half damage (Undying Sigil).</summary>
        public const string UndyingSigil = "UndyingSigil";
        /// <summary>M3: each Shiv played gives 1 Dexterity for the turn (Helical Dart).</summary>
        public const string HelicalDart = "HelicalDart";

        /// <summary>M3: extra turns drunk this turn (Ambergris); they start right after it.</summary>
        public const string ExtraTurnLater = "ExtraTurnLater";
        /// <summary>M3: extra turns owed: one is played after each turn resolves.</summary>
        public const string ExtraTurnDue = "ExtraTurnDue";

        /// <summary>Debuffs that count down by 1 at end of turn.</summary>
        public static bool IsDurationDebuff(string power) =>
            power == Vulnerable || power == Weak || power == Frail || power == Conqueror || power == Shrink || power == Debilitate;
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
        /// Takes HP away and returns what the powers that answer lost HP go by: the amount, less what Beating Remnant stopped.
        /// </summary>
        internal int Lose(int amount)
        {
            int through = Get(DuelCore.Powers.BeatingRemnant) > 0 ? Math.Min(amount, Math.Max(0, 20 - LostThisTurn)) : amount;
            Hp = Math.Max(0, Hp - amount);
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

        public Fighter(int maxHp, int? ostyHp = null)
        {
            if (maxHp <= 0) throw new ArgumentOutOfRangeException(nameof(maxHp));
            MaxHp = maxHp; Hp = maxHp; OstyHp = ostyHp; OstyMaxHp = ostyHp ?? 0;
            if (ostyHp.HasValue) Powers[DuelCore.Powers.DieForYou] = 1; // Osty always soaks, as in the base game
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
