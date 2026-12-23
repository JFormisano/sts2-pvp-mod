using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.Unit;

/// <summary>Both games check both loadouts, and one that breaks the rules starts no duel.</summary>
public class LoadoutDuelTests
{
    private static readonly CustomLoadout Legal = Build("STRIKE*5,DEFEND*4,BASH");
    private static readonly CustomLoadout TooMany = Build("STRIKE*5,DEFEND*4,BASH,A*3,B*3,C*3,D*3");

    private static CustomLoadout Build(string cards) => TestLoadout.Parse("cards=" + cards);

    private static (NetMatchSession Host, NetMatchSession Guest, Action Deliver) Match(CustomDuelRules? rules = null, MatchMode mode = MatchMode.CustomDuel)
    {
        var (h, g) = LoopbackTransport.CreatePair();
        var clock = new ManualClock();
        NetMatchSession Session(ITransport t, bool host) =>
            new(new NetSession(t, host, new SessionOptions { Seed = "S", Mode = mode, Clock = clock, Rules = host ? rules?.Encode() : null }),
                pools: _ => LoadoutCheckTests.Pool);
        var (a, b) = (Session(h, true), Session(g, false));
        void Deliver() { for (int i = 0; i < 12; i++) { a.Tick(); b.Tick(); } }
        a.Start(); b.Start(); Deliver();
        a.Ready(); b.Ready(); Deliver();
        return (a, b, Deliver);
    }

    private static void Report(NetMatchSession s, CustomLoadout? build) => s.BossDefeated(1, 1, new DuelLoadout(80, Build: build), 80);

    [Fact]
    public void Two_legal_loadouts_start_the_duel()
    {
        var (host, guest, deliver) = Match();
        Report(host, Legal);
        Report(guest, null);
        deliver();
        Assert.Equal((MatchPhase.DuelStarting, MatchPhase.DuelStarting), (host.Phase, guest.Phase));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void A_loadout_that_breaks_the_rules_starts_no_duel_on_either_game(bool hostCheats, bool cheaterReportsFirst)
    {
        var (host, guest, deliver) = Match();
        var (cheater, honest) = hostCheats ? (host, guest) : (guest, host);
        var (first, second) = cheaterReportsFirst ? (cheater, honest) : (honest, cheater);
        Report(first, first == cheater ? TooMany : Legal);
        deliver();
        Report(second, second == cheater ? TooMany : Legal);
        deliver();
        foreach (var s in new[] { host, guest })
        {
            Assert.Equal((MatchVerdict.Abandoned, MatchEndReason.BadLoadout), (s.Result!.Verdict, s.Result.Reason));
            Assert.Null(s.Duel);
        }
        Assert.StartsWith("Your loadout", cheater.Result!.Detail);
        Assert.StartsWith("Your opponent's loadout", honest.Result!.Detail);
    }

    [Fact]
    public void The_hosts_limits_apply()
    {
        var (host, guest, deliver) = Match(new CustomDuelRules(MinDeck: 11));
        Report(host, Legal);
        Report(guest, Legal);
        deliver();
        Assert.Equal(MatchEndReason.BadLoadout, host.Result!.Reason);
        Assert.Equal(MatchEndReason.BadLoadout, guest.Result!.Reason);
    }

    [Fact]
    public void A_full_match_has_no_loadout_rules()
    {
        var (host, guest, deliver) = Match(new CustomDuelRules(MinDeck: 40), MatchMode.Full);
        Report(host, null);
        Report(guest, null);
        deliver();
        Assert.Equal((MatchPhase.DuelStarting, MatchPhase.DuelStarting), (host.Phase, guest.Phase));
    }
}
