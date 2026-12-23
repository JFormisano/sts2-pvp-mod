using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.Unit;

/// <summary>Bug 90, found by proofs/match: frames and a close that arrive while Pump is running.</summary>
public class PumpRaceTests
{
    /// <summary>
    /// TcpTransport's reader thread may queue the last frames and close between Pump's last look at the inbox and its
    /// look at the connection. This end does so on the next empty look once <see cref="Armed"/>.
    /// </summary>
    private sealed class ArrivesLate(ITransport inner) : ITransport
    {
        public bool Armed { get; set; }
        public bool IsConnected => Armed || inner.IsConnected;
        public bool Send(byte[] frame) => inner.Send(frame);
        public bool TryReceive(out byte[] frame)
        {
            if (!Armed) return inner.TryReceive(out frame);
            Armed = false; // the reader thread delivers everything right after this look
            frame = Array.Empty<byte>();
            return false;
        }
        public void Close() => inner.Close();
        public void Dispose() => inner.Dispose();
    }

    [Fact]
    public void A_goodbye_that_arrives_in_the_middle_of_a_pump_still_counts()
    {
        var link = new SteppedLink();
        var guest = new ArrivesLate(link.Ends[1]);
        var m = new RealPair("S", link.Ends[0], guest);

        guest.Armed = true;
        m.Host.Quit();
        m.Pump();

        m.AssertResult(MatchResult.ClientWins, EndReason.Forfeit);
    }
}
