using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter.Coverage;
using Xunit;

namespace CardCoverage.Tests.Real;

/// <summary>Jacob's rulings of 2026-12-21: Metallicize and Plating block lands at the end of your turn, before attacks land
/// ("block next turn" stays at the next turn start), and area attacks hit only the Necrobinder.</summary>
public class NewRulingsTests : RealPlays
{
    [Fact] public void Plating_blocks_this_turns_attack_and_decays()
    {
        var d = New(); d.ResolveTurn(new[] { C("STONE_ARMOR") }, new[] { Strike });
        Assert.Equal(78, d.State[0].Hp);                      // 6 damage into 4 Plating
        d.BeginTurn(); d.ResolveTurn(None, new[] { Strike });
        Assert.Equal(75, d.State[0].Hp);                      // 3 Plating left
    }

    [Fact] public void Plating_block_does_not_carry_into_the_next_turn()
    {
        var d = New(); d.ResolveTurn(new[] { C("STONE_ARMOR") }, None);
        Assert.Equal(4, d.State[0].Block);
        d.BeginTurn(); Assert.Equal(0, d.State[0].Block);
    }

    [Fact] public void Plating_is_not_counted_by_Body_Slam_played_the_same_turn()
    {
        var body = new Play("BODY_SLAM", new Damage(0, Source: DamageSource.OwnBlock));
        var d = New(); d.ResolveTurn(new[] { C("STONE_ARMOR"), Defend, C("BODY_SLAM") }, None);
        Assert.Equal(75, d.State[1].Hp);
    }

    [Fact] public void Gorget_blocks_on_the_first_turn()
    {
        var d = New(); d.ResolveTurn(Relics(1, "GORGET"), new[] { Strike });
        Assert.Equal(78, d.State[0].Hp);
    }

    [Fact] public void Orichalcum_looks_at_block_before_Plating_arrives()
    {
        var d = New();
        d.ResolveTurn(new[] { C("STONE_ARMOR") }.Concat(Relics(1, "ORICHALCUM")).ToArray(), None);
        Assert.Equal(10, d.State[0].Block);
    }

    [Fact] public void Juggernaut_hits_when_Plating_block_is_gained()
    {
        var d = New(); d.ResolveTurn(new[] { C("JUGGERNAUT"), C("STONE_ARMOR") }, None);
        Assert.Equal(74, d.State[1].Hp);
    }

    [Theory]
    [InlineData("THUNDERCLAP", 4)]
    [InlineData("WHIRLWIND", 5)]
    public void Area_cards_cost_a_guarded_Necrobinder_one_share_only(string card, int damage)
    {
        var d = New(); d.ResolveTurn(new[] { C("BODYGUARD") }, new[] { C(card) });
        Assert.Equal(Math.Max(0, 5 - damage), d.State[0].OstyHp);
        Assert.Equal(80, d.State[0].Hp);
    }
}
