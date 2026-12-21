using Sts2Pvp.DuelCore;
using Xunit;

namespace CardCoverage.Tests.Real;

/// <summary>Each calculated card played straight after one that changes its number. Formulas from the effects table notes.
/// Stack and Squeeze count your own discard pile and deck, so the game's number stands and there is nothing to test here.</summary>
public class CalculatedCardTests : SessionPlays
{
    static Play[] P(string ids) => ids.Split(' ').Select(id => C(id)).ToArray();

    [Theory]
    [InlineData("NEGATIVE_PULSE TIMES_UP", 73)]                 // 7 Doom
    [InlineData("NEGATIVE_PULSE TIMES_UP NEGATIVE_PULSE TIMES_UP", 59)]   // 7 then 14
    [InlineData("BASH BULLY", 60)]                              // Bash 8, then (4 + 2x2) x 1.5 = 12
    [InlineData("BASH REND", 50)]                               // one debuff: 15 x 1.5 = 22
    [InlineData("DEADLY_POISON BASH REND", 42)]                 // two debuffs: 20 x 1.5 = 30
    [InlineData("BODYGUARD PROTECTOR", 65)]                     // 10 + 5
    [InlineData("BODYGUARD UNLEASH", 69)]                       // 6 + 5
    public void Damage_reads_your_earlier_plays(string cards, int foeHp)
    {
        var s = Start(); Turn(s, P(cards), None);
        Assert.Equal(foeHp, s.State[1].Hp);
    }

    [Fact] public void No_Escape_reads_your_earlier_Doom()
    {
        var s = Start(); Turn(s, P("NEGATIVE_PULSE NEGATIVE_PULSE NO_ESCAPE"), None);
        Assert.Equal(14 + 15, s.State[1].Doom);
    }

    [Theory]
    [InlineData("DEADLY_POISON MIRAGE", 5)]
    [InlineData("DEFEND_IRONCLAD MIMIC", 10)]
    [InlineData("BODYGUARD SACRIFICE", 15)]
    public void Block_reads_your_earlier_plays(string cards, int block)
    {
        var s = Start(); Turn(s, P(cards), None);
        Assert.Equal(block, s.State[0].Block);
    }

    [Fact] public void Sacrifice_kills_Osty()
    {
        var s = Start(); Turn(s, P("BODYGUARD SACRIFICE"), None);
        Assert.False(s.State[0].OstyAlive);
    }

    [Fact] public void The_opponents_hidden_plays_do_not_change_the_number()
    {
        var s = Start(); Turn(s, P("NEGATIVE_PULSE"), P("TIMES_UP"));
        Assert.Equal(80, s.State[0].Hp);
    }

    [Fact] public void Undoing_the_earlier_card_before_playing_changes_the_number()
    {
        var s = Start();
        s.AddPlay(C("NEGATIVE_PULSE")); s.UndoLast(); s.AddPlay(C("TIMES_UP"));
        s.EndPlanning(); s.ConfirmHandoff(); s.EndPlanning();
        Assert.Equal(80, s.State[1].Hp);
    }
}
