using Sts2Pvp.GameAdapter.Verify;

namespace Sts2Pvp.Verify.Tests;

public class LocatorTests
{
    static ScreenItem Item(string type, string text, bool clickable = false, bool enabled = true, string path = "A/B") =>
        new(type, path, text.Split('|'), 0, 0, 10, 10, clickable, enabled, false);

    static readonly ScreenItem[] Screen =
    {
        Item("Label", "Host by IP"), Item("Button", "Host by IP", clickable: true), Item("NSubmenuButton", "Host|Invite a friend to a match.", clickable: true, path: "Menu/HostButton"),
        Item("NCreature", "opponent|Silent", clickable: true), Item("Card", "1|Strike", clickable: true), Item("Card", "1|Strike", clickable: true),
    };

    [Fact] public void A_whole_text_wins_over_part_of_one() => Assert.Equal("NSubmenuButton", Locator.Parse("host").Pick(Screen).Type);
    [Fact] public void A_button_wins_over_a_label_with_the_same_text() => Assert.Equal("Button", Locator.Parse("Host by IP").Pick(Screen).Type);
    [Fact] public void Class_and_path_find_things_without_text()
    {
        Assert.Equal("opponent", Locator.Parse(".ncreature").Pick(Screen).Texts[0]);
        Assert.Equal("NSubmenuButton", Locator.Parse("/HostButton").Pick(Screen).Type);
    }

    [Fact] public void Two_matches_are_an_error_that_shows_both_until_one_is_chosen()
    {
        var e = Assert.Throws<LocatorException>(() => Locator.Parse("Strike").Pick(Screen));
        Assert.Contains("#2", e.Message);
        Assert.Same(Screen[5], Locator.Parse("Strike#2").Pick(Screen));
        Assert.Throws<LocatorException>(() => Locator.Parse("Strike#3").Pick(Screen));
    }

    [Fact] public void A_place_is_read_the_same_in_every_language() => Assert.Equal((960.5f, 400f), (Locator.Parse("@960.5,400").X, Locator.Parse("@960.5,400").Y));

    [Theory] [InlineData("")] [InlineData("@12")] [InlineData("@a,b")]
    public void Nonsense_is_refused(string s) => Assert.Throws<FormatException>(() => Locator.Parse(s));

    [Theory] [InlineData(null)] [InlineData("")] [InlineData("1")] [InlineData("33000")] [InlineData("33000:short")] [InlineData("80:0123456789abcdef")]
    public void The_door_stays_closed_without_a_port_and_a_long_token(string? s) => Assert.Null(DoorSetting.Parse(s));

    [Fact] public void What_the_opponent_sees_does_not_give_the_token_away()
    {
        var one = DoorSetting.Parse("33000:0123456789ABCDEF")!;
        Assert.Equal(one.VersionMark, DoorSetting.Parse("33001:0123456789ABCDEF")!.VersionMark); // both copies of a run
        Assert.NotEqual(one.VersionMark, DoorSetting.Parse("33000:0123456789ABCDEE")!.VersionMark);
        Assert.DoesNotContain(one.Token, one.VersionMark, StringComparison.OrdinalIgnoreCase);
    }
}
