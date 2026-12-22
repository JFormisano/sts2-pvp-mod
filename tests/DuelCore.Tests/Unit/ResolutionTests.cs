using Sts2Pvp.DuelCore;
using Xunit;
using static DuelCore.Tests.Unit.Kit;

namespace DuelCore.Tests.Unit;

public class ResolutionOrderTests
{
    [Fact]
    public void Block_is_applied_before_attacks_regardless_of_play_order()
    {
        var d1 = NewDuel(); Resolve(d1, L(Defend, Defend), L(Strike));
        var d2 = NewDuel(); Resolve(d2, L(Defend, Defend), L(Strike));
        Assert.Equal(80, d1.A().Hp);
        Assert.Equal(4, d1.A().Block);
    }

    [Fact]
    public void Attack_overflowing_block_hurts_by_the_excess()
    {
        var d = NewDuel(); Resolve(d, L(Defend), L(Bludgeon));
        Assert.Equal(80 - 27, d.A().Hp);
        Assert.Equal(0, d.A().Block);
    }

    [Fact]
    public void Self_powers_resolve_before_the_attack_chain_even_if_played_after()
    {
        var d = NewDuel(); Resolve(d, L(Strike, Inflame), None);
        Assert.Equal(72, d.B().Hp);
    }

    [Fact]
    public void Dexterity_counts_for_block_played_after_it_and_not_before()
    {
        var after = NewDuel(); Resolve(after, L(Pwr(Powers.Dexterity, 3), Defend), None);
        Assert.Equal(8, after.A().Block);
        Assert.Equal(3, after.A().Dexterity);

        var before = NewDuel(); Resolve(before, L(Defend, Pwr(Powers.Dexterity, 3)), None);
        Assert.Equal(5, before.A().Block);
        Assert.Equal(3, before.A().Dexterity);
    }

    [Fact]
    public void Dexterity_lost_counts_for_block_played_after_it()
    {
        var d = NewDuel(); Resolve(d, L(Defend, Pwr(Powers.Dexterity, -2), Defend), None);
        Assert.Equal(5 + 3, d.A().Block);
        Assert.Equal(-2, d.A().Dexterity);
    }

    [Fact]
    public void Temporary_dexterity_counts_for_later_block_only_and_is_gone_next_turn()
    {
        var d = NewDuel(); Resolve(d, L(Defend, Pwr(Powers.TempDexterity, 3), Defend), None);
        Assert.Equal(5 + 8, d.A().Block);
        Assert.Equal(0, d.A().Dexterity);
    }

    [Fact]
    public void Planning_preview_uses_the_same_Dexterity_order()
    {
        var plays = L(Defend, Pwr(Powers.Dexterity, 2), Defend);
        var d = NewDuel(); d.BeginTurn();
        var preview = new OpponentPreview(d.State, 0, d.Rules);
        foreach (var play in plays) preview.Add(play);
        Assert.Equal(5 + 7, preview.Self.Block);
    }

    [Fact]
    public void Both_chains_run_and_neither_player_is_first()
    {
        var d = NewDuel(); Resolve(d, L(Strike), L(Strike));
        Assert.Equal(74, d.A().Hp); Assert.Equal(74, d.B().Hp);
        Assert.Equal(DuelOutcome.Ongoing, d.Outcome);
    }

    [Fact]
    public void Body_Slam_uses_block_after_block_and_self_steps()
    {
        var d = NewDuel(); Resolve(d, L(BodySlam, Defend, Defend), None);
        Assert.Equal(70, d.B().Hp);
    }

    [Fact]
    public void Body_Slam_with_no_block_does_nothing()
    {
        var d = NewDuel(); Resolve(d, L(BodySlam), None);
        Assert.Equal(80, d.B().Hp);
    }

    [Fact]
    public void Self_HP_loss_happens_before_attacks_and_ignores_block()
    {
        var d = NewDuel(10, 10); Resolve(d, L(Defend, Offering), L(Strike));
        // Offering: 10 -> 4. Strike 6 vs block 5 -> 1 through -> 3
        Assert.Equal(3, d.A().Hp);
    }

    [Fact]
    public void Self_HP_loss_can_be_what_kills_with_an_attack()
    {
        var d = NewDuel(10, 10); Resolve(d, L(Offering), L(Strike));
        Assert.Equal(0, d.A().Hp);
        Assert.Equal(DuelOutcome.Player1Wins, d.Outcome);
    }

    [Fact]
    public void Empty_turn_changes_nothing()
    {
        var d = NewDuel(); var before = d.StateHash; Resolve(d, None, None);
        Assert.Equal(80, d.A().Hp); Assert.Equal(80, d.B().Hp);
        Assert.Equal(before, d.StateHash);
    }
}

public class ChainTests
{
    [Fact]
    public void Bash_deals_damage_then_applies_Vulnerable()
    {
        var d = NewDuel(); Resolve(d, L(Bash), None);
        Assert.Equal(72, d.B().Hp);
        Assert.Equal(2, d.B().Vulnerable);
    }

    [Fact]
    public void Bash_then_Strike_boosts_Strike_only()
    {
        var d = NewDuel(); Resolve(d, L(Bash, Strike), None);
        Assert.Equal(80 - 8 - 9, d.B().Hp);
    }

    [Fact]
    public void Strike_then_Bash_boosts_nothing()
    {
        var d = NewDuel(); Resolve(d, L(Strike, Bash), None);
        Assert.Equal(80 - 6 - 8, d.B().Hp);
    }

    [Theory]
    [InlineData("S,B,S", 57)]   // 6 + 8 + 9
    [InlineData("S,S,B", 60)]   // 6 + 6 + 8
    [InlineData("B,S,S", 54)]   // 8 + 9 + 9
    [InlineData("T,S,S", 62)]   // Trip: 9 + 9
    [InlineData("S,T,S", 65)]   // 6 + 9
    [InlineData("S,S,T", 68)]   // 6 + 6
    public void Play_order_decides_what_gets_boosted(string order, int expectedHp)
    {
        var plays = order.Split(',').Select(c => c switch { "S" => Strike, "B" => Bash, "T" => Trip, _ => throw new ArgumentException(c) }).ToArray();
        var d = NewDuel(); Resolve(d, plays, None);
        Assert.Equal(expectedHp, d.B().Hp);
    }

    [Fact]
    public void Debuff_you_apply_does_not_boost_the_opponents_hits_against_you()
    {
        var d = NewDuel(); Resolve(d, L(Bash), L(Strike));
        Assert.Equal(74, d.A().Hp);
    }

    [Fact]
    public void Vulnerable_on_you_boosts_the_opponents_hits_from_next_turn()
    {
        var d = NewDuel(); Turn(d, L(Bash), None);
        Resolve(d, None, L(Strike));  // Bob (player 1) hits Alice; Alice is not Vulnerable
        Assert.Equal(74, d.A().Hp);
        // and Alice's hit on the Vulnerable Bob is boosted
        var e = NewDuel(); Turn(e, L(Bash), None); Resolve(e, L(Strike), None);
        Assert.Equal(80 - 8 - 9, e.B().Hp);
    }

    [Fact]
    public void Weak_applied_this_turn_does_not_shrink_the_victims_attacks_this_turn()
    {
        var d = NewDuel(); Resolve(d, L(Neutralize), L(Strike));
        Assert.Equal(74, d.A().Hp);
        Assert.Equal(77, d.B().Hp);
        Assert.Equal(1, d.B().Weak);
    }

    [Fact]
    public void Weak_shrinks_attacks_from_next_turn()
    {
        var d = NewDuel(); Turn(d, L(Neutralize), None);
        Resolve(d, None, L(Strike));
        Assert.Equal(76, d.A().Hp); // floor(6 * 0.75) = 4
    }

    [Fact]
    public void Strength_changes_you_make_this_turn_apply_this_turn_to_your_own_hits()
    {
        var d = NewDuel(); Resolve(d, L(Strike, Inflame, Inflame), None);
        Assert.Equal(80 - 10, d.B().Hp);
    }

    [Fact]
    public void Debuff_only_skill_joins_the_chain_in_play_order()
    {
        var d = NewDuel(); Resolve(d, L(Strike, LegSweep, Strike), None);
        Assert.Equal(68, d.B().Hp);
        Assert.Equal(2, d.B().Weak);
        Assert.Equal(11, d.A().Block);
    }

    [Theory]
    [InlineData(6, 0, 0, false, 6)]
    [InlineData(6, 2, 0, false, 8)]
    [InlineData(6, 2, 1, false, 6)]    // (6+2)*0.75
    [InlineData(6, 0, 1, false, 4)]    // 4.5 -> 4
    [InlineData(6, 0, 0, true, 9)]
    [InlineData(6, 0, 1, true, 6)]     // 6*0.75*1.5 = 6.75 -> 6
    [InlineData(6, -10, 0, false, 0)]  // never negative
    [InlineData(10, 3, 1, true, 14)]   // 13*0.75*1.5 = 14.625 -> 14
    public void Damage_formula(int baseDmg, int strength, int weak, bool targetVulnerable, int expected)
    {
        var d = NewDuel(500, 500);
        d.A().Set(Powers.Strength, strength);
        if (weak > 0) d.A().Set(Powers.Weak, weak);
        if (targetVulnerable) d.B().Set(Powers.Vulnerable, 2);
        Resolve(d, L(Hit(baseDmg)), None);
        Assert.Equal(500 - expected, d.B().Hp);
    }

    [Fact]
    public void Multi_hit_attacks_apply_each_hit_with_modifiers()
    {
        var d = NewDuel();
        d.A().Set(Powers.Strength, 1);
        Resolve(d, L(new Play("Twin", new Damage(5, Hits: 2))), None);
        Assert.Equal(80 - 12, d.B().Hp);
    }

    [Fact]
    public void Unblockable_damage_ignores_block()
    {
        var d = NewDuel(); Resolve(d, L(new Play("Pierce", new Damage(7, Unblockable: true))), L(Defend, Defend));
        Assert.Equal(73, d.B().Hp);
    }

    [Fact]
    public void Block_calculation_with_Frail_and_Dexterity()
    {
        var d = NewDuel();
        d.A().Set(Powers.Dexterity, 3); d.A().Set(Powers.Frail, 1);
        Resolve(d, L(Defend), None);
        Assert.Equal(6, d.A().Block); // floor((5+3)*0.75)
    }

    [Fact]
    public void Block_is_never_negative()
    {
        var d = NewDuel(); d.A().Set(Powers.Dexterity, -9);
        Resolve(d, L(Defend), None);
        Assert.Equal(0, d.A().Block);
    }
}

public class DebuffDurationTests
{
    [Fact]
    public void Vulnerable_stays_the_turn_it_was_applied_then_counts_down_each_turn()
    {
        var d = NewDuel(500, 500);
        Turn(d, L(Bash), None);
        Assert.Equal(2, d.B().Vulnerable);
        Turn(d, None, None); Assert.Equal(1, d.B().Vulnerable);
        Turn(d, None, None); Assert.Equal(0, d.B().Vulnerable);
        Assert.False(d.B().Powers.ContainsKey(Powers.Vulnerable));
    }

    [Fact]
    public void Weak_counts_down_like_Vulnerable()
    {
        var d = NewDuel(500, 500);
        Turn(d, L(Neutralize), None);
        Assert.Equal(1, d.B().Weak);
        Turn(d, None, None);
        Assert.Equal(0, d.B().Weak);
    }
}
