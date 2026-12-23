using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.Unit;

/// <summary>The host's limits for a custom duel: how they step, reach the guest, and hold in the duel.</summary>
public class CustomDuelRulesTests
{
    [Fact]
    public void The_starting_rules() =>
        Assert.Equal(new[] { "20", "10", "3", "5", "5", "2", "Normal" }, Enum.GetValues<RuleId>().Select(new CustomDuelRules().Text));

    [Fact]
    public void The_least_cannot_go_above_the_most()
    {
        var level = new CustomDuelRules(MaxDeck: 12, MinDeck: 12);
        Assert.Equal(level, level.Step(RuleId.MinDeck, 1));
        Assert.Equal(level, level.Step(RuleId.MaxDeck, -1));
        Assert.Equal(13, level.Step(RuleId.MaxDeck, 1).MaxDeck);
        Assert.Equal(11, level.Step(RuleId.MinDeck, -1).MinDeck);
    }

    [Theory]
    [InlineData(RuleId.MaxDeck, 50)]
    [InlineData(RuleId.MaxCopies, 10)]
    [InlineData(RuleId.MaxUpgrades, 30)]
    [InlineData(RuleId.MaxRelics, 20)]
    [InlineData(RuleId.MaxPotions, 5)]
    public void Plus_stops_at_the_top(RuleId id, int top)
    {
        var rules = new CustomDuelRules();
        for (int i = 0; i < 100; i++) rules = rules.Step(id, 1);
        Assert.Equal(top.ToString(), rules.Text(id));
    }

    [Fact]
    public void Health_steps_up_from_Normal_and_back()
    {
        var rules = new CustomDuelRules();
        Assert.Equal(rules, rules.Step(RuleId.StartingHealth, -1));
        Assert.Equal(50, rules.Step(RuleId.StartingHealth, 1).StartingHealth);
        Assert.Null(rules.Step(RuleId.StartingHealth, 1).Step(RuleId.StartingHealth, -1).StartingHealth);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not rules")]
    public void Unreadable_rules_are_the_starting_ones(string? text) => Assert.Equal(new CustomDuelRules(), CustomDuelRules.Decode(text));

    [Fact]
    public void Rules_out_of_range_are_pulled_back_in() =>
        Assert.Equal(new CustomDuelRules(MaxDeck: 50, MinDeck: 50, MaxPotions: 0),
            CustomDuelRules.Decode(new CustomDuelRules(MaxDeck: 900, MinDeck: 800, MaxPotions: -1).Encode()));

    // ---------------------------------------------------------------- over the link

    private sealed class Lobby
    {
        private readonly ManualClock _clock = new();
        public NetMatchSession Host, Guest;

        public Lobby(CustomDuelRules? rules = null, MatchMode mode = MatchMode.CustomDuel)
        {
            var (h, g) = LoopbackTransport.CreatePair();
            Host = Session(h, true, mode, rules);
            Guest = Session(g, false, mode, null);
            Host.Start(); Guest.Start(); Deliver();
        }

        public NetMatchSession Session(ITransport t, bool host, MatchMode mode, CustomDuelRules? rules, RematchStart rematch = RematchStart.None) =>
            new(new NetSession(t, host, new SessionOptions { Seed = "S", Mode = mode, Rules = rules?.Encode(), Rematch = rematch, Clock = _clock }));

        public void Deliver() { for (int i = 0; i < 12; i++) { Host.Tick(); Guest.Tick(); } }
    }

    [Fact]
    public void The_guest_sees_the_hosts_rules_and_every_change()
    {
        var m = new Lobby(new CustomDuelRules(MaxDeck: 30));
        Assert.Equal(30, m.Guest.Rules.MaxDeck);
        m.Host.SetRules(new CustomDuelRules(MaxDeck: 15));
        m.Deliver();
        Assert.Equal(15, m.Guest.Rules.MaxDeck);
    }

    [Fact]
    public void The_guest_cannot_change_the_rules()
    {
        var m = new Lobby();
        m.Guest.SetRules(new CustomDuelRules(MaxRelics: 20));
        m.Deliver();
        Assert.Equal(new CustomDuelRules(), m.Host.Rules);
        Assert.Equal(new CustomDuelRules(), m.Guest.Rules);
    }

    [Fact]
    public void A_change_takes_the_guests_ready_back()
    {
        var m = new Lobby();
        m.Guest.Ready(); m.Deliver();
        Assert.True(m.Host.OpponentReady);
        m.Host.SetRules(new CustomDuelRules(MaxRelics: 1));
        Assert.False(m.Host.OpponentReady);
        m.Deliver();
        Assert.False(m.Guest.LocalReady);
        Assert.True(m.Guest.ReadyWithdrawn);
        m.Host.Ready(); m.Deliver();
        Assert.Equal((MatchPhase.Lobby, MatchPhase.Lobby), (m.Host.Phase, m.Guest.Phase));
        m.Guest.Ready(); m.Deliver();
        Assert.False(m.Guest.ReadyWithdrawn);
        Assert.Equal((MatchPhase.InRun, MatchPhase.InRun), (m.Host.Phase, m.Guest.Phase));
    }

    [Fact]
    public void A_ready_sent_before_the_change_arrived_does_not_start_the_match()
    {
        var m = new Lobby();
        m.Host.Ready(); m.Deliver();
        m.Guest.Ready(); // still on its way
        m.Host.SetRules(new CustomDuelRules(MaxRelics: 1));
        m.Deliver();
        Assert.Equal((MatchPhase.Lobby, MatchPhase.Lobby), (m.Host.Phase, m.Guest.Phase));
        Assert.False(m.Host.OpponentReady);
        Assert.False(m.Guest.LocalReady);
    }

    [Fact]
    public void Setting_the_same_rules_again_leaves_the_guest_ready()
    {
        var m = new Lobby();
        m.Host.SetRules(new CustomDuelRules(MaxRelics: 1));
        m.Deliver();
        m.Guest.Ready(); m.Deliver();
        m.Host.SetRules(new CustomDuelRules(MaxRelics: 1));
        m.Deliver();
        Assert.True(m.Host.OpponentReady);
        Assert.True(m.Guest.LocalReady);
    }

    [Theory]
    [InlineData(150, MatchMode.CustomDuel, 150, 150)]
    [InlineData(null, MatchMode.CustomDuel, 80, 70)]
    [InlineData(150, MatchMode.Full, 80, 70)]
    public void Starting_health_holds_in_a_custom_duel(int? health, MatchMode mode, int hostHp, int guestHp)
    {
        var m = new Lobby(new CustomDuelRules(StartingHealth: health), mode);
        m.Host.Ready(); m.Guest.Ready(); m.Deliver();
        m.Host.BossDefeated(1, 1, new DuelLoadout(80), 80);
        m.Guest.BossDefeated(1, 1, new DuelLoadout(70), 70);
        m.Deliver();
        foreach (var side in new[] { m.Host, m.Guest })
        {
            Assert.Equal((hostHp, hostHp), (side.Duel!.State[0].Hp, side.Duel.State[0].MaxHp));
            Assert.Equal((guestHp, guestHp), (side.Duel.State[1].Hp, side.Duel.State[1].MaxHp));
        }
    }

    [Fact]
    public void The_rules_go_into_a_rematch_lobby()
    {
        var rules = new CustomDuelRules(MaxDeck: 25, StartingHealth: 100);
        var m = new Lobby(rules);
        m.Host.Ready(); m.Guest.Ready(); m.Deliver();
        m.Guest.FloorEntered(1, 5);
        m.Host.PlayerDied(1, 3); // a quick way to a finished match
        m.Deliver();
        var (hostLink, guestLink) = (m.Host.TakeRematchLink()!, m.Guest.TakeRematchLink()!);
        m.Host.Dispose(); m.Guest.Dispose();
        m.Host = m.Session(hostLink.Transport, true, MatchMode.CustomDuel, rules, hostLink.Start);
        m.Guest = m.Session(guestLink.Transport, false, MatchMode.Full, null, guestLink.Start);
        m.Host.Start(); m.Guest.Start(); m.Deliver();
        Assert.Equal(rules, m.Guest.Rules);
    }

    /// <summary>A finished custom duel, then both rematch: the host is back first, the guest not yet.</summary>
    private static (Lobby, RematchLink) HostBackFirst()
    {
        var m = new Lobby();
        m.Host.Ready(); m.Guest.Ready(); m.Deliver();
        m.Guest.FloorEntered(1, 5);
        m.Host.PlayerDied(1, 3); // a quick way to a finished match
        m.Deliver();
        var (hostLink, guestLink) = (m.Host.TakeRematchLink()!, m.Guest.TakeRematchLink()!);
        m.Host.Dispose(); m.Guest.Dispose();
        m.Host = m.Session(hostLink.Transport, true, MatchMode.CustomDuel, null, hostLink.Start);
        m.Host.Start();
        return (m, guestLink);
    }

    private static void GuestBack(Lobby m, RematchLink link)
    {
        m.Guest = m.Session(link.Transport, false, MatchMode.Full, null, link.Start);
        m.Guest.Start(); m.Deliver();
    }

    [Fact]
    public void A_limit_lowered_before_the_guest_is_back_for_the_rematch_reaches_them()
    {
        var (m, guestLink) = HostBackFirst();
        m.Host.SetRules(new CustomDuelRules(MaxRelics: 2));
        GuestBack(m, guestLink);
        Assert.Equal(2, m.Guest.Rules.MaxRelics);
        Assert.False(m.Guest.ReadyWithdrawn);
    }

    [Fact]
    public void A_limit_lowered_in_the_rematch_lobby_takes_the_guests_ready_back()
    {
        var (m, guestLink) = HostBackFirst();
        GuestBack(m, guestLink);
        m.Guest.Ready(); m.Deliver();
        Assert.True(m.Host.OpponentReady);
        m.Host.SetRules(new CustomDuelRules(MaxRelics: 2));
        m.Deliver();
        Assert.False(m.Host.OpponentReady);
        Assert.False(m.Guest.LocalReady);
        Assert.True(m.Guest.ReadyWithdrawn);
        Assert.Equal((MatchPhase.Lobby, MatchPhase.Lobby), (m.Host.Phase, m.Guest.Phase));
    }
}
