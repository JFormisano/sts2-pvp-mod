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

    [Fact]
    public void Fifty_relics_go_in_and_the_next_does_not()
    {
        var rules = LargeLoadoutTests.Widest;
        var draft = new LoadoutDraft(LargeLoadoutTests.Pool);
        var relics = LargeLoadoutTests.Pool.Relics.ToList();
        foreach (var id in relics.Take(50)) Assert.True(draft.ToggleRelic(id, rules));
        Assert.False(draft.ToggleRelic(relics[50], rules));
        Assert.Equal(50, draft.Relics.Count);
        Assert.Empty(draft.RelicProblems(rules));
    }
}
