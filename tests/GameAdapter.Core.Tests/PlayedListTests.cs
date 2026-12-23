using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Xunit;

namespace Sts2Pvp.GameAdapter.Core.Tests;

public class PlayedListTests
{
    private static Play Card(string name, PlayTraits traits = PlayTraits.None) => new(name, new List<Effect>()) { Traits = traits };

    private static string Shown(params Play[] plays) =>
        string.Join(", ", PlayedList.Lines(plays).Select(l => $"{l.Play.Label}{(l.Upgraded ? "+" : "")} x{l.Count}"));

    [Fact]
    public void Back_to_back_repeats_are_one_line_in_the_order_played() =>
        Assert.Equal("Shiv x3, Defend x1, Shiv x1",
            Shown(Card("Shiv"), Card("Shiv"), Card("Shiv"), Card("Defend"), Card("Shiv")));

    [Fact]
    public void An_upgraded_copy_gets_its_own_line() =>
        Assert.Equal("Strike x1, Strike+ x1", Shown(Card("Strike"), Card("Strike", PlayTraits.Upgraded)));

    [Fact]
    public void Two_characters_cards_with_one_name_are_two_lines() =>
        Assert.Equal("Strike x1, Strike x1", Shown(Card("Strike") with { CardId = "STRIKE_IRONCLAD" }, Card("Strike") with { CardId = "STRIKE_SILENT" }));

    [Theory]
    [InlineData(1, 126, false)]
    [InlineData(6, 296, false)]
    [InlineData(7, 296, true)]
    public void The_tablet_grows_to_six_lines_then_scrolls(int lines, float height, bool scrolls)
    {
        Assert.Equal(height, PlayedList.Height(lines));
        Assert.Equal(scrolls, PlayedList.Scrolls(lines));
    }

    [Theory]
    [InlineData(0, 78)]   // up to 25 relics stay left of the tablet
    [InlineData(1, 149)]  // one full row reaches under it
    [InlineData(2, 217)]  // two full rows
    public void It_slides_down_below_the_relics_that_reach_it(int fullRows, float top)
    {
        var relics = Enumerable.Range(0, fullRows).Select(row => (1750f, 1818f, 145f + 68 * row));
        float left = 1920 - PlayedList.FromRight;
        Assert.Equal(top, Math.Max(PlayedList.Top, DuelSignPlace.TopFor(left, left + PlayedList.Width, relics)));
    }
}
