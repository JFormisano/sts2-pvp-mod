using Sts2Pvp.GameAdapter;
using Xunit;

namespace GameAdapter.Core.Tests;

public class ChoiceTimeoutTests
{
    private static readonly string[] Hand = { "a", "b", "c" };

    [Theory]
    [InlineData(1, "a")]
    [InlineData(2, "a,b")]
    [InlineData(0, "")]
    [InlineData(9, "a,b,c")]
    public void Takes_the_fewest_cards_allowed_from_the_front(int min, string expected) =>
        Assert.Equal(expected, string.Join(",", ChoiceTimeout.Pick(Array.Empty<string>(), Hand, min)));

    [Theory]
    [InlineData(1, "c")]
    [InlineData(2, "c,a")]
    [InlineData(0, "c")]
    public void Keeps_what_was_already_selected(int min, string expected) =>
        Assert.Equal(expected, string.Join(",", ChoiceTimeout.Pick(new[] { "c" }, Hand, min)));

    [Theory]
    [InlineData(6, false)]
    [InlineData(5, true)]
    [InlineData(0, true)]
    public void Is_due_shortly_before_expiry(int seconds, bool due) => Assert.Equal(due, ChoiceTimeout.Due(TimeSpan.FromSeconds(seconds)));
}
