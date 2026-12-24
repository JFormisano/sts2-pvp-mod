using Sts2Pvp.DuelCore;
using Xunit;
using static DuelCore.Tests.Unit.Kit;

namespace DuelCore.Tests.Unit;

public class LizardTailAnswerTests
{
    private static Duel OnThreeHp()
    {
        var d = NewDuel(80, 80);
        d.A().Hp = 3;
        d.A().Set(Powers.LizardTail, 1);
        return d;
    }

    // Bug 130: the overkill was healed too.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Demon_Tongue_heals_only_the_HP_there_was_to_lose(bool poison)
    {
        var d = OnThreeHp();
        d.A().Set(Powers.DemonTongue, 1);
        if (poison)
        {
            d.A().Set(Powers.Poison, 10);
            Resolve(d, None, None);
            d.BeginTurn();
        }
        else Resolve(d, L(new Play("Lose 10", new LoseHp(10))), None);
        Assert.Equal(43, d.A().Hp);
    }

    [Fact] public void A_Thorns_hit_that_Lizard_Tail_answers_still_sets_off_Rupture()
    {
        var d = OnThreeHp();
        d.A().Set(Powers.Rupture, 1);
        d.B().Set(Powers.Thorns, 10);
        Resolve(d, L(Strike), None);
        Assert.Equal(40, d.A().Hp);
        Assert.Equal(1, d.A().Strength);
    }
}
