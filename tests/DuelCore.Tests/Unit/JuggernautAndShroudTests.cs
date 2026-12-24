using Sts2Pvp.DuelCore;
using Xunit;
using static DuelCore.Tests.Unit.Kit;

namespace DuelCore.Tests.Unit;

public class JuggernautAndShroudTests
{
    // Bug 95: Juggernaut hit before Shroud's block for this turn's Doom was in.
    [Fact] public void Shrouds_block_for_this_turns_Doom_takes_the_Juggernaut_hit()
    {
        var d = NewDuel();
        d.A().Set(Powers.Juggernaut, 5);
        d.B().Set(Powers.Shroud, 5);
        Resolve(d, L(Defend), L(Doom(1)));
        Assert.Equal(80, d.B().Hp);
        Assert.Equal(0, d.B().Block);
    }
}
