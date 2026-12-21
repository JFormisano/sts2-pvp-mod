using CardCoverage.Tests.Support;
using Sts2Pvp.DuelCore;
using Xunit;

namespace CardCoverage.Tests.Unit;

/// <summary>Now/later classification per catalog item. Expectations are written from the bible rules, not read from the catalog:
/// effects on own hand/deck/energy are Now; board effects (block, damage, powers, HP loss, heal, Osty) are Later with a fixed phase.</summary>
public class ClassificationTests
{
    readonly ICardSource src = CardSources.Create();

    // name -> (now count, later phases in order)
    public static TheoryData<string, int, Phase[]> Table => new()
    {
        { "Strike", 0, new[] { Phase.Chain } },
        { "Defend", 0, new[] { Phase.Block } },
        { "Bash", 0, new[] { Phase.Chain, Phase.Chain } },
        { "Body Slam", 0, new[] { Phase.Chain } },
        { "Inflame", 0, new[] { Phase.SelfPower } },
        { "Pommel Strike", 1, new[] { Phase.Chain } },
        { "Offering", 2, new[] { Phase.SelfPower } },
        { "Acrobatics", 2, new Phase[0] },
        { "Survivor", 1, new[] { Phase.Block } },
        { "Leg Sweep", 0, new[] { Phase.Chain, Phase.Block } },
        { "Neutralize", 0, new[] { Phase.Chain, Phase.Chain } },
        { "Deadly Poison", 0, new[] { Phase.Chain } },
        { "Footwork", 0, new[] { Phase.SelfPower } },
        { "Doom 11 (test)", 0, new[] { Phase.Chain } },
        { "Summon Osty 6 (test)", 0, new[] { Phase.SelfPower } },
        { "Demon Form (test)", 0, new[] { Phase.SelfPower } },
        { "Barricade", 0, new[] { Phase.SelfPower } },
        { "Fire Potion", 0, new[] { Phase.Chain } },
        { "Block Potion", 0, new[] { Phase.Block } },
        { "Strength Potion", 0, new[] { Phase.SelfPower } },
        { "Fear Potion", 0, new[] { Phase.Chain } },
        { "Energy Potion", 1, new Phase[0] },
        { "Swift Potion", 1, new Phase[0] },
        { "Blood Potion", 0, new[] { Phase.SelfPower } },
    };

    [Theory, MemberData(nameof(Table))]
    public void Effects_are_classified_now_or_later(string name, int nowCount, Phase[] later)
    {
        var e = src.Get(name).Effects;
        Assert.Equal(nowCount, e.Count(x => x.Timing == Timing.Now));
        Assert.All(e.Where(x => x.Timing == Timing.Now), x => Assert.Equal(Phase.None, x.Phase));
        Assert.Equal(later, e.Where(x => x.Timing == Timing.Later).Select(x => x.Phase).ToArray());
    }

    [Fact]
    public void Every_catalog_item_has_at_least_one_effect_and_a_unique_name()
    {
        var all = src.All.ToList();
        Assert.All(all, c => Assert.NotEmpty(c.Effects));
        Assert.Equal(all.Count, all.Select(c => c.Name.ToLowerInvariant()).Distinct().Count());
    }

    [Fact]
    public void Every_characters_signature_mechanics_are_covered()
    {
        var chars = src.All.Where(c => c.Kind == ItemKind.Card).Select(c => c.Character).ToHashSet();
        Assert.Superset(new HashSet<string> { "Ironclad", "Silent", "Necrobinder" }, chars);
        Assert.Contains(src.All, c => c.Kind == ItemKind.Potion);
        Assert.Contains(src.All, c => c.Kind == ItemKind.Relic);
        Assert.Contains(src.All, c => c.Kind == ItemKind.Power);
    }
}
