using Sts2Pvp.GameAdapter;
using Xunit;

namespace MatchFlow.Tests.Unit;

/// <summary>A draft keeps its last answer to "does this fit", so every change to it, and to the rules, has to ask again.</summary>
public class LoadoutDraftAnswerTests
{
    private static readonly LoadoutPool Pool = new(
        new Dictionary<string, bool> { ["STRIKE"] = true, ["ANGER"] = true },
        new[] { "STRIKE", "STRIKE" },
        new HashSet<string> { "STRIKE" },
        new HashSet<string>(), new HashSet<string> { "ANCHOR" }, new HashSet<string> { "FIRE" });

    private static readonly CustomDuelRules Open = new(MaxDeck: 5, MinDeck: 1, MaxUpgrades: 5, MaxRelics: 1, MaxPotions: 1);
    private static readonly CustomDuelRules Shut = new(MaxDeck: 2, MinDeck: 2, MaxUpgrades: 0, MaxRelics: 0, MaxPotions: 0);

    /// <summary>The kept answer has to be the one a fresh check of the same build gives.</summary>
    private static void SameAsAFreshCheck(LoadoutDraft draft, int problems)
    {
        var said = draft.Problems(Shut);
        Assert.Equal(LoadoutCheck.Problems(draft.Loadout, Pool, Shut), said);
        Assert.Equal(problems, said.Count);
    }

    [Fact]
    public void EveryChangeToTheBuildIsCheckedAgain()
    {
        var draft = new LoadoutDraft(Pool);
        SameAsAFreshCheck(draft, 0);
        Assert.True(draft.Add("ANGER", Open));
        SameAsAFreshCheck(draft, 1);
        Assert.True(draft.Remove(new LoadoutCard("ANGER")));
        SameAsAFreshCheck(draft, 0);
        Assert.True(draft.Upgrade("STRIKE", Open));
        SameAsAFreshCheck(draft, 1);
        Assert.True(draft.UndoUpgrade("STRIKE"));
        SameAsAFreshCheck(draft, 0);
        Assert.True(draft.Add("ANGER", Open));
        SameAsAFreshCheck(draft, 1);
        draft.Reset();
        SameAsAFreshCheck(draft, 0);
        Assert.True(draft.ToggleRelic("ANCHOR", Open));
        SameAsAFreshCheck(draft, 1);
        Assert.True(draft.ToggleRelic("ANCHOR", Open));
        SameAsAFreshCheck(draft, 0);
        Assert.True(draft.ToggleRelic("ANCHOR", Open));
        SameAsAFreshCheck(draft, 1);
        draft.ClearRelics();
        SameAsAFreshCheck(draft, 0);
        Assert.True(draft.AddPotion("FIRE", Open));
        SameAsAFreshCheck(draft, 1);
        draft.RemovePotionAt(0);
        SameAsAFreshCheck(draft, 0);
        Assert.True(draft.AddPotion("FIRE", Open));
        SameAsAFreshCheck(draft, 1);
        draft.ClearPotions();
        SameAsAFreshCheck(draft, 0);
    }

    [Fact]
    public void NewRulesOrNamesAreCheckedAgain()
    {
        var draft = new LoadoutDraft(Pool);
        Assert.True(draft.ToggleRelic("ANCHOR", Open));
        Assert.Empty(draft.Problems(Open));
        Assert.Single(draft.Problems(Shut));
        Assert.Empty(draft.Problems(Open));
        var strikes = Open with { MaxDeck = 1 };
        Assert.StartsWith("Remove 1 card.", Assert.Single(draft.Problems(strikes)));
        // The same rules with other names for things give the text in those names.
        var copies = new LoadoutDraft(Pool);
        Assert.True(copies.Add("ANGER", Open));
        var one = Open with { MaxCopies = 0 };
        Assert.Contains("ANGER", Assert.Single(copies.Problems(one)));
        Assert.Contains("Anger!", Assert.Single(copies.Problems(one, _ => "Anger!")));
    }
}
