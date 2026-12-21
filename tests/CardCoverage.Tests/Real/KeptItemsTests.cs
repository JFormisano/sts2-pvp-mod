using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter.Coverage;
using Xunit;

namespace CardCoverage.Tests.Real;

/// <summary>The five items Jacob kept (2026-12-21), plus Helical Dart. Rules from docs/data/v0.111.1-rules.json.</summary>
public class KeptItemsTests : RealPlays
{
    static Play[] Tail => Relics(1, "LIZARD_TAIL");
    static Play[] Strikes(int n) => Enumerable.Repeat(Strike, n).ToArray();

    [Fact] public void Lizard_Tail_revives_at_half_max_HP_once()
    {
        var d = New(); d.State[0].Hp = 6;
        var r = d.ResolveTurn(Tail, new[] { Strike });
        Assert.Equal(DuelOutcome.Ongoing, r.Outcome); Assert.Equal(40, d.State[0].Hp);
        d.BeginTurn(); d.State[0].Hp = 6;
        Assert.Equal(DuelOutcome.Player1Wins, d.ResolveTurn(None, new[] { Strike }).Outcome);
    }

    [Fact] public void Later_hits_in_the_same_turn_still_land_after_the_revive()
    {
        var d = New(); d.State[0].Hp = 6; d.ResolveTurn(Tail, Strikes(2));
        Assert.Equal(34, d.State[0].Hp);
    }

    [Fact] public void Both_dying_with_one_Tail_means_its_holder_wins()
    {
        var d = New(); d.State[0].Hp = 6; d.State[1].Hp = 6;
        var r = d.ResolveTurn(Tail.Append(Strike).ToArray(), new[] { Strike });
        Assert.Equal(DuelOutcome.Player0Wins, r.Outcome); Assert.Equal(40, d.State[0].Hp);
    }

    [Fact] public void Both_dying_with_two_Tails_keeps_the_duel_going()
    {
        var d = New(); d.State[0].Hp = 6; d.State[1].Hp = 6;
        var r = d.ResolveTurn(Tail.Append(Strike).ToArray(), Tail.Append(Strike).ToArray());
        Assert.Equal(DuelOutcome.Ongoing, r.Outcome); Assert.Equal((40, 40), (d.State[0].Hp, d.State[1].Hp));
    }

    [Fact] public void Lizard_Tail_answers_Doom()
    {
        var d = New(); d.State[0].Hp = 10; d.State[0].Set(Powers.Doom, 10);
        Assert.Equal(DuelOutcome.Ongoing, d.ResolveTurn(Tail, None).Outcome); Assert.Equal(40, d.State[0].Hp);
    }

    [Fact] public void Lizard_Tail_answers_a_lethal_Poison_tick()
    {
        var d = New(); d.ResolveTurn(Tail, new[] { C("DEADLY_POISON") });
        d.State[0].Hp = 3; d.BeginTurn(); Assert.Equal(40, d.State[0].Hp);
    }

    [Fact] public void A_used_up_Lizard_Tail_does_nothing() => Assert.Empty(RelicTriggers.For(new[] { "LIZARD_TAIL" }, 1, _ => -1));

    [Fact] public void Beating_Remnant_caps_a_turn_at_20_and_resets()
    {
        var d = New(); d.ResolveTurn(Relics(1, "BEATING_REMNANT"), Strikes(6));
        Assert.Equal(60, d.State[0].Hp);
        d.BeginTurn(); d.ResolveTurn(None, Strikes(6)); Assert.Equal(40, d.State[0].Hp);
    }

    [Fact] public void Beating_Remnant_counts_self_damage_and_Poison()
    {
        var d = New(); d.ResolveTurn(Relics(1, "BEATING_REMNANT"), None);
        d.State[0].Set(Powers.Poison, 18); d.BeginTurn();
        d.ResolveTurn(new[] { C("OFFERING") }, None);
        Assert.Equal(60, d.State[0].Hp);
    }

    [Fact] public void Beating_Remnant_does_not_stop_Doom()
    {
        var d = New(); d.State[0].Hp = 30; d.State[0].Set(Powers.Doom, 30);
        Assert.Equal(DuelOutcome.Player1Wins, d.ResolveTurn(Relics(1, "BEATING_REMNANT"), None).Outcome);
    }

    [Fact] public void Paels_Legion_doubles_one_card_block_then_cools_down_two_turns()
    {
        var d = New(); d.ResolveTurn(Relics(1, "PAELS_LEGION").Concat(new[] { Defend, Defend }).ToArray(), None);
        Assert.Equal(15, d.State[0].Block);
        d.BeginTurn(); d.ResolveTurn(new[] { Defend }, None); Assert.Equal(5, d.State[0].Block);
        d.BeginTurn(); d.ResolveTurn(new[] { Defend }, None); Assert.Equal(10, d.State[0].Block);
    }

    [Fact] public void Paels_Legion_is_not_spent_on_relic_block()
    {
        var d = New(); d.ResolveTurn(Relics(1, "PAELS_LEGION", "ANCHOR").Append(Defend).ToArray(), None);
        Assert.Equal(20, d.State[0].Block);
    }

    // Jacob 2026-12-21: match the base game. A doomed opponent's powered attacks on the owner deal half, before block,
    // and Doom still kills at the end of the turn.
    [Theory]
    [InlineData(0, 74)]    // two Strikes of 3
    [InlineData(1, 79)]    // 3 and 3 into 5 block
    public void Undying_Sigil_halves_a_doomed_opponents_attacks(int defends, int hp)
    {
        var d = New(); d.State[1].Hp = 10; d.State[1].Set(Powers.Doom, 10);
        var r = d.ResolveTurn(Relics(1, "UNDYING_SIGIL").Concat(Enumerable.Repeat(Defend, defends)).ToArray(), Strikes(2));
        Assert.Equal(hp, d.State[0].Hp); Assert.Equal(DuelOutcome.Player0Wins, r.Outcome);
    }

    [Fact] public void Undying_Sigil_does_not_halve_the_owners_own_attacks()
    {
        var d = New(); d.State[1].Hp = 10; d.State[1].Set(Powers.Doom, 10);
        d.ResolveTurn(Relics(1, "UNDYING_SIGIL").Append(Strike).ToArray(), None);
        Assert.Equal(4, d.State[1].Hp);
    }

    [Fact] public void Undying_Sigil_leaves_a_healthy_opponent_alone()
    {
        var d = New(); d.ResolveTurn(Relics(1, "UNDYING_SIGIL"), new[] { Strike });
        Assert.Equal(74, d.State[0].Hp);
    }

    [Fact] public void Helical_Dart_Shivs_give_Dexterity_for_the_turn()
    {
        var d = New(); d.ResolveTurn(Relics(1, "HELICAL_DART").Concat(new[] { C("SHIV"), Defend }).ToArray(), None);
        Assert.Equal(6, d.State[0].Block); Assert.Equal(0, d.State[0].Dexterity);
    }
}
