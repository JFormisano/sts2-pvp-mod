using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;
using Xunit;

namespace Sts2Pvp.GameAdapter.Core.Tests;

public class ReadoutTests
{
    private static readonly Play Strike = new("Strike", new Damage(6));
    private static readonly Play Potion = new("FIRE_POTION", new Damage(20, Unpowered: true)) { Traits = PlayTraits.Potion };

    [Fact]
    public void Every_counting_power_is_listed_with_its_amount()
    {
        var f = new Fighter(50, ostyHp: 5);
        f.Set(Powers.Thorns, 3); f.Set(Powers.Intangible, 1); f.Set(Powers.DemonForm, 2); f.Set(Powers.Plating, 4); f.Set(Powers.PenNib, 4);
        Assert.Equal(new[] { (Powers.DemonForm, 2), (Powers.Intangible, 1), (Powers.PenNib, 3), (Powers.Plating, 4), (Powers.Thorns, 3) },
            DuelReadout.ShownPowers(f));
    }

    [Fact]
    public void Only_cards_and_potions_count_as_played()
    {
        var relic = new Play("ANCHOR", new GainBlock(10)) { TurnStart = true };
        var orbs = new Play("Orb passives (end of turn)", new GainBlock(2)) { TurnEnd = true };
        var trigger = new Play("Trigger", new GainBlock(1)) { Traits = PlayTraits.Trigger };
        Assert.Equal(new[] { Strike, Potion }, DuelReadout.Played(new[] { relic, Strike, trigger, Potion, orbs }));
    }

    [Fact]
    public void Hot_seat_shows_the_other_players_plays_only_after_the_turn_resolves()
    {
        var s = new HotSeatSession(new Fighter(50), new Fighter(50));
        s.Start();
        s.AddPlay(Strike); s.EndPlanning(); s.ConfirmHandoff();
        Assert.Null(s.OpponentLastPlayed);
        s.AddPlay(Potion); s.EndPlanning(); s.Continue(); s.ConfirmHandoff();
        Assert.Equal("FIRE_POTION", Assert.Single(s.OpponentLastPlayed!).Label);
    }

    [Fact]
    public void Network_opponent_plays_appear_at_the_reveal_and_stay_until_the_next_one()
    {
        var clock = new ManualClock();
        var (a, b) = LoopbackTransport.CreatePair();
        SessionOptions O(string n) => new() { PlayerName = n, Seed = "S", Clock = clock };
        var h = new NetSession(a, true, O("h")); var c = new NetSession(b, false, O("c"));
        void Pump() { for (int i = 0; i < 10; i++) { h.Pump(); c.Pump(); } }
        c.Start(); h.Start(); Pump(); h.SetReady(); c.SetReady(); Pump();
        h.FinishAct(1, 16); c.FinishAct(1, 16); Pump();
        var hs = new NetDuelSession(h, 1, new Fighter(50), new Fighter(50));
        var cs = new NetDuelSession(c, 1, new Fighter(50), new Fighter(50));
        hs.Start(); cs.Start(); Pump();

        cs.AddPlay(Strike); cs.EndPlanning(); Pump();
        Assert.Null(hs.OpponentLastPlayed); // they have ended, we have not
        hs.EndPlanning(); Pump();
        Assert.Equal("Strike", Assert.Single(hs.OpponentLastPlayed!).Label);
        Assert.Empty(cs.OpponentLastPlayed!);

        hs.Continue(); cs.Continue(); Pump();
        cs.AddPlay(Potion);
        Assert.Equal("Strike", Assert.Single(hs.OpponentLastPlayed!).Label);
    }
}
