using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;
using Xunit;

namespace GameAdapter.Core.Tests;

public class CommandMapperTests
{
    private readonly CommandMapper _m = new();

    [Theory]
    [InlineData("POWER.VULNERABLE", Powers.Vulnerable)]
    [InlineData("VulnerablePower", Powers.Vulnerable)]
    [InlineData("STRENGTH_POWER", Powers.Strength)]
    [InlineData("DieForYouPower", Powers.DieForYou)]
    public void Maps_power_ids(string id, string expected) => Assert.Equal(expected, _m.MapPower(id));

    [Fact] public void Unknown_power_is_null() => Assert.Null(_m.MapPower("POWER.PANACHE"));

    [Fact]
    public void Bash_maps_to_damage_then_vulnerable()
    {
        var r = _m.Map(new CardInfo("BASH", "Bash", new[]
        {
            new GameCommand(CommandKind.Damage, 8),
            new GameCommand(CommandKind.ApplyPower, 2, PowerId: "VulnerablePower", Target: CommandTarget.Opponent),
        }));
        Assert.Equal(new Effect[] { new Damage(8), new ApplyPower(PowerTarget.Opponent, Powers.Vulnerable, 2) }, r.Play.Effects);
        Assert.Empty(r.Warnings);
    }

    [Fact]
    public void Consecutive_identical_hits_merge()
    {
        var hit = new GameCommand(CommandKind.Damage, 3);
        var r = _m.Map(new CardInfo("TWIN", "Twin Strike", new[] { hit, hit }));
        Assert.Equal(new Effect[] { new Damage(3, 2) }, r.Play.Effects);
    }

    [Fact]
    public void Unmodelled_power_warns_and_is_dropped()
    {
        var r = _m.Map(new CardInfo("X", "X", new[] { new GameCommand(CommandKind.ApplyPower, 1, PowerId: "NoSuchPower", Target: CommandTarget.Self) }));
        Assert.Empty(r.Play.Effects);
        Assert.Single(r.Warnings);
    }

    [Fact]
    public void Self_block_and_now_effects_map()
    {
        var r = _m.Map(new CardInfo("D", "Defend", new[]
        {
            new GameCommand(CommandKind.GainBlock, 5, Target: CommandTarget.Self),
            new GameCommand(CommandKind.Now, 1, NowKind: NowKind.Draw),
        }));
        Assert.Equal(new Effect[] { new GainBlock(5), new NowEffect(NowKind.Draw, 1) }, r.Play.Effects);
    }
}

public class PlayCodecTests
{
    [Fact]
    public void Round_trips_every_effect_kind()
    {
        var play = new Play("All",
            new NowEffect(NowKind.Draw, 2), new GainBlock(7),
            new Damage(4, 3, DamageTarget.Both, true, DamageSource.OwnBlock, 3),
            new ApplyPower(PowerTarget.Opponent, Powers.Poison, 5), new ApplyPower(PowerTarget.Self, Powers.Strength, 2),
            new LoseHp(6), new Heal(3), new SummonOsty(9));
        var back = PlayCodec.FromItem(PlayCodec.ToItem(play));
        Assert.Equal(play.Label, back.Label);
        Assert.Equal(play.Effects, back.Effects);
    }
}

public class HotSeatTests
{
    private static HotSeatSession New(int hp = 50) { var s = new HotSeatSession(new Fighter(hp), new Fighter(hp)); s.Start(); return s; }

    [Fact]
    public void Flow_is_plan_handoff_plan_resolve()
    {
        var s = New();
        Assert.Equal(AdapterPhase.Planning, s.Phase); Assert.Equal(0, s.ActivePlayer); Assert.Equal(1, s.Turn);
        s.AddPlay(Cards.Strike());
        s.EndPlanning();
        Assert.Equal(AdapterPhase.Handoff, s.Phase);
        s.ConfirmHandoff();
        Assert.Equal(1, s.ActivePlayer);
        s.AddPlay(Cards.Defend());
        s.EndPlanning();
        Assert.Equal(AdapterPhase.TurnResolved, s.Phase);
        Assert.Equal(49, s.State[1].Hp); // Strike 6 into Defend 5
        Assert.Equal(50 - 0, s.State[0].Hp);
        s.Continue();
        Assert.Equal(2, s.Turn); Assert.Equal(0, s.ActivePlayer); Assert.Equal(AdapterPhase.Handoff, s.Phase);
        Assert.Empty(s.PendingPlays(0)); Assert.Null(s.Preview);
        s.ConfirmHandoff();
        Assert.Equal(AdapterPhase.Planning, s.Phase);
    }

    [Fact]
    public void Plans_are_hidden_from_the_other_player_and_during_handoff()
    {
        var s = New();
        s.AddPlay(Cards.Strike());
        Assert.Single(s.PendingPlays(0));
        Assert.Empty(s.PendingPlays(1));
        s.EndPlanning();
        Assert.Empty(s.PendingPlays(0)); Assert.Empty(s.PendingPlays(1));
        Assert.Null(s.Preview);
        s.ConfirmHandoff();
        Assert.Empty(s.PendingPlays(0)); // player 0's plans stay hidden from the seat
        Assert.Empty(s.PendingPlays(1));
    }

    [Fact]
    public void Preview_shows_only_own_plays()
    {
        var s = New();
        Assert.Equal(50, s.Preview!.Opponent.Hp);
        s.AddPlay(Cards.Strike());
        Assert.Equal(44, s.Preview!.Opponent.Hp);
        Assert.True(s.UndoLast());
        Assert.Equal(50, s.Preview!.Opponent.Hp);
        Assert.False(s.UndoLast());
    }

    [Fact]
    public void Timer_is_120s_and_auto_ends_planning_keeping_plays()
    {
        var s = New();
        Assert.Equal(TimeSpan.FromSeconds(120), s.TimeRemaining);
        s.AddPlay(Cards.Strike());
        s.Tick(TimeSpan.FromSeconds(119));
        Assert.Equal(AdapterPhase.Planning, s.Phase);
        s.Tick(TimeSpan.FromSeconds(2));
        Assert.Equal(AdapterPhase.Handoff, s.Phase);
        s.ConfirmHandoff();
        Assert.Equal(TimeSpan.FromSeconds(120), s.TimeRemaining); // fresh timer for player 1
        s.Tick(TimeSpan.FromSeconds(120));
        Assert.Equal(AdapterPhase.TurnResolved, s.Phase);
        Assert.Equal(44, s.State[1].Hp); // player 0's queued Strike still landed
    }

    [Fact]
    public void Lethal_turn_ends_the_duel()
    {
        var s = new HotSeatSession(new Fighter(5), new Fighter(5)); s.Start();
        DuelOutcome? ended = null; s.DuelEnded += o => ended = o;
        s.AddPlay(Cards.Strike()); s.EndPlanning(); s.ConfirmHandoff(); s.EndPlanning();
        Assert.Equal(AdapterPhase.Over, s.Phase); Assert.Equal(DuelOutcome.Player0Wins, ended);
        Assert.Throws<InvalidOperationException>(() => s.AddPlay(Cards.Strike()));
    }

    [Fact]
    public void Calls_in_the_wrong_phase_throw()
    {
        var s = New();
        Assert.Throws<InvalidOperationException>(() => s.ConfirmHandoff());
        Assert.Throws<InvalidOperationException>(() => s.Continue());
        s.EndPlanning();
        Assert.Throws<InvalidOperationException>(() => s.AddPlay(Cards.Strike()));
    }
}

public class ResolutionLogTests
{
    [Fact]
    public void One_line_with_turn_hp_hash_and_outcome()
    {
        var s = new HotSeatSession(new Fighter(50), new Fighter(50)); s.Start();
        s.AddPlay(Cards.Strike()); s.EndPlanning(); s.ConfirmHandoff(); s.EndPlanning();
        Assert.Equal($"RESOLVED turn=1 hp0=50 hp1=44 hash={s.LastResult!.StateHash} outcome=Ongoing", ResolutionLog.Format(s.State, s.LastResult));
    }

    [Fact]
    public void Clock_is_paused_during_handoff()
    {
        var s = new HotSeatSession(new Fighter(50), new Fighter(50)); s.Start();
        s.Tick(TimeSpan.FromSeconds(30)); s.EndPlanning();
        s.Tick(TimeSpan.FromSeconds(500));
        Assert.Equal(AdapterPhase.Handoff, s.Phase);
        s.ConfirmHandoff();
        Assert.Equal(TimeSpan.FromSeconds(120), s.TimeRemaining);
    }
}

public class PotionTests
{
    [Fact]
    public void Potion_maps_like_a_card_and_sits_in_play_order()
    {
        var m = new CommandMapper();
        var potion = m.Map(new CardInfo("FIRE_POTION", "Fire Potion", new[] { new GameCommand(CommandKind.Damage, 20) })).Play;
        var s = new HotSeatSession(new Fighter(50), new Fighter(50)); s.Start();
        s.AddPlay(Cards.Strike()); s.AddPlay(potion);
        Assert.Equal(new[] { "Strike", "Fire Potion" }, s.PendingPlays(0).Select(p => p.Label));
        Assert.Equal(24, s.Preview!.Opponent.Hp);
    }
}

public class NetDuelSessionTests
{
    private static (NetDuelSession host, NetDuelSession client, Action pump, ManualClock clock) Setup(int hp = 50)
    {
        var clock = new ManualClock();
        var (a, b) = LoopbackTransport.CreatePair();
        SessionOptions O(string n) => new() { PlayerName = n, Seed = "S", Clock = clock };
        var h = new NetSession(a, true, O("h")); var c = new NetSession(b, false, O("c"));
        void Pump() { for (int i = 0; i < 10; i++) { h.Pump(); c.Pump(); } }
        c.Start(); h.Start(); Pump(); h.SetReady(); c.SetReady(); Pump();
        h.FinishAct(1, 16); c.FinishAct(1, 16); Pump();
        var hs = new NetDuelSession(h, 1, new Fighter(hp), new Fighter(hp));
        var cs = new NetDuelSession(c, 1, new Fighter(hp), new Fighter(hp));
        hs.Start(); cs.Start(); Pump();
        return (hs, cs, Pump, clock);
    }

    [Fact]
    public void Both_sides_resolve_the_same_turn_and_agree()
    {
        var (h, c, pump, _) = Setup();
        Assert.Equal(AdapterPhase.Planning, h.Phase); Assert.Equal(AdapterPhase.Planning, c.Phase);
        h.AddPlay(Cards.Bash()); c.AddPlay(Cards.Defend());
        h.EndPlanning(); pump();
        Assert.Equal(AdapterPhase.WaitingForOpponent, h.Phase);
        Assert.Empty(h.PendingPlays(0)); // hidden while waiting
        c.EndPlanning(); pump();
        Assert.Equal(AdapterPhase.TurnResolved, h.Phase); Assert.Equal(AdapterPhase.TurnResolved, c.Phase);
        Assert.Equal(h.LastResult!.StateHash, c.LastResult!.StateHash);
        Assert.Equal(47, h.State[1].Hp); Assert.Equal(2, c.State[1].Vulnerable);
        h.Continue(); c.Continue(); pump();
        Assert.Equal(2, h.Turn); Assert.Equal(AdapterPhase.Planning, c.Phase);
    }

    [Fact]
    public void Lethal_duel_ends_on_both_sides_with_the_same_result()
    {
        var (h, c, pump, _) = Setup(5);
        DuelOutcome? ho = null, co = null; h.DuelEnded += o => ho = o; c.DuelEnded += o => co = o;
        h.AddPlay(Cards.Strike()); h.EndPlanning(); c.EndPlanning(); pump();
        Assert.Equal(DuelOutcome.Player0Wins, ho); Assert.Equal(DuelOutcome.Player0Wins, co);
        Assert.Equal(AdapterPhase.Over, c.Phase);
    }

    [Fact]
    public void Timer_expiry_commits_pending_plays()
    {
        var (h, c, pump, clock) = Setup();
        h.AddPlay(Cards.Strike());
        for (int i = 0; i < 125; i++) { clock.Advance(TimeSpan.FromSeconds(1)); pump(); h.Tick(default); c.Tick(default); }
        Assert.Equal(AdapterPhase.TurnResolved, h.Phase);
        Assert.Equal(44, h.State[1].Hp);
    }
}

public class AutoplayScriptTests
{
    private static readonly HandCard[] Hand =
    {
        new("STRIKE_IRONCLAD", 1), new("STRIKE_IRONCLAD", 1), new("DEFEND_IRONCLAD", 1), new("BASH", 2), new("STRIKE_IRONCLAD", 1),
    };

    [Fact]
    public void Every_scenario_is_findable_and_ends_with_an_end_or_timer_step()
    {
        foreach (var sc in AutoplayScripts.All)
        {
            Assert.Same(sc, AutoplayScripts.Find(sc.Name.ToUpperInvariant()));
            var steps = AutoplayScripts.PlanTurn(sc, sc.Name == "idletimeout" ? 3 : 2, Hand, 3, false); // idletimeout waits on turns 1 and 2
            Assert.Equal(StepKind.EndTurn, steps[^1].Kind);
        }
        Assert.Null(AutoplayScripts.Find("nope"));
    }

    [Fact]
    public void Win_plays_bash_first_then_strike_within_energy()
    {
        var steps = AutoplayScripts.PlanTurn(AutoplayScripts.Find("win")!, 1, Hand, 3, false);
        Assert.Equal(new[] { "BASH", "STRIKE_IRONCLAD", "EndTurn" }, steps.Select(s => s.Kind == StepKind.EndTurn ? "EndTurn" : s.Id));
    }

    [Fact]
    public void Loss_only_ends_the_turn() =>
        Assert.Equal(new[] { StepKind.EndTurn }, AutoplayScripts.PlanTurn(AutoplayScripts.Find("loss")!, 1, Hand, 3, false).Select(s => s.Kind));

    [Fact]
    public void Timer_turn_one_plays_one_strike_then_waits()
    {
        var steps = AutoplayScripts.PlanTurn(AutoplayScripts.Find("timer")!, 1, Hand, 3, false);
        Assert.Equal(new[] { StepKind.Card, StepKind.WaitForTimer }, steps.Select(s => s.Kind));
    }

    [Fact]
    public void Potion_comes_first_and_is_free()
    {
        var steps = AutoplayScripts.PlanTurn(AutoplayScripts.Find("potion")!, 1, Hand, 3, true);
        Assert.Equal(StepKind.Potion, steps[0].Kind); Assert.Equal("FIRE_POTION", steps[0].Id);
        Assert.Equal(3, steps.Count(s => s.Kind == StepKind.Card)); // three Strikes with 3 energy
    }

    [Fact]
    public void Relic_scenario_checks_anchor_absorbed_the_bots_strike()
    {
        var r = AutoplayScripts.Find("relic")!;
        Assert.Equal(new[] { "ANCHOR", "BAG_OF_MARBLES" }, r.StartRelics);
        Assert.True(AutoplayScripts.Check(r, DuelOutcome.Player0Wins, 3, 20, 5, 0, false, false, null).Pass);
        Assert.False(AutoplayScripts.Check(r, DuelOutcome.Player0Wins, 3, 14, 5, 0, false, false, null).Pass);
    }

    [Fact]
    public void Verdicts()
    {
        var win = AutoplayScripts.Find("win")!; var potion = AutoplayScripts.Find("potion")!; var sudden = AutoplayScripts.Find("sudden")!;
        Assert.True(AutoplayScripts.Check(win, DuelOutcome.Player0Wins, 3, 20, 10, 0, false, false, null).Pass);
        Assert.False(AutoplayScripts.Check(win, DuelOutcome.Player1Wins, 3, 20, 10, 0, false, false, null).Pass);
        Assert.False(AutoplayScripts.Check(win, DuelOutcome.Ongoing, 3, 20, 10, 0, false, false, null).Pass);
        Assert.False(AutoplayScripts.Check(win, DuelOutcome.Player0Wins, 3, 20, 10, 0, false, false, "Desync").Pass);
        Assert.True(AutoplayScripts.Check(potion, DuelOutcome.Player0Wins, 9, 20, 40 - 15 - 12, 2, false, true, null).Pass);
        Assert.False(AutoplayScripts.Check(potion, DuelOutcome.Player0Wins, 9, 20, 30, 2, false, true, null).Pass);
        Assert.False(AutoplayScripts.Check(sudden, DuelOutcome.Draw, 10, 20, 0, 0, false, false, null).Pass);
        Assert.True(AutoplayScripts.Check(sudden, DuelOutcome.Draw, 24, 20, 0, 0, false, false, null).Pass);
    }
}

public class M3MapperTests
{
    [Fact] public void Hand_and_energy_powers_are_now_effects_without_warning()
    {
        var m = new Sts2Pvp.GameAdapter.CommandMapper().Map(new Sts2Pvp.GameAdapter.CardInfo("X", "X", new[]
        { new Sts2Pvp.GameAdapter.GameCommand(Sts2Pvp.GameAdapter.CommandKind.ApplyPower, 1, Target: Sts2Pvp.GameAdapter.CommandTarget.Self, PowerId: "EnergyNextTurnPower") }));
        Assert.Empty(m.Warnings);
        Assert.Equal(Sts2Pvp.DuelCore.Timing.Now, m.Play.Effects[0].Timing);
    }

    [Theory]
    [InlineData("ThornsPower", "Thorns")] [InlineData("INTANGIBLE_POWER", "Intangible")] [InlineData("VigorPower", "Vigor")]
    [InlineData("MetallicizePower", "Metallicize")] [InlineData("PlatingPower", "Plating")] [InlineData("BufferPower", "Buffer")]
    public void New_powers_map(string id, string name) => Assert.Equal(name, new Sts2Pvp.GameAdapter.CommandMapper().MapPower(id));
}

public class M3CatalogTests
{
    private static Sts2Pvp.GameAdapter.MappedPlay Mapped(Sts2Pvp.GameAdapter.Coverage.EntryKind kind, string id) =>
        Sts2Pvp.GameAdapter.Coverage.CoverageCatalog.Mapped(Sts2Pvp.GameAdapter.Coverage.CoverageCatalog.Find(kind, id)!);

    [Fact] public void Catalog_loads_the_whole_table() => Assert.Equal(1207, Sts2Pvp.GameAdapter.Coverage.CoverageCatalog.All.Count);

    [Fact] public void Body_Slam_uses_block_even_when_the_game_recorded_a_number()
    {
        var m = new Sts2Pvp.GameAdapter.CommandMapper().Map(new Sts2Pvp.GameAdapter.CardInfo("CARD.BODY_SLAM", "Body Slam",
            new[] { new Sts2Pvp.GameAdapter.GameCommand(Sts2Pvp.GameAdapter.CommandKind.Damage, 5) }));
        var d = Assert.IsType<Sts2Pvp.DuelCore.Damage>(Assert.Single(m.Play.Effects));
        Assert.Equal(Sts2Pvp.DuelCore.DamageSource.OwnBlock, d.Source);
    }

    [Fact] public void A_potion_aimed_at_any_player_is_used_on_yourself()
    {
        var p = Assert.IsType<Sts2Pvp.DuelCore.ApplyPower>(Assert.Single(Mapped(Sts2Pvp.GameAdapter.Coverage.EntryKind.Potion, "STRENGTH_POTION").Play.Effects));
        Assert.Equal(Sts2Pvp.DuelCore.PowerTarget.Self, p.Target);
    }
}

public class OrbSnapshotTests
{
    [Fact]
    public void Hot_seat_shows_the_other_players_start_of_turn_orbs_only()
    {
        var s = new HotSeatSession(new Fighter(50), new Fighter(50)); s.Start();
        s.PublishOrbs(0, new[] { "LIGHTNING_ORB" }); s.PublishOrbs(1, new[] { "FROST_ORB", "DARK_ORB" });
        Assert.Equal(new[] { "FROST_ORB", "DARK_ORB" }, s.OpponentOrbs);
        s.PublishOrbs(1, new[] { "PLASMA_ORB" }); // changes made later in the turn are not published, so nothing else changes here
        s.EndPlanning();
        Assert.Empty(s.OpponentOrbs); // hidden during the handoff cover
        s.ConfirmHandoff();
        Assert.Equal(new[] { "LIGHTNING_ORB" }, s.OpponentOrbs);
    }

    [Fact]
    public void Net_session_gets_the_opponents_snapshot_for_this_turn_only()
    {
        var clock = new ManualClock();
        var (a, b) = LoopbackTransport.CreatePair();
        SessionOptions O(string n) => new() { PlayerName = n, Seed = "S", Clock = clock };
        var h = new NetSession(a, true, O("h")); var c = new NetSession(b, false, O("c"));
        void Pump() { for (int i = 0; i < 10; i++) { h.Pump(); c.Pump(); } }
        c.Start(); h.Start(); Pump(); h.SetReady(); c.SetReady(); Pump(); h.FinishAct(1, 16); c.FinishAct(1, 16); Pump();
        var hs = new NetDuelSession(h, 1, new Fighter(50), new Fighter(50)); var cs = new NetDuelSession(c, 1, new Fighter(50), new Fighter(50));
        hs.Start(); cs.Start(); Pump();
        hs.PublishOrbs(0, new[] { "LIGHTNING_ORB", "FROST_ORB" }); cs.PublishOrbs(0, new[] { "IGNORED" }); // only the local seat is sent
        Pump();
        Assert.Equal(new[] { "LIGHTNING_ORB", "FROST_ORB" }, cs.OpponentOrbs);
        Assert.Empty(hs.OpponentOrbs);
        hs.EndPlanning(); cs.EndPlanning(); Pump();
        hs.Continue(); cs.Continue(); Pump();
        Assert.Empty(cs.OpponentOrbs); // new turn, nothing published yet: last turn's snapshot is gone
    }

    [Fact]
    public void Mapper_carries_turn_start_and_turn_end_flags()
    {
        var m = new CommandMapper();
        var p = m.Map(new CardInfo("ORB_PASSIVES", "Orb passives", new[] { new GameCommand(CommandKind.Damage, 3, Unpowered: true) }, TurnEnd: true)).Play;
        Assert.True(p.TurnEnd); Assert.False(p.TurnStart);
        var q = m.Map(new CardInfo("ORB_START", "Orb start", new[] { new GameCommand(CommandKind.GainBlock, 2, Target: CommandTarget.Self, Unpowered: true) }, TurnStart: true)).Play;
        Assert.True(q.TurnStart);
    }
}

public class OrbScenarioTests
{
    [Fact]
    public void Orbs_scenario_generates_the_four_orb_cards_and_plays_them_first()
    {
        var sc = AutoplayScripts.Find("orbs")!;
        Assert.Equal(new[] { "DARKNESS", "GLASSWORK", "FUSION", "CHILL" }, sc.StartCards);
        var hand = new HandCard[] { new("DARKNESS", 1), new("GLASSWORK", 1), new("FUSION", 2), new("CHILL", 0), new("ZAP", 1), new("STRIKE_DEFECT", 1) };
        var steps = AutoplayScripts.PlanTurn(sc, 1, hand, 13, false);
        Assert.Equal(new[] { "DARKNESS", "GLASSWORK", "FUSION", "CHILL", "ZAP" }, steps.Where(s => s.Kind == StepKind.Card).Select(s => s.Id));
    }

    [Fact]
    public void Orbs_verdict_needs_damage_and_block_passives_and_netorbs_needs_a_snapshot()
    {
        var orbs = AutoplayScripts.Find("orbs")!; var net = AutoplayScripts.Find("netorbs")!;
        Assert.False(AutoplayScripts.Check(orbs, DuelOutcome.Player0Wins, 3, 20, 10, 0, false, false, null, 2, 0, 1).Pass);
        Assert.True(AutoplayScripts.Check(orbs, DuelOutcome.Player0Wins, 3, 20, 10, 0, false, false, null, 2, 0, 3).Pass);
        Assert.False(AutoplayScripts.Check(net, DuelOutcome.Draw, 2, 20, 10, 0, false, false, null, 1, 0, 3, 0).Pass);
        Assert.True(AutoplayScripts.Check(net, DuelOutcome.Draw, 2, 20, 10, 0, false, false, null, 1, 0, 3, 2).Pass);
    }
}

public class OrbReviewFixTests
{
    private static (NetDuelSession host, NetDuelSession client, Action pump) NetPair(int hp, bool tiebreak)
    {
        var clock = new ManualClock();
        var (a, b) = LoopbackTransport.CreatePair();
        SessionOptions O(string n) => new() { PlayerName = n, Seed = "S", Clock = clock };
        var h = new NetSession(a, true, O("h")); var c = new NetSession(b, false, O("c"));
        void Pump() { for (int i = 0; i < 10; i++) { h.Pump(); c.Pump(); } }
        c.Start(); h.Start(); Pump(); h.SetReady(); c.SetReady(); Pump(); h.FinishAct(1, 16); c.FinishAct(1, 16); Pump();
        var hs = new NetDuelSession(h, 1, new Fighter(hp), new Fighter(hp), null, tiebreak); var cs = new NetDuelSession(c, 1, new Fighter(hp), new Fighter(hp), null, tiebreak);
        hs.Start(); cs.Start(); Pump();
        return (hs, cs, Pump);
    }

    [Fact]
    public void Net_first_snapshot_stands_when_published_twice_in_a_turn()
    {
        var (h, c, pump) = NetPair(50, false);
        h.PublishOrbs(0, new[] { "LIGHTNING_ORB" });
        h.PublishOrbs(0, new[] { "LIGHTNING_ORB", "DARK_ORB" }); // mid-turn change: must not leak
        pump();
        Assert.Equal(new[] { "LIGHTNING_ORB" }, c.OpponentOrbs);
    }

    [Fact]
    public void Hot_seat_first_snapshot_stands_and_old_turns_never_show()
    {
        var s = new HotSeatSession(new Fighter(50), new Fighter(50)); s.Start();
        s.PublishOrbs(1, new[] { "FROST_ORB" }); s.PublishOrbs(1, new[] { "FROST_ORB", "DARK_ORB" });
        Assert.Equal(new[] { "FROST_ORB" }, s.OpponentOrbs);
        s.EndPlanning(); s.ConfirmHandoff(); s.EndPlanning(); s.Continue(); s.ConfirmHandoff();   // turn 2, player 0 planning
        Assert.Empty(s.OpponentOrbs); // player 1 has not published for turn 2: turn 1's snapshot is not shown
    }

    [Fact]
    public void Tiebreaker_turn_uses_the_network_turn_so_the_last_turns_orbs_do_not_show()
    {
        var (h, c, pump) = NetPair(6, true);
        h.PublishOrbs(0, new[] { "TURN1_ORB" }); c.PublishOrbs(1, new[] { "TURN1_ORB" }); pump();
        h.AddPlay(Cards.Strike()); c.AddPlay(Cards.Strike()); h.EndPlanning(); c.EndPlanning(); pump();   // both die: draw
        h.Continue(); c.Continue(); pump();                                                            // tiebreaker turn begins
        Assert.True(h.IsTiebreaker);
        Assert.Empty(c.OpponentOrbs); // new network turn: turn 1's snapshot must not carry over
        h.PublishOrbs(0, new[] { "TB_ORB" }); pump();
        Assert.Equal(new[] { "TB_ORB" }, c.OpponentOrbs);
    }

    [Fact]
    public void Trigger_plays_do_not_count_as_potions_for_reptile_trinket()
    {
        // Reptile Trinket gives 3 temporary Strength per potion used: it shows up as +3 damage on a following Strike.
        int StrikeDamage(PlayTraits traits)
        {
            var f = new Fighter(50); f.Set(Powers.ReptileTrinket, 3);
            var d = new Duel(f, new Fighter(50)); d.BeginTurn();
            d.ResolveTurn(new[] { new Play("Thing", new GainBlock(1)) { Traits = traits }, Cards.Strike() }, Array.Empty<Play>());
            return 50 - d.State[1].Hp;
        }
        Assert.Equal(6, StrikeDamage(PlayTraits.Trigger));  // a relic/power trigger: no Strength
        Assert.Equal(9, StrikeDamage(PlayTraits.Potion));   // an actual potion: +3 Strength
    }
}
