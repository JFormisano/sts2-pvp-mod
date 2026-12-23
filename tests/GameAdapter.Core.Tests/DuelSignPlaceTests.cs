using Sts2Pvp.GameAdapter;
using Xunit;

namespace Sts2Pvp.GameAdapter.Core.Tests;

public class DuelSignPlaceTests
{
    private static float Top(params (float, float, float)[] relics) => DuelSignPlace.TopFor(690, 1230, relics);

    [Fact]
    public void Relics_beside_the_sign_leave_it_in_its_usual_place() =>
        Assert.Equal(DuelSignPlace.Top, Top((20, 88, 148), (1232, 1300, 148)));

    [Fact]
    public void It_drops_just_under_the_lowest_row_that_reaches_it() =>
        Assert.Equal(220, Top((700, 768, 148), (700, 768, 216), (20, 88, 284)));

    [Fact]
    public void It_stops_at_the_lowest_place() =>
        Assert.Equal(DuelSignPlace.Lowest, Top((700, 768, 284)));

    [Theory]
    [InlineData(0, false)]   // no relics under it
    [InlineData(150, false)] // one row
    [InlineData(218, true)]  // two rows: bug 76
    public void The_opponent_sign_covers_a_rooms_choices_only_under_two_relic_rows(float relicBottom, bool covers)
    {
        const float height = 72;
        var top = relicBottom == 0 ? Top() : Top((700, 768, relicBottom));
        Assert.Equal(covers, DuelSignPlace.CoversChoices(top + height));
    }
}
