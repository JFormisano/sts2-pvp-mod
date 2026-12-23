using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.Unit;

/// <summary>A new link can close before the game has made its session, for example when a guest cancels just after connecting.</summary>
public class ClosedBeforeSessionTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_player_is_not_left_waiting_in_the_lobby(bool host)
    {
        var (mine, theirs) = LoopbackTransport.CreatePair();
        theirs.Close();

        var match = new NetMatchSession(new NetSession(mine, host, new SessionOptions()));
        match.Start();
        match.Tick();

        Assert.Equal(MatchPhase.Over, match.Phase);
        Assert.Equal(MatchEndReason.NotStarted, match.Result!.Reason);
    }

    [Fact]
    public async Task The_same_over_a_real_socket()
    {
        const int port = 33999;
        var accept = TcpTransport.AcceptAsync(port);
        var guest = await TcpTransport.ConnectAsync("127.0.0.1", port);
        guest.Close();
        var link = await accept;
        for (int i = 0; i < 200 && link.IsConnected; i++) await Task.Delay(10);
        Assert.False(link.IsConnected);

        var match = new NetMatchSession(new NetSession(link, true, new SessionOptions()));
        match.Start();
        match.Tick();

        Assert.Equal(MatchPhase.Over, match.Phase);
    }
}
