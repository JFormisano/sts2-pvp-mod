using System.Reflection;
using Sts2Pvp.DuelCore;
using Xunit;
using static DuelCore.Tests.Unit.Kit;

namespace DuelCore.Tests.EndToEnd;

/// <summary>
/// The same duel with the two seats swapped must go the same way: being the host is no advantage. Unlike PropertyTests, this
/// tries every power there is.
/// </summary>
public class SeatFairnessTests
{
    private static readonly string[] All = typeof(Powers).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue()!).ToArray();

    /// <summary>What cards and relics put on the opponent. Nothing gives the opponent a buff.</summary>
    private static readonly string[] Debuffs =
    {
        Powers.Vulnerable, Powers.Weak, Powers.Frail, Powers.Poison, Powers.Doom, Powers.Strangle, Powers.Oblivion, Powers.Hang,
        Powers.Conqueror, Powers.Demise, Powers.SicEm, Powers.Debilitate, Powers.Shrink, Powers.StrengthSap,
    };

    private static Fighter With(int hp, params (string Power, int Stacks)[] powers)
    {
        var f = new Fighter(60) { Hp = hp };
        foreach (var (power, stacks) in powers) f.Set(power, stacks);
        return f;
    }

    /// <summary>Plays the duel in both seatings and describes the first difference, or returns null.</summary>
    private static string? Difference(Fighter a, Fighter b, Play[] playsA, Play[] playsB, int turns = 3, int afterTurn = 0)
    {
        var d = new Duel(new DuelState(a.Clone(), b.Clone()) { Turn = afterTurn });
        var m = new Duel(new DuelState(b.Clone(), a.Clone()) { Turn = afterTurn });
        string? Compare(string when) =>
            Dump(d.A()) == Dump(m.B()) && Dump(d.B()) == Dump(m.A()) && Mirror(d.Outcome) == m.Outcome ? null
            : $"{when} {d.State.Turn}\n  A hosts: A {Dump(d.A())} | B {Dump(d.B())} | {d.Outcome}\n  B hosts: A {Dump(m.B())} | B {Dump(m.A())} | {Mirror(m.Outcome)}";
        for (int t = 0; t < turns; t++)
        {
            d.BeginTurn(); m.BeginTurn();
            if (Compare("start of turn") is { } atStart) return atStart;
            if (d.Outcome != DuelOutcome.Ongoing) return null;
            d.ResolveTurn(playsA, playsB); m.ResolveTurn(playsB, playsA);
            if (Compare("end of turn") is { } atEnd) return atEnd;
            if (d.Outcome != DuelOutcome.Ongoing) return null;
        }
        return null;
    }

    // Bug 83: at the start of a turn, one player's block and damage are both done before the other's.

    [Theory]
    [InlineData(Powers.RollingBoulder)]
    [InlineData(Powers.Inferno)]
    public void Crimson_Mantles_block_meets_turn_start_damage_the_same_way_in_both_seats(string damage) =>
        Assert.Null(Difference(With(60, (Powers.CrimsonMantle, 8)), With(60, (damage, 5)), Array.Empty<Play>(), Array.Empty<Play>(), turns: 1));

    [Theory]
    [InlineData(Powers.Countdown, Powers.RollingBoulder)]
    [InlineData(Powers.Countdown, Powers.Inferno)]
    [InlineData(Powers.Neurosurge, Powers.RollingBoulder)]
    [InlineData(Powers.Neurosurge, Powers.Inferno)]
    public void Shrouds_turn_start_block_meets_turn_start_damage_the_same_way_in_both_seats(string doom, string damage) =>
        Assert.Null(Difference(With(60, (doom, 1), (Powers.Shroud, 5)), With(60, (damage, 5)), Array.Empty<Play>(), Array.Empty<Play>(), turns: 1));

    // Bug 84: Inferno answers your own HP loss in the middle of the self-power step, so the other player's cards of that step
    // are in already or not, depending on the seat.

    public static TheoryData<string> Answers => new() { "Buffer", "Intangible", "Heal" };

    [Theory]
    [MemberData(nameof(Answers))]
    public void Inferno_meets_what_the_opponent_plays_the_same_turn_the_same_way_in_both_seats(string answer)
    {
        var play = answer == "Heal" ? new Play(answer, new Heal(10)) : Pwr(answer, 1);
        Assert.Null(Difference(With(60, (Powers.Inferno, 6)), With(57), L(Offering), L(play), turns: 1));
    }

    // Bug 85: a revive or heal between two losses of the same step.

    [Fact]
    public void Demise_The_Bomb_and_Lizard_Tail_end_a_turn_the_same_way_in_both_seats() =>
        Assert.Null(Difference(With(3, (Powers.Demise, 5), (Powers.LizardTail, 1)), With(60, (Powers.TheBomb, 1)), Array.Empty<Play>(), Array.Empty<Play>(), turns: 1));

    [Fact]
    public void Two_Infernos_and_Demon_Tongue_start_a_turn_the_same_way_in_both_seats() =>
        Assert.Null(Difference(With(6, (Powers.Inferno, 5)), With(6, (Powers.Inferno, 5), (Powers.DemonTongue, 1)), Array.Empty<Play>(), Array.Empty<Play>(), turns: 1));

    [Fact]
    public void Random_duels_with_every_power_go_the_same_way_in_both_seats()
    {
        for (int seed = 0; seed < 40_000; seed++)
        {
            var r = new Random(seed);
            Fighter Side()
            {
                var f = new Fighter(60, r.Next(2) == 0 ? null : 8) { Hp = r.Next(3, 61) };
                for (int n = r.Next(6); n > 0; n--) f.Set(All[r.Next(All.Length)], r.Next(1, 6));
                return f;
            }
            Play[] Plays() => Enumerable.Range(0, r.Next(5)).Select(_ => RandomPlay(r)).ToArray();
            var (a, b, playsA, playsB) = (Side(), Side(), Plays(), Plays());
            var why = Difference(a, b, playsA, playsB, afterTurn: r.Next(3) == 0 ? 14 : 0);
            Assert.True(why == null, $"seed {seed}, {why}\n  A plays {string.Join(", ", playsA.Select(p => p.Label))}\n  B plays {string.Join(", ", playsB.Select(p => p.Label))}");
        }
    }

    private static readonly PlayTraits[] AllTraits = Enum.GetValues<PlayTraits>();

    private static Play RandomPlay(Random r)
    {
        Effect e = r.Next(12) switch
        {
            0 or 1 or 2 => new Damage(r.Next(1, 25), r.Next(1, 4), (DamageTarget)r.Next(3), r.Next(5) == 0, Then: (DamageRider)r.Next(3)),
            3 => new Damage(r.Next(1, 9), Unpowered: true),
            4 => new Damage(0, Source: DamageSource.OwnBlock),
            5 => new GainBlock(r.Next(1, 15)),
            6 or 7 => new ApplyPower(PowerTarget.Self, All[r.Next(All.Length)], r.Next(1, 4)),
            8 or 9 => new ApplyPower(PowerTarget.Opponent, Debuffs[r.Next(Debuffs.Length)], r.Next(1, 4)),
            10 => new LoseHp(r.Next(1, 6)),
            _ => r.Next(3) switch { 0 => new SummonOsty(5), 1 => new KillOsty(), _ => new Heal(5) },
        };
        int when = r.Next(12);
        return new Play(e.ToString()!, e) { Traits = AllTraits[r.Next(AllTraits.Length)], TurnStart = when == 0, TurnEnd = when == 1 };
    }
}
