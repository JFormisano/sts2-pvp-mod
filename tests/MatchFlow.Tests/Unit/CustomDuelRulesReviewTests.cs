using System.Text;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.Unit;

/// <summary>Rule changes crossing Ready on the way, messages a changed game could send, and starting health.</summary>
public class CustomDuelRulesReviewTests
{
    private static readonly Seat HostSide = (Seat)0, GuestSide = (Seat)1;

    private readonly ManualClock _clock = new();
    private readonly SteppedLink _link = new();
    private NetMatchSession _host = null!, _guest = null!;

    private void Connect(CustomDuelRules? rules = null)
    {
        _host = Session(0, rules);
        _guest = Session(1, null);
        _host.Start(); _guest.Start();
        Deliver();
    }

    private NetMatchSession Session(int end, CustomDuelRules? rules) => new(new NetSession(_link.Ends[end], end == 0,
        new SessionOptions { Seed = "S", Mode = MatchMode.CustomDuel, Rules = rules?.Encode(), Clock = _clock }));

    private void Deliver()
    {
        for (int i = 0; i < 12; i++) { _host.Tick(); _guest.Tick(); }
    }

    /// <summary>Random Ready, Unready and rule changes, with each message held back for a random time.</summary>
    [Fact]
    public void Any_order_of_ready_and_rule_changes_starts_both_on_the_same_rules_and_sticks_nobody()
    {
        for (int seed = 0; seed < 4000; seed++)
        {
            var random = new Random(seed);
            var test = new CustomDuelRulesReviewTests();
            test.Connect();
            test._link.Auto = false;
            var (host, guest) = (test._host, test._guest);
            var seen = guest.Rules; // the rules on the guest's screen when they last pressed Ready
            for (int step = 0; step < 40 && host.Phase == MatchPhase.Lobby; step++)
            {
                switch (random.Next(9))
                {
                    case 0: if (!host.LocalReady) host.Ready(); break;
                    case 1: host.Unready(); break;
                    case 2: if (guest.Phase == MatchPhase.Lobby && !guest.LocalReady) { seen = guest.Rules; guest.Ready(); } break;
                    case 3: if (guest.Phase == MatchPhase.Lobby) guest.Unready(); break;
                    case 4: host.SetRules(host.Rules.Step(RuleId.MaxRelics, random.Next(2) * 2 - 1)); break;
                    case 5 or 6: if (test._link.CanDeliver(HostSide)) test._link.Deliver(HostSide); guest.Tick(); break;
                    default: if (test._link.CanDeliver(GuestSide)) test._link.Deliver(GuestSide); host.Tick(); break;
                }
                if (host.Phase != MatchPhase.Lobby) Assert.True(seen == host.Rules, $"seed {seed}: started on rules the guest had not seen");
            }
            while (test._link.CanDeliver(HostSide) || test._link.CanDeliver(GuestSide))
            {
                if (test._link.CanDeliver(HostSide)) test._link.Deliver(HostSide);
                if (test._link.CanDeliver(GuestSide)) test._link.Deliver(GuestSide);
                test.Deliver();
            }
            test._link.Auto = true;
            test.Deliver();
            Assert.True(host.Phase == guest.Phase, $"seed {seed}: host {host.Phase}, guest {guest.Phase}");
            Assert.True(host.Rules == guest.Rules, $"seed {seed}: different rules");
            if (host.Phase != MatchPhase.Lobby) continue;
            Assert.True(host.OpponentReady == guest.LocalReady, $"seed {seed}: the host and the guest disagree on the guest's Ready");
            if (!guest.LocalReady) guest.Ready();
            if (!host.LocalReady) host.Ready();
            test.Deliver();
            Assert.True((host.Phase, guest.Phase) == (MatchPhase.InRun, MatchPhase.InRun), $"seed {seed}: stuck");
        }
    }

    private void Forge(int from, string json)
    {
        _link.Ends[from].Send(Encoding.UTF8.GetBytes(json));
        Deliver();
    }

    [Fact]
    public void Rules_messages_from_the_guest_change_nothing()
    {
        Connect();
        var text = new CustomDuelRules(MaxRelics: 20).Encode().Replace("\"", "\\\"");
        Forge(1, $"{{\"t\":\"rules\",\"rules\":\"{text}\",\"revision\":5}}");
        Forge(1, $"{{\"t\":\"welcome\",\"hostName\":\"x\",\"seed\":\"y\",\"matchId\":\"z\",\"rules\":\"{text}\",\"rulesRevision\":5}}");
        Assert.Equal(new CustomDuelRules(), _host.Rules);
        _guest.Ready(); _host.Ready(); Deliver();
        Assert.Equal(MatchPhase.InRun, _host.Phase);
    }

    [Theory]
    [InlineData("""{"MaxDeck":5,"MinDeck":40}""", 5, 5)]
    [InlineData("""{"MaxDeck":-3,"MinDeck":-3}""", 1, 1)]
    [InlineData("""{"MaxDeck":2147483647}""", 300, 10)]
    [InlineData("""{"MaxDeck":"lots"}""", 20, 10)]
    [InlineData("[]", 20, 10)]
    public void Bad_rules_from_the_host_are_never_used_as_they_are(string rules, int max, int min)
    {
        Connect();
        Forge(0, $"{{\"t\":\"rules\",\"rules\":\"{rules.Replace("\"", "\\\"")}\",\"revision\":1}}");
        Assert.Equal((max, min), (_guest.Rules.MaxDeck, _guest.Rules.MinDeck));
    }

    [Theory]
    [InlineData(50)]  // below both characters
    [InlineData(75)]  // between them, after the relics' max HP
    [InlineData(300)] // above both
    public void Starting_health_replaces_max_hp_from_relics_too_and_leaves_Osty(int health)
    {
        Connect(new CustomDuelRules(StartingHealth: health));
        _host.Ready(); _guest.Ready(); Deliver();
        _host.BossDefeated(1, 1, new DuelLoadout(94), 94);    // 80 plus a max HP relic
        _guest.BossDefeated(1, 1, new DuelLoadout(66, 10), 66); // with an Osty
        Deliver();
        _host.StartDuel(); _guest.StartDuel(); Deliver(); // the two states' hashes are compared here
        Assert.Equal((MatchPhase.Dueling, MatchPhase.Dueling), (_host.Phase, _guest.Phase));
        foreach (var side in new[] { _host, _guest })
        {
            var state = side.Duel!.State;
            Assert.Equal((health, health, health, health), (state[0].Hp, state[0].MaxHp, state[1].Hp, state[1].MaxHp));
            Assert.Equal((null, 10), (state[0].OstyHp, state[1].OstyHp));
        }
        Assert.Equal(_host.Duel!.State.ComputeHash(), _guest.Duel!.State.ComputeHash());
    }

    /// <summary>Any mix of presses and held repeats leaves rules that are in range: they cross the link unchanged.</summary>
    [Fact]
    public void Any_presses_and_holds_keep_the_rules_in_range()
    {
        var random = new Random(1);
        var rules = new CustomDuelRules();
        var ids = Enum.GetValues<RuleId>();
        for (int i = 0; i < 20000; i++)
        {
            // Long runs of one button, so both ends of every range are reached.
            var (id, direction) = (ids[random.Next(ids.Length)], random.Next(2) * 2 - 1);
            for (int repeat = 0, held = random.Next(1, 80); repeat < held; repeat++)
            {
                rules = rules.Step(id, direction, CustomDuelRules.HoldAmount(id, repeat));
                Assert.Equal(rules, CustomDuelRules.Decode(rules.Encode()));
                Assert.InRange(rules.MinDeck, 1, rules.MaxDeck);
            }
        }
    }

    [Theory]
    [InlineData(int.MaxValue, int.MaxValue)] // Unlimited
    [InlineData(int.MaxValue - 1, 10)]       // not Unlimited, so an ordinary number past the top
    [InlineData(11, 10)]
    [InlineData(int.MinValue, 1)]
    public void Only_the_exact_Unlimited_value_is_unlimited(int sent, int copies) =>
        Assert.Equal(copies, CustomDuelRules.Decode(new CustomDuelRules(MaxCopies: sent).Encode()).MaxCopies);
}
