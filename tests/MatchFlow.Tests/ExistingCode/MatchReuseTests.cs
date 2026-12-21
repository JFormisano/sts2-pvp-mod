using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.ExistingCode;

/// <summary>
/// Code already on main, exercised the way a 3-act match uses it: one NetSession for the whole match.
/// These do not go through the reference match.
/// </summary>
public class MatchReuseTests
{
    private readonly ManualClock _clock = new();
    private readonly NetSession _host, _client;

    public MatchReuseTests()
    {
        var (a, b) = LoopbackTransport.CreatePair();
        SessionOptions O() => new() { GameVersion = "1", ModVersion = "1", Clock = _clock };
        _host = new NetSession(a, true, O());
        _client = new NetSession(b, false, O());
        _client.Start(); Pump();
        _host.SetReady(); _client.SetReady(); Pump();
    }

    private void Pump() { for (int i = 0; i < 12; i++) { _host.Pump(); _client.Pump(); } }

    private (NetDuelSession Host, NetDuelSession Client) Duel(int act)
    {
        _host.FinishAct(act, 17); Pump();
        _client.FinishAct(act, 17); Pump();
        var h = new NetDuelSession(_host, act, new Fighter(80), new Fighter(80));
        var c = new NetDuelSession(_client, act, new Fighter(80), new Fighter(80));
        h.Start(); c.Start(); Pump();
        return (h, c);
    }

    private void HostWins(NetDuelSession h, NetDuelSession c)
    {
        h.AddPlay(new Play("Kill", new Damage(999)));
        h.EndPlanning(); c.EndPlanning(); Pump();
    }

    [Fact]
    public void ProgressInTheNextActDoesNotCountAsBeatingItsBoss()
    {
        var (h, c) = Duel(1);
        HostWins(h, c);
        _host.EndDuel(); _client.EndDuel();

        _client.ReportProgress(2, 1); Pump();
        Assert.False(_host.Opponent.ActFinished);
        _host.FinishAct(2, 17); Pump();
        Assert.Equal(SessionPhase.WaitingForOpponentAct, _host.Phase);
    }

    [Fact]
    public void ADesyncIsStillSeenWhenTheNextTurnStartsBeforeTheOpponentsHashArrives()
    {
        _host.FinishAct(1, 17); _client.FinishAct(1, 17); Pump();
        _host.BeginDuel(1, "same"); _client.BeginDuel(1, "same"); Pump();
        _host.StartTurn(1); _client.StartTurn(1);
        _host.EndTurn(); _client.EndTurn(); Pump();

        _host.ReportTurnHash("aaaa"); _client.ReportTurnHash("bbbb");
        _host.StartTurn(2); _client.StartTurn(2); // neither has pumped yet
        Pump();

        Assert.Equal(SessionPhase.Desynced, _host.Phase);
        Assert.Equal(SessionPhase.Desynced, _client.Phase);
    }

    [Fact]
    public void ASecondDuelSessionOnTheSameLinkResolves()
    {
        var (h1, c1) = Duel(1);
        HostWins(h1, c1);
        _host.EndDuel(); _client.EndDuel();

        var (h2, c2) = Duel(2);
        HostWins(h2, c2);
        Assert.Equal(DuelOutcome.Player0Wins, h2.Outcome);
        Assert.Equal(DuelOutcome.Player0Wins, c2.Outcome);
    }
}
