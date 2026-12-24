using NetLink.Tests.Support;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;
using static NetLink.Tests.Support.Match;

namespace NetLink.Tests;

/// <summary>What a session must not let a later frame, or a later read, undo.</summary>
public class SessionGuardTests
{
    /// <summary>A modified game must not change its plays once it has seen ours.</summary>
    [Fact]
    public void A_second_commitment_does_not_replace_the_first()
    {
        var (a, b) = LoopbackTransport.CreatePair();
        var clock = new ManualClock();
        var host = new Peer(a, true, new SessionOptions { Clock = clock });
        var guest = new Peer(b, false, new SessionOptions { Clock = clock });
        void Pump() { for (int i = 0; i < 10; i++) { host.S.Pump(); guest.S.Pump(); } }
        guest.S.Start(); Pump();
        host.S.SetReady(); guest.S.SetReady(); Pump();
        host.S.FinishAct(1, 16); guest.S.FinishAct(1, 16); Pump();
        host.S.BeginDuel(1, "H0"); guest.S.BeginDuel(1, "H0"); Pump();
        host.S.StartTurn(1);
        host.S.EndTurn(new[] { Card("A") });

        void Say(string frame) => b.Send(System.Text.Encoding.UTF8.GetBytes(frame));

        // The cheat, by hand: commit to nothing, read our plays, then commit to something else and reveal that.
        Say("""{"t":"commit","act":1,"turn":1,"commitment":"placeholder"}""");
        host.S.Pump();
        const string json = """[{"id":"COUNTER"}]""";
        var commitment = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"1|1|n|{json}")));
        Say($$"""{"t":"commit","act":1,"turn":1,"commitment":"{{commitment}}"}""");
        Say("""{"t":"reveal","act":1,"turn":1,"playsJson":"[{\"id\":\"COUNTER\"}]","nonce":"n"}""");
        host.S.Pump();

        Assert.Empty(host.Reveals);
        Assert.Equal("opponent reveal does not match commitment", Assert.Single(host.Desyncs).What);
    }

    /// <summary>Once the link is handed on, what is still waiting on it belongs to the next match.</summary>
    [Fact]
    public void A_session_released_by_one_of_its_own_events_reads_nothing_more()
    {
        var m = new Match().StartRunning();
        RematchLink? link = null;
        m.Host.S.OpponentDecided += () => link = m.Host.S.ReleaseForRematch();
        m.Client.S.ReportDecided();
        m.ClientLink.Send("""{"t":"rematch"}"""u8.ToArray());

        m.Host.S.Pump();

        Assert.False(m.Host.S.OpponentWantsRematch);
        Assert.True(link!.Transport.TryReceive(out var frame));
        Assert.Equal("""{"t":"rematch"}""", System.Text.Encoding.UTF8.GetString(frame));
    }
}
