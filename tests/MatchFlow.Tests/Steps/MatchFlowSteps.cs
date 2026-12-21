using Reqnroll;

namespace MatchFlow.Tests.Steps;

[Binding]
public sealed class MatchFlowSteps
{
    private IMatchPair _m = null!;
    private static Seat S(string name) => name == "Alice" ? Seat.Host : Seat.Client;
    private IMatchPeer P(string name) => _m.Peer(S(name));
    private static EndReason Reason(string words) => words switch
    {
        "the final duel" => EndReason.FinalDuel,
        "the tiebreaker" => EndReason.Tiebreaker,
        "death" => EndReason.Death,
        _ => EndReason.Forfeit,
    };

    [Given(@"^Alice and Bob start a match$")]
    public void Start() => _m = MatchFactory.Create();

    [Given(@"^(Alice|Bob) has (\d+) of (\d+) HP$")]
    public void Hp(string who, int hp, int max) => P(who).SetRunHp(hp, max);

    [Given(@"^the duels of acts before (\d+) were drawn$")]
    public void Drawn(int act) { for (int a = 1; a < act; a++) _m.Act(a, null); }

    [Given(@"^(Alice|Bob) won the duels of acts 1 and 2$")]
    public void Won(string who) { _m.Act(1, S(who)); _m.Act(2, S(who)); }

    [Given(@"^(Alice|Bob) is on act (\d+) floor (\d+)$")]
    [When(@"^(Alice|Bob) reaches act (\d+) floor (\d+)$")]
    public void Reach(string who, int act, int floor) => _m.Floor(S(who), act, floor);

    [When(@"^(Alice|Bob) beats the act (\d+) boss$")]
    public void Boss(string who, int act) => _m.Boss(S(who), act);

    [When(@"^both beat the act (\d+) boss$")]
    public void BothBoss(int act) => _m.BothBoss(act);

    [When(@"^(Alice|Bob) wins the duel$")]
    public void Wins(string who) => _m.Decide(S(who));

    [When(@"^the duel is drawn$")]
    public void DrawDuel() => _m.Decide(null);

    [When(@"^Alice deals (\d+) and Bob deals (\d+)$")]
    public void Deals(int a, int b) => _m.Turn(new[] { Drive.Hit(a) }, new[] { Drive.Hit(b) });

    [When(@"^(Alice|Bob) dies on act (\d+) floor (\d+)$")]
    public void Dies(string who, int act, int floor) => _m.Die(S(who), act, floor);

    [When(@"^(Alice|Bob) quits$")]
    public void Quits(string who) { P(who).Quit(); _m.Pump(); }

    [Then(@"^(Alice|Bob) is waiting at the boss$")]
    public void Waiting(string who) => Assert.Equal(Stage.WaitingAtBoss, P(who).Stage);

    [Then(@"^(Alice|Bob) is still on the run$")]
    public void Running(string who) => Assert.Equal(Stage.Running, P(who).Stage);

    [Then(@"^both are duelling$")]
    public void Duelling() => Assert.All(new[] { _m.Host, _m.Client }, p => Assert.Equal(Stage.Duel, p.Stage));

    [Then(@"^both are in the tiebreaker$")]
    public void InTiebreak() => Assert.All(new[] { _m.Host, _m.Client }, p => Assert.Equal(Stage.Tiebreaker, p.Stage));

    [Then(@"^the duel HP is (\d+) for Alice and (\d+) for Bob$")]
    public void DuelHp(int a, int b) => Assert.All(new[] { _m.Host, _m.Client }, p => Assert.Equal(new[] { a, b }, p.Duel!.Hp));

    [Then(@"^(Alice|Bob) has (\d+) of (\d+) HP on the run$")]
    public void RunHp(string who, int hp, int max) => Assert.Equal((hp, max), (P(who).RunHp, P(who).RunMaxHp));

    [Then(@"^only (Alice|Bob) has an act (\d+) reward$")]
    public void Reward(string who, int act)
    {
        Assert.Equal(new[] { act }, P(who).Rewards);
        Assert.Empty(_m.Peer(S(who).Other()).Rewards);
    }

    [Then(@"^nobody has a reward$")]
    public void NoReward() => Assert.All(new[] { _m.Host, _m.Client }, p => Assert.Empty(p.Rewards));

    [Then(@"^the match is still on$")]
    public void StillOn() => _m.AssertOngoing();

    [Then(@"^(Alice|Bob) wins the match by (the final duel|the tiebreaker|death)$")]
    public void MatchWon(string who, string how) => _m.AssertResult(Drive.Wins(S(who)), Reason(how));

    [Then(@"^the match is a draw by (the tiebreaker|death)$")]
    public void MatchDrawn(string how) => _m.AssertResult(MatchResult.Draw, Reason(how));

    [Then(@"^Alice is told Alice won by forfeit$")]
    public void Forfeit() => Assert.Equal((MatchResult.HostWins, EndReason.Forfeit), (_m.Host.Result, _m.Host.Reason));
}
