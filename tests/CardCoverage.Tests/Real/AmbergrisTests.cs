using Sts2Pvp.DuelCore;
using Xunit;

namespace CardCoverage.Tests.Real;

/// <summary>Ambergris: heal, then one extra turn alone right after the turn you drink it (Jacob 2026-12-21, as the base game),
/// while the opponent waits and keeps their block. Weak and Vulnerable don't tick down between the two turns.</summary>
public class AmbergrisTests : SessionPlays
{
    static Play Amber => Potion("AMBERGRIS");

    /// <summary>Plays quiet turns and reports who takes each extra turn that comes up.</summary>
    static List<(bool, bool)> Extras(Play[] a, Play[] b, int turns = 5)
    {
        var s = Start(); var extras = new List<(bool, bool)>();
        Turn(s, a, b);
        for (int i = 0; i < turns; i++)
        {
            s.Continue();
            if (s.State.IsExtraTurn) extras.Add((s.State.Takes(0), s.State.Takes(1)));
            Turn(s, None, None);
        }
        return extras;
    }

    [Fact] public void One_Ambergris_gives_one_turn_to_the_drinker_alone() => Assert.Equal(new[] { (true, false) }, Extras(new[] { Amber }, None));
    [Fact] public void Player_two_can_be_the_one_who_takes_it() => Assert.Equal(new[] { (false, true) }, Extras(None, new[] { Amber }));
    [Fact] public void Both_drinking_together_share_one_extra_turn() => Assert.Equal(new[] { (true, true) }, Extras(new[] { Amber }, new[] { Amber }));
    [Fact] public void Two_Ambergris_give_two_turns() => Assert.Equal(new[] { (true, false), (true, false) }, Extras(new[] { Amber, Amber }, None));

    static void ToExtraTurn(Sts2Pvp.GameAdapter.HotSeatSession s)
    {
        for (int i = 0; i < 4; i++)
        {
            s.Continue();
            if (s.State.IsExtraTurn) return;
            Turn(s, None, None);
        }
        Assert.Fail("no extra turn came");
    }

    [Fact] public void Drinking_during_the_extra_turn_gives_another()
    {
        var s = Start(); Turn(s, new[] { Amber }, None); ToExtraTurn(s);
        Turn(s, new[] { Amber }, None); ToExtraTurn(s);
        Assert.True(s.State.Takes(0)); Assert.False(s.State.Takes(1));
    }

    [Fact] public void The_waiting_player_keeps_block_and_takes_no_Poison_tick()
    {
        var s = Start(); Turn(s, new[] { Amber }, None);
        // Put block and Poison on the waiter as the extra turn is about to start.
        for (int i = 0; i < 4 && !s.State.ExtraNext(0); i++) { s.Continue(); Turn(s, None, None); }
        s.State[1].Block = 9; s.State[1].Set(Powers.Poison, 3); s.State[0].Block = 4;
        s.Continue();
        Assert.True(s.State.IsExtraTurn);
        Assert.Equal((9, 80, 0), (s.State[1].Block, s.State[1].Hp, s.State[0].Block));
    }

    [Fact] public void The_drinker_can_attack_the_waiter_in_the_extra_turn()
    {
        var s = Start(); Turn(s, new[] { Amber }, None); ToExtraTurn(s);
        Turn(s, new[] { Strike }, None);
        Assert.Equal(74, s.State[1].Hp);
    }

    [Fact] public void Ambergris_heals_half_of_max_HP()
    {
        var s = Start(); s.State[0].Hp = 10; Turn(s, new[] { Amber }, None);
        Assert.Equal(50, s.State[0].Hp);
    }

    [Fact] public void The_extra_turn_comes_right_after_the_drink_turn()
    {
        var s = Start(); Turn(s, new[] { Amber }, None); s.Continue();
        Assert.True(s.State.IsExtraTurn); Assert.True(s.State.Takes(0)); Assert.False(s.State.Takes(1));
    }

    [Fact] public void The_turn_after_the_extra_turn_is_normal()
    {
        var s = Start(); Turn(s, new[] { Amber }, None); Turn(s, None, None); s.Continue();
        Assert.False(s.State.IsExtraTurn);
    }

    [Fact] public void The_waiter_keeps_the_block_from_the_drink_turn_and_the_drinker_does_not()
    {
        var s = Start(); Turn(s, new[] { Amber, Defend }, new[] { Defend }); s.Continue();
        Assert.Equal((0, 5), (s.State[0].Block, s.State[1].Block));
    }

    [Theory]
    [InlineData(true, 76)]     // drinker's Weak: Strike deals 4
    [InlineData(false, 71)]    // waiter's Vulnerable: Strike deals 9
    public void Weak_and_Vulnerable_do_not_tick_between_the_two_turns(bool weakOnDrinker, int waiterHp)
    {
        var s = Start();
        if (weakOnDrinker) s.State[0].Set(Powers.Weak, 1); else s.State[1].Set(Powers.Vulnerable, 1);
        Turn(s, new[] { Amber }, None); Turn(s, new[] { Strike }, None);
        Assert.Equal(waiterHp, s.State[1].Hp);
    }

    [Fact] public void The_drinkers_Poison_ticks_again_at_the_extra_turn_start()
    {
        var s = Start(); s.State[0].Set(Powers.Poison, 5); Turn(s, new[] { Amber }, None);
        int before = s.State[0].Hp; s.Continue();
        Assert.Equal(before - s.State[0].Poison - 1, s.State[0].Hp);
    }
}
