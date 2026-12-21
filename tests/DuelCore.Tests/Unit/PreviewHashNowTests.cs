using Sts2Pvp.DuelCore;
using Xunit;
using static DuelCore.Tests.Unit.Kit;

namespace DuelCore.Tests.Unit;

public class NowLaterClassificationTests
{
    [Theory]
    [InlineData(NowKind.Draw)] [InlineData(NowKind.GainEnergy)] [InlineData(NowKind.Discard)]
    [InlineData(NowKind.Exhaust)] [InlineData(NowKind.CreateCard)] [InlineData(NowKind.XCostCount)]
    public void Hand_deck_and_energy_effects_are_Now(NowKind kind)
    {
        var e = new NowEffect(kind, 2);
        Assert.Equal(Timing.Now, e.Timing);
        Assert.Equal(Phase.None, e.Phase);
    }

    [Fact]
    public void Board_effects_are_Later_in_the_agreed_phases()
    {
        Assert.Equal((Timing.Later, Phase.Block), (new GainBlock(5).Timing, new GainBlock(5).Phase));
        Assert.Equal(Phase.Chain, new Damage(6).Phase);
        Assert.Equal(Phase.SelfPower, new ApplyPower(PowerTarget.Self, Powers.Strength, 1).Phase);
        Assert.Equal(Phase.Chain, new ApplyPower(PowerTarget.Opponent, Powers.Vulnerable, 1).Phase);
        Assert.Equal(Phase.SelfPower, new LoseHp(6).Phase);
        Assert.Equal(Phase.SelfPower, new Heal(6).Phase);
        Assert.Equal(Phase.SelfPower, new SummonOsty(10).Phase);
        foreach (Effect e in new Effect[] { new GainBlock(1), new Damage(1), new ApplyPower(PowerTarget.Self, "x", 1), new LoseHp(1), new Heal(1), new SummonOsty(1) })
            Assert.Equal(Timing.Later, e.Timing);
    }

    [Fact]
    public void The_engine_ignores_Now_effects_at_resolution()
    {
        var withNow = NewDuel(); var without = NewDuel();
        var junk = new Play("Junk", new NowEffect(NowKind.Draw, 5), new NowEffect(NowKind.GainEnergy, 3), new NowEffect(NowKind.Exhaust, 1));
        Resolve(withNow, L(junk), None); Resolve(without, None, None);
        Assert.Equal(without.StateHash, withNow.StateHash);
    }

    [Fact]
    public void Queued_effects_do_not_change_state_until_resolved()
    {
        // The engine only mutates on ResolveTurn, so merely building plays leaves the duel untouched.
        var d = NewDuel(); var h = d.StateHash;
        var plays = L(Strike, Defend, Inflame);
        Assert.Equal(h, d.StateHash);
        Assert.Equal(3, plays.Length);
    }
}

public class PreviewTests
{
    [Fact]
    public void Preview_applies_only_my_plays_to_the_opponent()
    {
        var d = NewDuel(); var p = new OpponentPreview(d.State, me: 0);
        p.Add(Strike); p.Add(Bash);
        Assert.Equal(80 - 6 - 8, p.Opponent.Hp);
        Assert.Equal(2, p.Opponent.Vulnerable);
        Assert.Equal(80, p.Self.Hp);
    }

    [Fact]
    public void Preview_works_from_the_other_seat_too()
    {
        var d = NewDuel(); var p = new OpponentPreview(d.State, me: 1);
        p.Add(Strike);
        Assert.Equal(74, p.Opponent.Hp);
    }

    [Fact]
    public void Preview_matches_real_resolution_when_the_opponent_plays_nothing()
    {
        var d = NewDuel(); var p = new OpponentPreview(d.State, 0);
        var mine = L(Defend, Inflame, Strike, Bash, Strike);
        foreach (var c in mine) p.Add(c);
        Resolve(d, mine, None);
        Assert.Equal(d.B().Hp, p.Opponent.Hp);
        Assert.Equal(d.B().Vulnerable, p.Opponent.Vulnerable);
        Assert.Equal(d.A().Block, p.Self.Block);
        Assert.Equal(d.A().Strength, p.Self.Strength);
    }

    [Fact]
    public void RemoveLast_and_Clear_undo_plays()
    {
        var d = NewDuel(); var p = new OpponentPreview(d.State, 0);
        p.Add(Strike); p.Add(Strike);
        Assert.Equal(68, p.Opponent.Hp);
        Assert.True(p.RemoveLast()); Assert.Equal(74, p.Opponent.Hp);
        p.Clear(); Assert.Equal(80, p.Opponent.Hp);
        Assert.False(p.RemoveLast());
    }

    [Fact]
    public void Preview_never_mutates_the_real_duel()
    {
        var d = NewDuel(); var h = d.StateHash;
        var p = new OpponentPreview(d.State, 0); p.Add(Bludgeon); p.Add(Doom(80));
        Assert.Equal(h, d.StateHash);
        Assert.Equal(80, d.B().Hp);
    }

    [Fact]
    public void Preview_flags_Doom_thresholds_for_play_time_checks()
    {
        var d = NewDuel(); d.B().Hp = 20;
        var p = new OpponentPreview(d.State, 0);
        p.Add(Doom(20));
        Assert.True(p.Opponent.DoomLethal);
        Assert.Equal(20, p.Opponent.Hp);             // end-of-turn kills are not applied in the preview
        p.RemoveLast(); p.Add(Doom(19));
        Assert.False(p.Opponent.DoomLethal);
    }

    [Fact]
    public void Preview_Doom_counts_damage_from_earlier_plays()
    {
        var d = NewDuel(); d.B().Hp = 20;
        var p = new OpponentPreview(d.State, 0);
        p.Add(Doom(10)); Assert.False(p.Opponent.DoomLethal);
        p.Add(Strike); p.Add(Strike); Assert.True(p.Opponent.DoomLethal);    // 20 - 12 = 8 <= 10
    }

    [Fact]
    public void Preview_lets_if_target_has_X_checks_see_my_own_debuffs()
    {
        var d = NewDuel(); var p = new OpponentPreview(d.State, 0);
        p.Add(Trip);
        Assert.True(p.Opponent.Vulnerable > 0);
    }

    [Fact]
    public void Preview_does_not_include_the_real_opponents_plays_and_the_opponent_is_always_attacking()
    {
        var d = NewDuel(); var p = new OpponentPreview(d.State, 0);
        Assert.True(p.OpponentIntendsToAttack);
        Assert.Empty(p.Plays);
    }

    [Fact]
    public void Preview_doesnt_kill_through_lethal_damage_so_planning_can_continue()
    {
        var d = NewDuel(); d.B().Hp = 5;
        var p = new OpponentPreview(d.State, 0);
        p.Add(Strike); p.Add(Strike);
        Assert.Equal(0, p.Opponent.Hp);
    }
}

public class StateHashTests
{
    [Fact]
    public void Hash_is_16_lowercase_hex_chars()
    {
        var h = NewDuel().StateHash;
        Assert.Matches("^[0-9a-f]{16}$", h);
    }

    [Fact]
    public void Same_state_same_hash_across_independent_duels()
    {
        Assert.Equal(NewDuel().StateHash, NewDuel().StateHash);
    }

    [Fact]
    public void Clone_has_the_same_hash()
    {
        var d = NewDuel(); Resolve(d, L(Bash), L(Defend));
        Assert.Equal(d.StateHash, d.State.Clone().ComputeHash());
    }

    [Fact]
    public void Hash_ignores_power_insertion_order()
    {
        var a = NewDuel(); a.A().Set("Strength", 1); a.A().Set("Dexterity", 2);
        var b = NewDuel(); b.A().Set("Dexterity", 2); b.A().Set("Strength", 1);
        Assert.Equal(a.StateHash, b.StateHash);
    }

    public static IEnumerable<object[]> Mutations() => new (string, Action<Duel>)[]
    {
        ("hp", d => d.A().Hp -= 1),
        ("opponent hp", d => d.B().Hp -= 1),
        ("block", d => d.A().Block = 3),
        ("power", d => d.A().Set("Strength", 1)),
        ("opponent power", d => d.B().Set("Weak", 1)),
        ("osty", d => d.A().OstyHp = 4),
        ("turn", d => d.State.Turn += 1),
        ("max hp", d => d.A().MaxHp += 1),
    }.Select(t => new object[] { t.Item1, t.Item2 });

    [Theory, MemberData(nameof(Mutations))]
    public void Any_state_difference_changes_the_hash(string what, Action<Duel> mutate)
    {
        var a = NewDuel(); var b = NewDuel(); mutate(b);
        Assert.NotEqual(a.StateHash, b.StateHash);
        _ = what;
    }

    [Fact]
    public void Swapping_the_two_players_changes_the_hash()
    {
        var a = NewDuel(); a.A().Hp = 10;
        var b = NewDuel(); b.B().Hp = 10;
        Assert.NotEqual(a.StateHash, b.StateHash);
    }

    [Fact]
    public void TurnResult_hash_equals_the_duel_hash_after_resolution()
    {
        var d = NewDuel(); var r = Resolve(d, L(Strike), None);
        Assert.Equal(d.StateHash, r.StateHash);
    }

    [Fact]
    public void Two_clients_resolving_the_same_plays_agree_turn_after_turn()
    {
        var c1 = NewDuel(); var c2 = NewDuel();
        var script = new (Play[] a, Play[] b)[]
        {
            (L(Bash, Strike), L(Defend, Inflame)), (L(Poison(5)), L(Strike, Strike)), (L(Defend, Defend), L(Bash)), (L(Doom(10), Strike), L(Offering)),
        };
        foreach (var (a, b) in script)
        {
            var r1 = c1.ResolveTurn(a, b); var r2 = c2.ResolveTurn(a, b);
            Assert.Equal(r1.StateHash, r2.StateHash);
            if (c1.Outcome != DuelOutcome.Ongoing) break;
            c1.BeginTurn(); c2.BeginTurn();
            Assert.Equal(c1.StateHash, c2.StateHash);
        }
    }
}
