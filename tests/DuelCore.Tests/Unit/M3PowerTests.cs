using Sts2Pvp.DuelCore;
using Xunit;
using static DuelCore.Tests.Unit.Kit;

namespace DuelCore.Tests.Unit;

public class M3PowerTests
{
    [Fact] public void Intangible_caps_each_hit_at_one()
    {
        var d2 = NewDuel(); Resolve(d2, L(Pwr(Powers.Intangible, 1)), L(Hit(30), Hit(30)));
        Assert.Equal(78, d2.A().Hp);
    }

    [Fact] public void Intangible_loses_a_stack_each_turn()
    {
        var d = NewDuel(); Resolve(d, L(Pwr(Powers.Intangible, 1)), None);
        Assert.Equal(0, d.A().Get(Powers.Intangible));
    }

    [Fact] public void Buffer_negates_one_hit_that_reaches_hp()
    {
        var d = NewDuel(); Resolve(d, L(Pwr(Powers.Buffer, 1)), L(Hit(10), Hit(10)));
        Assert.Equal(70, d.A().Hp); Assert.Equal(0, d.A().Get(Powers.Buffer));
    }

    [Fact] public void Thorns_hurts_the_attacker_per_hit()
    {
        var d = NewDuel(); Resolve(d, L(Pwr(Powers.Thorns, 3)), L(Hit(5), Hit(5)));
        Assert.Equal(74, d.B().Hp);
    }

    [Fact] public void Vigor_boosts_only_the_next_attack_then_is_spent()
    {
        var d = NewDuel(); Resolve(d, L(Pwr(Powers.Vigor, 8), Strike, Strike), None);
        Assert.Equal(80 - 14 - 6, d.B().Hp); Assert.Equal(0, d.A().Get(Powers.Vigor));
    }

    // Jacob 2026-12-21: Metallicize and Plating block lands at the end of your turn, before attacks. "Block next turn" is unchanged.
    [Fact] public void Metallicize_and_Plating_give_block_at_end_of_turn_and_BlockNextTurn_at_next_turn_start()
    {
        var d = NewDuel(); Resolve(d, L(Pwr(Powers.Metallicize, 3), Pwr(Powers.Plating, 4), Pwr(Powers.BlockNextTurn, 5)), None);
        Assert.Equal(7, d.A().Block);
        d.BeginTurn();
        Assert.Equal(5, d.A().Block);
        Assert.Equal(0, d.A().Get(Powers.BlockNextTurn));
        Assert.Equal(3, d.A().Get(Powers.Metallicize));
    }
}
