using System.Text;
using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.Unit;

/// <summary>
/// The deciding moment. A side that has worked out the result keeps it through a later cut or quit. With no server one
/// limit is left: if the link breaks while the last message one side needs is still in flight, that side has no result.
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

    /// <summary>The host has lost and knows it. The client quits before hearing of the death, so it takes the loss.</summary>
    [Fact]
    public void QuittingWhileTheDecidingMessageIsInFlightIsALossForTheQuitterOnly()
    {
        var m = new RealPair("S");
        m.Host.Die(1, 5);                 // not delivered to the client yet
        m.Client.ReachFloor(1, 6);
        m.PumpOne(Seat.Host);             // host: the client is past my floor, I lost
        m.Client.Quit();                  // client has not ticked since the death was sent
        m.Pump();

        m.AssertResult(MatchResult.HostWins, EndReason.Forfeit);
    }

    [Theory]
    [InlineData(Seat.Host, Seat.Host)]
    [InlineData(Seat.Host, Seat.Client)]
    [InlineData(Seat.Client, Seat.Host)]
    [InlineData(Seat.Client, Seat.Client)]
    public void LosingEverythingAfterTheRevealsLeavesBothWithTheResult(Seat messageLostFrom, Seat duelWinner)
    {
        var (a, b) = LoopbackTransport.CreatePair();
        var links = new[] { new DiesOnResult(a), new DiesOnResult(b) };
        var m = new RealPair("S", links[0], links[1]);
        m.Act(1, null); m.Act(2, null);
        m.BothBoss(3);
        links[(int)messageLostFrom].Armed = true;
        m.Decide(duelWinner);
        m.Advance(TimeSpan.FromSeconds(30));

        // Both had the other's plays, so both knew who won before anything was lost.
        m.AssertResult(Drive.Wins(duelWinner), EndReason.FinalDuel);
    }
}
