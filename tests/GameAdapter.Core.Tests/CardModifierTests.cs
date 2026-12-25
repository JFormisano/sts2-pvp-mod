using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.GameAdapter.Coverage;
using Xunit;

namespace Sts2Pvp.GameAdapter.Core.Tests;

public class CardModifierTests
{
    private static Duel New(int? osty = null) { var d = new Duel(new Fighter(80, osty), new Fighter(80)); d.BeginTurn(); return d; }
    private static Effect Self(string p, int n) => new ApplyPower(PowerTarget.Self, p, n);
    private static Effect Foe(string p, int n) => new ApplyPower(PowerTarget.Opponent, p, n);
    private static Play Card(PlayTraits t, params Effect[] e) => new("c", e) { Traits = t };
    private static Play[] P(params Play[] p) => p;
    private static readonly Play[] None = Array.Empty<Play>();
    private static List<Play> Relics(params string[] ids) => RelicTriggers.For(ids, 1).ToList();

    [Theory]
    [InlineData("STRIKE_DUMMY", PlayTraits.Strike, 9)]
    [InlineData("MINIATURE_CANNON", PlayTraits.Upgraded, 9)]
    [InlineData("MYSTIC_LIGHTER", PlayTraits.Enchanted, 15)]
    [InlineData("VITRUVIAN_MINION", PlayTraits.Minion, 12)]
    [InlineData("STRIKE_DUMMY", PlayTraits.None, 6)]
    public void Relics_boost_only_matching_cards(string relic, PlayTraits traits, int damage)
    {
        var d = New();
        var plays = Relics(relic); plays.Add(Card(traits, new Damage(6)));
        d.ResolveTurn(plays, None);
        Assert.Equal(80 - damage, d.State[1].Hp);
    }

    [Fact]
    public void Fasten_covers_only_later_Defends_and_Unmovable_doubles_the_first_block()
    {
        var d = New();
        var defend = Card(PlayTraits.Defend, new GainBlock(5));
        d.ResolveTurn(P(defend, Card(PlayTraits.None, Self(Powers.Fasten, 4)), defend), None);
        Assert.Equal(14, d.State[0].Block);
        d.BeginTurn();
        d.ResolveTurn(P(Card(PlayTraits.None, Self(Powers.Unmovable, 1)), defend, defend), None);
        Assert.Equal(27, d.State[0].Block);
    }

    [Fact]
    public void Every_tenth_attack_is_doubled_by_Pen_Nib()
    {
        var d = New();
        var plays = RelicTriggers.For(new[] { "PEN_NIB" }, 1, _ => 8).ToList();
        plays.Add(Card(PlayTraits.None, new Damage(6))); plays.Add(Card(PlayTraits.None, new Damage(6)));
        d.ResolveTurn(plays, None);
        Assert.Equal(80 - 18, d.State[1].Hp);
    }

    [Fact]
    public void Hang_doubles_its_own_later_hits()
    {
        var d = New();
        var hang = Card(PlayTraits.Hang, new Damage(10), Foe(Powers.Hang, 2));
        d.ResolveTurn(P(hang, hang, hang), None);
        Assert.Equal(80 - 10 - 20 - 40, d.State[1].Hp);
        Assert.Equal(8, d.State[1].Get(Powers.Hang));
    }

    [Fact]
    public void Necro_Mastery_passes_Osty_damage_to_the_attacker()
    {
        var d = New(osty: 10);
        d.ResolveTurn(P(Card(PlayTraits.None, Self(Powers.NecroMastery, 1))), P(Card(PlayTraits.None, new Damage(6))));
        Assert.Equal(4, d.State[0].OstyHp);
        Assert.Equal(74, d.State[1].Hp);
    }

    [Fact]
    public void Toric_Toughness_repeats_its_block_for_two_turns()
    {
        var d = New();
        d.ResolveTurn(P(Card(PlayTraits.None, new GainBlock(5), Self(Powers.ToricToughness, 2))), None);
        foreach (var expected in new[] { 5, 5, 0 }) { d.BeginTurn(); Assert.Equal(expected, d.State[0].Block); d.ResolveTurn(None, None); }
    }

    [Fact]
    public void Monologue_adds_Strength_after_each_later_card_this_turn_only()
    {
        var d = New();
        var strike = Card(PlayTraits.None, new Damage(6));
        d.ResolveTurn(P(Card(PlayTraits.None, Self(Powers.Monologue, 1)), strike, strike), None);
        Assert.Equal(80 - 6 - 7, d.State[1].Hp);
        d.BeginTurn(); d.ResolveTurn(P(strike), None);
        Assert.Equal(80 - 6 - 7 - 6, d.State[1].Hp);
    }

    [Fact]
    public void End_of_turn_relics_read_the_hand_and_the_attacks()
    {
        var d = New();
        var plays = RelicTriggers.For(new[] { "RIPPLE_BASIN" }, 1).Concat(RelicTriggers.ForTurnEnd(new[] { "CLOAK_CLASP", "SCREAMING_FLAGON" }, 3)).ToList();
        d.ResolveTurn(plays, None);
        Assert.Equal(7, d.State[0].Block);
        Assert.Equal(80, d.State[1].Hp);
    }

    [Fact]
    public void Traits_and_id_traits_survive_the_mapper_and_codec()
    {
        var mapped = new CommandMapper().Map(new CardInfo("STRIKE_IRONCLAD", "Strike", new[] { new GameCommand(CommandKind.Damage, 6) }, Traits: PlayTraits.Upgraded)).Play;
        Assert.Equal(PlayTraits.Upgraded | PlayTraits.Strike, PlayCodec.FromItem(PlayCodec.ToItem(mapped)).Traits);
    }

    [Fact]
    public void Lizard_Tail_revives_once_and_a_used_one_does_nothing()
    {
        var d = New();
        d.State[0].Hp = 5;
        d.ResolveTurn(Relics("LIZARD_TAIL"), P(Card(PlayTraits.None, new Damage(50))));
        Assert.Equal(40, d.State[0].Hp);
        Assert.True(d.State[0].LizardTailUsed);
        Assert.False(d.State[1].LizardTailUsed);
        Assert.Equal(DuelOutcome.Ongoing, d.Outcome);
        Assert.Empty(RelicTriggers.For(new[] { "LIZARD_TAIL" }, 1, _ => -1));
    }

    [Fact]
    public void Beating_Remnant_caps_a_turn_at_20_but_not_Doom()
    {
        var d = New();
        d.ResolveTurn(Relics("BEATING_REMNANT"), P(Card(PlayTraits.None, new Damage(15, 3))));
        Assert.Equal(60, d.State[0].Hp);
        d.BeginTurn();
        d.ResolveTurn(None, P(Card(PlayTraits.None, Foe(Powers.Doom, 60))));
        Assert.Equal(DuelOutcome.Player1Wins, d.Outcome);
    }

    [Fact]
    public void Paels_Legion_doubles_a_card_block_every_other_turn()
    {
        var d = New();
        var defend = Card(PlayTraits.Defend, new GainBlock(5));
        var first = Relics("PAELS_LEGION"); first.Add(defend); first.Add(defend);
        d.ResolveTurn(first, None);
        Assert.Equal(15, d.State[0].Block);
        foreach (var expected in new[] { 5, 10 }) { d.BeginTurn(); d.ResolveTurn(P(defend), None); Assert.Equal(expected, d.State[0].Block); }
    }

    [Theory]
    [InlineData(30, 65)]    // doomed: half damage
    [InlineData(29, 50)]    // not quite: full damage
    public void Undying_Sigil_halves_a_doomed_opponents_attacks(int doom, int hp)
    {
        var d = New();
        d.State[1].Hp = 30;
        var plays = Relics("UNDYING_SIGIL"); plays.Add(Card(PlayTraits.None, Foe(Powers.Doom, doom)));
        d.ResolveTurn(plays, P(Card(PlayTraits.None, new Damage(30))));
        Assert.Equal(hp, d.State[0].Hp);
    }

    [Fact]
    public void Belt_Buckles_recorded_Dexterity_becomes_the_one_turn_kind()
    {
        var dex = new GameCommand(CommandKind.ApplyPower, 2, Target: CommandTarget.Self, PowerId: "DexterityPower");
        var buckle = dex with { PowerId = "BeltBucklePower" };
        Assert.Equal(new[] { buckle }, CommandFilters.WithoutBeltBuckle("FIRE_POTION", new[] { dex }, true, 0));
        Assert.Equal(new[] { buckle }, CommandFilters.WithoutBeltBuckle("FIRE_POTION", Array.Empty<GameCommand>(), true, 0));
        Assert.Equal(new[] { dex }, CommandFilters.WithoutBeltBuckle("FIRE_POTION", new[] { dex }, true, 1));
        Assert.Equal(new[] { dex, buckle }, CommandFilters.WithoutBeltBuckle("DEXTERITY_POTION", new[] { dex, dex }, true, 0));
    }

    private static Play LastPotion(string id, params GameCommand[] recorded) =>
        new CommandMapper().Map(new CardInfo(id, id, CommandFilters.WithoutBeltBuckle(id, recorded, true, 0), Traits: PlayTraits.Potion)).Play;

    [Fact]
    public void Drinking_your_last_potion_gives_Belt_Buckles_Dexterity_to_later_block_that_turn()
    {
        var d = New();
        var defend = Card(PlayTraits.Defend, new GainBlock(5));
        d.ResolveTurn(P(defend, LastPotion("FIRE_POTION"), defend), None);
        Assert.Equal(5 + 7, d.State[0].Block);
        Assert.Equal(0, d.State[0].Dexterity);
        // Next turn the relic gives it again, once.
        d.BeginTurn();
        var turn = Relics("BELT_BUCKLE"); turn.Add(defend);
        d.ResolveTurn(turn, None);
        Assert.Equal(7, d.State[0].Block);
        Assert.Equal(0, d.State[0].Dexterity);
    }

    [Fact]
    public void Belt_Buckle_does_not_stack_when_a_gained_potion_is_drunk_the_same_turn()
    {
        var d = New();
        var turn = Relics("BELT_BUCKLE"); // no potions at turn start
        turn.Add(LastPotion("FIRE_POTION")); // gained one and drank it
        turn.Add(Card(PlayTraits.Defend, new GainBlock(5)));
        d.ResolveTurn(turn, None);
        Assert.Equal(7, d.State[0].Block);
    }

    [Fact]
    public void Relics_recorded_outside_a_play_are_not_also_modelled()
        => Assert.All(OutsidePlayTriggers.Relics, name => Assert.False(RelicTriggers.Covers(
            string.Concat(name.Select((c, i) => i > 0 && char.IsUpper(c) ? "_" + c : c.ToString())).ToUpperInvariant())));

    [Fact]
    public void Ambergris_gives_one_turn_alone_right_away_and_the_opponent_keeps_block()
    {
        var d = New();
        var drink = Card(PlayTraits.Potion, Self(Powers.ExtraTurnLater, 1));
        var strike = Card(PlayTraits.None, new Damage(6));
        var defend = Card(PlayTraits.Defend, new GainBlock(5));
        d.ResolveTurn(P(drink), P(defend));
        Assert.True(d.State.ExtraNext(0));
        d.BeginTurn();
        Assert.True(d.State.IsExtraTurn); Assert.False(d.State.Takes(1));
        Assert.Equal(5, d.State[1].Block);
        d.ResolveTurn(P(strike), P(strike));    // the waiting side's plays don't count
        Assert.Equal(79, d.State[1].Hp); Assert.Equal(80, d.State[0].Hp);
        d.BeginTurn();
        Assert.False(d.State.IsExtraTurn);
        Assert.Equal(2, d.State.ClockTurn);
    }

    [Fact]
    public void Ambergris_on_both_sides_in_one_turn_gives_one_shared_extra_turn()
    {
        var d = New();
        var drink = P(Card(PlayTraits.Potion, Self(Powers.ExtraTurnLater, 1)));
        d.ResolveTurn(drink, drink); d.BeginTurn();
        Assert.True(d.State.Takes(0) && d.State.Takes(1) && d.State.IsExtraTurn);
    }

    private static Play[] PaelsEyeTurnEnd(params Play[] first) => first.Concat(RelicTriggers.ForTurnEnd(new[] { "PAELS_EYE" }, 3, paelsEyeFires: true)).ToArray();

    [Fact]
    public void Paels_Eye_gives_its_owner_alone_one_extra_turn()
    {
        var d = New();
        d.ResolveTurn(PaelsEyeTurnEnd(), P(Card(PlayTraits.Defend, new GainBlock(5))));
        d.BeginTurn();
        Assert.True(d.State.IsExtraTurn); Assert.True(d.State.Takes(0)); Assert.False(d.State.Takes(1));
        Assert.Equal(5, d.State[1].Block);
        d.ResolveTurn(None, None);
        d.BeginTurn();
        Assert.False(d.State.IsExtraTurn);
    }

    [Fact]
    public void Paels_Eye_and_Ambergris_on_the_same_turn_give_one_extra_turn()
    {
        var d = New();
        d.ResolveTurn(PaelsEyeTurnEnd(Card(PlayTraits.Potion, Self(Powers.ExtraTurnLater, 1))), None);
        d.BeginTurn(); Assert.True(d.State.IsExtraTurn);
        d.ResolveTurn(None, None);
        d.BeginTurn(); Assert.False(d.State.IsExtraTurn);
    }

    [Theory]
    [InlineData(false, "CLOAK_CLASP")]
    [InlineData(true, "PAELS_EYE,SCREAMING_FLAGON")]
    public void Paels_Eye_empties_the_hand_before_the_relics_that_count_it(bool fires, string expected)
    {
        var plays = RelicTriggers.ForTurnEnd(new[] { "PAELS_EYE", "CLOAK_CLASP", "SCREAMING_FLAGON" }, 3, fires);
        Assert.Equal(expected, string.Join(",", plays.Select(p => p.Label)));
    }

    [Fact]
    public void Hot_seat_skips_the_waiting_player_in_an_extra_turn()
    {
        var s = new HotSeatSession(new Fighter(80), new Fighter(80));
        void Round(params Play[] first)
        {
            foreach (var p in first) s.AddPlay(p);
            s.EndPlanning(); s.ConfirmHandoff(); s.EndPlanning(); s.Continue(); s.ConfirmHandoff();
        }
        s.Start();
        Round(Card(PlayTraits.Potion, Self(Powers.ExtraTurnLater, 1)));
        Assert.True(s.State.IsExtraTurn); Assert.Equal(0, s.ActivePlayer);
        s.EndPlanning();
        Assert.Equal(AdapterPhase.TurnResolved, s.Phase);
    }

    private static Play Catalog(string id) => CoverageCatalog.Mapped(CoverageCatalog.Find(EntryKind.Card, id)!).Play;

    [Fact]
    public void Times_Up_reads_Doom_at_the_start_of_the_turn_plus_your_own_earlier_plays()
    {
        var s = new HotSeatSession(new Fighter(80), new Fighter(80));
        s.Start();
        s.State[1].Set(Powers.Doom, 3);
        s.AddPlay(Card(PlayTraits.None, Foe(Powers.Doom, 7)));   // the preview starts from turn start; this adds to it
        s.AddPlay(Catalog("TIMES_UP"));
        s.AddPlay(Card(PlayTraits.None, Foe(Powers.Doom, 50)));  // later: changes nothing
        var hit = Assert.Single(s.PendingPlays(0)[1].Effects.OfType<Damage>());
        Assert.Equal(7, hit.Base);
    }

    [Theory]
    [InlineData("NO_ESCAPE", 25, 20)]
    [InlineData("BULLY", 0, 8)]
    [InlineData("REND", 0, 20)]
    public void Calculated_cards_use_the_target_powers(string id, int doom, int amount)
    {
        var self = new Fighter(80); var foe = new Fighter(80);
        foe.Set(Powers.Doom, doom); foe.Set(Powers.Vulnerable, id == "NO_ESCAPE" ? 0 : 2); foe.Set(Powers.Weak, id == "REND" ? 1 : 0);
        var fixedPlay = Formulas.Fix(Catalog(id), self, foe);
        Assert.Equal(amount, fixedPlay.Effects.Select(e => e switch { Damage d => d.Base, ApplyPower p => p.Amount, _ => 0 }).First());
    }

    [Fact]
    public void Sacrifice_turns_Osty_into_block()
    {
        var self = new Fighter(80, 10);
        var d = new Duel(self, new Fighter(80)); d.BeginTurn();
        d.ResolveTurn(P(Formulas.Fix(Catalog("SACRIFICE"), self, d.State[1])), None);
        Assert.Equal(30, d.State[0].Block); Assert.False(d.State[0].OstyAlive);
    }

    [Fact]
    public void Debuffs_tick_once_across_a_turn_and_its_extra_turn_and_own_turns_count_up()
    {
        var d = New();
        d.State[1].Set(Powers.Vulnerable, 3);
        d.ResolveTurn(P(Card(PlayTraits.Potion, Self(Powers.ExtraTurnLater, 2))), None);
        Assert.Equal(3, d.State[1].Vulnerable);   // an extra turn follows: no tick yet
        d.BeginTurn(); d.ResolveTurn(None, None);   // first of two extra turns: still the same round
        Assert.Equal(3, d.State[1].Vulnerable);
        d.BeginTurn(); d.ResolveTurn(None, None);   // the last one ends the round
        Assert.Equal(2, d.State[1].Vulnerable);
        Assert.Equal(3, d.State.OwnTurn(0));
        Assert.Equal(1, d.State.OwnTurn(1));
    }

    [Theory]
    [InlineData(80, 50)]
    [InlineData(60, 40)]
    public void Ambergris_heals_half_of_max_HP(int max, int hp)
    {
        var d = new Duel(new Fighter(max), new Fighter(80)); d.BeginTurn();
        d.State[0].Hp = 10;
        d.ResolveTurn(P(CoverageCatalog.Mapped(CoverageCatalog.Find(EntryKind.Potion, "AMBERGRIS")!).Play), None);
        Assert.Equal(hp, d.State[0].Hp);
    }

    [Theory]
    [InlineData("DEXTERITY_POWER", -2, false, true, true)]
    [InlineData("DEXTERITY_POWER", -2, true, true, false)]   // a card or enemy really takes 2 Dexterity away
    [InlineData("DEXTERITY_POWER", -2, false, false, false)] // no Belt Buckle held
    [InlineData("DEXTERITY_POWER", 2, false, true, false)]
    [InlineData("STRENGTH_POWER", -2, false, true, false)]
    public void Only_Belt_Buckles_own_Dexterity_loss_is_left_out(string power, int amount, bool hasSource, bool holdsBuckle, bool dropped)
        => Assert.Equal(dropped, CommandFilters.IsBeltBuckleLoss(new CommandMapper(), power, amount, hasSource, holdsBuckle));

    // These relics hit while a card is being played, so their damage is recorded with that card's own commands.
    [Theory]
    [InlineData("STRIKE_IRONCLAD", 6, 6)]   // Kusarigama
    [InlineData("BULLY", 4, 6)]             // Kusarigama, on a card whose number the duel works out
    [InlineData("DEFEND_IRONCLAD", 0, 5)]   // Letter Opener
    [InlineData("INFLAME", 0, 8)]           // Lost Wisp
    [InlineData("ZAP", 0, 30)]              // Metronome
    [InlineData("FEED", 10, 6)]             // Kusarigama never pays a kill reward
    [InlineData("BLIGHT_STRIKE", 8, 6)]     // nor adds Doom
    public void A_relics_hit_during_a_card_is_dealt(string card, int own, int relic)
    {
        var commands = new List<GameCommand>();
        if (own > 0) commands.Add(new GameCommand(CommandKind.Damage, own));
        commands.Add(new GameCommand(CommandKind.Damage, relic, Unpowered: true));
        var play = new CommandMapper().Map(new CardInfo(card, card, commands)).Play;
        var hit = play.Effects.OfType<Damage>().Last();
        Assert.Equal((relic, true, DamageRider.None, KillReward.None), (hit.Base, hit.Unpowered, hit.Then, hit.OnKill));
        var d = New(); d.ResolveTurn(P(play), None);
        Assert.Equal(80 - own - relic, d.State[1].Hp);
    }

    [Fact]
    public void Body_Slam_keeps_the_Kusarigama_hit_beside_its_own()
    {
        var play = new CommandMapper().Map(new CardInfo("BODY_SLAM", "Body Slam", new[]
        {
            new GameCommand(CommandKind.Damage, 0),
            new GameCommand(CommandKind.Damage, 6, Unpowered: true),
        })).Play;
        var d = New(); d.ResolveTurn(P(Card(PlayTraits.None, new GainBlock(10)), play), None);
        Assert.Equal(80 - 10 - 6, d.State[1].Hp);
    }
}
