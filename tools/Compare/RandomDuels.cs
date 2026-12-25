using Sts2Pvp.DuelCore;

namespace Sts2Pvp.Compare;

/// <summary>
/// Seeded duels that reach every effect, power, trait and formula of the engine. The same seed must give the same duel on the old and
/// the new code, so the lists here are written out: a power added to the engine later goes at the end of <see cref="AllPowers"/>.
/// </summary>
internal static class RandomDuels
{
    public static readonly string[] AllPowers = (
        "Strength Dexterity Vulnerable Weak Frail Poison Doom DieForYou Barricade Metallicize Plating BlockNextTurn Intangible Buffer Thorns " +
        "Vigor DemonForm Ritual NoxiousFumes WraithForm FlexPotion TempDexterity BeltBuckle StrengthSap Blur Regen FlameBarrier Envenom " +
        "SummonNextTurn Accelerant Countdown PrepTime Neurosurge CrimsonMantle Inferno RollingBoulder ShadowStep DoubleDamage " +
        "Gigantification Lethality Cruelty Tracking Shrink Debilitate Colossus NoBlock Shadowmeld Reflect TheGambit ReaperForm " +
        "MonarchsGaze HandDrill SelfFormingClay RedSkull Strangle Oblivion SleightOfFlesh Shroud Rupture Juggernaut Demise TheBomb " +
        "StrikeDummy MiniatureCannon MysticLighter Vitruvian Fasten Unmovable Vambrace PenNib UnsettlingLamp PhantomBlades Calcify Hang " +
        "Conqueror Parry SicEm NecroMastery ReptileTrinket DemonTongue Monologue ToricToughness ToricToughnessLater LizardTail " +
        "BeatingRemnant PaelsLegion UndyingSigil HelicalDart ExtraTurnLater ExtraTurnDue PaelsEye").Split(' ');

    private static readonly PlayTraits[] Traits = Enum.GetValues<PlayTraits>().Where(t => t != PlayTraits.None).ToArray();

    /// <summary>Kinder than a plain random pick: percentages need tens, and death-on-touch powers must stay rare or duels end at once.</summary>
    private static int Stacks(Random r, string power) => power switch
    {
        Powers.Lethality or Powers.Cruelty or Powers.Tracking => r.Next(1, 4) * 25,
        Powers.Strength or Powers.Dexterity => r.Next(-3, 6),
        Powers.Doom => r.Next(1, 30),
        _ => r.Next(1, 7),
    };

    private static string Power(Random r)
    {
        // Half the time one of the common ones, so their interactions come up often.
        var p = r.Next(2) == 0 ? AllPowers[r.Next(7)] : AllPowers[r.Next(AllPowers.Length)];
        // An extra turn or The Gambit in most duels would crowd out everything else.
        if (p is Powers.ExtraTurnLater or Powers.ExtraTurnDue or Powers.TheGambit && r.Next(4) != 0) p = Powers.Strength;
        return p;
    }

    private static Effect RandomEffect(Random r)
    {
        switch (r.Next(20))
        {
            case 0 or 1 or 2:
                return new Damage(r.Next(0, 16), r.Next(1, 4), (DamageTarget)r.Next(3), r.Next(8) == 0,
                    r.Next(12) == 0 ? DamageSource.OwnBlock : DamageSource.Fixed, r.Next(10) == 0 ? r.Next(2, 6) : 1, r.Next(8) == 0,
                    r.Next(10) == 0 ? (DamageRider)r.Next(1, 3) : DamageRider.None,
                    r.Next(12) == 0 ? (KillReward)r.Next(1, 4) : KillReward.None, r.Next(1, 20));
            case 3 or 4: return new GainBlock(r.Next(0, 14), r.Next(6) == 0);
            case 5 or 6: { var p = Power(r); return new ApplyPower(PowerTarget.Self, p, Stacks(r, p)); }
            case 7 or 8: { var p = Power(r); return new ApplyPower(PowerTarget.Opponent, p, Stacks(r, p)); }
            case 9: return new LoseHp(r.Next(1, 7));
            case 10: return new Heal(r.Next(1, 10));
            case 11: return new SummonOsty(r.Next(1, 20));
            case 12: return new HealOsty(r.Next(1, 8));
            case 13: return new KillOsty();
            case 14: return new BlockIfNone(r.Next(1, 8));
            case 15: return new DamageIfBlock(r.Next(1, 12), r.Next(1, 8));
            case 16: return new BlockIfNoAttack(r.Next(1, 8));
            case 17: return new NowEffect((NowKind)r.Next(7), r.Next(0, 4));
            default:
                var formula = new Formula((FormulaSource)r.Next(8), r.Next(0, 12), r.Next(0, 6), r.Next(1, 11));
                return r.Next(4) switch
                {
                    0 => new Damage(0) { Formula = formula },
                    1 => new GainBlock(0) { Formula = formula },
                    2 => new ApplyPower(PowerTarget.Opponent, Powers.Doom, 0) { Formula = formula },
                    _ => new Heal(0) { Formula = formula },
                };
        }
    }

    private static Play RandomPlay(Random r)
    {
        var effects = new List<Effect>();
        for (int n = r.Next(1, 4); n > 0; n--) effects.Add(RandomEffect(r));
        var traits = PlayTraits.None;
        if (r.Next(2) == 0) traits |= PlayTraits.Attack;
        while (r.Next(3) == 0) traits |= Traits[r.Next(Traits.Length)];
        int when = r.Next(12);
        return new Play("p" + r.Next(100), effects) { Traits = traits, TurnStart = when == 0, TurnEnd = when == 1 };
    }

    public static Play[] RandomPlays(Random r) => Enumerable.Range(0, r.Next(0, 6)).Select(_ => RandomPlay(r)).ToArray();

    public static Duel Start(Random r)
    {
        var rules = new DuelRules { SuddenDeathDoublesPoison = r.Next(5) == 0 };
        var duel = new Duel(RandomFighter(r), RandomFighter(r), rules);
        if (r.Next(5) == 0) duel.State.Turn = r.Next(10, 16); // sudden death
        return duel;
    }

    private static Fighter RandomFighter(Random r)
    {
        var f = new Fighter(r.Next(20, 140));
        if (r.Next(3) == 0) { f.OstyHp = r.Next(1, 20); f.OstyMaxHp = f.OstyHp.Value + r.Next(5); f.Set(Powers.DieForYou, 1); }
        for (int n = r.Next(0, 5); n > 0; n--) { var p = Power(r); f.Set(p, Stacks(r, p)); }
        return f;
    }
}
