using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Xunit;

namespace CardCoverage.Tests.Real;

/// <summary>Time's Up: the game computes the number from the preview opponent's Doom when you play it, and the duel
/// receives that fixed amount. Whether the recorded amount really is pre-modifier can only be checked in game.</summary>
public class TimesUpTests : RealPlays
{
    static Play TimesUp(int recorded) => new CommandMapper().Map(new CardInfo("TIMES_UP", "Time's Up",
        new[] { new GameCommand(CommandKind.Damage, recorded, Target: CommandTarget.Opponent) })).Play;

    static int PreviewDoom(Duel d, params Play[] queued)
    {
        var p = new OpponentPreview(d.State, 0, d.Rules);
        foreach (var q in queued) p.Add(q);
        return p.Opponent.Doom;
    }

    [Fact] public void The_preview_counts_start_of_turn_Doom_and_Doom_you_queued_this_turn()
    {
        var d = New(); d.State[1].Set(Powers.Doom, 5);
        Assert.Equal(5, PreviewDoom(d));
        Assert.Equal(12, PreviewDoom(d, C("NEGATIVE_PULSE")));
    }

    [Fact] public void It_does_not_use_up_the_Doom_and_Doom_still_kills_at_end_of_turn()
    {
        var d = New(); d.State[1].Hp = 24; d.State[1].Set(Powers.Doom, 12);
        var r = d.ResolveTurn(new[] { TimesUp(12) }, None);
        Assert.Equal(12, d.State[1].Doom); Assert.Equal(DuelOutcome.Player0Wins, r.Outcome);
    }

    [Theory]
    [InlineData(2, 0, false, 66)]   // Strength
    [InlineData(0, 4, false, 64)]   // Vigor
    [InlineData(0, 0, true, 62)]    // Vulnerable: 12 x 1.5
    public void Attack_modifiers_apply(int str, int vigor, bool vulnerable, int hp)
    {
        var d = New(); d.State[0].Set(Powers.Strength, str); d.State[0].Set(Powers.Vigor, vigor);
        if (vulnerable) d.State[1].Set(Powers.Vulnerable, 1);
        d.ResolveTurn(new[] { TimesUp(12) }, None); Assert.Equal(hp, d.State[1].Hp);
    }

    [Fact] public void Weak_block_and_Osty_apply()
    {
        var d = New(); d.State[0].Set(Powers.Weak, 1);
        d.ResolveTurn(new[] { TimesUp(12) }, new[] { C("BODYGUARD"), Defend });
        Assert.Equal(1, d.State[1].OstyHp); Assert.Equal(80, d.State[1].Hp);   // 9 - 5 block = 4 into 5 Osty HP
    }

    [Fact] public void The_amount_stays_fixed_if_Doom_changes_during_resolution()
    {
        var d = New(); d.ResolveTurn(new[] { TimesUp(0), C("NEGATIVE_PULSE") }, None);
        Assert.Equal(80, d.State[1].Hp);
    }

    [Fact] public void Mirrored_Times_Ups_end_mirrored()
    {
        var d = New(); d.State[0].Set(Powers.Doom, 9); d.State[1].Set(Powers.Doom, 9);
        var plays = new[] { TimesUp(9), C("NEGATIVE_PULSE") };
        d.ResolveTurn(plays, plays);
        Assert.Equal((76, 76), (d.State[0].Hp, d.State[1].Hp));   // 9 into the 5 block from Negative Pulse
    }
}
