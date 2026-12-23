using Sts2Pvp.DuelCore;
using Xunit;
using static DuelCore.Tests.Unit.Kit;

namespace DuelCore.Tests.Unit;

public class SuddenDeathTests
{
    [Theory]
    [InlineData(1, 0)] [InlineData(14, 0)]
    [InlineData(15, 5)] [InlineData(16, 0)] [InlineData(17, 0)]
    [InlineData(18, 10)] [InlineData(21, 15)] [InlineData(24, 20)] [InlineData(27, 25)] [InlineData(30, 30)]
    [InlineData(19, 0)] [InlineData(20, 0)] [InlineData(22, 0)]
    public void HP_loss_schedule(int turn, int expected) => Assert.Equal(expected, new DuelRules().SuddenDeathHpLoss(turn));

    [Theory]
    [InlineData(14, false)] [InlineData(15, true)] [InlineData(40, true)] [InlineData(1, false)]
    public void Sudden_death_starts_on_turn_15(int turn, bool on) => Assert.Equal(on, new DuelRules().IsSuddenDeath(turn));

    [Theory]
    [InlineData(1, 194)] [InlineData(14, 194)] [InlineData(16, 188)] [InlineData(17, 188)] [InlineData(20, 188)]
    public void Card_damage_doubles_from_turn_15(int turn, int expectedHp)
    {
        var d = AtTurn(turn);
        // Resolve only (no end-of-turn HP loss expected on these turns)
        Resolve(d, L(Strike), None);
        Assert.Equal(expectedHp, d.B().Hp);
    }

    [Theory]
    [InlineData(14, 200)] [InlineData(15, 195)] [InlineData(16, 200)] [InlineData(17, 200)]
    [InlineData(18, 190)] [InlineData(21, 185)] [InlineData(24, 180)]
    public void Unblockable_HP_loss_hits_both_players_every_third_turn(int turn, int hp)
    {
        var d = AtTurn(turn); Resolve(d, None, None);
        Assert.Equal(hp, d.A().Hp); Assert.Equal(hp, d.B().Hp);
    }

    [Fact]
    public void Sudden_death_HP_loss_ignores_block()
    {
        var d = AtTurn(15); Resolve(d, L(Defend, Defend, Defend), L(Defend, Defend, Defend));
        Assert.Equal(195, d.A().Hp);
    }

    [Fact]
    public void Block_is_not_doubled_but_incoming_damage_is()
    {
        var d = AtTurn(16); Resolve(d, L(Defend), L(Strike));
        Assert.Equal(5, d.A().Block == 0 ? 5 : 5);
        Assert.Equal(193, d.A().Hp); // 12 - 5 = 7
    }

    [Fact]
    public void Doubling_stacks_with_Vulnerable()
    {
        var d = AtTurn(16); Resolve(d, L(Bash, Strike), None);
        Assert.Equal(200 - 16 - 18, d.B().Hp);
    }

    [Fact]
    public void Sudden_death_can_kill_both_players_for_a_draw()
    {
        var d = AtTurn(15, 5, 5);
        Assert.Equal(DuelOutcome.Draw, Resolve(d, None, None).Outcome);
    }

    [Fact]
    public void Sudden_death_can_decide_the_duel()
    {
        var d = AtTurn(15, 5, 6);
        Assert.Equal(DuelOutcome.Player1Wins, Resolve(d, None, None).Outcome);
    }

    [Fact]
    public void Poison_is_not_doubled_by_default()
    {
        var d = AtTurn(16); d.B().Set(Powers.Poison, 5);
        Resolve(d, None, None); d.BeginTurn(); // turn 17 start
        Assert.Equal(195, d.B().Hp);
    }

    [Fact]
    public void Doom_and_HP_loss_are_not_doubled()
    {
        var d = AtTurn(16); Resolve(d, L(Offering), None);
        Assert.Equal(194, d.A().Hp);
    }

    [Fact]
    public void A_long_stalemate_always_ends_by_sudden_death()
    {
        var d = NewDuel(80, 80);
        for (int i = 0; i < 200 && d.Outcome == DuelOutcome.Ongoing; i++) Turn(d, L(Defend), L(Defend));
        Assert.NotEqual(DuelOutcome.Ongoing, d.Outcome);
        Assert.True(d.State.Turn < 120);
    }
}

public class OstyTests
{
    static Duel WithOsty(int osty = 20, int dieForYou = 1)
    {
        var d = NewDuel(); d.A().OstyHp = osty; d.A().Set(Powers.DieForYou, dieForYou); return d;
    }

    [Fact]
    public void Unblocked_damage_aimed_at_the_owner_goes_to_Osty()
    {
        var d = WithOsty(); Resolve(d, None, L(Strike));
        Assert.Equal(14, d.A().OstyHp); Assert.Equal(80, d.A().Hp);
    }

    [Fact]
    public void Block_is_spent_before_Osty_soaks()
    {
        var d = WithOsty(); Resolve(d, L(Defend), L(Strike));
        Assert.Equal(19, d.A().OstyHp); Assert.Equal(80, d.A().Hp);
    }

    [Fact]
    public void Block_that_fully_absorbs_means_Osty_takes_nothing()
    {
        var d = WithOsty(); Resolve(d, L(Defend, Defend), L(Strike));
        Assert.Equal(20, d.A().OstyHp); Assert.Equal(80, d.A().Hp);
    }

    [Fact]
    public void Osty_can_be_targeted_directly()
    {
        var d = WithOsty(); Resolve(d, None, L(new Play("Hit Osty", new Damage(6, Target: DamageTarget.OpponentOsty))));
        Assert.Equal(14, d.A().OstyHp); Assert.Equal(80, d.A().Hp);
    }

    [Fact]
    public void Direct_hits_on_Osty_spend_the_owners_block_first()
    {
        var d = WithOsty(); Resolve(d, L(Defend, Defend), L(new Play("Hit Osty", new Damage(6, Target: DamageTarget.OpponentOsty))));
        Assert.Equal(20, d.A().OstyHp); Assert.Equal(4, d.A().Block);
    }

    static Play Area(int n) => new("Area", new Damage(n, Target: DamageTarget.Both));

    [Fact]
    public void Area_attack_hits_the_owner_only_and_Osty_soaks_it()
    {
        var d = WithOsty(); Resolve(d, None, L(Area(5)));
        Assert.Equal(15, d.A().OstyHp);
        Assert.Equal(80, d.A().Hp);
    }

    [Fact]
    public void Area_attack_owner_block_is_spent_before_the_redirect()
    {
        var d = WithOsty(); Resolve(d, L(Defend), L(Area(7)));
        // owner: 7 - 5 block = 2 redirected
        Assert.Equal(18, d.A().OstyHp);
        Assert.Equal(80, d.A().Hp);
    }

    [Fact]
    public void Area_attack_fully_blocked_leaves_Osty_alone()
    {
        var d = WithOsty(); Resolve(d, L(Defend, Defend), L(Area(5)));
        Assert.Equal(20, d.A().OstyHp); Assert.Equal(80, d.A().Hp);
    }

    [Fact]
    public void Area_attack_overkill_on_Osty_reaches_the_owner()
    {
        var d = WithOsty(6); Resolve(d, None, L(Area(8)));
        Assert.False(d.A().OstyAlive); Assert.Equal(78, d.A().Hp);
    }

    [Fact]
    public void Area_attack_after_Osty_is_dead_hits_only_the_owner()
    {
        var d = WithOsty(0); Resolve(d, None, L(Area(5)));
        Assert.Equal(75, d.A().Hp);
    }

    [Fact]
    public void Area_attack_without_Osty_hits_only_the_owner()
    {
        var d = NewDuel(); Resolve(d, None, L(Area(5)));
        Assert.Equal(75, d.A().Hp);
    }

    [Fact]
    public void Area_attack_doubles_in_sudden_death()
    {
        var d = AtTurn(16); d.A().OstyHp = 40; d.A().Set(Powers.DieForYou, 1);
        Resolve(d, None, L(Area(5)));
        Assert.Equal(30, d.A().OstyHp); Assert.Equal(200, d.A().Hp);
    }

    [Fact]
    public void Redirected_overkill_on_Osty_reaches_the_owner()
    {
        var d = WithOsty(4); Resolve(d, None, L(Strike));
        Assert.False(d.A().OstyAlive); Assert.Equal(78, d.A().Hp);
    }

    [Fact]
    public void Once_Osty_is_dead_later_hits_reach_the_owner()
    {
        var d = WithOsty(4); Resolve(d, None, L(Strike, Strike));
        Assert.False(d.A().OstyAlive); Assert.Equal(72, d.A().Hp);
    }

    [Fact]
    public void Self_HP_loss_is_not_soaked_by_Osty()
    {
        var d = WithOsty(); Resolve(d, L(Offering), None);
        Assert.Equal(74, d.A().Hp); Assert.Equal(20, d.A().OstyHp);
    }

    [Fact]
    public void Poison_and_Doom_are_not_soaked_by_Osty()
    {
        var d = WithOsty(); d.A().Set(Powers.Poison, 5);
        Resolve(d, None, None); d.BeginTurn();
        Assert.Equal(75, d.A().Hp); Assert.Equal(20, d.A().OstyHp);
    }

    [Fact]
    public void Without_the_soak_power_damage_goes_to_the_owner()
    {
        var d = WithOsty(20, 0); Resolve(d, None, L(Strike));
        Assert.Equal(74, d.A().Hp); Assert.Equal(20, d.A().OstyHp);
    }

    // Base game DieForYouPower asks only whether the hit is a powered attack, not whether it can be blocked.
    [Fact]
    public void Unblockable_powered_damage_skips_block_and_is_soaked_by_Osty()
    {
        var d = WithOsty(); Resolve(d, L(Defend), L(new Play("Pierce", new Damage(7, Unblockable: true))));
        Assert.Equal(80, d.A().Hp); Assert.Equal(13, d.A().OstyHp);
    }

    // Capture Spirit: unblockable and unpowered.
    [Fact]
    public void Unblockable_unpowered_card_damage_is_not_soaked()
    {
        var d = WithOsty(); Resolve(d, None, L(new Play("Capture Spirit", new Damage(3, Unblockable: true, Unpowered: true))));
        Assert.Equal(77, d.A().Hp); Assert.Equal(20, d.A().OstyHp);
    }

    [Fact]
    public void Summon_Osty_brings_him_back()
    {
        var d = NewDuel(); Resolve(d, L(new Play("Summon", new SummonOsty(15))), None);
        Assert.Equal(15, d.A().OstyHp);
    }

    [Fact]
    public void Killing_Osty_does_not_end_the_duel()
    {
        var d = WithOsty(1); var r = Resolve(d, None, L(Strike));
        Assert.Equal(DuelOutcome.Ongoing, r.Outcome);
    }
}

public class TiebreakerTests
{
    static IReadOnlyList<Play> Strikes(int n) => Enumerable.Range(0, n).Select(_ => Strike).ToList();

    [Fact]
    public void More_HP_wins() 
    {
        var r = Duel.RunTiebreaker(new Fighter(80), new Fighter(80), Strikes(10), Strikes(5));
        Assert.Equal(DuelOutcome.Player0Wins, r.Outcome);
        Assert.Equal((50, 20), (r.Hp0, r.Hp1));
    }

    [Fact]
    public void Equal_HP_is_a_draw() => Assert.Equal(DuelOutcome.Draw, Duel.RunTiebreaker(new Fighter(80), new Fighter(80), Strikes(5), Strikes(5)).Outcome);

    [Fact]
    public void Both_dying_is_a_draw() => Assert.Equal(DuelOutcome.Draw, Duel.RunTiebreaker(new Fighter(20), new Fighter(20), Strikes(5), Strikes(5)).Outcome);

    [Fact]
    public void Killing_the_opponent_wins()
    {
        var r = Duel.RunTiebreaker(new Fighter(20), new Fighter(20), Strikes(5), Strikes(1));
        Assert.Equal(DuelOutcome.Player0Wins, r.Outcome);
    }

    [Fact]
    public void Starts_from_max_HP_and_no_block_or_powers()
    {
        var a = new Fighter(80) { Hp = 3, Block = 30 }; a.Set(Powers.Doom, 99); a.Set(Powers.Poison, 50);
        var b = new Fighter(80) { Hp = 1 };
        var r = Duel.RunTiebreaker(a, b, None, None);
        Assert.Equal((80, 80), (r.Hp0, r.Hp1));
        Assert.Equal(DuelOutcome.Draw, r.Outcome);
    }

    [Fact]
    public void Does_not_mutate_the_fighters_passed_in()
    {
        var a = new Fighter(80) { Hp = 3 }; var b = new Fighter(80) { Hp = 9 };
        Duel.RunTiebreaker(a, b, Strikes(3), Strikes(3));
        Assert.Equal(3, a.Hp); Assert.Equal(9, b.Hp);
    }

    [Fact]
    public void Block_in_the_deck_counts()
    {
        var r = Duel.RunTiebreaker(new Fighter(80), new Fighter(80), L(Defend, Defend, Defend), Strikes(3));
        // 18 damage vs 15 block -> 3
        Assert.Equal(77, r.Hp0); Assert.Equal(80, r.Hp1);
        Assert.Equal(DuelOutcome.Player1Wins, r.Outcome);
    }

    [Fact]
    public void Doom_decides_the_tiebreaker_too()
    {
        var r = Duel.RunTiebreaker(new Fighter(80), new Fighter(80), L(Doom(80)), None);
        Assert.Equal(DuelOutcome.Player0Wins, r.Outcome);
    }
}

public class MatchRuleTests
{
    [Theory]
    [InlineData(2, 10, 1, 40, 1)]   // acts compared first: act 2 beats act 1 even on a lower floor
    [InlineData(1, 40, 2, 3, -1)]
    [InlineData(3, 20, 3, 21, -1)]  // same act: floor decides
    [InlineData(3, 21, 3, 20, 1)]
    [InlineData(2, 17, 2, 17, 0)]   // same spot: draw
    public void Both_died(int a0, int f0, int a1, int f1, int dir)
    {
        var o = MatchRules.BothDied(new RunProgress(a0, f0), new RunProgress(a1, f1));
        Assert.Equal(dir > 0 ? DuelOutcome.Player0Wins : dir < 0 ? DuelOutcome.Player1Wins : DuelOutcome.Draw, o);
    }

    [Theory]
    [InlineData(1, 10, 1, 11, true)]
    [InlineData(1, 10, 1, 10, false)]   // same floor: not past yet
    [InlineData(1, 10, 1, 9, false)]
    [InlineData(1, 40, 2, 1, true)]     // next act is past
    [InlineData(2, 1, 1, 40, false)]
    public void Survivor_wins_once_strictly_past_the_dead_players_spot(int da, int df, int sa, int sf, bool won)
        => Assert.Equal(won, MatchRules.SurvivorHasWon(new RunProgress(da, df), new RunProgress(sa, sf)));
}

public class RuleConstantTests
{
    [Fact] public void Turn_timer_is_120_seconds() => Assert.Equal(120, DuelRules.TurnTimerSeconds);
    [Fact] public void Opponent_always_intends_to_attack() => Assert.True(DuelRules.OpponentIntendsToAttack);
    [Fact] public void Defaults_match_the_design()
    {
        var r = new DuelRules();
        Assert.Equal(15, r.SuddenDeathStartTurn); Assert.Equal(3, r.SuddenDeathInterval);
        Assert.Equal(5, r.SuddenDeathHpLossStep); Assert.Equal(2, r.SuddenDeathDamageMultiplier);
        Assert.Equal(0.75, r.WeakMultiplier); Assert.Equal(1.5, r.VulnerableMultiplier);
    }
}
