using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter.Coverage;
using Xunit;

namespace CardCoverage.Tests.Real;

/// <summary>Newly built relics, checked against the sentences in docs/data/v0.111.1-rules.json.</summary>
public class BuiltRelicTests : RealPlays
{
    [Theory]
    [InlineData(0, 6)]      // no block: Orichalcum gives 6
    [InlineData(1, 5)]      // any block: nothing
    public void Orichalcum_only_with_no_block(int defends, int block)
    {
        var d = New(); d.ResolveTurn(Enumerable.Repeat(Defend, defends).Concat(Relics(1, "ORICHALCUM")).ToArray(), None);
        Assert.Equal(block, d.State[0].Block);
    }

    [Theory]
    [InlineData(1, 80)]
    [InlineData(2, 74)]
    public void Parrying_Shield_needs_ten_block(int defends, int foeHp)
    {
        var d = New(); d.ResolveTurn(Enumerable.Repeat(Defend, defends).Concat(Relics(1, "PARRYING_SHIELD")).ToArray(), None);
        Assert.Equal(foeHp, d.State[1].Hp);
    }

    [Fact] public void Stone_Calendar_deals_52_at_the_end_of_turn_7_only()
    {
        Assert.Empty(Relics(6, "STONE_CALENDAR"));
        var d = New(7); d.ResolveTurn(Relics(7, "STONE_CALENDAR"), new[] { Defend });
        Assert.Equal(80 - 47, d.State[1].Hp);
    }

    [Fact] public void Mr_Struggles_deals_the_turn_number()
    {
        var d = New(4); d.ResolveTurn(Relics(4, "MR_STRUGGLES"), None);
        Assert.Equal(76, d.State[1].Hp);
    }

    [Theory]
    [InlineData(41, 74)]    // above half: Strike deals 6
    [InlineData(40, 71)]    // at half: 9
    public void Red_Skull_at_half_HP_or_less(int hp, int foeHp)
    {
        var d = New(); d.State[0].Hp = hp; d.ResolveTurn(Relics(1, "RED_SKULL").Append(Strike).ToArray(), None);
        Assert.Equal(foeHp, d.State[1].Hp);
    }

    [Fact] public void Hand_Drill_makes_broken_block_Vulnerable()
    {
        var d = New(); d.ResolveTurn(Relics(1, "HAND_DRILL").Append(Strike).ToArray(), new[] { Defend });
        Assert.Equal(2, d.State[1].Vulnerable);
    }

    [Fact] public void Hand_Drill_also_counts_block_broken_by_relic_damage()
    {
        var d = New(); d.ResolveTurn(Relics(1, "HAND_DRILL", "FESTIVE_POPPER"), new[] { Defend });
        Assert.Equal(2, d.State[1].Vulnerable);
    }

    [Fact] public void Self_Forming_Clay_after_an_unblocked_attack()
    {
        var d = New(); d.ResolveTurn(Relics(1, "SELF_FORMING_CLAY"), new[] { Strike });
        d.BeginTurn(); Assert.Equal(3, d.State[0].Block);
    }

    [Fact] public void Self_Forming_Clay_after_losing_HP_to_your_own_card()
    {
        var d = New(); d.ResolveTurn(Relics(1, "SELF_FORMING_CLAY").Append(C("OFFERING")).ToArray(), None);
        d.BeginTurn(); Assert.Equal(3, d.State[0].Block);
    }

    [Fact] public void Sparkling_Rouge_on_turn_3()
    {
        var d = New(3); d.ResolveTurn(Relics(3, "SPARKLING_ROUGE").Concat(new[] { Strike, Defend }).ToArray(), None);
        Assert.Equal(73, d.State[1].Hp); Assert.Equal(6, d.State[0].Block);
    }

    [Fact] public void Brimstone_gives_2_and_1_Strength_each_turn()
    {
        var d = New(); d.ResolveTurn(Relics(1, "BRIMSTONE").Append(Strike).ToArray(), None);
        Assert.Equal(72, d.State[1].Hp); Assert.Equal(1, d.State[1].Strength);
    }

    // Red Mask, Brimstone and Philosopher's Stone act before anyone plays, so the base game effect on the opponent's first attack holds.
    [Fact] public void Red_Mask_weakens_the_opponents_first_turn_attacks()
    {
        var d = New(); d.ResolveTurn(Relics(1, "RED_MASK"), new[] { Strike });
        Assert.Equal(76, d.State[0].Hp);
    }

    [Fact] public void Philosophers_Stone_boosts_the_opponent_on_the_first_turn_too()
    {
        var d = New(); d.ResolveTurn(Relics(1, "PHILOSOPHERS_STONE").Append(Strike).ToArray(), new[] { Strike });
        Assert.Equal(73, d.State[1].Hp); Assert.Equal(73, d.State[0].Hp);
    }

    [Theory]
    [InlineData("BOUND_PHYLACTERY", 1, 2)]
    [InlineData("PHYLACTERY_UNBOUND", 7, 9)]
    public void Osty_starts_fresh_and_phylacteries_keep_summoning(string relic, int first, int second)
    {
        int? osty = RelicTriggers.StartingOsty(new[] { relic });
        Fighter P() => new(80, osty, RelicTriggers.OstyEachTurn(new[] { relic }));
        var d = new Duel(P(), P()); d.BeginTurn();
        Assert.Equal(first, d.State[0].OstyHp); Assert.Equal(first, d.State[1].OstyHp);
        d.ResolveTurn(Relics(1, relic), Relics(1, relic));
        Assert.Equal(first, d.State[0].OstyHp);
        d.BeginTurn(); d.ResolveTurn(Relics(2, relic), Relics(2, relic));
        Assert.Equal(second, d.State[0].OstyHp); Assert.Equal(second, d.State[1].OstyHp);
    }

    [Fact] public void No_phylactery_no_Osty() => Assert.Null(RelicTriggers.StartingOsty(new[] { "ANCHOR" }));

    [Fact] public void Diamond_Diadem_block_is_kept_for_a_turn()
    {
        var d = New(); d.ResolveTurn(Relics(1, "DIAMOND_DIADEM"), None);
        d.BeginTurn(); Assert.Equal(20, d.State[0].Block);
    }

    [Fact] public void Twisted_Funnel_poisons_for_4()
    {
        var d = New(); d.ResolveTurn(Relics(1, "TWISTED_FUNNEL"), None);
        d.BeginTurn(); Assert.Equal(76, d.State[1].Hp);
    }

    [Fact] public void Sai_gives_7_block_every_turn()
    {
        var d = New(3); d.ResolveTurn(Relics(3, "SAI"), new[] { C("TWIN_STRIKE") });
        Assert.Equal(77, d.State[0].Hp);
    }
}

/// <summary>Newly built powers, checked against the sentences in docs/data/v0.111.1-rules.json.</summary>
public class BuiltPowerTests : RealPlays
{
    static void Two(Duel d, Play[] a, Play[] b) { d.ResolveTurn(a, b); d.BeginTurn(); }

    [Fact] public void Countdown_adds_Doom_each_turn() { var d = New(); Two(d, new[] { C("COUNTDOWN") }, None); Assert.Equal(6, d.State[1].Get(Powers.Doom)); }

    [Fact] public void Prep_Time_gives_Vigor_each_turn()
    {
        var d = New(); Two(d, new[] { C("PREP_TIME") }, None);
        d.ResolveTurn(new[] { Strike }, None); Assert.Equal(70, d.State[1].Hp);
    }

    [Fact] public void Crimson_Mantle_gives_block_at_turn_start() { var d = New(); Two(d, new[] { C("CRIMSON_MANTLE") }, None); Assert.Equal(7, d.State[0].Block); }

    [Fact] public void Inferno_hits_when_you_lose_HP_to_your_own_card()
    {
        var d = New(); d.ResolveTurn(new[] { C("INFERNO"), C("OFFERING") }, None);
        Assert.Equal(74, d.State[1].Hp);
    }

    [Fact] public void Rolling_Boulder_grows_by_5()
    {
        var d = New(); Two(d, new[] { C("ROLLING_BOULDER") }, None);
        Assert.Equal(75, d.State[1].Hp);
        Two(d, None, None); Assert.Equal(65, d.State[1].Hp);
    }

    [Fact] public void Rupture_counts_HP_lost_to_your_own_card()
    {
        var d = New(); d.ResolveTurn(new[] { C("RUPTURE"), C("OFFERING"), Strike }, None);
        Assert.Equal(1, d.State[0].Strength);
    }

    [Fact] public void Rupture_counts_a_Poison_tick_on_your_own_turn()
    {
        var d = New(); Two(d, new[] { C("RUPTURE") }, new[] { C("DEADLY_POISON") });
        Assert.Equal(1, d.State[0].Strength);
    }

    [Fact] public void Juggernaut_hits_once_per_block_gain()
    {
        var d = New(); d.ResolveTurn(new[] { C("JUGGERNAUT"), Defend, Defend }, None);
        Assert.Equal(68, d.State[1].Hp);
    }

    [Fact] public void The_Bomb_goes_off_at_the_end_of_the_third_turn()
    {
        var d = New(); Two(d, new[] { C("THE_BOMB") }, None); Two(d, None, None);
        Assert.Equal(80, d.State[1].Hp);
        d.ResolveTurn(None, None); Assert.Equal(40, d.State[1].Hp);
    }

    [Fact] public void Demise_takes_HP_at_the_end_of_every_turn()
    {
        var d = New(); d.ResolveTurn(new[] { Potion("POWDERED_DEMISE") }, new[] { Defend });
        Assert.Equal(71, d.State[1].Hp);
        d.BeginTurn(); d.ResolveTurn(None, None); Assert.Equal(62, d.State[1].Hp);
    }

    [Fact] public void Shadow_Step_doubles_one_attack_next_turn()
    {
        var d = New(); Two(d, new[] { C("SHADOW_STEP") }, None);
        d.ResolveTurn(new[] { Strike, Strike }, None); Assert.Equal(62, d.State[1].Hp);
    }

    [Fact] public void Lethality_boosts_only_the_first_attack()
    {
        var d = New(); d.ResolveTurn(new[] { C("LETHALITY"), Strike, Strike }, None);
        Assert.Equal(80 - 9 - 6, d.State[1].Hp);
    }

    [Fact] public void Gigantification_triples_one_attack()
    {
        var d = New(); d.ResolveTurn(new[] { Potion("GIGANTIFICATION_POTION"), Strike, Strike }, None);
        Assert.Equal(80 - 18 - 6, d.State[1].Hp); Assert.Equal(80, d.State[0].Hp);
    }

    [Fact] public void Cruelty_strengthens_Vulnerable()
    {
        var d = New(); d.ResolveTurn(new[] { C("CRUELTY"), C("BASH"), Strike }, None);
        Assert.Equal(80 - 8 - 10, d.State[1].Hp);
    }

    [Fact] public void Tracking_boosts_attacks_on_a_Weak_target()
    {
        var d = New(); d.State[1].Set(Powers.Weak, 1); d.ResolveTurn(new[] { C("TRACKING"), Strike }, None);
        Assert.Equal(71, d.State[1].Hp);
    }

    [Fact] public void Shrink_weakens_attacks_by_30_percent()
    {
        var d = New(); Two(d, new[] { Potion("BEETLE_JUICE") }, None);
        d.ResolveTurn(None, new[] { Strike }); Assert.Equal(76, d.State[0].Hp);
    }

    [Fact] public void Debilitate_doubles_the_bonus_from_Vulnerable()
    {
        var d = New(); d.ResolveTurn(new[] { C("DEBILITATE"), C("BASH"), Strike }, None);
        Assert.Equal(80 - 10 - 8 - 12, d.State[1].Hp);
    }

    [Fact] public void Panic_Button_blocks_card_block_for_the_next_two_turns()
    {
        var d = New(); Two(d, new[] { C("PANIC_BUTTON") }, None);
        d.ResolveTurn(new[] { Defend }, None); Assert.Equal(0, d.State[0].Block);
    }

    [Fact] public void Shadowmeld_doubles_block_from_cards_played_after_it()
    {
        var d = New(); d.ResolveTurn(new[] { C("SHADOWMELD"), Defend }, None);
        Assert.Equal(10, d.State[0].Block);
    }

    [Fact] public void Reflect_returns_blocked_damage()
    {
        var d = New(); d.ResolveTurn(new[] { C("REFLECT") }, new[] { Strike });
        Assert.Equal(74, d.State[1].Hp);
    }

    [Fact] public void The_Gambit_kills_on_the_first_unblocked_attack()
    {
        var d = New(); var r = d.ResolveTurn(new[] { C("THE_GAMBIT") }, Enumerable.Repeat(Strike, 9).ToArray());
        Assert.Equal(DuelOutcome.Player1Wins, r.Outcome);
    }

    [Fact] public void Reaper_Form_turns_damage_into_Doom()
    {
        var d = New(); d.ResolveTurn(new[] { C("REAPER_FORM"), Strike }, None);
        Assert.Equal(6, d.State[1].Get(Powers.Doom));
    }

    [Fact] public void Strangle_bites_on_each_later_card()
    {
        var d = New(); d.ResolveTurn(new[] { Strike, C("STRANGLE"), Strike }, None);
        Assert.Equal(80 - 6 - 8 - 2 - 6, d.State[1].Hp);
    }

    [Fact] public void Strangle_does_not_bite_on_a_potion()
    {
        // Flex's Strength lands in the self-power step, so Strangle deals 8 + 5; no 2 extra for the potion.
        var d = New(); d.ResolveTurn(new[] { C("STRANGLE"), Potion("FLEX_POTION") }, None);
        Assert.Equal(67, d.State[1].Hp);
    }

    [Fact] public void Sleight_of_Flesh_on_a_card_debuff()
    {
        var d = New(); d.ResolveTurn(new[] { C("SLEIGHT_OF_FLESH"), C("BASH") }, None);
        Assert.Equal(80 - 8 - 9, d.State[1].Hp);
    }

    [Fact] public void Sleight_of_Flesh_counts_Strangle_as_a_debuff()
    {
        var d = New(); d.ResolveTurn(new[] { C("SLEIGHT_OF_FLESH"), C("STRANGLE") }, None);
        Assert.Equal(80 - 8 - 9, d.State[1].Hp);
    }

    [Fact] public void Shroud_blocks_when_a_card_applies_Doom()
    {
        var d = New(); d.ResolveTurn(new[] { C("SHROUD"), C("NEGATIVE_PULSE") }, None);
        Assert.Equal(8, d.State[0].Block);
    }

    [Fact] public void Shroud_also_counts_Doom_from_Countdown()
    {
        var d = New(); Two(d, new[] { C("SHROUD"), C("COUNTDOWN") }, None);
        Assert.Equal(3, d.State[0].Block);
    }

    // The same cards on both sides must end the same way: player order is not a rule.
    [Theory]
    [InlineData("COLOSSUS", "BASH")]
    [InlineData("SHROUD", "NEGATIVE_PULSE STRIKE_IRONCLAD")]
    public void Mirrored_turns_end_mirrored(string setup, string cards)
    {
        var plays = (setup + " " + cards).Split(' ').Select(id => C(id)).ToArray();
        var d = New(); d.ResolveTurn(plays, plays);
        Assert.Equal((d.State[0].Hp, d.State[0].Block), (d.State[1].Hp, d.State[1].Block));
    }

    [Fact] public void Monarchs_Gaze_saps_the_target_next_turn()
    {
        var d = New(); d.ResolveTurn(new[] { C("MONARCHS_GAZE"), Strike }, None);
        d.BeginTurn(); d.ResolveTurn(None, new[] { Strike }); Assert.Equal(75, d.State[0].Hp);
    }

    [Fact] public void Oblivion_adds_Doom_per_later_card()
    {
        var d = New(); d.ResolveTurn(new[] { C("OBLIVION"), Defend, Defend }, None);
        Assert.Equal(6, d.State[1].Get(Powers.Doom));
    }

    [Fact] public void Neurosurge_dooms_its_owner_each_turn() { var d = New(); Two(d, new[] { C("NEUROSURGE") }, None); Assert.Equal(3, d.State[0].Get(Powers.Doom)); }
}
