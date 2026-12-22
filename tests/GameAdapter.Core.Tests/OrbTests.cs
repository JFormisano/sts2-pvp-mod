using System.Text;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;
using Xunit;

namespace Sts2Pvp.GameAdapter.Core.Tests;

/// <summary>Orbs as the duel sees them: the game computes orb values (Focus, Dark's stored value, Glass decay); the adapter records
/// them as unpowered damage and block. Lightning 3 passive / 8 evoke, Frost 2 / 5 (docs/data/v0.111.1-rules.json, rules.Orb).</summary>
internal static class Orbs
{
    private static readonly CommandMapper Mapper = new();

    public static GameCommand Hit(int amount) => new(CommandKind.Damage, amount) { Unpowered = true };
    public static GameCommand Block(int amount) => new(CommandKind.GainBlock, amount, Target: CommandTarget.Self) { Unpowered = true };

    public static Play TurnEnd(params GameCommand[] cmds) =>
        Mapper.Map(new CardInfo("ORB_PASSIVES_END", "Orb passives (end of turn)", cmds, TurnEnd: true)).Play;
    public static Play TurnStart(params GameCommand[] cmds) =>
        Mapper.Map(new CardInfo("ORB_PASSIVES_START", "Orb passives (turn start)", cmds, TurnStart: true)).Play;
    public static Play Dualcast(int evoke = 8) =>
        Mapper.Map(new CardInfo("DUALCAST", "Dualcast", new[] { Hit(evoke), Hit(evoke) })).Play;

    /// <summary>Both seats play their cards and the turn resolves.</summary>
    public static HotSeatSession Resolve(Fighter a, Fighter b, Play[] mine, Play[] theirs, int turn = 1)
    {
        var s = new HotSeatSession(a, b); s.Start();
        while (s.State.Turn < turn) { s.EndPlanning(); s.ConfirmHandoff(); s.EndPlanning(); s.Continue(); s.ConfirmHandoff(); }
        foreach (var p in mine) s.AddPlay(p);
        s.EndPlanning(); s.ConfirmHandoff();
        foreach (var p in theirs) s.AddPlay(p);
        s.EndPlanning();
        return s;
    }
}

public class OrbPassiveTests
{
    private static readonly Play[] Nothing = Array.Empty<Play>();

    [Fact]
    public void Frost_end_of_turn_block_protects_against_this_turns_attacks()
    {
        var s = Orbs.Resolve(new Fighter(50), new Fighter(50), new[] { Orbs.TurnEnd(Orbs.Block(2), Orbs.Block(2)) }, new[] { Cards.Strike() });
        Assert.Equal(48, s.State[0].Hp);
    }

    [Fact]
    public void Orb_block_ignores_dexterity_and_frail()
    {
        var me = new Fighter(50); me.AddPower(Powers.Dexterity, 3); me.AddPower(Powers.Frail, 2);
        var s = Orbs.Resolve(me, new Fighter(50), new[] { Orbs.TurnEnd(Orbs.Block(5)) }, new[] { Cards.Strike(10) });
        Assert.Equal(45, s.State[0].Hp);
    }

    [Fact]
    public void End_of_turn_orb_damage_comes_after_every_card_even_if_recorded_first()
    {
        var s = Orbs.Resolve(new Fighter(50), new Fighter(50), new[] { Orbs.TurnEnd(Orbs.Hit(3)), Cards.Strike() }, Nothing);
        Assert.Equal(new[] { 6, 3 }, s.LastResult!.Events.Where(e => e.Kind == EventKind.DamageToHp && e.Player == 1).Select(e => e.Amount));
    }

    [Fact]
    public void Orb_damage_ignores_strength_weak_and_vulnerable()
    {
        var me = new Fighter(50); me.AddPower(Powers.Strength, 4); me.AddPower(Powers.Weak, 2);
        var them = new Fighter(50); them.AddPower(Powers.Vulnerable, 2);
        var s = Orbs.Resolve(me, them, new[] { Orbs.TurnEnd(Orbs.Hit(3)), Orbs.Dualcast() }, Nothing);
        Assert.Equal(50 - 3 - 16, s.State[1].Hp);
    }

    [Fact]
    public void Orb_damage_is_not_doubled_in_sudden_death()
    {
        // Turn 16: doubling is on, and there is no sudden-death HP loss this turn.
        var s = Orbs.Resolve(new Fighter(500), new Fighter(500), new[] { Orbs.Dualcast(), Orbs.TurnEnd(Orbs.Hit(3)) }, Nothing, turn: 16);
        int before = 500 - new DuelRules().SuddenDeathHpLoss(15); // turn 15's HP loss has already landed
        Assert.Equal(before - 19, s.State[1].Hp);
    }

    [Fact]
    public void Orb_damage_is_blockable()
    {
        var s = Orbs.Resolve(new Fighter(50), new Fighter(50), new[] { Orbs.Dualcast() }, new[] { Cards.Defend() });
        Assert.Equal(50 - (16 - 5), s.State[1].Hp);
    }

    [Fact]
    public void Osty_does_not_soak_orb_damage_because_it_is_not_a_powered_attack()
    {
        var necro = new Fighter(50, 10); necro.AddPower(Powers.DieForYou, 1);
        var s = Orbs.Resolve(new Fighter(50), necro, new[] { Orbs.Dualcast() }, Nothing);
        Assert.Equal(34, s.State[1].Hp);
        Assert.Equal(10, s.State[1].OstyHp);
    }

    [Fact]
    public void Orb_passives_do_not_count_as_a_card_for_strangle()
    {
        Fighter Strangled() { var f = new Fighter(50); f.AddPower(Powers.Strangle, 4); return f; }
        var orb = Orbs.Resolve(new Fighter(50), Strangled(), new[] { Orbs.TurnStart(Orbs.Block(2)), Orbs.TurnEnd(Orbs.Hit(3)) }, Nothing);
        Assert.Equal(47, orb.State[1].Hp);
        var card = Orbs.Resolve(new Fighter(50), Strangled(), new[] { Cards.Strike() }, Nothing);
        Assert.Equal(40, card.State[1].Hp); // control: a card does set Strangle off
    }

    [Fact]
    public void Turn_start_block_is_up_before_attacks()
    {
        var s = Orbs.Resolve(new Fighter(50), new Fighter(50), new[] { Orbs.TurnStart(Orbs.Block(5)) }, new[] { Cards.Strike() });
        Assert.Equal(49, s.State[0].Hp);
    }

    [Fact]
    public void A_passive_can_be_the_killing_blow()
    {
        var s = Orbs.Resolve(new Fighter(50), new Fighter(3), new[] { Orbs.TurnEnd(Orbs.Hit(3)) }, Nothing);
        Assert.Equal(DuelOutcome.Player0Wins, s.Outcome);
    }
}

public class DualcastTests
{
    [Fact]
    public void Two_evokes_merge_into_two_unpowered_hits()
    {
        var d = Assert.IsType<Damage>(Assert.Single(Orbs.Dualcast().Effects));
        Assert.Equal((8, 2, true), (d.Base, d.Hits, d.Unpowered));
    }

    [Fact]
    public void The_preview_shows_both_evokes_at_once_and_the_real_opponent_is_untouched()
    {
        var s = new HotSeatSession(new Fighter(50), new Fighter(50)); s.Start();
        s.AddPlay(Orbs.Dualcast());
        Assert.Equal(34, s.Preview!.Opponent.Hp);
        Assert.Equal(50, s.State[1].Hp);
        Assert.True(s.UndoLast());
        Assert.Equal(50, s.Preview!.Opponent.Hp);
    }

    [Fact]
    public void Unpowered_and_powered_hits_do_not_merge()
    {
        var play = new CommandMapper().Map(new CardInfo("X", "X", new[] { Orbs.Hit(8), new GameCommand(CommandKind.Damage, 8) })).Play;
        Assert.Equal(2, play.Effects.Count);
    }
}

/// <summary>The orb snapshot over the network: what the opponent can learn before the turn resolves.</summary>
public class OrbWireTests
{
    private sealed class Tap(ITransport inner, List<string> sent) : ITransport
    {
        public bool IsConnected => inner.IsConnected;
        public bool Send(byte[] frame) { sent.Add(Encoding.UTF8.GetString(frame)); return inner.Send(frame); }
        public bool TryReceive(out byte[] frame) => inner.TryReceive(out frame);
        public void Close() => inner.Close();
        public void Dispose() => inner.Dispose();
    }

    private sealed record Duelists(NetDuelSession Host, NetDuelSession Client, Action Pump, List<string> HostSent);

    private static Duelists Start()
    {
        var clock = new ManualClock();
        var (a, b) = LoopbackTransport.CreatePair();
        var sent = new List<string>();
        SessionOptions O(string n) => new() { PlayerName = n, Seed = "S", Clock = clock };
        var h = new NetSession(new Tap(a, sent), true, O("h")); var c = new NetSession(b, false, O("c"));
        void Pump() { for (int i = 0; i < 10; i++) { h.Pump(); c.Pump(); } }
        c.Start(); h.Start(); Pump(); h.SetReady(); c.SetReady(); Pump();
        h.FinishAct(1, 16); c.FinishAct(1, 16); Pump();
        var hs = new NetDuelSession(h, 1, new Fighter(50), new Fighter(50));
        var cs = new NetDuelSession(c, 1, new Fighter(50), new Fighter(50));
        hs.Start(); cs.Start(); Pump();
        sent.Clear();
        return new Duelists(hs, cs, Pump, sent);
    }

    private static bool IsPing(string frame) => frame.Contains("\"ping\"");

    [Fact]
    public void Only_the_start_of_turn_snapshot_crosses_the_wire_before_both_end_the_turn()
    {
        var d = Start();
        d.Host.PublishOrbs(0, new[] { "LIGHTNING_ORB" }); d.Pump();
        d.HostSent.RemoveAll(IsPing);
        Assert.Contains("orbs", Assert.Single(d.HostSent));
        d.HostSent.Clear();

        // Channel Frost, evoke Lightning with Dualcast and run the end-of-turn passive: nothing may leave the machine.
        d.Host.AddPlay(Orbs.Dualcast());
        d.Host.AddPlay(Orbs.TurnEnd(Orbs.Block(2))); d.Pump();
        Assert.DoesNotContain(d.HostSent, f => !IsPing(f));
        Assert.Equal(new[] { "LIGHTNING_ORB" }, d.Client.OpponentOrbs);
        Assert.Equal(50, d.Client.State[1].Hp);
        Assert.Equal(50, d.Client.Preview!.Self.Hp);

        // The host ends first: only a commitment goes out, with nothing readable in it.
        d.Host.EndPlanning(); d.Pump();
        var frames = d.HostSent.Where(f => !IsPing(f)).ToList();
        Assert.Contains("commit", Assert.Single(frames));
        Assert.DoesNotContain("DUALCAST", frames[0], StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("FROST", frames[0], StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new[] { "LIGHTNING_ORB" }, d.Client.OpponentOrbs);
        Assert.Equal(50, d.Client.State[1].Hp);
    }

    [Fact]
    public void Orb_damage_and_block_resolve_the_same_on_both_machines_and_the_next_snapshot_shows_the_change()
    {
        var d = Start();
        d.Host.PublishOrbs(0, new[] { "LIGHTNING_ORB" });
        d.Client.PublishOrbs(1, Array.Empty<string>()); d.Pump();
        d.Host.AddPlay(Orbs.Dualcast()); d.Host.AddPlay(Orbs.TurnEnd(Orbs.Block(2)));
        d.Client.AddPlay(Cards.Strike());
        d.Host.EndPlanning(); d.Client.EndPlanning(); d.Pump();

        foreach (var s in new[] { d.Host, d.Client })
        {
            Assert.Equal(AdapterPhase.TurnResolved, s.Phase);
            Assert.Equal(46, s.State[0].Hp);
            Assert.Equal(34, s.State[1].Hp);
            Assert.Empty(s.OpponentOrbs);
        }
        Assert.Equal(d.Host.LastResult!.StateHash, d.Client.LastResult!.StateHash);

        d.Host.Continue(); d.Client.Continue(); d.Pump();
        Assert.Empty(d.Client.OpponentOrbs); // turn 1's snapshot is not carried into turn 2
        d.Host.PublishOrbs(0, new[] { "FROST_ORB" }); d.Pump();
        Assert.Equal(new[] { "FROST_ORB" }, d.Client.OpponentOrbs);
    }

    [Fact]
    public void A_snapshot_that_arrives_before_the_other_side_opens_the_turn_is_kept()
    {
        var d = Start();
        d.Host.AddPlay(Cards.Defend()); d.Client.AddPlay(Cards.Defend());
        d.Host.EndPlanning(); d.Client.EndPlanning(); d.Pump();
        d.Host.Continue(); d.Host.PublishOrbs(0, new[] { "DARK_ORB" }); d.Pump();
        d.Client.Continue(); d.Pump();
        Assert.Equal(new[] { "DARK_ORB" }, d.Client.OpponentOrbs);
    }
}
