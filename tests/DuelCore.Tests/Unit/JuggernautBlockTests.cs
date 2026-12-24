using Sts2Pvp.DuelCore;
using Xunit;
using static DuelCore.Tests.Unit.Kit;

namespace DuelCore.Tests.Unit;

public class JuggernautBlockTests
{
    [Theory]
    [InlineData(Powers.BlockNextTurn)]
    [InlineData(Powers.ToricToughness)]
    [InlineData(Powers.CrimsonMantle)]
    public void Block_that_arrives_at_the_turn_start_sets_it_off(string source)
    {
        var d = NewDuel(begin: false);
        d.A().Set(Powers.Juggernaut, 5);
        d.A().Set(source, 4);
        d.BeginTurn();
        Assert.Equal(75, d.B().Hp);
    }

    [Theory]
    [InlineData(Powers.Countdown)]
    [InlineData(Powers.Neurosurge)]
    public void Shrouds_turn_start_block_sets_it_off(string doom)
    {
        var d = NewDuel(begin: false);
        d.A().Set(Powers.Juggernaut, 5);
        d.A().Set(Powers.Shroud, 3);
        d.A().Set(doom, 1);
        d.BeginTurn();
        Assert.Equal(75, d.B().Hp);
    }

    [Fact] public void Shrouds_block_for_a_Doom_card_sets_it_off_once_for_each_Doom()
    {
        var d = NewDuel();
        d.A().Set(Powers.Juggernaut, 5);
        d.A().Set(Powers.Shroud, 3);
        Resolve(d, L(Doom(1), Doom(1)), None);
        Assert.Equal(70, d.B().Hp);
    }
}
