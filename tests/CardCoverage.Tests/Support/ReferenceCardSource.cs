using Sts2Pvp.DuelCore;
using static Sts2Pvp.DuelCore.PowerTarget;

namespace CardCoverage.Tests.Support;

/// <summary>Test-owned reference data. Numbers are base-game values; names marked (test) are generic stand-ins for
/// signature mechanics whose exact card is not important to the rules under test.</summary>
public sealed class ReferenceCardSource : ICardSource
{
    static Effect Dmg(int n, int hits = 1) => new Damage(n, hits);
    static Effect Block(int n) => new GainBlock(n);
    static Effect Opp(string p, int n) => new ApplyPower(Opponent, p, n);
    static Effect Self(string p, int n) => new ApplyPower(PowerTarget.Self, p, n);
    static Effect Now(NowKind k, int n = 0) => new NowEffect(k, n);

    static CardInfo C(string name, string ch, params Effect[] e) => new(name, ch, ItemKind.Card, e);
    static CardInfo P(string name, string ch, params Effect[] e) => new(name, ch, ItemKind.Power, e);
    static CardInfo Pot(string name, params Effect[] e) => new(name, "Any", ItemKind.Potion, e);
    static CardInfo R(string name, params Effect[] e) => new(name, "Any", ItemKind.Relic, e);

    readonly Dictionary<string, CardInfo> all;

    public ReferenceCardSource()
    {
        var list = new List<CardInfo>
        {
            // Ironclad: Strength scaling, Body Slam, Vulnerable
            C("Strike", "Ironclad", Dmg(6)),
            C("Defend", "Ironclad", Block(5)),
            C("Bash", "Ironclad", Dmg(8), Opp(Powers.Vulnerable, 2)),
            C("Twin Strike", "Ironclad", Dmg(5, 2)),
            C("Heavy Blade", "Ironclad", new Damage(14, StrengthMultiplier: 3)),
            C("Body Slam", "Ironclad", new Damage(0, Source: DamageSource.OwnBlock)),
            C("Pommel Strike", "Ironclad", Dmg(9), Now(NowKind.Draw, 1)),
            C("Inflame", "Ironclad", Self(Powers.Strength, 2)),
            C("Offering", "Ironclad", new LoseHp(6), Now(NowKind.GainEnergy, 2), Now(NowKind.Draw, 3)),
            C("Armaments", "Ironclad", Block(5), Now(NowKind.Other)),
            C("Whirlwind", "Ironclad", Now(NowKind.XCostCount), Dmg(5)),
            // Silent: Poison, Weak
            C("Neutralize", "Silent", Dmg(3), Opp(Powers.Weak, 1)),
            C("Deadly Poison", "Silent", Opp(Powers.Poison, 5)),
            C("Leg Sweep", "Silent", Opp(Powers.Weak, 2), Block(11)),
            C("Survivor", "Silent", Block(8), Now(NowKind.Discard, 1)),
            C("Acrobatics", "Silent", Now(NowKind.Draw, 3), Now(NowKind.Discard, 1)),
            C("Footwork", "Silent", Self(Powers.Dexterity, 2)),
            // Necrobinder: Doom, Osty (stand-in names, mechanics per bible)
            C("Doom 11 (test)", "Necrobinder", Opp(Powers.Doom, 11)),
            C("Doom 30 (test)", "Necrobinder", Opp(Powers.Doom, 30)),
            C("Summon Osty 6 (test)", "Necrobinder", new SummonOsty(6)),
            C("Osty Strike (test)", "Necrobinder", new Damage(6, Target: DamageTarget.OpponentOsty)),
            // Powers
            P("Demon Form (test)", "Ironclad", Self(Powers.Strength, 3)),
            P("Barricade", "Ironclad", Self(Powers.Barricade, 1)),
            // Potions
            Pot("Fire Potion", Dmg(20)),
            Pot("Block Potion", Block(12)),
            Pot("Strength Potion", Self(Powers.Strength, 2)),
            Pot("Fear Potion", Opp(Powers.Vulnerable, 3)),
            Pot("Weak Potion", Opp(Powers.Weak, 3)),
            Pot("Energy Potion", Now(NowKind.GainEnergy, 2)),
            Pot("Swift Potion", Now(NowKind.Draw, 3)),
            Pot("Blood Potion", new Heal(15)),
            // Relics (start-of-duel effects)
            R("Vajra", Self(Powers.Strength, 1)),
            R("Oddly Smooth Stone", Self(Powers.Dexterity, 1)),
            R("Bag of Marbles", Opp(Powers.Vulnerable, 1)),
        };
        all = list.ToDictionary(c => c.Name, StringComparer.OrdinalIgnoreCase);
    }

    public IEnumerable<CardInfo> All => all.Values;
    public CardInfo Get(string name) => all.TryGetValue(name, out var c) ? c : throw new KeyNotFoundException($"Unknown card '{name}'");
}
