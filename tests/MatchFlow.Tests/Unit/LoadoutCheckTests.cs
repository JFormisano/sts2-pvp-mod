using Sts2Pvp.GameAdapter;

namespace MatchFlow.Tests.Unit;

/// <summary>What a custom duel loadout may hold under the host's limits.</summary>
public class LoadoutCheckTests
{
    private static readonly CustomDuelRules Rules = new();
    internal static readonly LoadoutPool Pool = new(
        Cards: new Dictionary<string, bool>
        {
            ["STRIKE"] = true, ["DEFEND"] = true, ["BASH"] = true, ["A"] = true, ["B"] = true, ["C"] = true, ["D"] = true, ["E"] = true, ["FIXED"] = false,
        },
        StarterDeck: new[] { "STRIKE", "STRIKE", "STRIKE", "STRIKE", "STRIKE", "DEFEND", "DEFEND", "DEFEND", "DEFEND", "BASH" },
        Basics: new HashSet<string> { "STRIKE", "DEFEND" },
        StartingRelics: new HashSet<string> { "BLOOD" },
        Relics: new HashSet<string> { "BLOOD", "R1", "R2", "R3", "R4", "R5", "R6" },
        Potions: new HashSet<string> { "P1", "P2" });

    private static CustomLoadout Build(string cards = "", string relics = "", string potions = "") => TestLoadout.Parse(
        $"cards=STRIKE*5,DEFEND*4,BASH{(cards == "" ? "" : "," + cards)};relics={relics};potions={potions}");

    private static IReadOnlyList<string> Check(CustomLoadout? build, CustomDuelRules? rules = null) => LoadoutCheck.Problems(build, Pool, rules ?? Rules);

    [Fact]
    public void The_starter_deck_fits() => Assert.Empty(Check(Build()));

    [Fact]
    public void No_build_means_the_starter_deck() => Assert.Empty(Check(null));

    [Fact]
    public void The_starter_deck_is_checked_against_the_limits_too() =>
        Assert.Equal(new[] { "Add 2 cards. The host's minimum is 12." }, Check(null, Rules with { MinDeck = 12 }));

    [Fact]
    public void Too_few_cards() =>
        Assert.Equal(new[] { "Add 1 card. The host's minimum is 10." }, Check(TestLoadout.Parse("cards=STRIKE*5,DEFEND*4")));

    [Fact]
    public void Too_many_cards() =>
        Assert.Equal(new[] { "Remove 3 cards. The host's limit is 15." }, Check(Build("A*3,B*3,C*2"), Rules with { MaxDeck = 15 }));

    [Fact]
    public void Both_ends_of_the_deck_size_fit() => Assert.Empty(Check(Build("A*3,B*3,C*3,D")));

    [Fact]
    public void Copies_count_upgraded_and_plain_together()
    {
        Assert.Empty(Check(Build("A*2,A+")));
        Assert.Equal(new[] { "Remove 1 copy of A. The host's limit is 3." }, Check(Build("A*3,A+")));
    }

    [Fact]
    public void Strikes_and_defends_are_capped_at_what_the_character_starts_with()
    {
        Assert.Equal(new[] { "Remove 1 copy of STRIKE. You start with 5." }, Check(Build("STRIKE")));
        Assert.Empty(Check(Build(), Rules with { MaxCopies = 1 })); // the starter's own don't count toward the copy limit
    }

    [Fact]
    public void Other_starter_cards_use_the_copy_limit()
    {
        Assert.Empty(Check(Build("BASH*2")));
        Assert.Single(Check(Build("BASH*3")));
    }

    [Fact]
    public void Too_many_upgrades()
    {
        Assert.Empty(Check(Build("A+*3,B+*2")));
        Assert.Equal(new[] { "Undo 1 upgrade. The host's limit is 5." }, Check(Build("A+*3,B+*3")));
    }

    [Fact]
    public void Unlimited_copies_and_upgrades_still_cap_strikes()
    {
        var rules = Rules with { MaxDeck = 300, MaxCopies = CustomDuelRules.Unlimited, MaxUpgrades = CustomDuelRules.Unlimited };
        Assert.Empty(Check(Build("A+*40,B*40"), rules));
        Assert.Equal(new[] { "Remove 1 copy of STRIKE. You start with 5." }, Check(Build("STRIKE"), rules));
    }

    [Fact]
    public void Relics_don_t_count_the_starting_one()
    {
        Assert.Empty(Check(Build(relics: "R1,R2,R3,R4,R5")));
        Assert.Equal(new[] { "Remove 1 relic. The host's limit is 5." }, Check(Build(relics: "R1,R2,R3,R4,R5,R6")));
    }

    [Theory]
    [InlineData("R1,R1", "R1 is in your relics twice.")]
    [InlineData("BLOOD", "You already start with BLOOD.")]
    [InlineData("NOPE", "NOPE isn't a relic.")]
    public void Bad_relics(string relics, string problem) => Assert.Equal(new[] { problem }, Check(Build(relics: relics)));

    [Theory]
    [InlineData("ARCHAIC_TOOTH")]
    [InlineData("DUSTY_TOME")]
    [InlineData("SEA_GLASS")]
    [InlineData("TOUCH_OF_OROBAS")]
    public void Relics_that_need_setting_up_first_are_refused(string relic)
    {
        var pool = Pool with { Relics = new HashSet<string> { relic } };
        Assert.Equal(new[] { $"{relic} can't be used yet." }, LoadoutCheck.Problems(Build(relics: relic), pool, Rules));
    }

    [Fact]
    public void Potions_may_repeat_up_to_the_limit()
    {
        Assert.Empty(Check(Build(potions: "P1*2")));
        Assert.Equal(new[] { "Remove 1 potion. The host's limit is 2." }, Check(Build(potions: "P1*2,P2")));
        Assert.Equal(new[] { "NOPE isn't a potion." }, Check(Build(potions: "NOPE")));
    }

    [Fact]
    public void A_card_outside_the_characters_cards_is_refused() =>
        Assert.Equal(new[] { "NOPE isn't a card your character can use." }, Check(Build("NOPE")));

    [Fact]
    public void A_card_that_cannot_be_upgraded_is_refused_upgraded() =>
        Assert.Equal(new[] { "FIXED can't be upgraded." }, Check(Build("FIXED+")));

    [Fact]
    public void A_loadout_with_missing_parts_is_refused() =>
        Assert.NotEmpty(Check(new CustomLoadout(null!, Array.Empty<string>(), Array.Empty<string>())));

    [Fact]
    public void A_loadout_with_null_entries_is_refused() =>
        Assert.NotEmpty(Check(new CustomLoadout(new LoadoutCard[] { null! }, new string[] { null! }, Array.Empty<string>())));

    [Fact]
    public void The_test_setting_reads_counts_and_upgrades()
    {
        var b = TestLoadout.Parse("cards=A+*2,B; relics=R1 ;potions=P1*2");
        Assert.Equal(new[] { new LoadoutCard("A", true), new LoadoutCard("A", true), new LoadoutCard("B") }, b.Cards);
        Assert.Equal(new[] { "R1" }, b.Relics);
        Assert.Equal(new[] { "P1", "P1" }, b.Potions);
    }

    [Theory]
    [InlineData("A,B")]
    [InlineData("card=A")]
    [InlineData("cards=A*x")]
    [InlineData("cards=A*100000")]
    public void A_mistyped_test_setting_says_so(string text) => Assert.Throws<FormatException>(() => TestLoadout.Parse(text));
}
