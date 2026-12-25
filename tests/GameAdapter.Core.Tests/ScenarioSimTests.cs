using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.GameAdapter.Coverage;
using Xunit;
using Xunit.Abstractions;

namespace Sts2Pvp.GameAdapter.Core.Tests;

/// <summary>
/// Runs the scripted real-deck scenarios (src/GameAdapter.Core/AutoplayDecks.cs) through DuelCore with the plays the game would record,
/// and checks each scenario's own Verify against the result. The game run then proves the recording and mapping produce the same plays.
/// </summary>
public class ScenarioSimTests
{
    private readonly ITestOutputHelper _out;
    public ScenarioSimTests(ITestOutputHelper output) => _out = output;

    private static Effect Self(string p, int n) => new ApplyPower(PowerTarget.Self, p, n);
    private static Effect Foe(string p, int n) => new ApplyPower(PowerTarget.Opponent, p, n);
    private static Effect Hit(int n, int hits = 1) => new Damage(n, hits);
    private static Effect Blk(int n) => new GainBlock(n);

    private static Play Card(string label, PlayTraits t, params Effect[] e) => new(label, e) { Traits = t };

    /// <summary>The play the game records for a card id ("X+" is the upgraded card). Numbers are v0.111.1 base and upgraded values.</summary>
    private static readonly CommandMapper Mapper = new();

    internal static Play Book(string idPlus, int turn = 1, bool kusarigama = false)
    {
        bool up = idPlus.EndsWith("+");
        string id = up ? idPlus[..^1] : idPlus;
        PlayTraits u = up ? PlayTraits.Upgraded : PlayTraits.None;
        int U(int basic, int upgraded) => up ? upgraded : basic;
        var attack = PlayTraits.Attack | u;
        return id switch
        {
            "STRIKE_IRONCLAD" or "STRIKE_SILENT" or "STRIKE_DEFECT" or "STRIKE_NECROBINDER" or "STRIKE_REGENT" =>
                Card(id, attack | PlayTraits.Strike, Hit(U(6, 9))),
            "DEFEND_IRONCLAD" or "DEFEND_SILENT" or "DEFEND_DEFECT" or "DEFEND_NECROBINDER" or "DEFEND_REGENT" =>
                Card(id, PlayTraits.Defend | u, Blk(U(5, 8))),
            "BASH" => Card(id, attack, Hit(U(8, 10)), Foe(Powers.Vulnerable, U(2, 3))),
            "INFLAME" => Card(id, u, Self(Powers.Strength, U(2, 3))),
            "SHRUG_IT_OFF" => Card(id, u, Blk(U(8, 11)), new NowEffect(NowKind.Draw, 1)),
            "TWIN_STRIKE" => Card(id, attack | PlayTraits.Strike, Hit(U(5, 7), 2)),
            "UPPERCUT" => Card(id, attack, Hit(U(13, 13)), Foe(Powers.Weak, U(1, 2)), Foe(Powers.Vulnerable, U(1, 2))),
            "IRON_WAVE" => Card(id, attack, Blk(U(5, 7)), Hit(U(5, 7))),
            "THUNDERCLAP" => Card(id, attack, Hit(U(4, 7)), Foe(Powers.Vulnerable, 1)),
            "FLAME_BARRIER" => Card(id, u, Blk(U(12, 16)), Self(Powers.FlameBarrier, U(4, 6))),
            "FOOTWORK" => Card(id, u, Self(Powers.Dexterity, U(2, 3))),
            "LEG_SWEEP" => Card(id, u, Foe(Powers.Weak, U(2, 3)), Blk(U(11, 14))),
            "NEUTRALIZE" => Card(id, attack, Hit(U(3, 4)), Foe(Powers.Weak, U(1, 2))),
            "DEADLY_POISON" => Card(id, u, Foe(Powers.Poison, U(5, 7))),
            "BACKSTAB" => Card(id, attack, Hit(U(11, 15))),
            "ZAP" => Card(id, u),
            "BEAM_CELL" => Card(id, attack, Hit(U(3, 4)), Foe(Powers.Vulnerable, U(1, 2))),
            "DUALCAST" => Card(id, u, Hit(8), Hit(8)),
            "SCOURGE" => Card(id, u, Foe(Powers.Doom, U(13, 16)), new NowEffect(NowKind.Draw, 1)),
            "COUNTDOWN" => Card(id, u, Self(Powers.Countdown, U(6, 9))),
            "FEAR" => Card(id, attack, Hit(U(7, 8)), Foe(Powers.Vulnerable, U(1, 2))),
                        "KINGLY_PUNCH" => Card(id, attack, Hit(U(8, 10))),
            "NO_ESCAPE" => new Play(id, new ApplyPower(PowerTarget.Opponent, Powers.Doom, 0) { Formula = new Formula(FormulaSource.TargetDoom, U(10, 15), U(5, 5), 10) }) { Traits = u },
            "TIMES_UP" => new Play(id, new Damage(0) { Formula = new Formula(FormulaSource.TargetDoom, 0, 1, 1) }) { Traits = attack },
            "BULLY" => new Play(id, new Damage(0) { Formula = new Formula(FormulaSource.TargetVulnerable, U(4, 7), U(2, 3), 1) }) { Traits = attack },
            "REND" => new Play(id, new Damage(0) { Formula = new Formula(FormulaSource.TargetDebuffs, U(10, 15), U(5, 8), 1) }) { Traits = attack },
            "HAVOC" => Card(id, u),
            // Body Slam deals your Block; with Kusarigama its third Attack of the turn also records the relic's unpowered 6 during the play
            "BODY_SLAM" => Mapper.Map(new CardInfo(id, "Body Slam", kusarigama
                ? new[] { new GameCommand(CommandKind.Damage, 0), new GameCommand(CommandKind.Damage, 6, Unpowered: true) }
                : new[] { new GameCommand(CommandKind.Damage, 0) }, Traits: attack)).Play,
            "BLOODLETTING" => Card(id, u, new LoseHp(3), new NowEffect(NowKind.GainEnergy, 2)),
            // the card's own hit counts as the game works them out when it is played (docs/card-coverage.md, "What the game is told about damage")
            "SPITE" => Card(id, attack, Hit(5, turn >= 3 ? 2 : 1)),
            "TEAR_ASUNDER" => Card(id, attack, Hit(5, turn >= 3 ? 4 : 2)),
            "FISTICUFFS" => Mapper.Map(new CardInfo(id, "Fisticuffs", new[] { new GameCommand(CommandKind.Damage, U(7, 9)), new GameCommand(CommandKind.GainBlock, 0, Target: CommandTarget.Self) }, Traits: attack)).Play,
            "BLIGHT_STRIKE" => Mapper.Map(new CardInfo(id, "Blight Strike", new[] { new GameCommand(CommandKind.Damage, U(8, 10)), new GameCommand(CommandKind.ApplyPower, 0, PowerId: "DoomPower") }, Traits: attack)).Play,
            "BEAT_INTO_SHAPE" => Card(id, attack, Hit(5)),
            "SOVEREIGN_BLADE" => Card(id, attack | PlayTraits.SovereignBlade, Hit(20)),
            "ALCHEMIZE" => Card(id, u),
            "VICIOUS" => Card(id, u),
            "LETHALITY" => Card(id, u),
            // potions
            "BLOCK_POTION" => Card(id, PlayTraits.Potion, new GainBlock(12, true)),
            "STRENGTH_POTION" => Card(id, PlayTraits.Potion, Self(Powers.Strength, 2)),
            "FIRE_POTION" => Card(id, PlayTraits.Potion, new Damage(20, 1, DamageTarget.Opponent, false, DamageSource.Fixed, 1, true)),
            "VULNERABLE_POTION" => Card(id, PlayTraits.Potion, Foe(Powers.Vulnerable, 3)),
            "BLOOD_POTION" => Card(id, PlayTraits.Potion, new Heal(8)), // 20% of the 40 HP its scenario uses
            _ => throw new ArgumentException("no entry in the sim's card book for " + idPlus),
        };
    }

    private static readonly Dictionary<string, string[]> Starter = new()
    {
        ["IRONCLAD"] = new[] { "BURNING_BLOOD" }, ["SILENT"] = new[] { "RING_OF_THE_SNAKE" }, ["DEFECT"] = new[] { "CRACKED_CORE" },
        ["NECROBINDER"] = new[] { "BOUND_PHYLACTERY" }, ["REGENT"] = new[] { "DIVINE_RIGHT" },
    };

    /// <summary>Runs a scenario's script against the bot through a hot-seat session (which works out calculated amounts as each card is added, like the real duel) and returns what the run would record.</summary>
    internal static RunRecord Run(AutoplayScenario sc)
    {
        var relics = Starter[sc.Character].Where(r => !sc.RemoveRelics.Contains(r)).Concat(sc.StartRelics).ToList();
        var s = new HotSeatSession(new Fighter(sc.Hp, RelicTriggers.StartingOsty(relics), RelicTriggers.OstyEachTurn(relics)), new Fighter(sc.Hp));
        s.Start();
        var rec = new RunRecord { Start = sc.Hp };
        int potions = sc.StartPotions.Length;
        for (int turn = 1; turn <= sc.Script!.Length; turn++)
        {
            var st = sc.Script[turn - 1];
            foreach (var play in RelicTriggers.For(relics, turn, null, potions)) s.AddPlay(play);
            potions += st.GivePotions.Length;
            foreach (var id in st.Play)
            {
                var play = Book(id, turn, relics.Contains("KUSARIGAMA"));
                if (play.Has(PlayTraits.Potion))
                {
                    potions--;
                    // Drinking the last potion makes Belt Buckle give its Dexterity at once; the game layer turns that into the duel's own BeltBuckle power.
                    if (potions == 0 && relics.Contains("BELT_BUCKLE")) play = new Play(play.Label, play.Effects.Append(Self(Powers.BeltBuckle, 2)).ToArray()) { Traits = play.Traits };
                }
                s.AddPlay(play);
                if (id == "ALCHEMIZE") potions++; // it puts a potion on the belt
            }
            s.EndPlanning(); s.ConfirmHandoff();
            s.AddPlay(Cards.Strike()); s.AddPlay(Cards.Defend());
            s.EndPlanning();
            rec.Turn(turn).After = s.State.Clone();
            if (s.State.Outcome != DuelOutcome.Ongoing) break;
            s.Continue(); s.ConfirmHandoff();
        }
        rec.Outcome = s.State.Outcome;
        if (relics.Contains("LIZARD_TAIL")) rec.LizardTailUsed = s.State[0].LizardTailUsed;
        return rec;
    }

    /// <summary>
    /// The two-copy run of run-scenarios.ps1: both players hold the scenario's relics and play its script. The sim draws nothing, so each
    /// Bash is noted as replaced by Vicious's draw; the game run is what checks that.
    /// </summary>
    private static RunRecord RunTwoCopies(AutoplayScenario sc)
    {
        var relics = Starter[sc.Character].Where(r => !sc.RemoveRelics.Contains(r)).Concat(sc.StartRelics).ToList();
        var s = new HotSeatSession(new Fighter(sc.Hp), new Fighter(sc.Hp));
        s.Start();
        var rec = new RunRecord { Start = sc.Hp, Networked = true };
        for (int turn = 1; turn <= sc.Script!.Length; turn++)
        {
            for (int seat = 0; seat < 2; seat++)
            {
                foreach (var play in RelicTriggers.For(relics, turn, null, sc.StartPotions.Length)) s.AddPlay(play);
                foreach (var id in sc.Script[turn - 1].Play)
                {
                    s.AddPlay(Book(id, turn));
                    if (seat == 0 && id == "BASH") rec.Turn(turn).Hand.Add((id, 0));
                }
                s.EndPlanning();
                if (seat == 0) s.ConfirmHandoff();
            }
            rec.Turn(turn).After = s.State.Clone();
            if (s.State.Outcome != DuelOutcome.Ongoing) break;
            s.Continue(); s.ConfirmHandoff();
        }
        rec.Outcome = s.State.Outcome;
        return rec;
    }

    [Fact]
    public void A_scripted_poison_reaches_both_players_alike()
    {
        var s = new HotSeatSession(new Fighter(200), new Fighter(200));
        s.Start();
        var poisoned = AutoplayScripts.Find("emotionchip")!.Script!.Single(t => t.Poison > 0);
        poisoned.AddPoison(s.State);
        Assert.Equal(poisoned.Poison, s.State[0].Poison);
        Assert.Equal(poisoned.Poison, s.State[1].Poison);
    }

    [Theory]
    [InlineData("stacks")]
    [InlineData("redskull")]
    public void The_script_passes_its_check_against_another_copy(string name)
    {
        var sc = AutoplayScripts.Find(name)!;
        var r = RunTwoCopies(sc);
        Dump(name, r, sc.Script!.Length);
        Assert.Null(sc.Verify!(r));
    }

    private void Dump(string name, RunRecord r, int turns)
    {
        for (int t = 1; t <= turns; t++)
        {
            var a = r.Turn(t).After;
            if (a == null) break;
            _out.WriteLine($"{name} T{t}: me hp={a[0].Hp} blk={a[0].Block} str={a[0].Strength} dex={a[0].Dexterity} | opp hp={a[1].Hp} blk={a[1].Block} vuln={a[1].Vulnerable} weak={a[1].Weak} poison={a[1].Poison} doom={a[1].Doom} | {string.Join(",", a[0].Powers.Select(k => k.Key + "=" + k.Value))} / {string.Join(",", a[1].Powers.Select(k => k.Key + "=" + k.Value))}");
        }
    }

    [Theory]
    [InlineData("deck-ironclad")]
    [InlineData("deck-defect")]
    [InlineData("kusarigama-bodyslam")]
    [InlineData("dealt-necro")]
    [InlineData("dealt-ironclad")]
    [InlineData("buckle-last-potion")]
    [InlineData("osty-fresh")]
    [InlineData("earlier-damage")]
    [InlineData("beat-into-shape")]
    [InlineData("lizard")]
    [InlineData("stonecalendar")]
    [InlineData("deck-silent")]
    [InlineData("deck-necro")]
    [InlineData("deck-regent")]
    [InlineData("potions")]
    [InlineData("calc-necro")]
    [InlineData("calc-ironclad")]
    [InlineData("poisononce")]
    [InlineData("doomonce")]
    [InlineData("beltbuckle")]
    [InlineData("redskull")]
    public void The_script_reaches_the_numbers_worked_out_by_hand(string name)
    {
        var sc = AutoplayScripts.Find(name)!;
        var r = Run(sc);
        Dump(name, r, sc.Script!.Length);
        Assert.Null(sc.Verify!(r));
    }
}
