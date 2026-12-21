using CardCoverage.Tests.Support;
using Sts2Pvp.DuelCore;
using Xunit;

namespace CardCoverage.Tests.Unit;

/// <summary>Single-card resolution effects, table driven. Expected numbers are hand-computed from the agreed rules.</summary>
public class ResolutionTests
{
    [Theory]
    [InlineData("Strike", 74)]
    [InlineData("Twin Strike", 70)]
    [InlineData("Bash", 72)]
    [InlineData("Neutralize", 77)]
    [InlineData("Pommel Strike", 71)]
    [InlineData("Fire Potion", 60)]
    [InlineData("Heavy Blade", 66)]
    public void Attack_deals_expected_damage_to_unblocked_opponent(string card, int expectedHp)
    {
        var h = new Harness().PlayA(card); h.Resolve();
        Assert.Equal(expectedHp, h.B.Hp);
        Assert.Equal(80, h.A.Hp);
    }

    [Theory]
    [InlineData("Defend", 5)]
    [InlineData("Leg Sweep", 11)]
    [InlineData("Survivor", 8)]
    [InlineData("Block Potion", 12)]
    public void Block_card_gives_expected_block(string card, int block)
    {
        var h = new Harness().PlayA(card); h.Resolve();
        Assert.Equal(block, h.A.Block);
    }

    [Theory]
    [InlineData("Bash", "Vulnerable", 2)]
    [InlineData("Neutralize", "Weak", 1)]
    [InlineData("Leg Sweep", "Weak", 2)]
    [InlineData("Deadly Poison", "Poison", 5)]
    [InlineData("Doom 11 (test)", "Doom", 11)]
    [InlineData("Fear Potion", "Vulnerable", 3)]
    public void Debuff_cards_apply_stacks_to_opponent(string card, string power, int stacks)
    {
        var h = new Harness().PlayA(card); h.Resolve();
        // Weak/Vulnerable applied this turn do not count down yet (PROPOSED rule), so stacks are intact.
        Assert.Equal(stacks, h.B.Get(power));
    }

    [Theory]
    [InlineData("Inflame", "Strength", 2)]
    [InlineData("Demon Form (test)", "Strength", 3)]
    [InlineData("Footwork", "Dexterity", 2)]
    [InlineData("Strength Potion", "Strength", 2)]
    [InlineData("Barricade", "Barricade", 1)]
    public void Self_power_cards_apply_to_owner(string card, string power, int stacks)
    {
        var h = new Harness().PlayA(card); h.Resolve();
        Assert.Equal(stacks, h.A.Get(power));
        Assert.Equal(0, h.B.Get(power));
    }

    [Fact] public void Offering_costs_6_hp_even_with_block()
    {
        var h = new Harness().PlayA("Defend", "Offering"); h.Resolve();
        Assert.Equal(74, h.A.Hp); Assert.Equal(5, h.A.Block);
    }

    [Fact] public void Blood_potion_heals_but_never_above_max()
    {
        var h = new Harness(); h.A.Hp = 70; h.PlayA("Blood Potion"); h.Resolve();
        Assert.Equal(80, h.A.Hp);
    }

    [Theory]
    [InlineData("Energy Potion")]
    [InlineData("Swift Potion")]
    [InlineData("Acrobatics")]
    public void Now_only_items_change_nothing_on_the_board(string name)
    {
        var h = new Harness(); var hash = h.Duel.StateHash;
        h.PlayA(name); h.Resolve();
        Assert.Equal(80, h.A.Hp); Assert.Equal(80, h.B.Hp);
        Assert.Equal(0, h.A.Block); Assert.Empty(h.A.Powers); Assert.Empty(h.B.Powers);
    }

    [Theory]
    [InlineData("Vajra", "Strength", 1)]
    [InlineData("Oddly Smooth Stone", "Dexterity", 1)]
    public void Relic_start_of_duel_self_effect(string relic, string power, int n)
    {
        var h = new Harness().Relic(0, relic);
        Assert.Equal(n, h.A.Get(power));
    }

    [Fact] public void Bag_of_marbles_puts_vulnerable_on_opponent_at_start()
    {
        var h = new Harness().Relic(0, "Bag of Marbles").PlayA("Strike"); h.Resolve();
        Assert.Equal(80 - 9, h.B.Hp);
    }
}
