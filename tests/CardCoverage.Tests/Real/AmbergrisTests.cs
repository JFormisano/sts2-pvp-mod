using Sts2Pvp.DuelCore;
using Xunit;

namespace CardCoverage.Tests.Real;

/// <summary>Ambergris: heal, then one extra turn alone while the opponent keeps their block. Nothing here depends on WHEN the
/// extra turn comes (after this turn or the next), which is not settled.</summary>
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
}
