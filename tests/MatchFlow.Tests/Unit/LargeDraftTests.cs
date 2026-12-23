using Sts2Pvp.GameAdapter;

namespace MatchFlow.Tests.Unit;

/// <summary>The builder's own limits at the widest settings.</summary>
public class LargeDraftTests
{
    [Fact]
    public void Three_hundred_upgraded_copies_go_in_when_nothing_else_limits_them()
    {
        var rules = LargeLoadoutTests.Widest;
        var draft = new LoadoutDraft(LargeLoadoutTests.Pool);
        var id = LargeLoadoutTests.Pool.Cards.Keys.First();
        for (int i = 0; i < 300; i++)
        {
            Assert.True(draft.Add(id, rules));
            Assert.True(draft.Upgrade(id, rules));
        }
        Assert.False(draft.Add(id, rules));
        Assert.Equal((300, 300), (draft.Cards.Count, draft.Upgrades));
        Assert.Empty(draft.Problems(rules));
    }
}
