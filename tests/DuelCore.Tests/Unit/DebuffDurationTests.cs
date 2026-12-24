using Sts2Pvp.DuelCore;
using Xunit;
using static DuelCore.Tests.Unit.Kit;

namespace DuelCore.Tests.Unit;

public class ShrinkAndDebilitateDurationTests
{
    private static Play Put(string power, int n) => new(power, new ApplyPower(PowerTarget.Opponent, power, n));

    [Theory]
    [InlineData(Powers.Shrink)]
    [InlineData(Powers.Debilitate)]
    public void Does_not_count_down_on_the_turn_it_is_applied(string power)
    {
        var d = NewDuel(); Resolve(d, L(Put(power, 1)), None);
        Assert.Equal(1, d.B().Get(power));
        d.BeginTurn(); Resolve(d, None, None);
        Assert.Equal(0, d.B().Get(power));
    }

    [Fact] public void One_Shrink_weakens_the_next_turns_attack()
    {
        var d = NewDuel(); Turn(d, L(Put(Powers.Shrink, 1)), None);
        Resolve(d, None, L(Hit(10)));
        Assert.Equal(73, d.A().Hp);
    }
}
