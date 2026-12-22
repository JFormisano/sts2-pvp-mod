using CardCoverage.Tests.Support;
using Sts2Pvp.DuelCore;
using Xunit;

namespace CardCoverage.Tests.EndToEnd;

/// <summary>Per-character signature interactions through the real engine. Player A is the character under test.</summary>
public class SignatureScenarios
{
    // ---- Ironclad: Strength scaling, Body Slam, Vulnerable ordering
    [Fact] public void Inflame_then_Heavy_Blade_same_turn_scales_x3()
    {
        var h = new Harness().PlayA("Inflame", "Heavy Blade"); h.Resolve();
        Assert.Equal(80 - (14 + 2 * 3), h.B.Hp);       // self powers (step 2) precede the chain
    }
    [Fact] public void Heavy_Blade_played_before_Inflame_still_scales_because_powers_resolve_first()
    {
        var h = new Harness().PlayA("Heavy Blade", "Inflame"); h.Resolve();
        Assert.Equal(80 - 20, h.B.Hp);
    }
    [Fact] public void Strength_boosts_every_hit_of_Twin_Strike()
    {
        var h = new Harness().PlayA("Inflame", "Twin Strike"); h.Resolve();
        Assert.Equal(80 - 2 * (5 + 2), h.B.Hp);
    }
    [Fact] public void Body_Slam_uses_block_gained_this_turn_regardless_of_play_order()
    {
        var h = new Harness().PlayA("Body Slam", "Defend", "Defend"); h.Resolve();
        Assert.Equal(80 - 10, h.B.Hp); Assert.Equal(10, h.A.Block);
    }
    [Fact] public void Bash_then_Strike_hits_vulnerable_but_Strike_then_Bash_does_not()
    {
        var a = new Harness().PlayA("Bash", "Strike"); a.Resolve();
        var b = new Harness().PlayA("Strike", "Bash"); b.Resolve();
        Assert.Equal(80 - (8 + 9), a.B.Hp);
        Assert.Equal(80 - (6 + 8), b.B.Hp);
    }
    [Fact] public void Bash_vulnerable_makes_opponents_next_turn_hits_hurt_less_never_yours_back()
    {
        var h = new Harness().PlayA("Bash"); h.Resolve(); h.Next();
        h.PlayA("Strike").PlayB("Strike"); h.Resolve();
        Assert.Equal(80 - 8 - 9, h.B.Hp);   // still Vulnerable (2 -> 1 after turn 1)
        Assert.Equal(80 - 6, h.A.Hp);
    }
    [Fact] public void Simultaneous_trade_is_symmetric()
    {
        var h = new Harness().PlayA("Strike").PlayB("Strike"); h.Resolve();
        Assert.Equal(74, h.A.Hp); Assert.Equal(74, h.B.Hp);
    }

    // ---- Silent: Poison, Weak
    [Fact] public void Poison_ticks_from_next_turn_ignores_block_and_decays()
    {
        var h = new Harness().PlayA("Deadly Poison").PlayB("Defend"); h.Resolve();
        Assert.Equal(80, h.B.Hp);
        h.Next(); Assert.Equal(75, h.B.Hp); Assert.Equal(4, h.B.Poison);
        h.Resolve(); h.Next(); Assert.Equal(71, h.B.Hp);
    }
    [Fact] public void Neutralize_weak_applied_this_turn_does_not_cut_this_turns_hit_but_cuts_next_turns()
    {
        var h = new Harness().PlayA("Neutralize").PlayB("Strike"); h.Resolve();
        Assert.Equal(80 - 6, h.A.Hp);
        h.Next(); h.PlayB("Strike"); h.Resolve();
        Assert.Equal(80 - 6 - 4, h.A.Hp);   // 6 * 0.75 = 4.5 -> 4
    }
    [Fact] public void Leg_Sweep_blocks_the_opponents_simultaneous_hit()
    {
        var h = new Harness().PlayA("Leg Sweep").PlayB("Strike"); h.Resolve();
        Assert.Equal(80, h.A.Hp);
    }
    [Fact] public void Dexterity_gained_this_turn_does_not_boost_this_turns_block()
    {
        var h = new Harness().PlayA("Footwork", "Defend"); h.Resolve();
        Assert.Equal(5, h.A.Block);        // PROPOSED engine choice, see bible
        h.Next(); h.PlayA("Defend"); h.Resolve();
        Assert.Equal(7, h.A.Block);
    }

    // ---- Necrobinder: Doom, Osty
    [Fact] public void Doom_kills_at_end_of_turn_when_hp_at_or_below_stacks_ignoring_block()
    {
        var h = new Harness(hpB: 11).PlayA("Doom 11 (test)").PlayB("Defend"); var r = h.Resolve();
        Assert.Equal(DuelOutcome.Player0Wins, r.Outcome);
    }
    [Fact] public void Doom_above_hp_threshold_does_not_kill()
    {
        var h = new Harness(hpB: 12).PlayA("Doom 11 (test)"); var r = h.Resolve();
        Assert.Equal(DuelOutcome.Ongoing, r.Outcome);
    }
    [Fact] public void Doom_and_lethal_damage_same_turn_dies_in_step4_before_doom()
    {
        var h = new Harness(hpB: 6).PlayA("Doom 30 (test)", "Strike"); var r = h.Resolve();
        Assert.Equal(DuelOutcome.Player0Wins, r.Outcome);
    }
    [Fact] public void Both_dooming_each_other_is_a_draw()
    {
        var h = new Harness(11, 11).PlayA("Doom 11 (test)").PlayB("Doom 11 (test)"); var r = h.Resolve();
        Assert.Equal(DuelOutcome.Draw, r.Outcome);
    }
    [Fact] public void Osty_dies_to_the_first_hit_and_the_second_hit_reaches_the_owner()
    {
        var h = new Harness().PlayA("Summon Osty 6 (test)"); h.Resolve(); h.Next();
        h.PlayB("Strike", "Strike"); h.Resolve();
        Assert.False(h.A.OstyAlive); Assert.Equal(74, h.A.Hp);   // the first Strike is exactly lethal to Osty
    }
    [Fact] public void Osty_does_not_soak_poison()
    {
        var h = new Harness().PlayA("Summon Osty 6 (test)").PlayB("Deadly Poison"); h.Resolve(); h.Next();
        Assert.Equal(75, h.A.Hp);               // B poisoned A; Osty is untouched
        Assert.Equal(6, h.A.OstyHp);
    }
    [Fact] public void Osty_soak_lets_owner_take_nothing_while_osty_has_hp()
    {
        var h = new Harness().PlayA("Summon Osty 6 (test)"); h.Resolve(); h.Next();
        h.PlayB("Strike"); h.Resolve();
        Assert.Equal(80, h.A.Hp); Assert.False(h.A.OstyAlive);
    }
    [Fact] public void Osty_can_be_targeted_directly()
    {
        var h = new Harness(); h.B.OstyHp = 10; h.B.Powers[Powers.DieForYou] = 1;
        h.PlayA("Osty Strike (test)"); h.Resolve();
        Assert.Equal(4, h.B.OstyHp); Assert.Equal(80, h.B.Hp);
    }

    // ---- Potions in the chain
    [Fact] public void Potions_sit_in_the_chain_where_they_were_used()
    {
        var a = new Harness().PlayA("Fear Potion", "Strike"); a.Resolve();
        var b = new Harness().PlayA("Strike", "Fear Potion"); b.Resolve();
        Assert.Equal(80 - 9, a.B.Hp); Assert.Equal(80 - 6, b.B.Hp);
    }
    [Fact] public void Strength_potion_boosts_same_turn_attacks()
    {
        var h = new Harness().PlayA("Strike", "Strength Potion"); h.Resolve();
        Assert.Equal(80 - 8, h.B.Hp);
    }

    // ---- Determinism / hash
    [Fact] public void Same_plays_give_same_state_hash()
    {
        string Run() { var h = new Harness().PlayA("Bash", "Strike").PlayB("Deadly Poison", "Defend"); return h.Resolve().StateHash; }
        Assert.Equal(Run(), Run());
    }
    [Fact] public void Different_cards_give_different_state_hash()
    {
        var a = new Harness().PlayA("Strike").Resolve().StateHash;
        var b = new Harness().PlayA("Bash").Resolve().StateHash;
        Assert.NotEqual(a, b);
    }
}
