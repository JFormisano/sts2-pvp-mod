using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.GameAdapter.Coverage;
using Xunit;

namespace GameAdapter.Core.Tests;

public class RelicAndPowerTests
{
    static Duel New() { var d = new Duel(new Fighter(80), new Fighter(80)); d.BeginTurn(); return d; }
    static Play[] Relics(int turn, params string[] ids) => RelicTriggers.For(ids, turn).ToArray();
    static readonly Play[] None = Array.Empty<Play>();

    [Fact] public void Anchor_blocks_on_turn_one_only()
    {
        var d = New(); d.ResolveTurn(Relics(1, "ANCHOR"), None);
        Assert.Equal(10, d.State[0].Block);
        Assert.Empty(Relics(2, "ANCHOR"));
    }

    [Fact] public void Stone_dexterity_counts_for_the_same_turns_block()
    {
        var d = New(); d.ResolveTurn(Relics(1, "ODDLY_SMOOTH_STONE").Append(Cards.Defend()).ToArray(), None);
        Assert.Equal(6, d.State[0].Block);
    }

    [Fact] public void Marbles_make_the_turn_one_attack_hit_harder()
    {
        var d = New(); d.ResolveTurn(Relics(1, "BAG_OF_MARBLES").Append(Cards.Strike()).ToArray(), None);
        Assert.Equal(71, d.State[1].Hp);
    }

    [Fact] public void Hourglass_damage_ignores_strength()
    {
        var d = New(); d.ResolveTurn(Relics(1, "VAJRA", "MERCURY_HOURGLASS"), None);
        Assert.Equal(77, d.State[1].Hp);
    }

    [Fact] public void A_relic_play_survives_the_network_codec()
    {
        var play = Relics(1, "ANCHOR")[0];
        var back = PlayCodec.FromItem(PlayCodec.ToItem(play));
        Assert.True(back.TurnStart);
        Assert.Equal(play.Effects, back.Effects);
    }

    [Fact] public void Demon_Form_Noxious_Fumes_and_Wraith_Form_act_each_turn()
    {
        var d = New();
        d.ResolveTurn(new[] { new Play("p", new ApplyPower(PowerTarget.Self, Powers.DemonForm, 3),
            new ApplyPower(PowerTarget.Self, Powers.NoxiousFumes, 2), new ApplyPower(PowerTarget.Self, Powers.WraithForm, 1)) }, None);
        d.BeginTurn();
        Assert.Equal(3, d.State[0].Strength); Assert.Equal(-1, d.State[0].Dexterity); Assert.Equal(2, d.State[1].Poison);
        d.BeginTurn();
        Assert.Equal(6, d.State[0].Strength); Assert.Equal(78, d.State[1].Hp); Assert.Equal(3, d.State[1].Poison);
    }

    [Fact] public void Flex_potion_strength_lasts_one_turn()
    {
        var d = New(); d.ResolveTurn(new[] { new Play("flex", new ApplyPower(PowerTarget.Self, Powers.FlexPotion, 5)), Cards.Strike() }, None);
        Assert.Equal(69, d.State[1].Hp); Assert.Equal(0, d.State[0].Strength);
    }
}
