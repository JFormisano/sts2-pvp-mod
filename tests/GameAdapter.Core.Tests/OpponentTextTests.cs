using Xunit;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.GameAdapter.Tests;

public class OpponentTextTests
{
    [Theory]
    [InlineData(0, 0, false, false, "Opponent: starting")]
    [InlineData(3, 15, false, false, "Opponent: Act 3 Floor 15")]
    [InlineData(1, 16, true, false, "Opponent: Act 1 Floor 16 (beat the boss)")]
    [InlineData(2, 7, false, true, "Opponent: Act 2 Floor 7 (died)")]
    public void SaysHowFarTheOpponentIs(int act, int floor, bool finished, bool dead, string text) =>
        Assert.Equal(text, OpponentText.For(new OpponentProgress(act, floor, finished, dead)));
}
