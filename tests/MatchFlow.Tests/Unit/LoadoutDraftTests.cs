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

    // Random presses under random limits: the buttons never take a deck past a limit it was within.
    [Fact]
    public void NoRunOfPressesBreaksALimit()
    {
        var random = new Random(1);
        for (int game = 0; game < 2000; game++)
        {
            var rules = new CustomDuelRules(MaxDeck: random.Next(10, 31), MaxCopies: random.Next(1, 5), MaxUpgrades: random.Next(0, 6));
            var draft = new LoadoutDraft(Pool);
            for (int press = 0; press < 60; press++) Press(draft, rules, random);
            Assert.DoesNotContain(draft.Problems(rules), p => !p.StartsWith("Add "));
        }
    }

    // The host lowers the limits under a built deck: taking cards and upgrades away, then adding, always gets back to a fit.
    [Fact]
    public void ADeckCanAlwaysBeBroughtWithinNewLimits()
    {
        var random = new Random(2);
        var pool = Pool with { Cards = Enumerable.Range(0, 60).ToDictionary(i => "C" + i, _ => true).Concat(Pool.Cards).ToDictionary(x => x.Key, x => x.Value) };
        for (int game = 0; game < 500; game++)
        {
            var draft = new LoadoutDraft(pool);
            for (int press = 0; press < 80; press++) Press(draft, new CustomDuelRules(MaxDeck: 50, MaxCopies: 10, MaxUpgrades: 30), random);
            int max = random.Next(1, 51);
            var rules = new CustomDuelRules(MaxDeck: max, MinDeck: random.Next(1, max + 1), MaxCopies: random.Next(1, 11), MaxUpgrades: random.Next(0, 6));

            foreach (var card in draft.Cards.ToList())
                if (card.Upgraded && draft.Upgrades > rules.MaxUpgrades) Assert.True(draft.UndoUpgrade(card.Id));
            foreach (var id in draft.Cards.Select(c => c.Id).Distinct().ToList())
                while (draft.Copies(id) > pool.CopyLimit(id, rules)) Assert.True(draft.Remove(draft.Cards.First(c => c.Id == id)));
            while (draft.Cards.Count > rules.MaxDeck) Assert.True(draft.Remove(draft.Cards[^1]));
            while (draft.Cards.Count < rules.MinDeck) Assert.Contains(pool.Cards.Keys, id => draft.Add(id, rules));

            Assert.Empty(draft.Problems(rules));
        }
    }

    private static void Press(LoadoutDraft draft, CustomDuelRules rules, Random random)
    {
        var ids = draft.Pool.Cards.Keys.ToList();
        var id = ids[random.Next(ids.Count)];
        switch (random.Next(5))
        {
            case 0: case 1: draft.Add(id, rules); break;
            case 2: draft.Upgrade(id, rules); break;
            case 3: draft.UndoUpgrade(id); break;
            default:
                if (draft.Cards.Count > 0) draft.Remove(draft.Cards[random.Next(draft.Cards.Count)]);
                break;
        }
    }

    private static readonly LoadoutPool Items = Pool with
    {
        StartingRelics = new HashSet<string> { "BURNING_BLOOD" },
        Relics = new HashSet<string> { "BURNING_BLOOD", "VAJRA", "ANCHOR", "PEAR" },
        Potions = new HashSet<string> { "FIRE", "BLOCK" },
    };

    [Fact]
    public void ARelicIsPickedOnceAndASecondPickDropsIt()
    {
        var draft = new LoadoutDraft(Items);
        Assert.True(draft.ToggleRelic("VAJRA", Rules));
        Assert.True(draft.ToggleRelic("ANCHOR", Rules));
        Assert.True(draft.ToggleRelic("VAJRA", Rules));
        Assert.Equal(new[] { "ANCHOR" }, draft.Relics);
    }

    [Fact]
    public void TheStartingRelicAndUnknownOnesAreNotPicked()
    {
        var draft = new LoadoutDraft(Items);
        Assert.False(draft.ToggleRelic("BURNING_BLOOD", Rules));
        Assert.False(draft.ToggleRelic("NOTHING", Rules));
        Assert.False(draft.AddPotion("NOTHING", Rules));
        Assert.Empty(draft.Relics);
        Assert.Empty(draft.Potions);
    }

    [Fact]
    public void RelicsAndPotionsStopAtTheLimitAndPotionsRepeat()
    {
        var rules = new CustomDuelRules(MaxRelics: 2, MaxPotions: 2);
        var draft = new LoadoutDraft(Items);
        Assert.True(draft.ToggleRelic("VAJRA", rules));
        Assert.True(draft.ToggleRelic("ANCHOR", rules));
        Assert.False(draft.ToggleRelic("PEAR", rules));
        Assert.True(draft.AddPotion("FIRE", rules));
        Assert.True(draft.AddPotion("FIRE", rules));
        Assert.False(draft.AddPotion("BLOCK", rules));
        Assert.Equal(new[] { "FIRE", "FIRE" }, draft.Potions);
    }

    [Fact]
    public void RelicsAndPotionsGoIntoTheDuelWithTheStarterDeck()
    {
        var draft = new LoadoutDraft(Items);
        draft.ToggleRelic("VAJRA", Rules);
        draft.AddPotion("FIRE", Rules);
        Assert.Equal(Starter, draft.Loadout!.Cards.Select(c => c.Id));
        Assert.Equal(new[] { "VAJRA" }, draft.Loadout.Relics);
        Assert.Equal(new[] { "FIRE" }, draft.Loadout.Potions);
        draft.ClearRelics();
        draft.ClearPotions();
        Assert.Null(draft.Loadout);
    }

    [Fact]
    public void ALoweredLimitTakesNothingAwayAndEachPartSaysWhatToRemove()
    {
        var draft = new LoadoutDraft(Items);
        draft.ToggleRelic("VAJRA", Rules);
        draft.ToggleRelic("ANCHOR", Rules);
        draft.AddPotion("FIRE", Rules);
        var lowered = new CustomDuelRules(MaxRelics: 1, MaxPotions: 0);
        Assert.Equal(new[] { "Remove 1 relic. The host's limit is 1." }, draft.RelicProblems(lowered));
        Assert.Equal(new[] { "Remove 1 potion. The host's limit is 0." }, draft.PotionProblems(lowered));
        Assert.Empty(draft.CardProblems(lowered));
        Assert.Equal(draft.RelicProblems(lowered).Concat(draft.PotionProblems(lowered)), draft.Problems(lowered));
        Assert.Equal(2, draft.Relics.Count);
        Assert.Single(draft.Potions);
    }

    [Fact]
    public void ResettingTheDeckKeepsRelicsAndPotions()
    {
        var draft = new LoadoutDraft(Items);
        draft.Add("ANGER", Rules);
        draft.ToggleRelic("VAJRA", Rules);
        draft.AddPotion("FIRE", Rules);
        draft.Reset();
        Assert.True(draft.IsStarter);
        Assert.Single(draft.Relics);
        Assert.Single(draft.Potions);
    }

    [Fact]
    public void AnotherCharactersStartingRelicIsAnOrdinaryPickAndCounts()
    {
        var rules = new CustomDuelRules(MaxRelics: 1);
        var silent = Items with
        {
            StartingRelics = new HashSet<string> { "RING_OF_THE_SNAKE" },
            Relics = new HashSet<string> { "BURNING_BLOOD", "RING_OF_THE_SNAKE", "VAJRA" },
        };
        var draft = new LoadoutDraft(silent);
        Assert.True(draft.ToggleRelic("BURNING_BLOOD", rules));
        Assert.False(draft.ToggleRelic("VAJRA", rules));
        Assert.Empty(draft.Problems(rules));
        // The same build taken as the Ironclad, who starts with that relic, is refused.
        var ironclad = Items with { Relics = silent.Relics };
        Assert.Equal(new[] { "You already start with BURNING_BLOOD." }, LoadoutCheck.RelicProblems(draft.Relics, ironclad, rules));
    }

    [Fact]
    public void UnderALoweredLimitNothingCanBeAddedAndEveryPickCanStillBeDropped()
    {
        var draft = new LoadoutDraft(Items);
        draft.ToggleRelic("VAJRA", Rules);
        draft.ToggleRelic("ANCHOR", Rules);
        draft.AddPotion("FIRE", Rules);
        draft.AddPotion("BLOCK", Rules);
        var none = new CustomDuelRules(MaxRelics: 0, MaxPotions: 0);
        Assert.False(draft.ToggleRelic("PEAR", none));
        Assert.False(draft.AddPotion("FIRE", none));
        Assert.True(draft.ToggleRelic("VAJRA", none));
        draft.RemovePotionAt(0);
        Assert.Equal(new[] { "ANCHOR" }, draft.Relics);
        Assert.Equal(new[] { "BLOCK" }, draft.Potions);
        Assert.True(draft.ToggleRelic("ANCHOR", none));
        draft.RemovePotionAt(0);
        Assert.Empty(draft.Problems(none));
    }

    [Fact]
    public void ARelicOrPotionOverTheLimitKeepsAnUntouchedDeckFromFitting()
    {
        var draft = new LoadoutDraft(Items);
        draft.ToggleRelic("VAJRA", Rules);
        Assert.NotEmpty(draft.Problems(new CustomDuelRules(MaxRelics: 0)));
        draft.ClearRelics();
        draft.AddPotion("FIRE", Rules);
        Assert.NotEmpty(draft.Problems(new CustomDuelRules(MaxPotions: 0)));
    }
}
