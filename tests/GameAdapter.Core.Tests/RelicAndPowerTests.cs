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

public class SecondBatchPowerTests
{
    static Duel New() { var d = new Duel(new Fighter(80), new Fighter(80)); d.BeginTurn(); return d; }
    static Play Self(string p, int n) => new(p, new ApplyPower(PowerTarget.Self, p, n));
    static readonly Play[] None = Array.Empty<Play>();

    [Fact] public void Strength_sap_weakens_only_the_opponents_next_turn()
    {
        var d = New(); d.ResolveTurn(new[] { new Play("shackles", new ApplyPower(PowerTarget.Opponent, Powers.StrengthSap, 4)) }, None);
        d.BeginTurn(); Assert.Equal(-4, d.State[1].Strength);
        d.ResolveTurn(None, new[] { Cards.Strike() }); Assert.Equal(78, d.State[0].Hp);
        Assert.Equal(0, d.State[1].Strength);
    }

    [Fact] public void Temporary_dexterity_helps_this_turns_block_then_leaves()
    {
        var d = New(); d.ResolveTurn(new[] { Self(Powers.TempDexterity, 5), Cards.Defend() }, None);
        Assert.Equal(10, d.State[0].Block); Assert.Equal(0, d.State[0].Dexterity);
    }

    [Fact] public void Blur_keeps_block_for_one_turn_start()
    {
        var d = New(); d.ResolveTurn(new[] { Cards.Defend(), Self(Powers.Blur, 1) }, None);
        d.BeginTurn(); Assert.Equal(5, d.State[0].Block);
        d.BeginTurn(); Assert.Equal(0, d.State[0].Block);
    }

    [Fact] public void Flame_Barrier_reflects_this_turn_only()
    {
        var d = New(); d.ResolveTurn(new[] { Self(Powers.FlameBarrier, 4) }, new[] { Cards.Strike() });
        Assert.Equal(76, d.State[1].Hp); Assert.Equal(0, d.State[0].Get(Powers.FlameBarrier));
    }

    [Fact] public void Envenom_poisons_on_unblocked_hits_and_Regen_heals_down()
    {
        var d = New(); d.ResolveTurn(new[] { Self(Powers.Envenom, 2), Cards.Strike() }, new[] { new Play("hit", new Damage(10)), Self(Powers.Regen, 5) });
        Assert.Equal(2, d.State[1].Poison); Assert.Equal(4, d.State[1].Get(Powers.Regen));
        Assert.Equal(79, d.State[1].Hp);
    }
}
