using System.Text.RegularExpressions;

namespace DuelCore.Tests.Support;

public enum Who { A, B }
public enum Target { Self, Opponent, OpponentOsty, OpponentSide }

/// <summary>One primitive effect. The engine adapter maps these onto DuelCore's real primitives.</summary>
public abstract record Effect;
public sealed record Damage(int Amount) : Effect;
public sealed record AreaDamage(int Amount) : Effect;                   // hits the target's Creature and its Osty
public sealed record DamageEqualToOwnBlock() : Effect;                 // Body Slam
public sealed record GainBlock(int Amount) : Effect;
public sealed record ApplyPower(string Power, int Stacks, bool OnSelf) : Effect;
public sealed record LoseHp(int Amount) : Effect;                       // self HP loss, bypasses block
public sealed record Draw(int Count) : Effect;                          // "now" effect
public sealed record GainEnergy(int Amount) : Effect;                   // "now" effect
public sealed record ExhaustFromHand(int Count) : Effect;               // "now" effect
public sealed record GainStrengthIfOpponentIntendsAttack(int Amount) : Effect;

public sealed record CardSpec(string Name, int Cost, Target DefaultTarget, params Effect[] Effects);

/// <summary>Card definitions used by the tests. Numbers are the base-game values and are written
/// here from the design, not from the engine.</summary>
public static class Cards
{
    static readonly Dictionary<string, CardSpec> All = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Strike"] = new("Strike", 1, Target.Opponent, new Damage(6)),
        ["Defend"] = new("Defend", 1, Target.Self, new GainBlock(5)),
        ["Bash"] = new("Bash", 2, Target.Opponent, new Damage(8), new ApplyPower("Vulnerable", 2, false)),
        ["Bludgeon"] = new("Bludgeon", 3, Target.Opponent, new Damage(32)),
        ["Inflame"] = new("Inflame", 1, Target.Self, new ApplyPower("Strength", 2, true)),
        ["Neutralize"] = new("Neutralize", 0, Target.Opponent, new Damage(3), new ApplyPower("Weak", 1, false)),
        ["Leg Sweep"] = new("Leg Sweep", 2, Target.Opponent, new ApplyPower("Weak", 2, false), new GainBlock(11)),
        ["Trip"] = new("Trip", 0, Target.Opponent, new ApplyPower("Vulnerable", 2, false)),
        ["Deadly Poison"] = new("Deadly Poison", 1, Target.Opponent, new ApplyPower("Poison", 5, false)),
        ["Offering"] = new("Offering", 0, Target.Self, new LoseHp(6), new GainEnergy(2), new Draw(3)),
        ["Pommel Strike"] = new("Pommel Strike", 1, Target.Opponent, new Damage(9), new Draw(1)),
        ["Adrenaline"] = new("Adrenaline", 0, Target.Self, new GainEnergy(1), new Draw(2)),
        ["True Grit"] = new("True Grit", 1, Target.Self, new GainBlock(7), new ExhaustFromHand(1)),
        ["Body Slam"] = new("Body Slam", 1, Target.Opponent, new DamageEqualToOwnBlock()),
        ["Spot Weakness"] = new("Spot Weakness", 1, Target.Opponent, new GainStrengthIfOpponentIntendsAttack(3)),
        ["Area attack 5"] = new("Area attack 5", 1, Target.OpponentSide, new AreaDamage(5)),
        // Potions are modelled as free cards with the potion flag set by the caller.
        ["Fire Potion"] = new("Fire Potion", 0, Target.Opponent, new Damage(20)),
        ["Vulnerable Potion"] = new("Vulnerable Potion", 0, Target.Opponent, new ApplyPower("Vulnerable", 3, false)),
    };

    static readonly Regex Doom = new(@"^Doom (\d+)$", RegexOptions.IgnoreCase);

    public static CardSpec Get(string name)
    {
        if (All.TryGetValue(name, out var c)) return c;
        var m = Doom.Match(name);
        if (m.Success) return new CardSpec(name, 1, Target.Opponent, new ApplyPower("Doom", int.Parse(m.Groups[1].Value), false));
        throw new KeyNotFoundException($"Unknown test card '{name}'");
    }
}
