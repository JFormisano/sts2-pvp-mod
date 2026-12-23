using System;
using System.Collections.Generic;
using System.Linq;

namespace Sts2Pvp.DuelCore
{
    /// <summary>Whether an effect applies as soon as the card is played (own hand/deck/energy) or waits for resolution (the board).</summary>
    public enum Timing { Now, Later }

    /// <summary>Resolution step an effect belongs to.</summary>
    public enum Phase { None = 0, Block = 1, SelfPower = 2, Chain = 3 }

    public enum NowKind { Draw, GainEnergy, Discard, Exhaust, CreateCard, XCostCount, Other }

    /// <summary>Both is an area attack: as in the base game it hits the player only, and Osty soaks it through the redirect.</summary>
    public enum DamageTarget { Opponent, OpponentOsty, Both }
    public enum PowerTarget { Self, Opponent }
    /// <summary>Where a Damage effect's base number comes from. Read at resolution time.</summary>
    public enum DamageSource { Fixed, OwnBlock }

    /// <summary>A single effect of a card or potion. Build ad-hoc cards from these primitives; no game dependency.</summary>
    public abstract record Effect
    {
        public abstract Timing Timing { get; }
        /// <summary>Resolution phase; Phase.None for Now effects.</summary>
        public abstract Phase Phase { get; }
        /// <summary>Set on an amount the duel works out itself. <see cref="Formulas.Fix"/> turns it into a number when the card is played.</summary>
        public Formula? Formula { get; init; }
    }

    /// <summary>An effect on your own hand/deck/energy. Applied immediately by the game; the engine ignores it at resolution.</summary>
    public sealed record NowEffect(NowKind Kind, int Amount = 0) : Effect
    {
        public override Timing Timing => Timing.Now;
        public override Phase Phase => Phase.None;
    }

    /// <summary>Gain block (step 1). Amount + Dexterity, x Frail multiplier, floored, min 0.</summary>
    public sealed record GainBlock(int Amount, bool Unpowered = false) : Effect
    {
        public override Timing Timing => Timing.Later;
        public override Phase Phase => Phase.Block;
    }

    /// <summary>
    /// What the attacker gets from the damage a card actually dealt, which is only known when the turn resolves: Doom on the
    /// target (Blight Strike) or block for themselves (Fisticuffs).
    /// </summary>
    public enum DamageRider { None, Doom, Block }

    /// <summary>What a card pays its player outside the duel when its own hit is the one that kills (the game's "Fatal").</summary>
    public enum KillReward { None, MaxHp, Gold, CardReward }

    /// <summary>Damage to the opponent (step 3, in play order). See docs/duelcore-api.md for the damage formula.</summary>
    public sealed record Damage(
        int Base,
        int Hits = 1,
        DamageTarget Target = DamageTarget.Opponent,
        bool Unblockable = false,
        DamageSource Source = DamageSource.Fixed,
        int StrengthMultiplier = 1,
        // Relic damage: ignores Strength, Weak, Vulnerable, Vigor and Thorns.
        bool Unpowered = false,
        DamageRider Then = DamageRider.None,
        KillReward OnKill = KillReward.None,
        int OnKillAmount = 0) : Effect
    {
        public override Timing Timing => Timing.Later;
        public override Phase Phase => Phase.Chain;
    }

    /// <summary>Apply a power. Target Self resolves in step 2; Target Opponent rides the attack chain in play order (step 3).</summary>
    public sealed record ApplyPower(PowerTarget Target, string Power, int Amount) : Effect
    {
        public override Timing Timing => Timing.Later;
        public override Phase Phase => Target == PowerTarget.Self ? Phase.SelfPower : Phase.Chain;
    }

    /// <summary>Lose HP yourself (e.g. Offering). Unblockable, not redirected to Osty. Step 2.</summary>
    public sealed record LoseHp(int Amount) : Effect
    {
        public override Timing Timing => Timing.Later;
        public override Phase Phase => Phase.SelfPower;
    }

    /// <summary>Heal yourself, capped at max HP. Step 2.</summary>
    public sealed record Heal(int Amount) : Effect
    {
        public override Timing Timing => Timing.Later;
        public override Phase Phase => Phase.SelfPower;
    }

    /// <summary>Summon Osty with this much HP (if Osty is dead or missing; otherwise adds this to his HP and max HP). Step 2.</summary>
    public sealed record SummonOsty(int Hp) : Effect
    {
        public override Timing Timing => Timing.Later;
        public override Phase Phase => Phase.SelfPower;
    }

    /// <summary>Heal your living Osty, capped at his max HP. Step 2.</summary>
    public sealed record HealOsty(int Amount) : Effect
    {
        public override Timing Timing => Timing.Later;
        public override Phase Phase => Phase.SelfPower;
    }

    /// <summary>Your Osty dies (Sacrifice). Step 2.</summary>
    public sealed record KillOsty : Effect
    {
        public override Timing Timing => Timing.Later;
        public override Phase Phase => Phase.SelfPower;
    }

    /// <summary>End-of-turn block only if you have none (Orichalcum). Use in a TurnEnd play.</summary>
    public sealed record BlockIfNone(int Amount) : Effect
    {
        public override Timing Timing => Timing.Later;
        public override Phase Phase => Phase.Block;
    }

    /// <summary>End-of-turn damage only if you hold at least this much block (Parrying Shield). Use in a TurnEnd play.</summary>
    public sealed record DamageIfBlock(int MinBlock, int Amount) : Effect
    {
        public override Timing Timing => Timing.Later;
        public override Phase Phase => Phase.Chain;
    }

    /// <summary>End-of-turn block only if you played no attack this turn (Ripple Basin). Use in a TurnEnd play.</summary>
    public sealed record BlockIfNoAttack(int Amount) : Effect
    {
        public override Timing Timing => Timing.Later;
        public override Phase Phase => Phase.Block;
    }

    /// <summary>What kind of card a play was, for powers and relics that boost only some cards.</summary>
    [Flags]
    public enum PlayTraits
    {
        None = 0, Attack = 1, Strike = 2, Defend = 4, Shiv = 8, Upgraded = 16, Enchanted = 32, Minion = 64,
        OstyAttack = 128, SovereignBlade = 256, Hang = 512, Potion = 1024,
        /// <summary>A relic or power trigger outside any card (not a card, not a potion): gets no per-card effects and no Reptile Trinket strength.</summary>
        Trigger = 2048,
    }

    /// <summary>One card or potion played, in play order. Potions are Plays too and sit in the chain where they were used.</summary>
    public sealed record Play(string Label, IReadOnlyList<Effect> Effects)
    {
        public Play(string label, params Effect[] effects) : this(label, (IReadOnlyList<Effect>)effects) { }
        /// <summary>A turn-start trigger (relic): its self effects apply before the block step.</summary>
        public bool TurnStart { get; init; }
        /// <summary>The game's id of the card or potion, for showing it on screen; null for a play made by hand. Not part of the duel state.</summary>
        public string? CardId { get; init; }
        public PlayTraits Traits { get; init; }
        public bool Has(PlayTraits t) => (Traits & t) != 0;
        /// <summary>
        /// End-of-turn triggers (orb passives): resolved after the cards. Its block lands before the attacks but after Body Slam
        /// has read your block; its damage goes at the end of your chain.
        /// </summary>
        public bool TurnEnd { get; init; }
    }

    /// <summary>Ready-made primitives for common cards. Handy for tests; the real card data comes from the adapter.</summary>
    public static class Cards
    {
        public static Play Strike(int dmg = 6) => new Play("Strike", new Damage(dmg));
        public static Play Defend(int block = 5) => new Play("Defend", new GainBlock(block));
        public static Play Bash(int dmg = 8, int vuln = 2) => new Play("Bash", new Damage(dmg), new ApplyPower(PowerTarget.Opponent, Powers.Vulnerable, vuln));
        public static Play Inflame(int str = 2) => new Play("Inflame", new ApplyPower(PowerTarget.Self, Powers.Strength, str));
        public static Play BodySlam() => new Play("Body Slam", new Damage(0, Source: DamageSource.OwnBlock));
        public static Play LegSweep(int weak = 2, int block = 11) => new Play("Leg Sweep", new ApplyPower(PowerTarget.Opponent, Powers.Weak, weak), new GainBlock(block));
        public static Play DeadlyPoison(int poison = 5) => new Play("Deadly Poison", new ApplyPower(PowerTarget.Opponent, Powers.Poison, poison));
        public static Play Offering(int hp = 6) => new Play("Offering", new LoseHp(hp), new NowEffect(NowKind.GainEnergy, 2), new NowEffect(NowKind.Draw, 3));
    }
}
