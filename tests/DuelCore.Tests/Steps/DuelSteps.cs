using DuelCore.Tests.Support;
using Reqnroll;
using Xunit;

namespace DuelCore.Tests.Steps;

[Binding]
public sealed class DuelSteps
{
    readonly DuelContext ctx;
    public DuelSteps(DuelContext ctx) => this.ctx = ctx;

    static Who W(string name) => name switch
    {
        "Alice" or "herself" => Who.A,
        "Bob" or "himself" => Who.B,
        _ => throw new ArgumentException($"Unknown player '{name}'")
    };
    static Who Other(Who w) => w == Who.A ? Who.B : Who.A;
    IDuelDriver D => ctx.Driver;

    // ---------- setup ----------
    [Given(@"^a duel between Alice(?: the Necrobinder)? and Bob, each with (\d+) max HP$")]
    public void Duel(int maxHp) => ctx.Start(new DuelSetup(maxHp, maxHp));

    [Given(@"^Alice has Osty with (\d+) HP$")]
    [Given(@"^Osty has (\d+) HP$")]
    public void OstyHp(int hp) => ctx.Do(d => d.SetOsty(Who.A, hp));

    [Given(@"^the duel is on turn (\d+)$")]
    public void OnTurn(int t) => ctx.Do(d => d.SetTurn(t));

    [Given(@"^(Alice|Bob) has (\d+) HP$")]
    public void SetHp(string who, int hp) => ctx.Do(d => d.SetHp(W(who), hp));

    [Given(@"^(Alice|Bob) has Strength (-?\d+)$")]
    public void SetStrength(string who, int n) => ctx.Do(d => d.SetPower(W(who), "Strength", n));

    [Given(@"^(Alice|Bob) has (\d+) energy$")]
    public void SetEnergy(string who, int e) => ctx.Do(d => d.SetEnergy(W(who), e));

    [Given(@"^(Alice|Bob) has (\d+) cards in hand and (\d+) in (?:her|his) draw pile$")]
    public void SetPiles(string who, int hand, int draw) => ctx.Do(d => d.SetPiles(W(who), hand, draw));

    [Given(@"^(Alice|Bob) has (\d+) cards in hand$")]
    public void SetHand(string who, int hand) => ctx.Do(d => d.SetPiles(W(who), hand, 10));

    // ---------- plays ----------
    [Given(@"^(Alice|Bob) (plays|uses|tries to play) an area attack for 5 damage on (?:Alice|Bob)'s side$")]
    [When(@"^(Alice|Bob) (plays|uses|tries to play) an area attack for 5 damage on (?:Alice|Bob)'s side$")]
    public void Area(string who, string verb) => Act(who, "Area attack 5", Target.OpponentSide, false, verb);

    [Given(@"^(Alice|Bob) (plays|uses|tries to play) ([A-Za-z0-9' -]+?) on (Alice|Bob|herself|himself|Osty)$")]
    [When(@"^(Alice|Bob) (plays|uses|tries to play) ([A-Za-z0-9' -]+?) on (Alice|Bob|herself|himself|Osty)$")]
    public void PlayOn(string who, string verb, string card, string target)
    {
        var actor = W(who);
        var t = target == "Osty" ? Target.OpponentOsty
              : (target is "herself" or "himself" || W(target) == actor) ? Target.Self : Target.Opponent;
        Act(who, card, t, verb == "uses", verb);
    }

    [Given(@"^(Alice|Bob) (plays|uses|tries to play) ((?:(?! on ).)+)$")]
    [When(@"^(Alice|Bob) (plays|uses|tries to play) ((?:(?! on ).)+)$")]
    public void PlayNoTarget(string who, string verb, string card)
    {
        var spec = Cards.Get(card);
        Act(who, card, spec.DefaultTarget, verb == "uses", verb);
    }

    void Act(string who, string card, Target t, bool potion, string verb)
    {
        var spec = Cards.Get(card);
        var ok = ctx.Play(W(who), spec, t, potion);
        if (verb != "tries to play") Assert.True(ok, $"{who} could not {verb} {card}; the engine rejected a play the scenario expects to be legal");
    }

    [When(@"^both players end turn$")]
    public void EndTurn() => ctx.Resolve();

    [When(@"^the next turn starts$")]
    public void NextTurn() => ctx.BeginIfPending();

    [When(@"^(\d+) more turns start$")]
    public void MoreTurns(int n)
    {
        for (int i = 1; i <= n; i++) { ctx.BeginIfPending(); if (i < n) ctx.Resolve(); }
    }

    // ---------- assertions ----------
    [Then(@"^(Alice|Bob) (?:still )?has (\d+) HP$")]
    public void HasHp(string who, int hp) => Assert.Equal(hp, D.Hp(W(who)));

    [Then(@"^(Alice|Bob) has (\d+) block$")]
    public void HasBlock(string who, int n) => Assert.Equal(n, D.Block(W(who)));

    [Then(@"^(Alice|Bob) has ([A-Za-z]+) (-?\d+)$")]
    public void HasPowerAfter(string who, string power, int n) => Assert.Equal(n, D.Power(W(who), power));

    [Then(@"^(Alice|Bob) has (-?\d+) (?!HP|block|energy)([A-Za-z]+)$")]
    public void HasPowerBefore(string who, int n, string power)
    {
        Assert.Equal(n, D.Power(W(who), power));
    }

    [Then(@"^(Alice|Bob) has (\d+) energy immediately$")]
    public void EnergyNow(string who, int n) => Assert.Equal(n, D.Energy(W(who)));

    [Then(@"^(Alice|Bob) has (\d+) cards? in (?:her|his) hand immediately$")]
    [Then(@"^(Alice|Bob) has (\d+) cards? in hand immediately$")]
    public void HandNow(string who, int n) => Assert.Equal(n, D.HandCount(W(who)));

    [Then(@"^(Alice|Bob) has (\d+) cards? in (?:her|his) exhaust pile immediately$")]
    public void ExhaustNow(string who, int n) => Assert.Equal(n, D.ExhaustCount(W(who)));

    [Then(@"^Osty has (\d+) HP$")]
    public void OstyHas(int hp) => Assert.Equal(hp, D.OstyHp(Who.A));

    [Then(@"^Osty is dead$")]
    public void OstyDead() => Assert.Null(D.OstyHp(Who.A));

    [Then(@"^it is turn (\d+)$")]
    public void IsTurn(int t) => Assert.Equal(t, D.Turn);

    [Then(@"^the play is rejected$")]
    public void Rejected() => Assert.False(ctx.LastPlayAccepted);

    [Then(@"^(Alice|Bob) wins the duel$")]
    public void Wins(string who) => Assert.Equal(W(who) == Who.A ? Outcome.AWins : Outcome.BWins, D.Outcome);

    [Then(@"^the duel is a draw$")]
    public void Draw() => Assert.Equal(Outcome.Draw, D.Outcome);

    [Then(@"^the duel has no winner yet$")]
    public void NoWinner() => Assert.Equal(Outcome.InProgress, D.Outcome);

    [Then(@"^the duel has a winner$")]
    public void HasWinner() => Assert.Contains(D.Outcome, new[] { Outcome.AWins, Outcome.BWins });

    // ---------- state hash ----------
    [Then(@"^replaying the same plays on a fresh duel gives the same state hash$")]
    public void SameHash()
    {
        var fresh = ctx.Replay();
        Assert.Equal(D.StateHash(), fresh.StateHash());
    }

    [Then(@"^replaying different plays on a fresh duel gives a different state hash$")]
    public void DiffHash()
    {
        var fresh = ctx.Replay(d => { d.Play(Who.B, Cards.Get("Strike"), Target.Opponent); d.ResolveTurn(); });
        Assert.NotEqual(D.StateHash(), fresh.StateHash());
    }

    // ---------- tiebreaker ----------
    [Given(@"^an Act 3 tiebreaker between Alice and Bob, each with (\d+) max HP$")]
    public void TbSetup(int maxHp) => ctx.Tiebreaker = (maxHp, 0, 0);

    [Given(@"^(Alice|Bob)'s deck is (\d+) Strikes?$")]
    public void TbDeck(string who, int n)
    {
        var t = ctx.Tiebreaker!.Value;
        ctx.Tiebreaker = W(who) == Who.A ? (t.maxHp, n, t.b) : (t.maxHp, t.a, n);
    }

    [When(@"^the tiebreaker turn resolves$")]
    public void TbRun()
    {
        var t = ctx.Tiebreaker!.Value;
        ctx.TiebreakerResult = D.RunTiebreaker(t.maxHp, t.a, t.b);
    }

    [Then(@"^(Alice|Bob) wins the match$")]
    public void MatchWin(string who) => Assert.Equal(W(who) == Who.A ? Outcome.AWins : Outcome.BWins, ctx.TiebreakerResult);

    [Then(@"^the match is a draw$")]
    public void MatchDraw() => Assert.Equal(Outcome.Draw, ctx.TiebreakerResult);
}
