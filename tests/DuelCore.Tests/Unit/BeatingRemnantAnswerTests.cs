using Sts2Pvp.DuelCore;
using Xunit;
using static DuelCore.Tests.Unit.Kit;

namespace DuelCore.Tests.Unit;

public class BeatingRemnantAnswerTests
{
    private static Duel Capped(string answer, int stacks)
    {
        var d = NewDuel(100, 100);
        d.A().Set(Powers.BeatingRemnant, 1);
        d.A().Set(answer, stacks);
        return d;
    }

    private static Play Lose(int n) => new("Lose " + n, new LoseHp(n));

    [Fact] public void Demon_Tongue_heals_only_what_was_really_lost()
    {
        var d = NewDuel(100, 100);
        d.A().Hp = 50;                       // before the cap is on, which would hold this drop back too
        d.A().Set(Powers.BeatingRemnant, 1);
        d.A().Set(Powers.DemonTongue, 1);
        Resolve(d, L(Lose(30)), None);       // the cap lets 20 through
        Assert.Equal(50, d.A().Hp);
    }

    [Fact] public void A_loss_the_cap_stopped_does_not_set_off_Rupture()
    {
        var d = Capped(Powers.Rupture, 1);
        Resolve(d, L(Lose(20), Lose(5)), None);
        Assert.Equal(80, d.A().Hp);
        Assert.Equal(1, d.A().Strength);
    }
}
