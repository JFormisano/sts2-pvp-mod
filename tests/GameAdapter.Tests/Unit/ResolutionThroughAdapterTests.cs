using GameAdapter.Tests.Support;

namespace GameAdapter.Tests.Unit;

/// <summary>The agreed resolution rules, driven through the adapter (cards -> commands -> mapper -> engine), not through the engine directly.</summary>
public class ResolutionThroughAdapterTests
{
    static IAdapterSession Duel() => Fx.Started();

    [Fact]
    public void Both_chains_run_side_by_side()
    {
        var a = Duel(); a.PlayTurn(new[] { "Strike" }, new[] { "Strike", "Strike" });
        Assert.Equal((68, 74), (a.Hp(0), a.Hp(1)));
    }

    [Fact]
    public void Block_comes_first_so_defend_played_after_strike_still_protects()
    {
        var a = Duel(); a.PlayTurn(new[] { "Strike" }, new[] { "Strike", "Defend" });
        Assert.Equal((74, 79), (a.Hp(0), a.Hp(1)));   // B's Defend (5) takes the edge off A's Strike (6) although played second
    }

    [Fact]
    public void Defend_blocks_the_opponents_strike_regardless_of_play_order()
    {
        var a = Duel(); a.PlayTurn(new[] { "Defend" }, new[] { "Strike" });   // A defends, B strikes: 6 - 5 = 1 through
        Assert.Equal(79, a.Hp(0));
        var b = Duel(); b.PlayTurn(new[] { "Strike" }, new[] { "Defend" });   // mirrored
        Assert.Equal(79, b.Hp(1));
    }

    [Fact]
    public void Inflame_before_strike_boosts_it_this_turn()
    {
        var a = Duel(); a.PlayTurn(new[] { "Inflame", "Strike" }, Array.Empty<string>());
        Assert.Equal(72, a.Hp(1));
        Assert.Equal(2, a.Pow(0, "Strength"));
    }

    [Fact]
    public void Inflame_after_strike_still_boosts_it_because_self_powers_resolve_first()
    {
        var a = Duel(); a.PlayTurn(new[] { "Strike", "Inflame" }, Array.Empty<string>());
        Assert.Equal(72, a.Hp(1));
    }

    [Fact]
    public void Body_slam_uses_the_block_gained_this_turn()
    {
        var a = Duel(); a.PlayTurn(new[] { "Body Slam", "Defend", "Defend" }, Array.Empty<string>());
        Assert.Equal(70, a.Hp(1));
    }

    [Fact]
    public void Bash_then_strike_gets_vulnerable_on_the_strike_but_strike_then_bash_does_not()
    {
        var a = Duel(); a.PlayTurn(new[] { "Bash", "Strike" }, Array.Empty<string>());
        Assert.Equal(80 - 8 - 9, a.Hp(1));
        var b = Duel(); b.PlayTurn(new[] { "Strike", "Bash" }, Array.Empty<string>());
        Assert.Equal(80 - 6 - 8, b.Hp(1));
        Assert.Equal(2, b.Pow(1, "Vulnerable") + 0);
    }

    [Fact]
    public void Weak_put_on_you_this_turn_does_not_shrink_your_attack_until_next_turn()
    {
        var a = Duel(); a.PlayTurn(new[] { "Neutralize" }, new[] { "Strike" });   // A: 3 damage + Weak 1 on B. B's Strike is still a full 6
        Assert.Equal((74, 77), (a.Hp(0), a.Hp(1)));
        Assert.Equal(1, a.Pow(1, "Weak"));
    }

    [Fact]
    public void Weak_shrinks_attacks_from_the_next_turn_on()
    {
        var a = Duel(); a.PlayTurn(new[] { "Leg Sweep" }, Array.Empty<string>());   // B now has Weak 2
        a.PlayTurn(Array.Empty<string>(), new[] { "Strike" });                      // 6 * 0.75 = 4.5 -> 4
        Assert.Equal(76, a.Hp(0));
    }

    [Fact]
    public void Both_players_dead_in_the_same_resolution_is_a_draw()
    {
        var a = Duel(); a.DebugSetHp(0, 6); a.DebugSetHp(1, 6);
        a.PlayTurn(new[] { "Strike" }, new[] { "Strike" });
        Assert.Equal(DuelResult.Draw, a.Result); Assert.Equal(Screen.Over, a.Screen);
    }

    [Fact]
    public void One_player_dead_means_the_other_wins()
    {
        var a = Duel(); a.DebugSetHp(0, 6); a.PlayTurn(Array.Empty<string>(), new[] { "Strike" });
        Assert.Equal(DuelResult.Seat1Wins, a.Result);
    }

    [Fact]
    public void Self_hp_loss_can_kill_you()
    {
        var a = Duel(); a.DebugSetHp(0, 6);
        a.PlayTurn(new[] { "Offering" }, Array.Empty<string>());
        Assert.Equal(DuelResult.Seat1Wins, a.Result);
    }

    [Fact]
    public void Self_hp_loss_and_a_killing_strike_in_the_same_turn_is_a_draw()
    {
        var a = Duel(); a.DebugSetHp(0, 6); a.DebugSetHp(1, 6);
        a.PlayTurn(new[] { "Offering", "Strike" }, Array.Empty<string>());
        Assert.Equal(DuelResult.Draw, a.Result);
    }

    [Fact]
    public void Doom_kills_at_end_of_turn_when_hp_is_at_or_below_the_stacks_and_block_does_not_help()
    {
        var a = Duel(); a.DebugSetHp(1, 20);
        a.PlayTurn(new[] { "Doom 30" }, new[] { "Defend", "Defend" });
        Assert.Equal(DuelResult.Seat0Wins, a.Result);
    }

    [Fact]
    public void Doom_does_not_kill_above_the_threshold()
    {
        var a = Duel(); a.PlayTurn(new[] { "Doom 30" }, Array.Empty<string>());
        Assert.Equal(DuelResult.Ongoing, a.Result); Assert.Equal(30, a.Pow(1, "Doom"));
    }

    [Fact]
    public void Poison_ticks_at_the_start_of_the_next_turn()
    {
        var a = Duel(); a.PlayTurn(new[] { "Deadly Poison" }, Array.Empty<string>());
        Assert.Equal(75, a.Hp(1)); Assert.Equal(4, a.Pow(1, "Poison"));
    }

    // ------------------------------------------------------------------ Osty
    [Fact]
    public void Osty_soaks_unblocked_card_damage_for_the_owner()
    {
        var a = Duel(); a.DebugSetOsty(1, 20);
        a.PlayTurn(new[] { "Strike" }, Array.Empty<string>());
        Assert.Equal(80, a.Hp(1)); Assert.Equal(14, a.View(1).Self.OstyHp);
    }

    [Fact]
    public void Area_attack_hits_osty_and_the_owners_share_is_soaked_too()
    {
        var a = Duel(); a.DebugSetOsty(1, 20);
        a.PlayTurn(new[] { "Quake" }, Array.Empty<string>());
        Assert.Equal(80, a.Hp(1)); Assert.Equal(10, a.View(1).Self.OstyHp);
    }

    // ------------------------------------------------------------------ sudden death
    [Theory]
    [InlineData(14, 74, 80)]    // normal damage, no HP loss
    [InlineData(15, 63, 75)]    // strike doubled to 12, then 5 HP loss each
    [InlineData(16, 68, 80)]    // doubled only
    [InlineData(18, 58, 70)]    // doubled strike and 10 HP loss
    [InlineData(21, 53, 65)]    // 15 HP loss
    public void Sudden_death_doubles_card_damage_and_drains_every_third_turn(int turn, int bHp, int aHp)
    {
        var a = Duel(); a.DebugSetTurn(turn);
        a.PlayTurn(new[] { "Strike" }, Array.Empty<string>());
        Assert.Equal((bHp, aHp), (a.Hp(1), a.Hp(0)));
    }

    [Fact]
    public void Sudden_death_hp_loss_ignores_block()
    {
        var a = Duel(); a.DebugSetTurn(15);
        a.PlayTurn(new[] { "Defend", "Defend" }, Array.Empty<string>());
        Assert.Equal(75, a.Hp(0));
    }

    [Fact]
    public void Poison_is_not_doubled_in_sudden_death()
    {
        var a = Duel(); a.DebugSetTurn(14); a.PlayTurn(new[] { "Deadly Poison" }, Array.Empty<string>()); // turn 15 starts: poison 5 once
        Assert.Equal(75, a.Hp(1));
    }
}
