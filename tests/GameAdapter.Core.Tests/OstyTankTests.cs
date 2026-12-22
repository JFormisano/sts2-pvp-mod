using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;
using Xunit;

/// <summary>A hit aimed at the player goes to their living Osty, while planning and when the turn resolves, on both copies.</summary>
public class OstyTankTests
{
    private static Play Hit(DamageTarget aim = DamageTarget.Opponent, int hits = 1) => new("Strike", new Damage(6, hits, aim)) { Traits = PlayTraits.Attack };

    /// <summary>Two copies of one duel; <paramref name="attacker"/> queues the plays and the other side has Osty.</summary>
    private static void Check(int attacker, int osty, Play[] plays, (int Hp, int Osty) planned, (int Hp, int Osty) resolved)
    {
        var (a, b) = LoopbackTransport.CreatePair();
        SessionOptions Options(string n) => new() { PlayerName = n, Seed = "S", Clock = new ManualClock() };
        var h = new NetSession(a, true, Options("h")); var c = new NetSession(b, false, Options("c"));
        void Pump() { for (int i = 0; i < 10; i++) { h.Pump(); c.Pump(); } }
        c.Start(); h.Start(); Pump(); h.SetReady(); c.SetReady(); Pump();
        h.FinishAct(1, 16); c.FinishAct(1, 16); Pump();
        Fighter P0() => new(200, attacker == 1 ? osty : null);
        Fighter P1() => new(200, attacker == 0 ? osty : null);
        var copies = new[] { new NetDuelSession(h, 1, P0(), P1()), new NetDuelSession(c, 1, P0(), P1()) };
        foreach (var copy in copies) copy.Start();
        Pump();

        int defender = 1 - attacker;
        foreach (var play in plays) copies[attacker].AddPlay(play);
        var seen = copies[attacker].Preview!.Opponent;
        Assert.Equal(planned, (seen.Hp, seen.OstyHp!.Value));
        copies[0].EndPlanning(); copies[1].EndPlanning(); Pump();

        foreach (var copy in copies) Assert.Equal(resolved, (copy.State[defender].Hp, copy.State[defender].OstyHp!.Value));
        Assert.Equal(copies[0].LastResult!.StateHash, copies[1].LastResult!.StateHash);
    }

    [Theory, InlineData(0), InlineData(1)]
    public void A_hit_on_the_player_goes_to_Osty(int attacker) => Check(attacker, 10, new[] { Hit() }, (200, 4), (200, 4));

    [Theory, InlineData(0), InlineData(1)]
    public void Only_what_Osty_cannot_take_reaches_the_player(int attacker) => Check(attacker, 3, new[] { Hit() }, (197, 0), (197, 0));

    [Theory, InlineData(0), InlineData(1)]
    public void Each_hit_of_a_multi_hit_attack_goes_to_Osty_until_he_dies(int attacker) => Check(attacker, 10, new[] { Hit(hits: 3) }, (192, 0), (192, 0));

    [Theory, InlineData(0), InlineData(1)]
    public void Once_an_earlier_hit_has_killed_Osty_the_next_reaches_the_player(int attacker) =>
        Check(attacker, 3, new[] { Hit(DamageTarget.OpponentOsty), Hit() }, (194, 0), (194, 0));

    [Theory, InlineData(0), InlineData(1)]
    public void Osty_does_not_take_Poison_or_Doom(int attacker) => Check(attacker, 10,
        new[] { new Play("Poison", new ApplyPower(PowerTarget.Opponent, Powers.Poison, 5), new ApplyPower(PowerTarget.Opponent, Powers.Doom, 500)) },
        (200, 10), (0, 10));

    [Fact]
    public void Osty_does_not_take_HP_loss()
    {
        var duel = new Duel(new Fighter(200, 10), new Fighter(200));
        duel.BeginTurn();
        duel.ResolveTurn(new[] { new Play("Offering", new LoseHp(6)) }, Array.Empty<Play>());
        Assert.Equal((194, 10), (duel.State[0].Hp, duel.State[0].OstyHp!.Value));
    }
}

public class OstyTankScenarioTests
{
    private static RunRecord Run(DamageTarget aim)
    {
        var duel = new Duel(new Fighter(200), new Fighter(200, 10));
        var record = new RunRecord();
        foreach (var (turn, strikes) in new[] { (1, 1), (2, 3) })
        {
            duel.BeginTurn();
            var preview = new OpponentPreview(duel.State, 0);
            var t = record.Turn(turn);
            for (int i = 0; i < strikes; i++) { t.Plays.Add(new Play("Strike", new Damage(6, Target: aim))); preview.Add(t.Plays[^1]); }
            t.PlannedHp = preview.Opponent.Hp;
            t.PlannedOstyHp = Math.Max(1, preview.Opponent.OstyHp!.Value); // the screen keeps him at 1
            duel.ResolveTurn(t.Plays, new[] { Cards.Strike(), Cards.Defend() });
            t.After = duel.State.Clone();
        }
        return record;
    }

    [Fact]
    public void Passes_when_Osty_takes_the_hits() => Assert.Null(AutoplayChecks.OstyTank(Run(DamageTarget.Opponent)));

    [Fact]
    public void Fails_when_the_strikes_went_at_Osty() => Assert.NotNull(AutoplayChecks.OstyTank(Run(DamageTarget.OpponentOsty)));
}
