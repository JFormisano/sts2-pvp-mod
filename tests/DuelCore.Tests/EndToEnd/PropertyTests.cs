using Sts2Pvp.DuelCore;
using Xunit;
using static DuelCore.Tests.Unit.Kit;

namespace DuelCore.Tests.EndToEnd;

/// <summary>Randomised whole-duel invariants. Seeds are fixed so failures reproduce.</summary>
public class PropertyTests
{
    static Play RandomPlay(Random r)
    {
        var e = new List<Effect>();
        int n = r.Next(1, 4);
        for (int i = 0; i < n; i++)
        {
            switch (r.Next(12))
            {
                case 0: e.Add(new Damage(r.Next(1, 15), Hits: r.Next(1, 4))); break;
                case 1: e.Add(new Damage(r.Next(1, 10), Target: DamageTarget.OpponentOsty)); break;
                case 2: e.Add(new Damage(r.Next(1, 10), Target: DamageTarget.Both)); break;
                case 3: e.Add(new Damage(r.Next(1, 8), Unblockable: true)); break;
                case 4: e.Add(new GainBlock(r.Next(1, 12))); break;
                case 5: e.Add(new ApplyPower(PowerTarget.Self, r.Next(3) == 0 ? Powers.Dexterity : Powers.Strength, r.Next(1, 3))); break;
                case 6: e.Add(new ApplyPower(PowerTarget.Opponent, new[] { Powers.Vulnerable, Powers.Weak, Powers.Frail }[r.Next(3)], r.Next(1, 3))); break;
                case 7: e.Add(new ApplyPower(PowerTarget.Opponent, Powers.Poison, r.Next(1, 6))); break;
                case 8: e.Add(new ApplyPower(PowerTarget.Opponent, Powers.Doom, r.Next(1, 20))); break;
                case 9: e.Add(new LoseHp(r.Next(1, 5))); break;
                case 10: e.Add(new Heal(r.Next(1, 8))); break;
                default: e.Add(new SummonOsty(r.Next(5, 20))); break;
            }
        }
        return new Play("r", e);
    }

    static Play[] RandomPlays(Random r) => Enumerable.Range(0, r.Next(0, 5)).Select(_ => RandomPlay(r)).ToArray();

    static Duel RandomDuel(Random r)
    {
        var d = new Duel(new Fighter(r.Next(30, 120)), new Fighter(r.Next(30, 120)));
        foreach (var f in new[] { d.A(), d.B() })
            if (r.Next(2) == 0) { f.OstyHp = r.Next(5, 20); f.Set(Powers.DieForYou, 1); }
        d.BeginTurn();
        return d;
    }

    static void AssertSane(Duel d)
    {
        foreach (var f in new[] { d.A(), d.B() })
        {
            Assert.InRange(f.Hp, 0, f.MaxHp);
            Assert.True(f.Block >= 0);
            Assert.True(f.OstyHp is null || f.OstyHp >= 0);
            foreach (var kv in f.Powers)
                if (kv.Key is not (Powers.Strength or Powers.Dexterity)) Assert.True(kv.Value > 0, $"{kv.Key}={kv.Value}");
        }
    }

    [Fact]
    public void Invariants_hold_over_random_duels()
    {
        for (int seed = 0; seed < 300; seed++)
        {
            var rnd = new Random(seed); var d = RandomDuel(rnd);
            for (int t = 0; t < 40 && d.Outcome == DuelOutcome.Ongoing; t++)
            {
                d.ResolveTurn(RandomPlays(rnd), RandomPlays(rnd));
                AssertSane(d);
                if (d.Outcome == DuelOutcome.Ongoing) { d.BeginTurn(); AssertSane(d); }
            }
            if (d.Outcome != DuelOutcome.Ongoing)
            {
                bool dead0 = d.A().IsDead, dead1 = d.B().IsDead;
                Assert.Equal(dead0 && dead1 ? DuelOutcome.Draw : dead0 ? DuelOutcome.Player1Wins : DuelOutcome.Player0Wins, d.Outcome);
            }
            else Assert.False(d.A().IsDead || d.B().IsDead);
        }
    }

    [Fact]
    public void Resolution_is_deterministic_and_clients_agree()
    {
        for (int seed = 0; seed < 150; seed++)
        {
            var r1 = new Random(seed); var r2 = new Random(seed);
            var d1 = RandomDuel(r1); var d2 = RandomDuel(r2);
            for (int t = 0; t < 25 && d1.Outcome == DuelOutcome.Ongoing; t++)
            {
                var a = RandomPlays(r1); var b = RandomPlays(r1); RandomPlays(r2); RandomPlays(r2);
                var res1 = d1.ResolveTurn(a, b); var res2 = d2.ResolveTurn(a, b);
                Assert.Equal(res1.StateHash, res2.StateHash);
                Assert.Equal(res1.Outcome, res2.Outcome);
                if (d1.Outcome == DuelOutcome.Ongoing) { d1.BeginTurn(); d2.BeginTurn(); }
            }
        }
    }

    [Fact]
    public void Swapping_the_seats_mirrors_the_result()
    {
        for (int seed = 0; seed < 300; seed++)
        {
            var rnd = new Random(seed);
            var d = RandomDuel(rnd);
            var m = new Duel(d.B().Clone(), d.A().Clone());
            m.State.Turn = d.State.Turn;
            for (int t = 0; t < 20 && d.Outcome == DuelOutcome.Ongoing; t++)
            {
                var a = RandomPlays(rnd); var b = RandomPlays(rnd);
                d.ResolveTurn(a, b); m.ResolveTurn(b, a);
                Assert.Equal(Dump(d.A()), Dump(m.B()));
                Assert.Equal(Dump(d.B()), Dump(m.A()));
                Assert.Equal(Mirror(d.Outcome), m.Outcome);
                if (d.Outcome == DuelOutcome.Ongoing) { d.BeginTurn(); m.BeginTurn(); }
            }
        }
    }

    [Fact]
    public void Preview_never_disagrees_with_real_resolution_when_the_opponent_is_idle()
    {
        for (int seed = 0; seed < 200; seed++)
        {
            var rnd = new Random(seed); var d = RandomDuel(rnd);
            var mine = RandomPlays(rnd);
            var p = new OpponentPreview(d.State, 0);
            foreach (var c in mine) p.Add(c);
            var before = d.State.Clone();
            d.ResolveTurn(mine, None);
            // Compare before end-of-turn effects only where the duel is still going and no end-of-turn rule could have fired.
            if (d.Outcome == DuelOutcome.Ongoing && before.Turn < 15 && d.A().Doom == 0 && d.B().Doom == 0)
            {
                Assert.Equal(Dump(d.B()).Split(' ')[1], Dump(p.Opponent).Split(' ')[1]);
                Assert.Equal(d.B().Hp, p.Opponent.Hp);
                Assert.Equal(d.A().Hp, p.Self.Hp);
            }
        }
    }

    [Fact]
    public void Adding_unrelated_Now_effects_never_changes_the_outcome()
    {
        for (int seed = 0; seed < 100; seed++)
        {
            var rnd = new Random(seed); var d1 = RandomDuel(rnd); var d2 = d1.State.Clone();
            var dd2 = new Duel(d2);
            var a = RandomPlays(rnd); var b = RandomPlays(rnd);
            var a2 = a.Select(p => new Play(p.Label, p.Effects.Append(new NowEffect(NowKind.Draw, 2)).ToArray())).ToArray();
            d1.ResolveTurn(a, b); dd2.ResolveTurn(a2, b);
            Assert.Equal(d1.StateHash, dd2.StateHash);
        }
    }
}
