using Reqnroll;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Xunit;

namespace GameAdapter.Tests.Steps;

[Binding]
public sealed class PlayedListSteps
{
    Sts2Pvp.GameAdapter.IAdapterSession s = null!;

    static int Seat(string who) => who == "first" ? 0 : 1;

    static Play Make(string name) => name switch
    {
        "a relic" => new Play("Trigger", new GainBlock(1)) { Traits = PlayTraits.Trigger },
        _ when name.EndsWith("_POTION") => new Play(name, new Damage(1)) { Traits = PlayTraits.Potion, CardId = name },
        _ => new Play(name, new GainBlock(1)) { CardId = name.ToUpperInvariant() },
    };

    void EndTurn(string cards)
    {
        foreach (var name in cards.Split(", ").Where(c => c != "nothing")) s.AddPlay(Make(name));
        s.EndPlanning();
    }

    [Given(@"^a played-list duel$")]
    public void Duel()
    {
        s = new HotSeatSession(new Fighter(200), new Fighter(200));
        s.Start();
    }

    [Given(@"^a turn in which the first player played (.+) and the second played (.+)$")]
    public void Turn(string first, string second)
    {
        EndTurn(first); s.ConfirmHandoff();
        EndTurn(second); s.Continue(); s.ConfirmHandoff();
    }

    [When(@"^the first player ends a turn with (.+)$")]
    public void FirstEnds(string cards) { EndTurn(cards); s.ConfirmHandoff(); }

    [Then(@"^the (first|second) player's list is not there yet$")]
    public void NotYet(string who) => Assert.Null(s.LastPlayedAgainst(Seat(who)));

    [Then(@"^the (first|second) player's list is empty$")]
    public void Empty(string who) => Assert.Empty(PlayedList.Lines(s.LastPlayedAgainst(Seat(who))!));

    [Then(@"^the (first|second) player's list reads ""(.*)""$")]
    public void Reads(string who, string expected) => Assert.Equal(expected, string.Join(", ", PlayedList.Lines(s.LastPlayedAgainst(Seat(who))!)
        .Select(l => l.Play.Label + (l.Potion ? " (potion)" : "") + (l.Count > 1 ? $" x{l.Count}" : ""))));
}
