using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;
using Xunit;

namespace Sts2Pvp.GameAdapter.Core.Tests;

public class TurnForecastTests
{
    private static HotSeatSession Duel(Action<Fighter>? me = null, Action<Fighter>? them = null, int? ostyHp = null)
    {
        var (a, b) = (new Fighter(50), new Fighter(50, ostyHp));
        me?.Invoke(a); them?.Invoke(b);
        var s = new HotSeatSession(a, b);
        s.Start();
        return s;
    }

    private static TurnForecast Forecast(HotSeatSession s, params Play[] turnEnd) => TurnForecast.For(s, 0, turnEnd)!;

    [Fact]
    public void Damage_is_one_total_before_block_with_strength_and_vulnerable()
    {
        var s = Duel(me: f => f.Set(Powers.Strength, 2));
        s.AddPlay(Cards.Bash());   // 8 + 2
        s.AddPlay(Cards.Strike()); // (6 + 2) x 1.5
        Assert.Equal(22, Forecast(s).Damage);
    }

    [Fact]
    public void Weak_on_you_lowers_the_total()
    {
        var s = Duel(me: f => f.Set(Powers.Weak, 1));
        s.AddPlay(Cards.Strike(8));
        Assert.Equal(6, Forecast(s).Damage);
    }

    [Fact]
    public void Osty_soaking_the_hit_or_being_aimed_at_keeps_one_total()
    {
        var s = Duel(ostyHp: 4);
        s.AddPlay(Cards.Strike(10));
        s.AddPlay(new Play("Aimed", new Damage(3, Target: DamageTarget.OpponentOsty)));
        Assert.Equal(13, Forecast(s).Damage);
    }

    [Fact]
    public void A_potion_counts()
    {
        var s = Duel();
        s.AddPlay(new Play("FIRE_POTION", new Damage(20, Unpowered: true)) { Traits = PlayTraits.Potion });
        Assert.Equal(20, Forecast(s).Damage);
    }

    [Fact]
    public void The_start_of_turn_state_and_its_hash_are_untouched()
    {
        var s = Duel(me: f => f.Set(Powers.Plating, 3));
        var hash = s.State.ComputeHash();
        s.AddPlay(Cards.Bash());
        Forecast(s, new Play("CLOAK_CLASP", new GainBlock(2, true)) { TurnEnd = true });
        Assert.Equal(hash, s.State.ComputeHash());
        Assert.Equal(50, s.State[1].Hp);
        Assert.Equal(0, s.State[1].Vulnerable);
    }

    [Fact]
    public void Block_is_what_you_have_when_the_attacks_start()
    {
        var s = Duel(me: f => { f.Set(Powers.Plating, 4); f.Set(Powers.Metallicize, 2); });
        Assert.Equal(6, Forecast(s).Block); // before any card
        s.AddPlay(Cards.Defend());
        var clasp = new Play("CLOAK_CLASP", new GainBlock(3, true)) { TurnEnd = true };
        Assert.Equal(14, Forecast(s, clasp).Block);
        s.AddPlay(clasp); // ending the turn queues it: it isn't counted twice
        Assert.Equal(14, Forecast(s, clasp).Block);
    }

    [Fact]
    public void Pending_powers_are_the_amounts_added_on_each_side()
    {
        var s = Duel(me: f => f.Set(Powers.Vigor, 5), them: f => f.Set(Powers.Vulnerable, 1));
        s.AddPlay(Cards.Bash());
        s.AddPlay(Cards.Inflame());
        var forecast = Forecast(s);
        Assert.Equal(new[] { (Powers.Strength, 2) }, forecast.Mine); // Vigor used up is not an amount added
        Assert.Equal(new[] { (Powers.Vulnerable, 2) }, forecast.Theirs);
    }

    [Fact]
    public void Strength_taken_from_the_opponent_shows_as_a_loss()
    {
        var s = Duel();
        s.AddPlay(new Play("Dark Shackles", new ApplyPower(PowerTarget.Opponent, Powers.StrengthSap, 9)));
        Assert.Contains((Powers.Strength, -9), Forecast(s).Theirs);
    }

    [Fact]
    public void Only_the_player_planning_gets_a_forecast()
    {
        var s = Duel();
        s.AddPlay(Cards.Strike());
        Assert.Null(TurnForecast.For(s, 1, Array.Empty<Play>()));
        s.EndPlanning();
        Assert.Null(TurnForecast.For(s, 0, Array.Empty<Play>()));
        s.ConfirmHandoff();
        Assert.Equal(0, TurnForecast.For(s, 1, Array.Empty<Play>())!.Damage); // the other side's plays show nothing
    }

    [Fact]
    public void The_line_after_a_resolved_turn_says_where_the_damage_went()
    {
        var s = Duel(ostyHp: 4);
        s.AddPlay(Cards.Strike(10)); s.EndPlanning(); s.ConfirmHandoff();
        s.AddPlay(Cards.Defend(7)); s.EndPlanning();
        Assert.Equal("AFTER turn=1 block0=0 block1=0 osty0=- osty1=1 blocked0=0 blocked1=7 ostyhit0=0 ostyhit1=3",
            ResolutionLog.Defenses(s.State, s.LastResult!));
    }

    [Fact]
    public void Net_duel_forecast_says_nothing_about_the_other_sides_plays()
    {
        var clock = new ManualClock();
        var (a, b) = LoopbackTransport.CreatePair();
        SessionOptions O(string n) => new() { PlayerName = n, Seed = "S", Clock = clock };
        var h = new NetSession(a, true, O("h")); var c = new NetSession(b, false, O("c"));
        void Pump() { for (int i = 0; i < 10; i++) { h.Pump(); c.Pump(); } }
        c.Start(); h.Start(); Pump(); h.SetReady(); c.SetReady(); Pump(); h.FinishAct(1, 16); c.FinishAct(1, 16); Pump();
        var hs = new NetDuelSession(h, 1, new Fighter(50), new Fighter(50)); var cs = new NetDuelSession(c, 1, new Fighter(50), new Fighter(50));
        hs.Start(); cs.Start(); Pump();

        hs.AddPlay(Cards.Strike(10));
        var before = TurnForecast.For(hs, 0, Array.Empty<Play>())!;
        cs.AddPlay(Cards.Defend(7)); cs.AddPlay(Cards.Bash()); cs.EndPlanning(); Pump(); // they are done; we are still planning
        var after = TurnForecast.For(hs, 0, Array.Empty<Play>())!;

        Assert.Equal((before.Damage, before.Block), (after.Damage, after.Block));
        Assert.Equal(before.Mine, after.Mine);
        Assert.Equal(before.Theirs, after.Theirs);
        Assert.Equal(50, hs.State[1].Hp);
        hs.EndPlanning(); Pump();
        Assert.Equal(hs.LastResult!.StateHash, cs.LastResult!.StateHash);
    }
}
