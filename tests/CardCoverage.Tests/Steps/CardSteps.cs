using CardCoverage.Tests.Support;
using Reqnroll;
using Sts2Pvp.DuelCore;
using Xunit;

namespace CardCoverage.Tests.Steps;

[Binding]
public sealed class CardSteps
{
    Harness h = null!;
    bool nextPending;
    static int I(string who) => who == "Alice" ? 0 : 1;

    [Given(@"^a duel between Alice and Bob, each with (\d+) max HP$")]
    public void Duel(int hp) => h = new Harness(hp, hp);

    [Given(@"^(Alice|Bob) has (\d+) HP$")]
    public void SetHp(string who, int hp) { h.Duel.State[I(who)].Hp = hp; h.Duel.State[I(who)].MaxHp = Math.Max(hp, h.Duel.State[I(who)].MaxHp); }

    [When(@"^(Alice|Bob) plays (.+)$")]
    public void Plays(string who, string list)
    {
        if (nextPending) { h.Next(); nextPending = false; }
        var names = System.Text.RegularExpressions.Regex.Matches(list, "\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToArray();
        h.Play(I(who), names);
    }

    [When(@"^both players end turn$")]
    public void EndTurn() { h.Resolve(); nextPending = true; }

    [When(@"^the next turn starts$")]
    public void NextTurn() { h.Next(); nextPending = false; }

    [Then(@"^(Alice|Bob) has (\d+) HP$")]
    public void HasHp(string who, int hp) => Assert.Equal(hp, h.Duel.State[I(who)].Hp);

    [Then(@"^(Alice|Bob) has (\d+) block$")]
    public void HasBlock(string who, int b) => Assert.Equal(b, h.Duel.State[I(who)].Block);

    [Then(@"^(Alice|Bob) has (\d+) (?!HP|block)([A-Za-z]+)$")]
    public void HasPower(string who, int n, string power) => Assert.Equal(n, h.Duel.State[I(who)].Get(power));

    [Then(@"^Alice wins$")] public void AWins() => Assert.Equal(DuelOutcome.Player0Wins, h.Last!.Outcome);
    [Then(@"^the duel is a draw$")] public void IsDraw() => Assert.Equal(DuelOutcome.Draw, h.Last!.Outcome);
}
