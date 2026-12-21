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
        var r = _m.Map(new CardInfo("X", "X", new[] { new GameCommand(CommandKind.ApplyPower, 1, PowerId: "LoopPower", Target: CommandTarget.Self) }));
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
