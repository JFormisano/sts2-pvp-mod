using GameAdapter.Tests.Support;
using Reqnroll;
using Xunit;

namespace GameAdapter.Tests.Steps;

[Binding]
public sealed class HotSeatSteps
{
    IAdapterSession s = null!;
    PlayAttempt? lastAttempt;
    int Seat(string who) => who is "Alice" or "her" ? 0 : 1;
    static string[] List(string csv) => csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    static PlayerClass Class(string c) => Enum.Parse<PlayerClass>(c);

    // ------------------------------------------------------------------ setup
    [Given(@"^a same-screen duel between Alice the (Ironclad|Silent) and Bob the (Ironclad|Silent), each with (\d+) max HP$")]
    public void Duel(string ca, string cb, int hp) { s = AdapterBinding.Create(); s.Start(new SessionSetup(hp, hp, 40, 40, Class(ca), Class(cb))); }

    [Given(@"^Alice's run HP is (\d+) and Bob's run HP is (\d+)$")]
    public void RunHp(int a, int b) { s.Start(new SessionSetup(80, 80, a, b)); }

    [Given(@"^(Alice|Bob) holds (.+)$")]
    public void Hand(string who, string cards) { s.DebugSetHand(Seat(who), List(cards)); }

    [Given(@"^(Alice|Bob) has (\d+) HP$")]
    public void Hp(string who, int hp) => s.DebugSetHp(Seat(who), hp);

    [Given(@"^the duel is on turn (\d+)$")]
    public void OnTurn(int t) => s.DebugSetTurn(t);

    [Given(@"^Bob has Osty with (\d+) HP$")]
    public void Osty(int hp) => s.DebugSetOsty(1, hp);

    // ------------------------------------------------------------------ actions
    [When(@"^(Alice|Bob) takes the keyboard$")]
    [Given(@"^(Alice|Bob) takes the keyboard$")]
    public void Take(string who) { Assert.Equal(Seat(who), s.ActiveSeat); s.ConfirmHandoff(); }

    [When(@"^(Alice|Bob) plays (.+)$")]
    [Given(@"^(Alice|Bob) plays (.+)$")]
    public void Plays(string who, string cards) { foreach (var c in List(cards)) { lastAttempt = s.Play(Seat(who), c); } }

    [When(@"^(Alice|Bob) tries to play (.+)$")]
    public void Tries(string who, string card) => lastAttempt = s.Play(Seat(who), card);

    [When(@"^(Alice|Bob) uses the (.+ Potion)$")]
    public void Potion(string who, string p) => lastAttempt = s.UsePotion(Seat(who), p);

    [When(@"^(Alice|Bob) ends (?:her|his) turn$")]
    [Given(@"^(Alice|Bob) ends (?:her|his) turn$")]
    public void End(string who) => s.EndTurn(Seat(who));

    [When(@"^(\d+) seconds pass$")]
    [Given(@"^(\d+) seconds pass$")]
    public void Clock(double sec) => s.AdvanceClock(sec);

    [When(@"^the turn is played out: Alice plays (.*) and Bob plays (.*)$")]
    [Given(@"^the turn is played out: Alice plays (.*) and Bob plays (.*)$")]
    public void PlayedOut(string a, string b)
    {
        var ca = List(a).Where(c => c != "nothing").ToArray(); var cb = List(b).Where(c => c != "nothing").ToArray();
        s.PlayTurn(ca, cb);
    }

    // ------------------------------------------------------------------ assertions
    [Then(@"^the screen is (Planning|Handoff|Resolution|Over)$")]
    public void ScreenIs(string sc) => Assert.Equal(Enum.Parse<Screen>(sc), s.Screen);

    [Then(@"^the keyboard is with (Alice|Bob)$")]
    public void KeyboardWith(string who) => Assert.Equal(Seat(who), s.ActiveSeat);

    [Then(@"^(Alice|Bob) sees no hand and no queued plays$")]
    public void SeesNothing(string who) { var v = s.View(Seat(who)); Assert.Empty(v.Hand); Assert.Empty(v.OwnQueuedPlays); Assert.Empty(v.OpponentPlaysVisible); }

    [Then(@"^(Alice|Bob) sees none of the other player's plays$")]
    public void NoOpponentPlays(string who) => Assert.Empty(s.View(Seat(who)).OpponentPlaysVisible);

    [Then(@"^(Alice|Bob) has (\d+) HP$")]
    public void HpIs(string who, int hp) => Assert.Equal(hp, s.Hp(Seat(who)));

    [Then(@"^(Alice|Bob) has (\d+) block$")]
    public void BlockIs(string who, int n) => Assert.Equal(n, s.View(Seat(who)).Self.Block);

    [Then(@"^(Alice|Bob) has (\d+) energy$")]
    public void EnergyIs(string who, int n) => Assert.Equal(n, s.View(Seat(who)).Energy);

    [Then(@"^(Alice|Bob) has (\d+) cards in hand$")]
    public void HandCount(string who, int n) => Assert.Equal(n, s.View(Seat(who)).Hand.Count);

    [Then(@"^(Alice|Bob) has ([A-Za-z]+) (\d+)$")]
    public void PowerIs(string who, string power, int n) => Assert.Equal(n, s.Pow(Seat(who), power));

    [Then(@"^(Alice|Bob) has no ([A-Za-z]+)$")]
    public void NoPower(string who, string power) => Assert.Equal(0, s.Pow(Seat(who), power));

    [Then(@"^(Alice|Bob)'s preview shows the opponent at (\d+) HP$")]
    public void PreviewOpp(string who, int hp) => Assert.Equal(hp, s.View(Seat(who)).OpponentPreview.Hp);

    [Then(@"^(Alice|Bob)'s preview shows herself at (\d+) HP$")]
    [Then(@"^(Alice|Bob)'s preview shows himself at (\d+) HP$")]
    public void PreviewSelf(string who, int hp) => Assert.Equal(hp, s.View(Seat(who)).SelfPreview.Hp);

    [Then(@"^(Alice|Bob)'s preview shows (\d+) block on herself$")]
    public void PreviewBlock(string who, int n) => Assert.Equal(n, s.View(Seat(who)).SelfPreview.Block);

    [Then(@"^Bob's Osty has (\d+) HP$")]
    public void OstyIs(int hp) => Assert.Equal(hp, s.View(1).Self.OstyHp);

    [Then(@"^the opponent counts as intending to attack for both players$")]
    public void Intends() { Assert.True(s.View(0).OpponentIntendsToAttack); Assert.True(s.View(1).OpponentIntendsToAttack); }

    [Then(@"^the play is refused$")]
    public void Refused() { Assert.NotNull(lastAttempt); Assert.False(lastAttempt!.Accepted); }

    [Then(@"^the play is accepted$")]
    public void Accepted() { Assert.NotNull(lastAttempt); Assert.True(lastAttempt!.Accepted, lastAttempt.Reason); }

    [Then(@"^(\d+) seconds are left on the clock$")]
    public void TimeLeft(double sec) => Assert.Equal(sec, s.TimeLeft, 2);

    [Then(@"^it is turn (\d+)$")]
    public void TurnIs(int t) => Assert.Equal(t, s.Turn);

    [Then(@"^(Alice|Bob) wins the duel$")]
    public void Wins(string who) => Assert.Equal(Seat(who) == 0 ? DuelResult.Seat0Wins : DuelResult.Seat1Wins, s.Result);

    [Then(@"^the duel is a draw$")]
    public void Draw() => Assert.Equal(DuelResult.Draw, s.Result);

    [Then(@"^the duel is still going$")]
    public void Going() => Assert.Equal(DuelResult.Ongoing, s.Result);

    [Then(@"^(Alice|Bob) goes back to (\d+) HP in the run$")]
    public void RunHpIs(string who, int hp) => Assert.Equal(hp, s.RunHpAfterDuel(Seat(who)));

    [Then(@"^the duel started with (\d+) HP for (Alice|Bob)$")]
    public void StartedWith(int hp, string who) { var f = s.View(Seat(who)).Self; Assert.Equal(hp, f.MaxHp); }
}
