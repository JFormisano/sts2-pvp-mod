using Xunit;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.GameAdapter.Tests;

public class DuelSignTextTests
{
    private static DuelSignText At(AdapterPhase phase, double seconds = 87, int turn = 6, int? clockTurn = null, bool tiebreaker = false) =>
        DuelSignText.For(phase, turn, clockTurn ?? turn, tiebreaker, TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(120), new DuelRules());

    [Fact]
    public void Planning_ShowsTheTurnTheTimeAndWhatIsLeftOfTheRing()
    {
        var sign = At(AdapterPhase.Planning);
        Assert.Equal(("Duel Turn 6", "Play your cards", "1:27", false, false), (sign.Title, sign.Line, sign.Clock, sign.Urgent, sign.RingRed));
        Assert.Equal(0.725f, sign.Ring, 3);
    }

    [Theory]
    [InlineData(10, "0:10", "Play your cards", false)]
    [InlineData(9, "0:09", "Hurry!", true)]
    [InlineData(8.2, "0:09", "Hurry!", true)]
    [InlineData(0, "0:00", "Hurry!", true)]
    public void UnderTenSeconds_HurriesInRed(double seconds, string clock, string line, bool red)
    {
        var sign = At(AdapterPhase.Planning, seconds);
        Assert.Equal((clock, line, red, red), (sign.Clock, sign.Line, sign.Urgent, sign.RingRed));
    }

    [Theory]
    [InlineData(14, false, "Play your cards")]
    [InlineData(15, true, "Sudden Death")]
    [InlineData(16, true, "Sudden Death")]
    public void FromTurnFifteen_TheSignIsRed(int turn, bool sudden, string line)
    {
        var sign = At(AdapterPhase.Planning, turn: turn);
        Assert.Equal(($"Duel Turn {turn}", line, sudden, sudden), (sign.Title, sign.Line, sign.SuddenDeath, sign.RingRed));
    }

    [Fact]
    public void ExtraTurnsDoNotBringSuddenDeathForward()
    {
        var sign = At(AdapterPhase.Planning, turn: 15, clockTurn: 14);
        Assert.False(sign.SuddenDeath);
        Assert.Equal("Duel Turn 15", sign.Title);
    }

    [Fact]
    public void SuddenDeath_StillHurries() =>
        Assert.Equal(("Hurry!", true), (At(AdapterPhase.Planning, 5, turn: 15).Line, At(AdapterPhase.Planning, 5, turn: 15).SuddenDeath));

    [Theory]
    [InlineData(6, false)]
    [InlineData(15, true)]
    public void Waiting_HasNoRing_AndKeepsSuddenDeathRed(int turn, bool sudden)
    {
        var sign = At(AdapterPhase.WaitingForOpponent, turn: turn);
        Assert.Equal(("Waiting for your opponent", "\u2026", 0f, false, sudden), (sign.Line, sign.Clock, sign.Ring, sign.Urgent, sign.SuddenDeath));
    }

    [Fact]
    public void Tiebreaker_SaysOneTurnDecidesIt()
    {
        var sign = At(AdapterPhase.Planning, turn: 1, tiebreaker: true);
        Assert.Equal(("Tiebreaker", "One turn decides it", false), (sign.Title, sign.Line, sign.SuddenDeath));
    }

    [Theory]
    [InlineData(AdapterPhase.TurnResolved)]
    [InlineData(AdapterPhase.Over)]
    public void Resolving_IsTheTitleAlone(AdapterPhase phase)
    {
        var sign = At(phase);
        Assert.Equal(("Duel Turn 6", "", "", 0f), (sign.Title, sign.Line, sign.Clock, sign.Ring));
    }

    [Fact]
    public void BeforeTheFirstTurn_ThereIsNoTurnNumber() => Assert.Equal("Duel", At(AdapterPhase.NotStarted, turn: 0).Title);
}
