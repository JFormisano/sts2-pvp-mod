using Sts2Pvp.DuelCore;
using Xunit;
using static DuelCore.Tests.Unit.Kit;

namespace DuelCore.Tests.Unit;

public class DamageReactionTests
{
    [Fact] public void Reflected_damage_sets_off_Rupture_as_Thorns_does()
    {
        var d = NewDuel(); d.A().Set(Powers.Rupture, 1);
        Resolve(d, L(Strike), L(Pwr(Powers.Reflect, 1), Defend));
        Assert.Equal(75, d.A().Hp);
        Assert.Equal(1, d.A().Strength);
    }

    [Theory]
    [InlineData(Powers.Juggernaut)]
    [InlineData(Powers.RollingBoulder)]
    [InlineData(Powers.TheBomb)]
    public void A_powers_hit_sets_off_Self_Forming_Clay(string power)
    {
        var d = NewDuel(begin: false);
        d.A().Set(power, 1);
        d.B().Set(Powers.SelfFormingClay, 1);
        d.BeginTurn();
        Resolve(d, L(Defend), None);
        Assert.True(d.B().Hp < 80);
        Assert.Equal(3, d.B().Get(Powers.BlockNextTurn));
    }

    [Fact] public void A_relics_end_of_turn_hit_sets_off_Self_Forming_Clay()
    {
        var d = NewDuel(); d.B().Set(Powers.SelfFormingClay, 1);
        Resolve(d, L(Defend, Defend, new Play("Parrying Shield", new DamageIfBlock(10, 6)) { TurnEnd = true }), None);
        Assert.Equal(3, d.B().Get(Powers.BlockNextTurn));
    }
}
