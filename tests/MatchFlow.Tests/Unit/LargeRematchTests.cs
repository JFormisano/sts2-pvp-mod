using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.Unit;

/// <summary>The biggest loadout the host can allow, again after a Rematch.</summary>
public class LargeRematchTests
{
    [Fact]
    public void A_rematch_takes_the_biggest_loadout_again()
    {
        var (h, g) = LoopbackTransport.CreatePair();
        var clock = new ManualClock();
        var rules = LargeLoadoutTests.Widest;
        NetMatchSession Session(ITransport t, bool host, RematchStart rematch = RematchStart.None) =>
            new(new NetSession(t, host, new SessionOptions { Seed = "S", Mode = MatchMode.CustomDuel, Rules = host ? rules.Encode() : null, Rematch = rematch, Clock = clock }),
                pools: _ => LargeLoadoutTests.Pool);
        var (host, guest) = (Session(h, true), Session(g, false));
        void Deliver() { for (int i = 0; i < 12; i++) { host.Tick(); guest.Tick(); } }
        void ReachTheDuel()
        {
            host.Start(); guest.Start(); Deliver();
            host.Ready(); guest.Ready(); Deliver();
            host.BossDefeated(1, 1, new DuelLoadout(5000, Build: LargeLoadoutTests.Biggest()), 5000);
            guest.BossDefeated(1, 1, new DuelLoadout(5000, Build: LargeLoadoutTests.Biggest()), 5000);
            Deliver();
            Assert.Equal((MatchPhase.DuelStarting, MatchPhase.DuelStarting), (host.Phase, guest.Phase));
        }

        ReachTheDuel();
        host.StartDuel(); guest.StartDuel();
        Deliver();
        host.Duel!.AddPlay(Drive.Hit(5000)); host.Duel.EndPlanning(); guest.Duel!.EndPlanning(); // all 5000 health in one hit
        Deliver();
        var (hostLink, guestLink) = (host.TakeRematchLink()!, guest.TakeRematchLink()!);
        host.Dispose(); guest.Dispose();
        host = Session(hostLink.Transport, true, hostLink.Start);
        guest = Session(guestLink.Transport, false, guestLink.Start);

        ReachTheDuel();
        Assert.Equal(rules, guest.Rules);
    }
}
