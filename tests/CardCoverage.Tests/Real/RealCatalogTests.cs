using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.GameAdapter.Coverage;
using Xunit;
using Xunit.Abstractions;
using Cmd = Sts2Pvp.GameAdapter.CommandKind;

namespace CardCoverage.Tests.Real;

/// <summary>Bound to the builder's real catalog (CoverageCatalog, 1207 rows of v0.111.1). Expectations come from the bible rules:
/// now = own hand/deck/energy, later = board, with fixed phases. They are written here, not read from Classification.</summary>
public class RealCatalogTests
{
    readonly ITestOutputHelper log;
    public RealCatalogTests(ITestOutputHelper log) => this.log = log;

    // Agreed rule: effects on your own hand, deck, energy (and stars, card costs, play counts, Focus) are "now".
    // Listed here by what each power changes (checked against its hook names in the effects table), not copied from CommandMapper.
    static readonly HashSet<string> PassThrough = Powers(
        // energy and stars
        "EnergyNextTurn StarNextTurn Demesne Friendship Genesis Orbit Radiance",
        // draw, retain and card movement
        "DrawCardsNextTurn RetainHand NoDraw Clarity MachineLearning ToolsOfTheTrade Tyranny WellLaidPlans Rebound Nostalgia " +
        "DarkEmbrace Iteration Stratagem Aggression ForegoneConclusion Entropy MasterPlanner",
        // card creation and auto-play (the played card is recorded as its own card)
        "CallOfTheVoid CreativeAi HelloWorld InfiniteBlades Nightmare SpectrumShift Hellraiser Mayhem Stampede",
        // costs and play counts
        "Confused Corruption FreeAttack FreeSkill VoidForm Veilpiercer Burst Duplication EchoForm OneTwoPunch SignalBoost",
        // your own orb, shiv and card-damage stats, which the game bakes into the recorded amounts
        "Accuracy Automation Focus BiasedCognition FocusedStrike Hotfix Synchronize HyperbeamFocusDown",
        // card-triggered powers: the game runs them, and what they issue while a card resolves is recorded from that card
        "Vicious Loop Storm Hailstorm Thunder Spinner Coolant LightningRod ConsumingShadow TrashToTreasure " +
        "Afterimage Rage Panache SerpentForm FeelNoPain DanseMacabre SpiritOfAsh Haunt Smokestack PillarOfCreation Arsenal " +
        "BlackHole ChildOfTheStars DevourLife Speedster Calamity CorrosiveWave PaleBlueDot",
        // forge, stars, card and cost powers (FreePower is what Synthesis grants)
        "Furnace SwordSage SentryMode Feral FreePower Pagestorm Juggling TheSealedThrone Subroutine BorrowedTime Pyre FanOfKnives SeekingEdge");
    static HashSet<string> Powers(params string[] groups) =>
        groups.SelectMany(g => g.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Select(x => x + "Power").ToHashSet(StringComparer.OrdinalIgnoreCase);
    static bool IsNow(GameCommand c) => c.Kind == Cmd.Now || (c.Kind == Cmd.ApplyPower && c.Target == CommandTarget.Self && c.PowerId != null && PassThrough.Contains(c.PowerId));

    static (Timing, Phase) Expect(GameCommand c) => c.Kind switch
    {
        _ when IsNow(c) => (Timing.Now, Phase.None),
        Cmd.Now => (Timing.Now, Phase.None),
        Cmd.GainBlock => (Timing.Later, Phase.Block),
        Cmd.Damage => (Timing.Later, Phase.Chain),
        Cmd.ApplyPower => c.Target == CommandTarget.Self ? (Timing.Later, Phase.SelfPower) : (Timing.Later, Phase.Chain),
        _ => (Timing.Later, Phase.SelfPower),   // LoseHp, Heal, SummonOsty
    };

    public static IEnumerable<object[]> PlayableRows() =>
        RealTable.All.Where(e => (e.Kind is EntryKind.Card or EntryKind.Potion) && e.Commands is { Count: > 0 })
            .Select(e => new object[] { e.Kind.ToString(), e.Id });

    static CatalogEntry Row(string kind, string id) => RealTable.Find(Enum.Parse<EntryKind>(kind), id)!;

    [Fact] public void Catalog_has_every_kind_and_unique_ids()
    {
        Assert.Equal(1207, RealTable.All.Count);
        foreach (var k in Enum.GetValues<EntryKind>()) Assert.NotEmpty(RealTable.Of(k));
        Assert.Equal(RealTable.All.Count, RealTable.All.Select(e => (e.Kind, e.Id)).Distinct().Count());
        foreach (var ch in new[] { "Ironclad", "Silent", "Necrobinder", "Defect", "Regent" })
            Assert.Contains(RealTable.Of(EntryKind.Card), e => e.Character == ch);
    }

    [Theory, MemberData(nameof(PlayableRows))]
    public void Mapped_effects_follow_now_later_rules(string kind, string id)
    {
        var row = Row(kind, id);
        var mapped = RealTable.Mapped(row);
        var effects = mapped.Play.Effects;
        Assert.All(effects, e => { if (e.Timing == Timing.Now) Assert.Equal(Phase.None, e.Phase); else Assert.NotEqual(Phase.None, e.Phase); });
        // Every Now command surfaces as a Now effect; board commands never become Now.
        int nowCmds = row.Commands!.Count(IsNow);
        Assert.Equal(nowCmds, effects.Count(e => e.Timing == Timing.Now));
        // Phases, in command order, for commands that mapped (dropped ones carry a warning).
        var expected = row.Commands!.Where(c => !IsNow(c)).Select(Expect).ToList();
        var actual = effects.Where(e => e.Timing == Timing.Later).Select(e => (e.Timing, e.Phase)).ToList();
        // Sacrifice also kills your Osty (its own table note), which the table has no command for.
        if (id == "SACRIFICE") expected.Add((Timing.Later, Phase.SelfPower));
        // These fold their follow-up (the second command) into the damage, which pays it out at resolution or after the duel.
        if (id is "BLIGHT_STRIKE" or "FISTICUFFS" or "THE_HUNT") expected.RemoveAt(1);
        if (mapped.Warnings.Count == 0) Assert.Equal(expected, actual);
        else Assert.True(actual.Count <= expected.Count);
    }

    [Theory, MemberData(nameof(PlayableRows))]
    public void Every_mapped_play_resolves_without_error_and_is_deterministic(string kind, string id)
    {
        var play = RealTable.Mapped(Row(kind, id)).Play;
        string Run()
        {
            var d = new Duel(new Fighter(80), new Fighter(80)); d.BeginTurn();
            return d.ResolveTurn(new[] { play }, new[] { Cards.Strike() }).StateHash;
        }
        Assert.Equal(Run(), Run());
    }

    [Theory, MemberData(nameof(PlayableRows))]
    public void Now_only_plays_leave_the_board_untouched(string kind, string id)
    {
        var play = RealTable.Mapped(Row(kind, id)).Play;
        if (!play.Effects.All(e => e.Timing == Timing.Now)) return;
        var d = new Duel(new Fighter(80), new Fighter(80)); d.BeginTurn();
        d.ResolveTurn(new[] { play }, new Play[0]);
        Assert.Equal(80, d.State[0].Hp); Assert.Equal(80, d.State[1].Hp);
        Assert.Equal(0, d.State[0].Block); Assert.Empty(d.State[0].Powers); Assert.Empty(d.State[1].Powers);
    }

    [Fact] public void Full_rows_never_carry_mapper_warnings_and_unsupported_rows_map_nothing()
    {
        var bad = new List<string>();
        foreach (var e in RealTable.All.Where(e => e.Kind is EntryKind.Card or EntryKind.Potion))
        {
            var m = RealTable.Mapped(e);
            if (e.Status == CoverageStatus.Full && m.Warnings.Count > 0) bad.Add($"{e.Id}: Full but warns {m.Warnings[0]}");
            if (e.Status == CoverageStatus.Unsupported && m.Play.Effects.Any(x => x.Timing == Timing.Later)) bad.Add($"{e.Id}: Unsupported but has board effects");
        }
        Assert.True(bad.Count == 0, string.Join("\n", bad.Take(20)));
    }

    // ---- signature cards by real id, hand-computed
    static Play P(string id, EntryKind k = EntryKind.Card) => RealTable.Mapped(RealTable.Find(k, id)!).Play;
    static Duel NewDuel(int a = 80, int b = 80) { var d = new Duel(new Fighter(a), new Fighter(b)); d.BeginTurn(); return d; }

    [Fact] public void Strike_and_Defend_per_character()
    {
        foreach (var ch in new[] { "IRONCLAD", "SILENT", "DEFECT", "NECROBINDER", "REGENT" })
        {
            var d = NewDuel(); d.ResolveTurn(new[] { P("STRIKE_" + ch), P("DEFEND_" + ch) }, new Play[0]);
            Assert.Equal(74, d.State[1].Hp); Assert.Equal(5, d.State[0].Block);
        }
    }
    [Fact] public void Bash_then_Strike_uses_vulnerable()
    {
        var d = NewDuel(); d.ResolveTurn(new[] { P("BASH"), P("STRIKE_IRONCLAD") }, new Play[0]);
        Assert.Equal(80 - 8 - 9, d.State[1].Hp);
    }
    [Fact] public void Deadly_Poison_applies_5_and_ticks_next_turn()
    {
        var d = NewDuel(); d.ResolveTurn(new[] { P("DEADLY_POISON") }, new Play[0]); d.BeginTurn();
        Assert.Equal(75, d.State[1].Hp); Assert.Equal(4, d.State[1].Poison);
    }
    [Fact] public void Neutralize_deals_3_and_applies_weak()
    {
        var d = NewDuel(); d.ResolveTurn(new[] { P("NEUTRALIZE") }, new Play[0]);
        Assert.Equal(77, d.State[1].Hp); Assert.Equal(1, d.State[1].Weak);
    }
    [Fact] public void Leg_Sweep_gives_11_block_and_2_weak()
    {
        var d = NewDuel(); d.ResolveTurn(new[] { P("LEG_SWEEP") }, new Play[0]);
        Assert.Equal(11, d.State[0].Block); Assert.Equal(2, d.State[1].Weak);
    }
    [Fact] public void Twin_Strike_hits_twice()
    {
        var d = NewDuel(); d.ResolveTurn(new[] { P("TWIN_STRIKE") }, new Play[0]);
        Assert.Equal(70, d.State[1].Hp);
    }
    [Fact] public void Offering_loses_6_hp()
    {
        var d = NewDuel(); d.ResolveTurn(new[] { P("OFFERING") }, new Play[0]);
        Assert.Equal(74, d.State[0].Hp);
    }
    [Fact] public void Footwork_and_Inflame_apply_self_powers()
    {
        var d = NewDuel(); d.ResolveTurn(new[] { P("FOOTWORK"), P("INFLAME") }, new Play[0]);
        Assert.Equal(2, d.State[0].Dexterity);
        Assert.Equal(2, d.State[0].Strength);   // Inflame: +2 Strength. The table has amount 0 (BUG reported)
    }
    [Fact] public void Body_Slam_hits_for_block()
    {
        var d = NewDuel(); d.ResolveTurn(new[] { P("DEFEND_IRONCLAD"), P("DEFEND_IRONCLAD"), P("BODY_SLAM") }, new Play[0]);
        Assert.Equal(70, d.State[1].Hp);
    }
    [Fact] public void Block_potion_is_block_and_potions_fit_the_chain()
    {
        var d = NewDuel(); d.ResolveTurn(new[] { P("BLOCK_POTION", EntryKind.Potion) }, new Play[0]);
        Assert.Equal(12, d.State[0].Block);
    }
}

public class CatalogWiringTests
{
    [Fact] public void CoverageCatalog_All_exposes_the_full_table()
    {
        // The builder's docs say CoverageCatalog.All loads all 1207 rows; at 8061d7c it only holds the 3 seed rows.
        Assert.Equal(RealTable.All.Count, CoverageCatalog.All.Count);
    }
}
