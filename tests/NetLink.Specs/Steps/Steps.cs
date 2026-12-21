using NetLink.Tests.Support;
using Reqnroll;
using Sts2Pvp.NetLink;
using Xunit;

namespace NetLink.Specs.Steps;

[Binding]
public sealed class Steps
{
    private Match _m = null!;
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);

    private static PlayItem[] Cards(string csv) =>
        csv.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
           .Select((c, i) => new PlayItem(c, i, 0)).ToArray();

    private void Elapse(int seconds, bool hostOnly = false)
    {
        for (int s = 0; s < seconds; s++)
        {
            _m.Clock.Advance(Tick);
            _m.Host.S.Pump();
            if (!hostOnly) _m.Client.S.Pump();
        }
        if (!hostOnly) _m.Pump();
    }

    // ---- Given ----
    [Given(@"a host and a client with matching versions and seed ""(.*)""")]
    public void GivenMatching(string seed) => _m = new Match(seed: seed);

    [Given(@"a host on game ""(.*)"" mod ""(.*)"" and a client on game ""(.*)"" mod ""(.*)""")]
    public void GivenVersions(string hg, string hm, string cg, string cm) =>
        _m = new Match(hostGame: hg, hostMod: hm, clientGame: cg, clientMod: cm);

    [Given("a running match")]
    public void GivenRunning() => _m = new Match().StartRunning();

    [Given(@"the host beat the act (\d+) boss on floor (\d+)")]
    [When(@"the host beats the act (\d+) boss on floor (\d+)")]
    public void HostBeatsBoss(int act, int floor) { _m.Host.S.FinishAct(act, floor); _m.Pump(); }

    [When(@"the client beats the act (\d+) boss on floor (\d+)")]
    public void ClientBeatsBoss(int act, int floor) { _m.Client.S.FinishAct(act, floor); _m.Pump(); }

    [Given("both players are in a duel at turn 1")]
    public void GivenDuel() => _m.StartDuel();

    [Given(@"the host has already played ""(.*)""")]
    public void GivenHostPlayed(string cards) => _m.Host.S.SetPlays(Cards(cards));

    [Given(@"the host ended turn playing ""(.*)""")]
    [When(@"the host ends turn playing ""(.*)""")]
    public void HostEnds(string cards) { _m.Host.S.EndTurn(Cards(cards)); _m.Pump(); }

    [When(@"the client ends turn playing ""(.*)""")]
    public void ClientEnds(string cards) { _m.Client.S.EndTurn(Cards(cards)); _m.Pump(); }

    [Given("both players ended turn")]
    public void BothEnded()
    {
        _m.Host.S.EndTurn(Cards("Strike")); _m.Client.S.EndTurn(Cards("Defend")); _m.Pump();
    }

    [Given(@"both players report the state ""(.*)""")]
    [When(@"both players report the state ""(.*)""")]
    public void BothReport(string h) { _m.Host.S.ReportTurnHash(h); _m.Client.S.ReportTurnHash(h); _m.Pump(); }

    [When(@"the host reports the state ""(.*)"" and the client reports the state ""(.*)""")]
    public void DifferentReport(string a, string b) { _m.Host.S.ReportTurnHash(a); _m.Client.S.ReportTurnHash(b); _m.Pump(); }

    [Given("both players report a draw")]
    public void BothDraw()
    {
        _m.Host.S.ReportDuelResult("draw"); _m.Client.S.ReportDuelResult("draw"); _m.Pump();
        _m.Host.S.EndDuel(); _m.Client.S.EndDuel();
    }

    [When("both players move on and finish act 2")]
    public void MoveOn() { _m.Host.S.FinishAct(2, 33); _m.Client.S.FinishAct(2, 33); _m.Pump(); }

    [When("both players begin the act 2 duel")]
    public void BeginAct2()
    {
        _m.Host.S.BeginDuel(2, "N0"); _m.Client.S.BeginDuel(2, "N0"); _m.Pump();
        _m.Host.S.StartTurn(1); _m.Client.S.StartTurn(1);
    }

    [When("the client connects")]
    public void Connect() => _m.Connect();

    [When("both players ready up")]
    public void ReadyUp() => _m.ReadyUp();

    [When("only the host readies up")]
    public void OnlyHostReady() { _m.Host.S.SetReady(); _m.Pump(); }

    [When("the client dies on act (\\d+) floor (\\d+)")]
    public void ClientDies(int act, int floor) { _m.Client.S.ReportDeath(act, floor); _m.Pump(); }

    [When("the client quits")]
    public void ClientQuits() { _m.Client.S.Dispose(); _m.Pump(); }

    [When(@"(\d+) minutes? pass(?:es)?")]
    public void Minutes(int n) => Elapse(n * 60);

    [When(@"(\d+) seconds pass")]
    public void Seconds(int n) => Elapse(n);

    [When(@"(\d+) seconds pass with only the host running")]
    public void SecondsHostOnly(int n) => Elapse(n, hostOnly: true);

    [Given("a duel where the connection never times out")]
    public void LongLinkDuel() => _m = new Match(linkTimeout: TimeSpan.FromHours(1)).StartRunning().StartDuel();

    [When(@"the client's messages stop arriving for (\d+) seconds")]
    public void Stall(int n) { _m.ClientLink.DropOutgoing = true; Elapse(n); }

    // ---- Then ----
    [Then("both players are connected to the same match")]
    public void SameMatch()
    {
        Assert.True(_m.Host.S.HandshakeComplete);
        Assert.True(_m.Client.S.HandshakeComplete);
        Assert.Equal(_m.Host.S.MatchId, _m.Client.S.MatchId);
    }

    [Then(@"the client's seed is ""(.*)""")]
    public void ClientSeed(string seed) => Assert.Equal(seed, _m.Client.S.Seed);

    [Then("the match starts for both players")]
    public void MatchStarts()
    {
        Assert.Equal(SessionPhase.Running, _m.Host.S.Phase);
        Assert.Equal(SessionPhase.Running, _m.Client.S.Phase);
        Assert.Equal(1, _m.Host.MatchStartedCount);
        Assert.Equal(1, _m.Client.MatchStartedCount);
    }

    [Then("the match has not started")]
    public void NotStarted()
    {
        Assert.Equal(0, _m.Host.MatchStartedCount);
        Assert.Equal(0, _m.Client.MatchStartedCount);
    }

    [Then(@"the client is refused with a reason mentioning ""(.*)""")]
    public void Refused(string reason) => Assert.Contains(reason, Assert.Single(_m.Client.Rejections));

    [Then("both players are disconnected")]
    public void BothDisconnected()
    {
        Assert.Equal(SessionPhase.Disconnected, _m.Host.S.Phase);
        Assert.Equal(SessionPhase.Disconnected, _m.Client.S.Phase);
    }

    [Then("the host is waiting for the opponent")]
    [Then("the host is still waiting for the opponent")]
    public void HostWaiting() => Assert.Equal(SessionPhase.WaitingForOpponentAct, _m.Host.S.Phase);

    [Then(@"the client sees that the host finished act (\d+)")]
    public void ClientSeesFinished(int act)
    {
        Assert.True(_m.Client.S.Opponent.ActFinished);
        Assert.Equal(act, _m.Client.S.Opponent.Act);
    }

    [Then(@"both players are about to duel in act (\d+)")]
    public void AboutToDuel(int act)
    {
        Assert.Equal(act, _m.Host.DuelReadyAct);
        Assert.Equal(act, _m.Client.DuelReadyAct);
    }

    [Then("the host is told the opponent left")]
    public void OpponentLeft() => Assert.Contains("opponent left", Assert.Single(_m.Host.Disconnects));

    [Then(@"the host sees the client dead on act (\d+) floor (\d+)")]
    public void SeesDead(int act, int floor)
    {
        var o = _m.Host.S.Opponent;
        Assert.True(o.Dead); Assert.Equal(act, o.Act); Assert.Equal(floor, o.Floor);
    }

    [Then("the client cannot see any plays")]
    public void ClientNoPlays() => Assert.Empty(_m.Client.Reveals);

    [Then("the host never saw any plays")]
    public void HostNoPlays() => Assert.Empty(_m.Host.Reveals);

    [Then("the host is waiting for the opponent to end turn")]
    public void HostWaitingTurn() => Assert.Equal(SessionPhase.DuelWaitingForOpponent, _m.Host.S.Phase);

    [Then(@"the host sees the opponent played ""(.*)""")]
    public void HostSees(string cards) =>
        Assert.Equal(cards.Split(", "), _m.Host.Reveals.Single().OpponentPlays.Select(p => p.Id));

    [Then(@"the client sees the opponent played ""(.*)""")]
    public void ClientSees(string cards) =>
        Assert.Equal(cards.Split(", "), _m.Client.Reveals.Single().OpponentPlays.Select(p => p.Id));

    [Then("the turn is agreed by both players")]
    public void Agreed()
    {
        Assert.Equal(new[] { 1 }, _m.Host.HashAgreed);
        Assert.Equal(new[] { 1 }, _m.Client.HashAgreed);
    }

    [Then("both players are told the game desynced")]
    public void Desynced()
    {
        Assert.Single(_m.Host.Desyncs);
        Assert.Single(_m.Client.Desyncs);
    }

    [Then("both players are planning turn 1")]
    public void Planning()
    {
        Assert.Empty(_m.Host.Desyncs);
        Assert.Equal(SessionPhase.DuelPlanning, _m.Host.S.Phase);
        Assert.Equal(SessionPhase.DuelPlanning, _m.Client.S.Phase);
        Assert.Equal(1, _m.Host.S.CurrentTurn);
        Assert.Equal(2, _m.Host.S.CurrentAct);
    }

    [Then(@"the host's timer ran out on turn (\d+)")]
    public void TimerRan(int t) => Assert.Equal(new[] { t }, _m.Host.TimerExpired);

    [Then("no timer has run out")]
    public void NoTimer() { Assert.Empty(_m.Host.TimerExpired); Assert.Empty(_m.Client.TimerExpired); }

    [Then(@"the host has (\d+) seconds left")]
    public void SecondsLeft(int s) => Assert.Equal(TimeSpan.FromSeconds(s), _m.Host.S.TurnTimeRemaining);

    [Then(@"the host is told the opponent is unresponsive on turn (\d+)")]
    public void Unresponsive(int t) => Assert.Equal(new[] { t }, _m.Host.Unresponsive);

    [Then("the host is disconnected with a timeout")]
    public void TimedOut()
    {
        Assert.Equal(SessionPhase.Disconnected, _m.Host.S.Phase);
        Assert.Contains("timeout", _m.Host.S.DisconnectReason);
    }
}
