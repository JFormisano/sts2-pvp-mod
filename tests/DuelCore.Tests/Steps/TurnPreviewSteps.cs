using Reqnroll;
using Sts2Pvp.DuelCore;
using Xunit;

namespace DuelCore.Tests.Steps;

[Binding]
public sealed class TurnPreviewSteps
{
    Duel _duel = null!;
    OpponentPreview _preview = null!;
    string _hash = "";
    readonly List<Play> _plays = new();

    void NewPreview()
    {
        _plays.Clear();
        _preview = new OpponentPreview(_duel.State, 0);
        _hash = _duel.StateHash;
    }

    void Add(Play play) { _plays.Add(play); _preview.Add(play); }

    [Given(@"^a preview duel where each fighter has (\d+) HP$")]
    public void Start(int hp)
    {
        _duel = new Duel(new Fighter(hp), new Fighter(hp));
        _duel.BeginTurn();
        NewPreview();
    }

    [Given(@"^the previewing player has (\d+) (Strength|Plating)$")]
    public void Power(int n, string power)
    {
        _duel.State[0].Set(power == "Strength" ? Powers.Strength : Powers.Plating, n);
        NewPreview();
    }

    [When(@"^they preview a Bash$")]
    public void Bash() => Add(Cards.Bash());

    [When(@"^they preview a Strike for (\d+)$")]
    public void Strike(int n) => Add(Cards.Strike(n));

    [When(@"^they preview a Defend for (\d+)$")]
    public void Defend(int n) => Add(Cards.Defend(n));

    [When(@"^the turn ends and the next one starts$")]
    public void NextTurn()
    {
        _duel.ResolveTurn(_plays.ToArray(), Array.Empty<Play>());
        _duel.BeginTurn();
        NewPreview();
    }

    [Then(@"^the damage total is (\d+)$")]
    public void Total(int n) => Assert.Equal(n, _preview.DamageDealt);

    [Then(@"^the block number is (\d+)$")]
    public void BlockNumber(int n) => Assert.Equal(n, _preview.BlockWhenAttacksStart(Array.Empty<Play>()));

    [Then(@"^the duel's state hash is unchanged$")]
    public void HashUnchanged() => Assert.Equal(_hash, _duel.StateHash);

    [Then(@"^ending the turn with no opposing block takes (\d+) HP$")]
    public void Takes(int n) => TakesThrough(Array.Empty<Play>(), n);

    [Then(@"^ending the turn against (\d+) opposing block takes (\d+) HP$")]
    public void TakesBlocked(int block, int n) => TakesThrough(new[] { Cards.Defend(block) }, n);

    void TakesThrough(Play[] theirs, int lost)
    {
        int before = _duel.State[1].Hp;
        _duel.ResolveTurn(_plays.ToArray(), theirs);
        Assert.Equal(lost, before - _duel.State[1].Hp);
    }
}
