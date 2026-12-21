using Sts2Pvp.DuelCore;
using Xunit;
using static DuelCore.Tests.Unit.Kit;

namespace DuelCore.Tests.Unit;

public class DeathAndDrawTests
{
    [Fact]
    public void One_death_means_the_other_player_wins()
    {
        var d = NewDuel(10, 10); var r = Resolve(d, L(Bludgeon), None);
        Assert.Equal(DuelOutcome.Player0Wins, r.Outcome);
        Assert.Equal(0, d.B().Hp);
    }

    [Fact]
    public void Both_dying_the_same_turn_is_a_draw()
    {
        var d = NewDuel(10, 10); var r = Resolve(d, L(Bludgeon), L(Bludgeon));
        Assert.Equal(DuelOutcome.Draw, r.Outcome);
    }

    [Fact]
    public void A_player_who_dies_mid_chain_still_finishes_their_chain()
    {
        // Alice kills Bob with her first Strike (6 dmg vs 5 HP); Bob's chain still runs fully and kills Alice. Draw.
        var d = NewDuel(10, 5); var r = Resolve(d, L(Strike, Strike), L(Strike, Strike));
        Assert.Equal(DuelOutcome.Draw, r.Outcome);
        Assert.Equal(0, d.A().Hp);
    }

    [Fact]
    public void HP_is_clamped_at_zero_never_negative()
    {
        var d = NewDuel(10, 10); Resolve(d, L(Bludgeon), None);
        Assert.Equal(0, d.B().Hp);
    }

    [Fact]
    public void Surviving_with_1_HP_is_not_death()
    {
        var d = NewDuel(10, 7); var r = Resolve(d, L(Strike), None);
        Assert.Equal(1, d.B().Hp);
        Assert.Equal(DuelOutcome.Ongoing, r.Outcome);
    }

    [Fact]
    public void Block_can_save_a_player_from_lethal_damage()
    {
        var d = NewDuel(10, 10); var r = Resolve(d, None, L(Strike, Strike));
        Assert.Equal(DuelOutcome.Player1Wins, r.Outcome);
        var e = NewDuel(10, 10); var r2 = Resolve(e, L(Defend), L(Strike, Strike));
        Assert.Equal(3, e.A().Hp);
        Assert.Equal(DuelOutcome.Ongoing, r2.Outcome);
    }

    [Fact]
    public void Deaths_in_the_chain_stop_the_turn_before_end_of_turn_effects()
    {
        // Bob dies in step 3. Doom would also have fired at end of turn, but the duel is already decided.
        var d = NewDuel(10, 10);
        d.B().Set(Powers.Doom, 99);
        var r = Resolve(d, L(Strike, Strike), None);
        Assert.Equal(DuelOutcome.Player0Wins, r.Outcome);
    }

    [Fact]
    public void Resolving_after_the_duel_ended_throws()
    {
        var d = NewDuel(10, 10); Resolve(d, L(Bludgeon), None);
        Assert.Throws<InvalidOperationException>(() => Resolve(d, None, None));
        Assert.Throws<InvalidOperationException>(() => d.BeginTurn());
    }

    [Fact]
    public void Resolving_before_the_first_BeginTurn_throws()
    {
        var d = NewDuel(begin: false);
        Assert.Throws<InvalidOperationException>(() => Resolve(d, None, None));
    }

    [Fact]
    public void Null_play_lists_are_treated_as_empty()
    {
        var d = NewDuel();
        d.ResolveTurn(null!, null!);
        Assert.Equal(80, d.A().Hp);
    }

    [Fact]
    public void Heal_never_exceeds_max_HP()
    {
        var d = NewDuel(); d.A().Hp = 70;
        Resolve(d, L(new Play("Heal", new Heal(50))), None);
        Assert.Equal(80, d.A().Hp);
    }
}

public class DoomTests
{
    [Theory]
    [InlineData(30, 30, true)]
    [InlineData(30, 31, true)]
    [InlineData(30, 29, false)]
    [InlineData(1, 1, true)]
    public void Doom_kills_when_HP_is_at_or_below_stacks(int hp, int doom, bool dies)
    {
        var d = NewDuel(); d.B().Hp = hp;
        var r = Resolve(d, L(Doom(doom)), None);
        Assert.Equal(dies ? DuelOutcome.Player0Wins : DuelOutcome.Ongoing, r.Outcome);
        Assert.Equal(dies ? 0 : hp, d.B().Hp);
    }

    [Fact]
    public void Doom_ignores_block()
    {
        var d = NewDuel(); d.B().Hp = 20;
        var r = Resolve(d, L(Doom(20)), L(Defend, Defend, Defend, Defend));
        Assert.Equal(DuelOutcome.Player0Wins, r.Outcome);
    }

    [Fact]
    public void Doom_is_checked_after_attacks_lower_HP_in_the_same_turn()
    {
        var d = NewDuel(); d.B().Hp = 40;
        var r = Resolve(d, L(Doom(20), Strike, Strike, Strike, Strike), None);
        // 40 - 24 = 16 <= 20
        Assert.Equal(DuelOutcome.Player0Wins, r.Outcome);
    }

    [Fact]
    public void Doom_placed_after_the_attacks_in_play_order_is_still_checked_at_end_of_turn()
    {
        var d = NewDuel(); d.B().Hp = 40;
        var r = Resolve(d, L(Strike, Strike, Strike, Strike, Doom(20)), None);
        Assert.Equal(DuelOutcome.Player0Wins, r.Outcome);
    }

    [Fact]
    public void Both_players_doomed_in_the_same_turn_is_a_draw()
    {
        var d = NewDuel(10, 10);
        var r = Resolve(d, L(Doom(10)), L(Doom(10)));
        Assert.Equal(DuelOutcome.Draw, r.Outcome);
    }

    [Fact]
    public void Doom_stacks_accumulate_across_turns()
    {
        var d = NewDuel(); d.B().Hp = 30;
        Turn(d, L(Doom(10)), None);
        Assert.Equal(10, d.B().Doom);
        Assert.Equal(DuelOutcome.Ongoing, d.Outcome);
        var r = Resolve(d, L(Doom(20)), None);
        Assert.Equal(DuelOutcome.Player0Wins, r.Outcome);
    }

    [Fact]
    public void Doom_does_not_tick_down_or_expire()
    {
        var d = NewDuel(); d.B().Hp = 50;
        Turn(d, L(Doom(10)), None); Turn(d, None, None); Turn(d, None, None);
        Assert.Equal(10, d.B().Doom);
    }

    [Fact]
    public void Doom_zero_never_kills_even_at_zero_HP_boundaries()
    {
        var d = NewDuel(); var r = Resolve(d, None, None);
        Assert.Equal(DuelOutcome.Ongoing, r.Outcome);
    }
}

public class PoisonTests
{
    [Fact]
    public void Poison_applied_this_turn_does_not_tick_this_turn()
    {
        var d = NewDuel(); Resolve(d, L(Poison(5)), None);
        Assert.Equal(80, d.B().Hp);
        Assert.Equal(5, d.B().Poison);
    }

    [Fact]
    public void Poison_ticks_at_the_start_of_the_next_turn_and_loses_one_stack()
    {
        var d = NewDuel(); Resolve(d, L(Poison(5)), None); d.BeginTurn();
        Assert.Equal(75, d.B().Hp);
        Assert.Equal(4, d.B().Poison);
    }

    [Fact]
    public void Poison_ignores_block()
    {
        var d = NewDuel(); Resolve(d, L(Poison(5)), L(Defend, Defend)); d.BeginTurn();
        Assert.Equal(75, d.B().Hp);
    }

    [Fact]
    public void Poison_can_kill_at_the_start_of_a_turn()
    {
        var d = NewDuel(); d.B().Hp = 5; Resolve(d, L(Poison(5)), None);
        var r = d.BeginTurn();
        Assert.Equal(DuelOutcome.Player0Wins, r.Outcome);
    }

    [Fact]
    public void Both_poisoned_to_death_at_the_same_time_is_a_draw()
    {
        var d = NewDuel(5, 5); Resolve(d, L(Poison(5)), L(Poison(5)));
        Assert.Equal(DuelOutcome.Draw, d.BeginTurn().Outcome);
    }

    [Fact]
    public void Poison_runs_down_to_zero_and_removes_itself()
    {
        var d = NewDuel(); Resolve(d, L(Poison(5)), None);
        for (int i = 0; i < 5; i++) { d.BeginTurn(); if (i < 4) Resolve(d, None, None); }
        Assert.Equal(80 - 15, d.B().Hp);
        Assert.Equal(0, d.B().Poison);
    }

    [Fact]
    public void Poison_stacks_add_up()
    {
        var d = NewDuel(); Resolve(d, L(Poison(3), Poison(4)), None);
        Assert.Equal(7, d.B().Poison);
    }
}
