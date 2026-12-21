using GameAdapter.Tests.Support;

namespace GameAdapter.Tests.Unit;

/// <summary>M2: two players at one keyboard. Planning is hidden, the keyboard is handed over, resolution runs once both ended.</summary>
public class HotSeatFlowTests
{
    [Fact]
    public void Duel_starts_on_turn_1_at_full_max_hp_with_a_handoff_to_seat_0()
    {
        var a = Fx.Started(new SessionSetup(MaxHp0: 80, MaxHp1: 70, RunHp0: 12, RunHp1: 30));
        Assert.Equal(1, a.Turn); Assert.Equal(Screen.Handoff, a.Screen); Assert.Equal(0, a.ActiveSeat);
        Assert.Equal(DuelResult.Ongoing, a.Result);
        Assert.Equal((80, 80), (a.View(0).Self.Hp, a.View(0).Self.MaxHp));
        Assert.Equal((70, 70), (a.View(1).Self.Hp, a.View(1).Self.MaxHp));
    }

    [Fact]
    public void Each_player_draws_five_cards_and_has_three_energy_when_planning_starts()
    {
        var a = Fx.Started(); a.ConfirmHandoff();
        var v = a.View(0);
        Assert.Equal(Screen.Planning, v.Screen); Assert.Equal(5, v.Hand.Count); Assert.Equal(3, v.Energy);
        a.EndTurn(0); a.ConfirmHandoff();
        Assert.Equal(5, a.View(1).Hand.Count); Assert.Equal(3, a.View(1).Energy);
    }

    [Fact]
    public void Ironclad_first_two_hands_are_exactly_the_starter_deck()
    {
        var a = Fx.Started(); var seen = new List<string>();
        for (int t = 0; t < 2; t++)
        {
            a.ConfirmHandoff(); seen.AddRange(a.View(0).Hand);
            a.EndTurn(0); a.ConfirmHandoff(); a.EndTurn(1);
        }
        Assert.Equal(5, seen.Count(c => c == "Strike")); Assert.Equal(4, seen.Count(c => c == "Defend")); Assert.Equal(1, seen.Count(c => c == "Bash"));
        Assert.Equal(10, seen.Count);
    }

    [Fact]
    public void Silent_hands_only_hold_silent_starter_cards()
    {
        var a = Fx.Started(new SessionSetup(Class0: PlayerClass.Silent, Class1: PlayerClass.Silent)); a.ConfirmHandoff();
        Assert.All(a.View(0).Hand, c => Assert.Contains(c, new[] { "Strike", "Defend", "Neutralize", "Survivor" }));
    }

    [Fact]
    public void Same_seed_deals_the_same_hands_and_different_seeds_may_differ()
    {
        var x = Fx.Started(new SessionSetup(Seed: 7)); var y = Fx.Started(new SessionSetup(Seed: 7));
        x.ConfirmHandoff(); y.ConfirmHandoff();
        Assert.Equal(x.View(0).Hand, y.View(0).Hand);
    }

    // ------------------------------------------------------------------ hidden planning
    [Fact]
    public void Handoff_screen_shows_no_hand_and_no_plays_to_anyone()
    {
        var a = Fx.Started(); a.ConfirmHandoff(); a.Play(0, a.View(0).Hand[0]); a.EndTurn(0);
        Assert.Equal(Screen.Handoff, a.Screen);
        foreach (var s in new[] { 0, 1 })
        {
            Assert.Empty(a.View(s).Hand); Assert.Empty(a.View(s).OwnQueuedPlays); Assert.Empty(a.View(s).OpponentPlaysVisible);
        }
    }

    [Fact]
    public void Second_player_cannot_see_the_first_players_plays_or_their_effects()
    {
        var a = Fx.Started();
        a.DebugSetHand(0, "Strike", "Strike", "Bash"); a.DebugSetEnergy(0, 9);
        a.ConfirmHandoff(); a.Play(0, "Strike"); a.Play(0, "Bash"); a.EndTurn(0); a.ConfirmHandoff();
        var v = a.View(1);
        Assert.Empty(v.OpponentPlaysVisible); Assert.Empty(v.OwnQueuedPlays);
        Assert.Equal(80, v.SelfPreview.Hp); Assert.Equal(80, v.Self.Hp);   // seat 1 sees nothing of seat 0's plan
        Assert.Empty(v.SelfPreview.Powers);                                  // no Vulnerable on me in my own preview
    }

    [Fact]
    public void Only_the_active_seat_may_play_and_only_while_planning()
    {
        var a = Fx.Started();
        Assert.False(a.Play(0, "Strike").Accepted);                    // handoff screen up
        a.ConfirmHandoff();
        a.DebugSetHand(1, "Strike");
        Assert.False(a.Play(1, "Strike").Accepted);                    // not seat 1's turn to plan yet
        a.DebugSetHand(0, "Strike"); Assert.True(a.Play(0, "Strike").Accepted);
        a.EndTurn(0);
        a.DebugSetHand(0, "Strike"); Assert.False(a.Play(0, "Strike").Accepted); // already ended
    }

    // ------------------------------------------------------------------ playing cards
    [Fact]
    public void Playing_a_card_spends_energy_removes_it_from_hand_and_queues_it()
    {
        var a = Fx.Started(); a.DebugSetHand(0, "Strike", "Defend", "Bash"); a.ConfirmHandoff();
        Assert.True(a.Play(0, "Bash").Accepted);
        var v = a.View(0);
        Assert.Equal(1, v.Energy); Assert.DoesNotContain("Bash", v.Hand); Assert.Equal(new[] { "Bash" }, v.OwnQueuedPlays);
    }

    [Fact]
    public void Card_that_costs_too_much_or_is_not_in_hand_is_refused_without_changing_anything()
    {
        var a = Fx.Started(); a.DebugSetHand(0, "Bash", "Strike"); a.DebugSetEnergy(0, 1); a.ConfirmHandoff();
        var before = a.View(0);
        Assert.False(a.Play(0, "Bash").Accepted);        // cost 2, energy 1
        Assert.False(a.Play(0, "Defend").Accepted);      // not in hand
        var after = a.View(0);
        Assert.Equal(before.Energy, after.Energy); Assert.Equal(before.Hand, after.Hand); Assert.Empty(after.OwnQueuedPlays);
        Assert.Equal((before.OpponentPreview.Hp, before.OpponentPreview.Block), (after.OpponentPreview.Hp, after.OpponentPreview.Block));
    }

    [Fact]
    public void Card_the_mapper_rejects_is_refused_and_leaves_the_hand_alone()
    {
        var a = Fx.Started(); a.DebugSetHand(0, "Mystery"); a.ConfirmHandoff();
        var r = a.Play(0, "Mystery");
        Assert.False(r.Accepted); Assert.False(string.IsNullOrWhiteSpace(r.Reason));
        Assert.Contains("Mystery", a.View(0).Hand); Assert.Equal(3, a.View(0).Energy); Assert.Empty(a.View(0).OwnQueuedPlays);
    }

    // ------------------------------------------------------------------ now vs later
    [Fact]
    public void Board_effects_wait_for_resolution_but_the_preview_shows_them()
    {
        var a = Fx.Started(); a.DebugSetHand(0, "Strike", "Defend"); a.ConfirmHandoff();
        a.Play(0, "Strike"); a.Play(0, "Defend");
        var v = a.View(0);
        Assert.Equal(80, v.Self.Hp); Assert.Equal(0, v.Self.Block);             // live board untouched
        Assert.Equal(5, v.SelfPreview.Block);                                    // preview applies my own plays
        Assert.Equal(74, v.OpponentPreview.Hp);
        Assert.Equal(80, a.View(1).Self.Hp);                                     // the real opponent is untouched
    }

    [Fact]
    public void Offering_draws_and_gives_energy_right_away_but_hp_loss_waits()
    {
        var a = Fx.Started(); a.DebugSetHand(0, "Offering"); a.ConfirmHandoff();
        a.Play(0, "Offering");
        var v = a.View(0);
        Assert.Equal(5, v.Energy); Assert.Equal(3, v.Hand.Count);               // 3 + 2 energy, 3 cards drawn
        Assert.Equal(80, v.Self.Hp); Assert.Equal(74, v.SelfPreview.Hp);
    }

    [Fact]
    public void Preview_never_contains_the_real_opponents_plays()
    {
        var a = Fx.Started(); a.DebugSetHand(0, "Strike"); a.DebugSetHand(1, "Strike", "Defend"); a.ConfirmHandoff();
        a.Play(0, "Strike"); a.EndTurn(0); a.ConfirmHandoff(); a.Play(1, "Strike"); a.Play(1, "Defend");
        Assert.Equal(74, a.View(0).OpponentPreview.Hp);  // seat 0's preview still shows only seat 0's own Strike
        Assert.Equal(0, a.View(0).OpponentPreview.Block);
        Assert.Equal(74, a.View(1).OpponentPreview.Hp);  // seat 1 previewing seat 0: only seat 1's Strike
    }

    [Fact]
    public void Opponent_always_counts_as_intending_to_attack()
    {
        var a = Fx.Started(); a.ConfirmHandoff();
        Assert.True(a.View(0).OpponentIntendsToAttack); Assert.True(a.View(1).OpponentIntendsToAttack);
    }

    [Fact]
    public void Potion_is_free_and_queued_in_play_order_with_cards()
    {
        var a = Fx.Started(); a.DebugSetHand(0, "Strike"); a.ConfirmHandoff();
        a.Play(0, "Strike"); Assert.True(a.UsePotion(0, "Fire Potion").Accepted);
        Assert.Equal(new[] { "Strike", "Fire Potion" }, a.View(0).OwnQueuedPlays);
        Assert.Equal(2, a.View(0).Energy);                                       // potion cost no energy
        Assert.Equal(54, a.View(0).OpponentPreview.Hp);
    }

    // ------------------------------------------------------------------ turn flow
    [Fact]
    public void Resolution_runs_once_after_both_ended_then_the_next_turn_starts_with_a_handoff_to_seat_0()
    {
        var a = Fx.Started(); a.PlayTurn(new[] { "Strike" }, new[] { "Strike" });
        Assert.NotNull(a.LastResolution); Assert.Equal(1, a.LastResolution!.Turn);
        Assert.Equal(2, a.Turn); Assert.Equal(Screen.Handoff, a.Screen); Assert.Equal(0, a.ActiveSeat);
        Assert.Equal((74, 74), (a.Hp(0), a.Hp(1)));
        a.ConfirmHandoff();
        Assert.Equal(5, a.View(0).Hand.Count); Assert.Equal(3, a.View(0).Energy); Assert.Empty(a.View(0).OwnQueuedPlays);
    }

    [Fact]
    public void Resolution_does_not_run_while_only_one_player_has_ended()
    {
        var a = Fx.Started(); a.DebugSetHand(0, "Strike"); a.ConfirmHandoff(); a.Play(0, "Strike"); a.EndTurn(0);
        Assert.Null(a.LastResolution); Assert.Equal(80, a.Hp(1));
    }

    [Fact]
    public void Block_clears_at_the_start_of_the_next_turn()
    {
        var a = Fx.Started(); a.PlayTurn(new[] { "Defend" }, Array.Empty<string>());
        Assert.Equal(0, a.View(0).Self.Block);
    }

    [Fact]
    public void Ended_duel_refuses_further_input()
    {
        var a = Fx.Started(); a.DebugSetHp(1, 5); a.PlayTurn(new[] { "Strike" }, Array.Empty<string>());
        Assert.Equal(Screen.Over, a.Screen); Assert.Equal(DuelResult.Seat0Wins, a.Result);
        a.DebugSetHand(0, "Strike"); Assert.False(a.Play(0, "Strike").Accepted);
    }

    [Fact]
    public void Duel_damage_does_not_carry_back_into_the_run()
    {
        var a = Fx.Started(new SessionSetup(RunHp0: 33, RunHp1: 41)); a.DebugSetHp(1, 5);
        a.PlayTurn(new[] { "Strike" }, Array.Empty<string>());
        Assert.Equal(33, a.RunHpAfterDuel(0)); Assert.Equal(41, a.RunHpAfterDuel(1));
    }

    [Fact]
    public void Equal_plays_give_equal_state_hashes_and_different_plays_do_not()
    {
        var x = Fx.Started(); var y = Fx.Started(); var z = Fx.Started();
        x.PlayTurn(new[] { "Strike" }, new[] { "Defend" }); y.PlayTurn(new[] { "Strike" }, new[] { "Defend" }); z.PlayTurn(new[] { "Defend" }, new[] { "Defend" });
        Assert.Equal(x.StateHash(), y.StateHash()); Assert.NotEqual(x.StateHash(), z.StateHash());
        Assert.Equal(x.LastResolution!.StateHash, y.LastResolution!.StateHash);
    }
}
