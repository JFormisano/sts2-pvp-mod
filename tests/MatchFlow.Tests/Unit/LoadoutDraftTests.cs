using Sts2Pvp.GameAdapter;
using Xunit;

namespace MatchFlow.Tests.Unit;

public class LoadoutDraftTests
{
    private static readonly string[] Starter =
        { "STRIKE", "STRIKE", "STRIKE", "STRIKE", "STRIKE", "DEFEND", "DEFEND", "DEFEND", "DEFEND", "BASH" };

    private static readonly LoadoutPool Pool = new(
        new Dictionary<string, bool> { ["STRIKE"] = true, ["DEFEND"] = true, ["BASH"] = true, ["ANGER"] = true, ["WOUND"] = false },
        Starter,
        new HashSet<string> { "STRIKE", "DEFEND" },
        new HashSet<string>(), new HashSet<string>(), new HashSet<string>());

    private static readonly CustomDuelRules Rules = new();

    [Fact]
    public void StartsAsTheStarterDeckWhichGoesIntoTheDuelAsNoBuild()
    {
        var draft = new LoadoutDraft(Pool);
        Assert.Equal(Starter, draft.Cards.Select(c => c.Id));
        Assert.True(draft.IsStarter);
        Assert.Null(draft.Loadout);
        Assert.Empty(draft.Problems(Rules));
    }

    [Fact]
    public void AStarterStrikeCanBePutBackButNotAddedBeyondTheStart()
    {
        var draft = new LoadoutDraft(Pool);
        Assert.False(draft.Add("STRIKE", Rules)); // five is more than the copy limit, and already all you start with
        Assert.True(draft.Remove(new LoadoutCard("STRIKE")));
        Assert.True(draft.Add("STRIKE", Rules));
        Assert.False(draft.Add("STRIKE", Rules));
    }

    [Fact]
    public void OtherCardsStopAtTheCopyLimit()
    {
        var draft = new LoadoutDraft(Pool);
        for (int i = 0; i < 3; i++) Assert.True(draft.Add("ANGER", Rules));
        Assert.False(draft.Add("ANGER", Rules));
        Assert.True(draft.Add("BASH", Rules));
        Assert.True(draft.Add("BASH", Rules));
        Assert.False(draft.Add("BASH", Rules)); // the starter's one counts
    }

    [Fact]
    public void NothingIsAddedToAFullDeckOrFromOutsideThePool()
    {
        var draft = new LoadoutDraft(Pool);
        Assert.False(draft.Add("ANGER", new CustomDuelRules(MaxDeck: 10)));
        Assert.False(draft.Add("NEOW", Rules));
        Assert.Equal(10, draft.Cards.Count);
    }

    [Fact]
    public void UpgradesStopAtTheLimitAndCanBeUndone()
    {
        var draft = new LoadoutDraft(Pool);
        var one = new CustomDuelRules(MaxUpgrades: 1);
        Assert.True(draft.Upgrade("STRIKE", one));
        Assert.False(draft.Upgrade("BASH", one));
        Assert.Equal(1, draft.Copies(new LoadoutCard("STRIKE", true)));
        Assert.Equal(5, draft.Copies("STRIKE"));
        Assert.False(draft.IsStarter);
        Assert.True(draft.UndoUpgrade("STRIKE"));
        Assert.True(draft.IsStarter);
    }

    [Fact]
    public void ACardThatCannotBeUpgradedIsNot()
    {
        var draft = new LoadoutDraft(Pool);
        draft.Add("WOUND", Rules);
        Assert.False(draft.Upgrade("WOUND", Rules));
    }

    [Fact]
    public void ALoweredLimitTakesNothingAwayAndSaysWhatToChange()
    {
        var draft = new LoadoutDraft(Pool);
        for (int i = 0; i < 3; i++) draft.Add("ANGER", Rules);
        draft.Upgrade("ANGER", Rules);
        var lower = new CustomDuelRules(MaxDeck: 11, MaxCopies: 2, MaxUpgrades: 0);

        var problems = draft.Problems(lower, id => id == "ANGER" ? "Anger" : id);

        Assert.Equal(13, draft.Cards.Count);
        Assert.Equal(new[]
        {
            "Remove 2 cards. The host's limit is 11.",
            "Remove 1 copy of Anger. The host's limit is 2.",
            "Undo 1 upgrade. The host's limit is 0.",
        }, problems);
    }

    [Fact]
    public void AStarterDeckUnderTheMinimumDoesNotFit()
    {
        var problems = new LoadoutDraft(Pool).Problems(new CustomDuelRules(MinDeck: 12));
        Assert.Equal(new[] { "Add 2 cards. The host's minimum is 12." }, problems);
    }

    [Fact]
    public void ResetGoesBackToTheStarterDeck()
    {
        var draft = new LoadoutDraft(Pool);
        draft.Remove(new LoadoutCard("BASH"));
        draft.Add("ANGER", Rules);
        draft.Reset();
        Assert.True(draft.IsStarter);
    }

    [Fact]
    public void WhatGoesIntoTheDuelIsWhatTheCheckPasses()
    {
        var draft = new LoadoutDraft(Pool);
        draft.Add("ANGER", Rules);
        draft.Upgrade("BASH", Rules);
        Assert.Empty(LoadoutCheck.Problems(draft.Loadout, Pool, Rules));
        Assert.Equal(11, draft.Loadout!.Cards.Count);
    }
}
