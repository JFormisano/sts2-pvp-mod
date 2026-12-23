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
    [InlineData(RuleId.MaxDeck, "300")]
    [InlineData(RuleId.MaxCopies, "Unlimited")]
    [InlineData(RuleId.MaxUpgrades, "Unlimited")]
    [InlineData(RuleId.MaxRelics, "50")]
    [InlineData(RuleId.MaxPotions, "5")]
    public void Plus_stops_at_the_top(RuleId id, string top)
    {
        var rules = new CustomDuelRules();
        for (int i = 0; i < 400; i++) rules = rules.Step(id, 1);
        Assert.Equal(top, rules.Text(id));
    }

    [Fact]
    public void Health_steps_up_from_Normal_and_back()
    {
        var rules = new CustomDuelRules();
        Assert.Equal(rules, rules.Step(RuleId.StartingHealth, -1));
        Assert.Equal(80, rules.Step(RuleId.StartingHealth, 1).StartingHealth);
        var one = new CustomDuelRules(StartingHealth: 1);
        Assert.Null(one.Step(RuleId.StartingHealth, -1).StartingHealth);
        Assert.Equal(1, new CustomDuelRules(StartingHealth: 80).Step(RuleId.StartingHealth, -1, 100).StartingHealth);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not rules")]
    public void Unreadable_rules_are_the_starting_ones(string? text) => Assert.Equal(new CustomDuelRules(), CustomDuelRules.Decode(text));

    [Fact]
    public void Rules_out_of_range_are_pulled_back_in() =>
        Assert.Equal(new CustomDuelRules(MaxDeck: 300, MinDeck: 300, MaxPotions: 0),
            CustomDuelRules.Decode(new CustomDuelRules(MaxDeck: 900, MinDeck: 800, MaxPotions: -1).Encode()));

    [Theory]
    [InlineData(RuleId.MaxCopies, 10)]
    [InlineData(RuleId.MaxUpgrades, 30)]
    public void Unlimited_is_one_press_past_the_top_number(RuleId id, int top)
    {
        var atTop = new CustomDuelRules(MaxCopies: 10, MaxUpgrades: 30);
        var unlimited = atTop.Step(id, 1);
        Assert.Equal("Unlimited", unlimited.Text(id));
        Assert.Equal(unlimited, unlimited.Step(id, 1));
        Assert.Equal(top.ToString(), unlimited.Step(id, -1).Text(id));
    }

    [Fact]
    public void Unlimited_reaches_the_guest()
    {
        var m = new Lobby();
        var rules = new CustomDuelRules(MaxCopies: CustomDuelRules.Unlimited, MaxUpgrades: CustomDuelRules.Unlimited);
        m.Host.SetRules(rules);
        m.Deliver();
        Assert.Equal(rules, m.Guest.Rules);
        Assert.Equal(("Unlimited", "Unlimited"), (m.Guest.Rules.Text(RuleId.MaxCopies), m.Guest.Rules.Text(RuleId.MaxUpgrades)));
    }

    [Theory]
    [InlineData(1, 1, 1, 0, 1)]
    [InlineData(300, 300, 50, 5, 5000)]
    public void The_ends_of_each_range_reach_the_guest(int most, int least, int relics, int potions, int health)
    {
        var rules = new CustomDuelRules(MaxDeck: most, MinDeck: least, MaxRelics: relics, MaxPotions: potions, StartingHealth: health);
        var m = new Lobby(rules);
        Assert.Equal(rules, m.Guest.Rules);
    }

    [Theory]
    [InlineData(301, 51, 6, 5001, 300, 50, 5, 5000)]
    [InlineData(0, -1, -1, 0, 1, 0, 0, 1)]
    public void Past_an_end_is_pulled_back(int deck, int relics, int potions, int health, int toDeck, int toRelics, int toPotions, int toHealth) =>
        Assert.Equal(new CustomDuelRules(MaxDeck: toDeck, MinDeck: Math.Min(10, toDeck), MaxRelics: toRelics, MaxPotions: toPotions, StartingHealth: toHealth),
            CustomDuelRules.Decode(new CustomDuelRules(MaxDeck: deck, MaxRelics: relics, MaxPotions: potions, StartingHealth: health).Encode()));

    [Theory]
    [InlineData(1)]
    [InlineData(5000)]
    public void A_duel_can_be_played_at_either_end_of_health(int health)
    {
        var m = new Lobby(new CustomDuelRules(StartingHealth: health));
        m.Host.Ready(); m.Guest.Ready(); m.Deliver();
        m.Host.BossDefeated(1, 1, new DuelLoadout(80), 80);
        m.Guest.BossDefeated(1, 1, new DuelLoadout(70), 70);
        m.Deliver();
        m.Host.StartDuel(); m.Guest.StartDuel(); m.Deliver();
        var guest = m.Guest.Duel!;
        Assert.Equal((health, health), (guest.State[0].MaxHp, guest.State[1].MaxHp));
        m.Host.Duel!.AddPlay(Drive.Hit(1));
        m.Host.Duel.EndPlanning(); guest.EndPlanning();
        m.Deliver();
        Assert.Equal(health - 1, guest.State[1].Hp);
        if (health == 1) Assert.Equal((MatchVerdict.Win, MatchVerdict.Loss), (m.Host.Result!.Verdict, m.Guest.Result!.Verdict));
        else Assert.Equal((MatchPhase.Dueling, MatchPhase.Dueling), (m.Host.Phase, m.Guest.Phase));
    }

    [Theory]
    [InlineData(RuleId.StartingHealth, "5000")]
    [InlineData(RuleId.MaxDeck, "300")]
    [InlineData(RuleId.MaxRelics, "50")]
    public void A_held_button_crosses_its_range_quickly(RuleId id, string top)
    {
        var rules = new CustomDuelRules(StartingHealth: 1);
        int repeats = 0;
        while (rules.Step(id, 1) != rules) rules = rules.Step(id, 1, CustomDuelRules.HoldAmount(id, repeats++));
        Assert.InRange(repeats, 1, 80); // at 0.08 s each, under 7 s
        Assert.Equal(top, rules.Text(id));
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData(" 5000 ", 5000)]
    [InlineData("999999", 5000)]
    [InlineData("0", 1)]
    [InlineData("", null)]
    [InlineData("normal", null)]
    [InlineData("12a", 70)]
    public void Typed_health(string text, int? health) =>
        Assert.Equal(health, new CustomDuelRules(StartingHealth: 70).WithTypedHealth(text).StartingHealth);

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
