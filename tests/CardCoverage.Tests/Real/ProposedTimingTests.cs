using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.GameAdapter.Coverage;
using Xunit;

namespace CardCoverage.Tests.Real;

/// <summary>Lasting powers and relics. The timings are the builder's PROPOSALS, not yet confirmed by Jacob.
/// Run or skip them as a group with: --filter "Rules=Proposed". Change expectations here if Jacob picks otherwise.</summary>
[Trait("Rules", "Proposed")]
public class ProposedTimingTests
{
    static Play C(string id, EntryKind k = EntryKind.Card) => CoverageCatalog.Mapped(CoverageCatalog.Find(k, id)!).Play;
    static Play Strike => C("STRIKE_IRONCLAD");
    static Play Defend => C("DEFEND_IRONCLAD");
    static Play[] None => new Play[0];

    sealed class G
    {
        public readonly Duel D = new(new Fighter(80), new Fighter(80));
        public G() => D.BeginTurn();
        public Fighter A => D.State[0];
        public Fighter B => D.State[1];
        public G Turn(Play[] a, Play[] b) { D.ResolveTurn(a, b); return this; }
        public G Next() { D.BeginTurn(); return this; }
    }

    [Fact] public void Plating_blocks_at_next_turn_start_and_decays()
    {
        var g = new G().Turn(new[] { C("STONE_ARMOR") }, None);
        Assert.Equal(0, g.A.Block);
        g.Next(); Assert.Equal(4, g.A.Block);
        g.Turn(None, None).Next(); Assert.Equal(3, g.A.Block);
    }

    [Fact] public void Block_next_turn_gives_block_now_and_again_next_turn()
    {
        var g = new G().Turn(new[] { C("DODGE_AND_ROLL") }, None);
        Assert.Equal(4, g.A.Block);
        g.Next(); Assert.Equal(4, g.A.Block);
        g.Turn(None, None).Next(); Assert.Equal(0, g.A.Block);
    }

    [Fact] public void Demon_Form_adds_strength_each_following_turn()
    {
        var g = new G().Turn(new[] { C("DEMON_FORM") }, None);
        Assert.Equal(0, g.A.Strength);
        g.Next(); Assert.Equal(3, g.A.Strength);
        g.Turn(new[] { Strike }, None); Assert.Equal(80 - 9, g.B.Hp);
        g.Next(); Assert.Equal(6, g.A.Strength);
    }

    [Fact] public void Noxious_Fumes_applies_after_the_tick_each_following_turn()
    {
        var g = new G().Turn(new[] { C("NOXIOUS_FUMES") }, None).Next();
        Assert.Equal(2, g.B.Poison); Assert.Equal(80, g.B.Hp);
        g.Turn(None, None).Next();
        Assert.Equal(78, g.B.Hp); Assert.Equal(3, g.B.Poison);
    }

    [Fact] public void Wraith_Form_gives_two_intangible_turns_and_drains_dexterity()
    {
        var g = new G().Turn(new[] { C("WRAITH_FORM") }, new[] { Strike });
        Assert.Equal(79, g.A.Hp);
        g.Next(); Assert.Equal(-1, g.A.Dexterity);
        g.Turn(new[] { Defend }, None); Assert.Equal(4, g.A.Block);
        g.Next(); g.Turn(None, new[] { Strike }); Assert.Equal(73, g.A.Hp);
    }

    [Fact] public void Apparition_caps_every_hit_at_1_for_one_turn_only()
    {
        var g = new G().Turn(new[] { C("APPARITION") }, new[] { C("TWIN_STRIKE") });
        Assert.Equal(78, g.A.Hp);
        g.Next().Turn(None, new[] { Strike }); Assert.Equal(72, g.A.Hp);
    }

    [Fact] public void Buffer_cancels_only_the_next_hit_that_reaches_HP()
    {
        var g = new G().Turn(new[] { C("BUFFER") }, new[] { Strike, Strike });
        Assert.Equal(74, g.A.Hp);
    }

    [Fact] public void Buffer_is_not_spent_on_a_fully_blocked_hit()
    {
        var g = new G().Turn(new[] { C("BUFFER"), Defend, Defend }, new[] { Strike, Strike });
        Assert.Equal(80, g.A.Hp); Assert.Equal(0, g.A.Block);
    }

    [Fact] public void Thorns_hits_back_per_card_hit()
    {
        var g = new G().Turn(new[] { C("CALTROPS") }, new[] { C("TWIN_STRIKE") });
        Assert.Equal(74, g.B.Hp); Assert.Equal(70, g.A.Hp);
    }

    [Fact] public void Thorns_damage_can_be_blocked()
    {
        var g = new G().Turn(new[] { C("CALTROPS") }, new[] { Defend, Strike });
        Assert.Equal(80, g.B.Hp); Assert.Equal(2, g.B.Block);
    }

    [Fact] public void Vigor_boosts_only_the_first_hit_of_the_next_attack_then_is_spent()
    {
        var g = new G().Turn(new[] { C("PATTER"), C("TWIN_STRIKE"), Strike }, None);
        Assert.Equal(80 - (7 + 5 + 6), g.B.Hp); Assert.Equal(0, g.A.Get(Powers.Vigor));
    }

    [Fact] public void Flex_potion_strength_lasts_one_turn()
    {
        var g = new G().Turn(new[] { C("FLEX_POTION", EntryKind.Potion), Strike }, None);
        Assert.Equal(80 - 11, g.B.Hp); Assert.Equal(0, g.A.Strength); Assert.Equal(0, g.B.Strength);
    }

    // ---- relics
    static readonly string[] Supported =
    { "ANCHOR", "BAG_OF_MARBLES", "RED_MASK", "AKABEKO", "VAJRA", "ODDLY_SMOOTH_STONE", "BRONZE_SCALES", "BLOOD_VIAL", "HORN_CLEAT", "CAPTAINS_WHEEL", "MERCURY_HOURGLASS" };

    static G Duel1(string[] relics, params Play[] cards)
    {
        var g = new G();
        return g.Turn(RelicTriggers.For(relics, 1).Concat(cards).ToArray(), None);
    }

    [Fact] public void All_eleven_relics_are_in_the_catalog_as_Full()
    {
        foreach (var id in Supported)
        {
            Assert.True(RelicTriggers.Covers(id), id);
            Assert.Equal(CoverageStatus.Full, CoverageCatalog.Find(EntryKind.Relic, id)!.Status);
        }
        Assert.Equal(11, CoverageCatalog.Of(EntryKind.Relic).Count(r => r.Status == CoverageStatus.Full));
    }

    [Theory]
    [InlineData("ANCHOR", 1, 1)] [InlineData("ANCHOR", 2, 0)]
    [InlineData("HORN_CLEAT", 1, 0)] [InlineData("HORN_CLEAT", 2, 1)] [InlineData("HORN_CLEAT", 3, 0)]
    [InlineData("CAPTAINS_WHEEL", 3, 1)] [InlineData("CAPTAINS_WHEEL", 4, 0)]
    [InlineData("MERCURY_HOURGLASS", 1, 1)] [InlineData("MERCURY_HOURGLASS", 9, 1)]
    [InlineData("VAJRA", 1, 1)] [InlineData("VAJRA", 2, 0)]
    public void Relics_fire_on_their_turn(string id, int turn, int plays) => Assert.Equal(plays, RelicTriggers.For(new[] { id }, turn).Count);

    [Theory]
    [InlineData("VAJRA", 73)]
    [InlineData("BAG_OF_MARBLES", 71)]
    [InlineData("AKABEKO", 66)]
    [InlineData("MERCURY_HOURGLASS", 71)]
    public void Relic_applies_before_cards(string relic, int bobHp) => Assert.Equal(bobHp, Duel1(new[] { relic }, Strike).B.Hp);

    [Fact] public void Anchor_and_stone_block_ignores_dexterity_but_cards_use_it()
    {
        Assert.Equal(16, Duel1(new[] { "ODDLY_SMOOTH_STONE", "ANCHOR" }, Defend).A.Block);
    }

    [Fact] public void Anchor_block_ignores_dexterity_even_if_the_stone_is_held_after_it()
    {
        Assert.Equal(16, Duel1(new[] { "ANCHOR", "ODDLY_SMOOTH_STONE" }, Defend).A.Block);
    }

    [Fact] public void Mercury_ignores_strength_and_vulnerable()
    {
        Assert.Equal(80 - 3 - 10, Duel1(new[] { "VAJRA", "BAG_OF_MARBLES", "MERCURY_HOURGLASS" }, Strike).B.Hp);
    }

    [Fact] public void Red_Mask_weakens_and_Blood_Vial_heals_2()
    {
        var g = new G(); g.A.Hp = 70;
        g.Turn(RelicTriggers.For(new[] { "RED_MASK", "BLOOD_VIAL" }, 1).ToArray(), None);
        Assert.Equal(1, g.B.Weak); Assert.Equal(72, g.A.Hp);
    }

    [Fact] public void Bronze_Scales_reflects_3()
    {
        var g = new G().Turn(RelicTriggers.For(new[] { "BRONZE_SCALES" }, 1).ToArray(), new[] { Strike });
        Assert.Equal(77, g.B.Hp);
    }

    [Fact] public void Relic_plays_survive_the_network_codec()
    {
        var mine = Enumerable.Range(1, 3).SelectMany(t => RelicTriggers.For(Supported, t)).ToList();
        Assert.All(mine, p =>
        {
            var back = PlayCodec.FromItem(PlayCodec.ToItem(p));
            Assert.Equal(p.TurnStart, back.TurnStart);
            Assert.Equal(p.Effects, back.Effects);
        });
        var first = RelicTriggers.For(Supported, 1);
        string Hash(IReadOnlyList<Play> plays) { var d = new Duel(new Fighter(80), new Fighter(80)); d.BeginTurn(); return d.ResolveTurn(plays, new[] { Strike }).StateHash; }
        Assert.Equal(Hash(first), Hash(first.Select(p => PlayCodec.FromItem(PlayCodec.ToItem(p))).ToList()));
    }
}
