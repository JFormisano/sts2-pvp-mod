using Sts2Pvp.DuelCore;
using Xunit;
using static DuelCore.Tests.Unit.Kit;

namespace DuelCore.Tests.EndToEnd;

/// <summary>Whole duels played turn by turn with hand-computed expectations.</summary>
public class DuelScenarioTests
{
    [Fact]
    public void Ironclad_vs_Silent_two_turn_duel()
    {
        var d = NewDuel(80, 70);   // player 0 Ironclad, player 1 Silent

        // T1: Ironclad Bash+Strike (8, then Vulnerable, then 9) = 17, Silent blocks 5 first -> 12 through.
        // Silent: Neutralize on Alice (3, Weak 1) + Defend.
        Resolve(d, L(Bash, Strike), L(Neutralize, Defend));
        Assert.Equal(70 - 12, d.B().Hp);          // 58
        Assert.Equal(80 - 3, d.A().Hp);           // 77
        Assert.Equal(2, d.B().Vulnerable); Assert.Equal(1, d.A().Weak); Assert.Equal(0, d.B().Block);
        d.BeginTurn();

        // T2: Weak 1 on Ironclad (fresh in T1, not yet ticked) and Vulnerable 2 on Silent.
        // Ironclad Strike: floor(6 * 0.75 * 1.5) = 6. Silent: Poison 5 and two Strikes (6 each, Silent is not Weak).
        Resolve(d, L(Strike), L(Poison(5), Strike, Strike));
        Assert.Equal(58 - 6, d.B().Hp);           // 52
        Assert.Equal(77 - 12, d.A().Hp);          // 65
        Assert.Equal(5, d.A().Poison);
    }

    [Fact]
    public void Necrobinder_Osty_and_Doom_duel_ends_by_Doom()
    {
        var d = NewDuel(60, 60);
        d.A().OstyHp = 15; d.A().Set(Powers.DieForYou, 1);

        Turn(d, L(Doom(30)), L(Strike, Strike, Strike));      // Osty takes 15 of 18 -> dead; Alice takes the other 3
        Assert.False(d.A().OstyAlive); Assert.Equal(57, d.A().Hp);
        Assert.Equal(30, d.B().Doom);

        Turn(d, L(Strike, Strike, Strike, Strike), L(Strike, Strike));  // Bob 60 -> 36; Alice 57 -> 45
        Assert.Equal(36, d.B().Hp); Assert.Equal(45, d.A().Hp);

        var r = Resolve(d, L(Strike), None);                // Bob 36 -> 30 -> Doom 30 >= 30 at end of turn
        Assert.Equal(DuelOutcome.Player0Wins, r.Outcome);
    }

    [Fact]
    public void Mutual_destruction_is_a_draw_and_the_tiebreaker_settles_it()
    {
        var d = NewDuel(12, 12);
        var r = Resolve(d, L(Strike, Strike), L(Strike, Strike));
        Assert.Equal(DuelOutcome.Draw, r.Outcome);
        var tb = Duel.RunTiebreaker(new Fighter(12), new Fighter(12), L(Strike, Strike, Strike), L(Strike));
        Assert.Equal(DuelOutcome.Player0Wins, tb.Outcome);
    }

    [Fact]
    public void Defensive_stalemate_is_ended_by_sudden_death()
    {
        var d = NewDuel(60, 60);
        int guard = 0;
        while (d.Outcome == DuelOutcome.Ongoing && guard++ < 100) Turn(d, L(Defend, Defend), L(Defend, Defend));
        Assert.NotEqual(DuelOutcome.Ongoing, d.Outcome);
        // Draw is the expected result of a perfectly symmetric stalemate: both lose the same HP every third turn from turn 15.
        Assert.Equal(DuelOutcome.Draw, d.Outcome);
        // 5+10+15+20 = 50 after turn 24, +25 on turn 27 kills 60 - 50 = 10 HP
        Assert.Equal(27, d.State.Turn);
    }

    [Fact]
    public void Aggressor_beats_turtle_in_sudden_death()
    {
        var d = AtTurn(15, 40, 40);
        var r = Resolve(d, L(Strike, Strike), L(Defend, Defend));
        // Alice: 24 damage -> 12 block... Bob has 10 block: (12*2=24)-10 = 14 -> Bob 40-14 = 26, then -5 sudden death = 21. Alice 35.
        Assert.Equal(21, d.B().Hp); Assert.Equal(35, d.A().Hp);
        Assert.Equal(DuelOutcome.Ongoing, r.Outcome);
    }

    [Fact]
    public void Doom_race_where_the_slower_doom_loses()
    {
        var d = NewDuel(30, 40);
        Turn(d, L(Doom(25)), L(Doom(40)));               // Alice has Doom 40 vs HP 30 -> dies at end of turn 1.
        Assert.Equal(DuelOutcome.Player1Wins, d.Outcome);
    }

    [Fact]
    public void Poison_plus_Vulnerable_plus_block_game()
    {
        var d = NewDuel(80, 80);
        Turn(d, L(Poison(4), Bash), L(Defend, Defend, Defend));     
        // Bash is fully blocked (8 vs 15). Turn() starts T2, so Poison already ticked 4 -> 76 and dropped to 3.
        Assert.Equal(76, d.B().Hp); Assert.Equal(3, d.B().Poison);
        Turn(d, L(Strike), None);                          // Vulnerable 2 still -> 9 ; Bob 76 -> 67; T3 poison 3 -> 64
        Assert.Equal(64, d.B().Hp); Assert.Equal(2, d.B().Poison);
    }
}
