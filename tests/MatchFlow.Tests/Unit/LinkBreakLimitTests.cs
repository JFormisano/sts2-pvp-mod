using System.Text;
using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.Unit;

/// <summary>
/// Limits with no server, when something happens while the deciding message is in flight. A broken link leaves one side
/// with the result and the other with none, never two winners.
/// </summary>
public class LinkBreakLimitTests
{
    /// <summary>Delivers everything until armed; then loses the next duel result and every frame after it.</summary>
    private sealed class DiesOnResult(ITransport inner) : ITransport
    {
        private bool _dead;
        public bool Armed { get; set; }
        public bool IsConnected => inner.IsConnected;
        public bool Send(byte[] frame)
        {
            _dead |= Armed && Encoding.UTF8.GetString(frame).Contains("\"t\":\"result\"");
            return _dead || inner.Send(frame);
        }
        public bool TryReceive(out byte[] frame) => inner.TryReceive(out frame);
        public void Close() => inner.Close();
        public void Dispose() => inner.Dispose();
    }

    /// <summary>A quit cannot take back what the opponent already decided from a message still on its way.</summary>
    [Fact]
    public void QuittingWhileTheDecidingMessageIsInFlightLeavesEachSideWithALoss()
    {
        var m = new RealPair("S");
        m.Host.Die(1, 5);                 // not delivered to the client yet
        m.Client.ReachFloor(1, 6);
        m.PumpOne(Seat.Host);             // host: the client is past my floor, I lost
        m.Client.Quit();                  // client has not ticked since the death was sent
        m.Pump();

        Assert.Equal(MatchResult.ClientWins, m.Host.Result);
        Assert.Equal(MatchResult.HostWins, m.Client.Result);
    }

    [Theory]
    [InlineData(Seat.Host, Seat.Host)]
    [InlineData(Seat.Host, Seat.Client)]
    [InlineData(Seat.Client, Seat.Host)]
    [InlineData(Seat.Client, Seat.Client)]
    public void LosingTheDecidingMessageLeavesOneSideWithNoResult(Seat messageLostFrom, Seat duelWinner)
    {
        var (a, b) = LoopbackTransport.CreatePair();
        var links = new[] { new DiesOnResult(a), new DiesOnResult(b) };
        var m = new RealPair("S", links[0], links[1]);
        m.Act(1, null); m.Act(2, null);
        m.BothBoss(3);
        links[(int)messageLostFrom].Armed = true;
        m.Decide(duelWinner);
        m.Advance(TimeSpan.FromSeconds(30));

        // The sender of the lost result still heard the other side, so it has the winner. The other side heard nothing.
        Assert.Equal(Drive.Wins(duelWinner), m.Peer(messageLostFrom).Result);
        Assert.Equal(MatchResult.NoResult, m.Peer(messageLostFrom.Other()).Result);
    }
}
