using NetLink.Tests.Support;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;
using static NetLink.Tests.Support.Match;

namespace NetLink.Tests;

/// <summary>Bug 129: a modified game that keeps the link alive but holds back part of its turn must still be reported.</summary>
public class WithheldTurnTests
{
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(5);
    private const string Commit = """{"t":"commit","act":1,"turn":1,"commitment":"never opened"}""";
    private const string Reveal = """{"t":"reveal","act":1,"turn":1,"playsJson":"[]","nonce":"n"}""";

    [Theory]
    [InlineData(Commit)]
    [InlineData(Reveal)]
    public void Half_a_turn_is_reported_once_after_the_timer_and_the_grace(string only)
    {
        var (m, guest) = HostWaiting();
        guest.Send(only);
        for (int i = 0; i < 26; i++) guest.Wait(Step); // 130 s
        Assert.Empty(m.Host.Unresponsive);
        for (int i = 0; i < 40; i++) guest.Wait(Step);

        Assert.Equal(new[] { 1 }, m.Host.Unresponsive);
        Assert.Equal(SessionPhase.DuelWaitingForOpponent, m.Host.S.Phase);
    }

    /// <summary>An opponent who ends at the last moment still has the grace to send the plays.</summary>
    [Fact]
    public void A_late_commitment_leaves_time_for_the_plays_to_follow()
    {
        var (m, guest) = HostWaiting();
        for (int i = 0; i < 26; i++) guest.Wait(Step);
        guest.Send(Commit);
        guest.Wait(Step);
        guest.Wait(Step); // 140 s: past the timer and grace, but only 10 s since the plays became due

        Assert.Empty(m.Host.Unresponsive);
        guest.Wait(Step);
        Assert.Equal(new[] { 1 }, m.Host.Unresponsive);
    }

    /// <summary>A host that has ended turn 1, and an opponent driven frame by frame that never stops pinging.</summary>
    private static (Match, Modified) HostWaiting()
    {
        var m = new Match().StartRunning().StartDuel();
        m.Host.S.EndTurn(new[] { Card("A") });
        return (m, new Modified(m));
    }
}

internal sealed class Modified(Match m)
{
    public void Send(string frame)
    {
        m.ClientLink.Send(System.Text.Encoding.UTF8.GetBytes(frame));
        m.Host.S.Pump();
    }

    public void Wait(TimeSpan time)
    {
        m.Clock.Advance(time);
        Send("""{"t":"ping","ticks":0}""");
    }
}
