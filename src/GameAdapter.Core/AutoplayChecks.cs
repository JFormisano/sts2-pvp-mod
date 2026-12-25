using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

/// <summary>One scripted turn: cards generated into the hand, then cards (or potions) used in this order before ending the turn.</summary>
/// <param name="Poison">Poison put on me in the duel while planning this turn, so it ticks at the next turn's start.</param>
public sealed record ScriptTurn(string[] Give, string[] Play, int Poison = 0)
{
    public static ScriptTurn Pass => new(Array.Empty<string>(), Array.Empty<string>());
    /// <summary>
    /// Puts <see cref="Poison"/> on both players. Every copy of the game has to make the same change to the duel, or two copies of a
    /// script stop matching.
    /// </summary>
    public void AddPoison(DuelState state)
    {
        if (Poison <= 0) return;
        for (int p = 0; p < 2; p++) state[p].AddPower(Powers.Poison, Poison);
    }
    /// <summary>Potions put on the belt before the cards of this turn are played (a potion id in <see cref="Play"/> then uses it).</summary>
    public string[] GivePotions { get; init; } = Array.Empty<string>();
    /// <summary>Cards put on top of the draw pile, so a card that plays the top card (Havoc) has a known card to play.</summary>
    public string[] TopOfDraw { get; init; } = Array.Empty<string>();
}

/// <summary>What a scripted run saw of one turn.</summary>
public sealed class TurnRecord
{
    /// <summary>Plays queued while this turn was being planned, turn-start and turn-end triggers included.</summary>
    public List<Play> Plays { get; } = new();
    /// <summary>Change in hand size across each card used: -1 is a card leaving and nothing drawn.</summary>
    public List<(string Card, int Delta)> Hand { get; } = new();
    public List<string>? MyOrbs { get; set; }
    public List<string>? OpponentOrbs { get; set; }
    /// <summary>The duel said this planning phase is an extra turn (Ambergris) for me.</summary>
    public bool Extra { get; set; }
    /// <summary>Cards in my hand when the turn opened, before the script clears it.</summary>
    public int HandAtStart { get; set; }
    /// <summary>The opponent's Osty was on screen as a creature while this turn was planned.</summary>
    public bool OstyShown { get; set; }
    /// <summary>The opponent's HP on screen once this turn's plays were queued.</summary>
    public int? PlannedHp { get; set; }
    /// <summary>The opponent's Osty's HP on screen once this turn's plays were queued; null if he wasn't shown.</summary>
    public int? PlannedOstyHp { get; set; }
    /// <summary>The duel after this turn resolved.</summary>
    public DuelState? After { get; set; }
}

/// <summary>What a scripted run saw. <see cref="Turn"/> is 1-based.</summary>
public sealed class RunRecord
{
    private readonly Dictionary<int, TurnRecord> _turns = new();
    public HashSet<string> Hooks { get; } = new();
    public bool Networked { get; set; }
    /// <summary>My HP before turn 1 (the scenario's duel HP).</summary>
    public int Start { get; set; }
    /// <summary>The duel's final outcome, once it is over.</summary>
    public DuelOutcome Outcome { get; set; } = DuelOutcome.Ongoing;
    /// <summary>The real Lizard Tail relic's WasUsed when the duel ended (null: no Lizard Tail held).</summary>
    public bool? LizardTailUsed { get; set; }
    /// <summary>Places where the creatures on screen did not show what the duel said (HP and block, checked as each turn opened).</summary>
    public List<string> Mismatches { get; } = new();
    public TurnRecord Turn(int turn) => _turns.TryGetValue(turn, out var t) ? t : _turns[turn] = new TurnRecord();
}

/// <summary>What the duel should show after a turn resolved. A null field is not checked.</summary>
public sealed record Want(int Turn, int? MyHp = null, int? OppHp = null, int? MyBlock = null, int? OppBlock = null, int? MyStr = null, int? MyDex = null,
    int? OppVuln = null, int? OppWeak = null, int? OppPoison = null, int? OppDoom = null, int? MyOsty = null);

/// <summary>The checks of the scripted scenarios. Each returns what is wrong, or null.</summary>
public static class AutoplayChecks
{
    /// <summary>The duel's state after each listed turn against the numbers worked out by hand from the cards (see the scenario's comments).</summary>

    private static int Loss(RunRecord r, int turn) => (turn == 1 ? r.Start : r.Turn(turn - 1).After![0].Hp) - r.Turn(turn).After![0].Hp;

    /// <summary>Ambergris: turn 2 is an extra turn (only I act: the bot does not hit me), turn 3 is a normal one; in a network duel the opponent's orbs show during the extra turn.</summary>
    public static string? Ambergris(RunRecord r)
    {
        if (r.Mismatches.Count > 0) return "the screen did not match the duel: " + r.Mismatches[0];
        if (r.Turn(3).After == null) return "turn 3 never resolved";
        return First(
            (r.Turn(2).Extra, "turn 2 was not an extra turn after drinking Ambergris on turn 1"),
            (!r.Turn(3).Extra, "turn 3 was also an extra turn"),
            (r.Networked || Loss(r, 2) == 0, $"I lost {Loss(r, 2)} HP in my extra turn: the opponent should not act in it"),
            (r.Networked || Loss(r, 3) == 6, $"I lost {Loss(r, 3)} HP in turn 3, expected the bot's Strike of 6"),
            (r.Turn(2).MyOrbs is { Count: > 0 }, "no orbs published during the extra turn"),
            (!r.Networked || (r.Turn(2).OpponentOrbs != null && r.Turn(2).OpponentOrbs!.SequenceEqual(r.Turn(2).MyOrbs!)),
                $"opponent orbs during the extra turn [{string.Join(",", r.Turn(2).OpponentOrbs ?? new())}] do not match mine [{string.Join(",", r.Turn(2).MyOrbs ?? new())}]"));
    }

    /// <summary>Havoc plays the Strike+ on top of the draw pile: two plays queued, the Strike's 9 minus the bot's 5 block (HP -4).</summary>
    public static string? Nested(RunRecord r)
    {
        if (r.Mismatches.Count > 0) return "the screen did not match the duel: " + r.Mismatches[0];
        if (r.Networked) return null; // against another copy the bot numbers do not apply; hashes are compared by the run script
        var t = r.Turn(1);
        if (t.After == null) return "turn 1 never resolved";
        var cards = t.Plays.Where(p => !p.TurnStart && !p.TurnEnd).ToList();
        return First(
            (cards.Count == 2, $"{cards.Count} plays were queued for Havoc and the card it played, expected 2: " + string.Join(", ", cards.Select(p => p.Label))),
            (cards.SelectMany(p => p.Effects).OfType<Damage>().Count(d => d.Base == 9) == 1, "the Strike's 9 damage was not queued exactly once"),
            (t.After[1].Hp == t.After[1].MaxHp - 4, $"opponent HP was {t.After[1].Hp}, expected {t.After[1].MaxHp - 4} (9 damage, 5 absorbed by the bot's block)"));
    }

    /// <summary>The Abacus: the draw pile (10 cards, 5 drawn a turn) is shuffled again at the start of turn 3, and the 6 block from that hook absorbs the Strike. A turn without HP loss from turn 3 on, every other turn losing the Strike's 6 (turn 1 may also be free if the game counts the first shuffle), and the hook ran outside a card.</summary>
    public static string? Abacus(RunRecord r)
    {
        if (r.Mismatches.Count > 0) return "the screen did not match the duel: " + r.Mismatches[0];
        if (r.Networked) return null; // against another copy the bot numbers do not apply; hashes are compared by the run script
        if (r.Turn(4).After == null) return "turn 4 never resolved";
        var free = Enumerable.Range(1, 4).Where(t => Loss(r, t) == 0).ToList();
        return First(
            (r.Hooks.Contains("TheAbacus"), "The Abacus never ran outside a card"),
            (free.Any(t => t >= 3), "turns without HP loss: " + (free.Count == 0 ? "none" : string.Join(",", free)) + "; expected one from turn 3 on, where the draw pile was shuffled"),
            (Enumerable.Range(1, 4).Where(t => !free.Contains(t)).All(t => Loss(r, t) == 6), "a turn without the Abacus lost something other than the bot's Strike of 6"));
    }

    /// <summary>Charon's Ashes on an Ethereal card exhausted at the end of turn 1: 3 unpowered damage into the bot's 5 block leaves 2, HP untouched.</summary>
    public static string? Ethereal(RunRecord r)
    {
        if (r.Mismatches.Count > 0) return "the screen did not match the duel: " + r.Mismatches[0];
        if (r.Networked) return null; // against another copy the bot numbers do not apply; hashes are compared by the run script
        var a = r.Turn(1).After;
        if (a == null) return "turn 1 never resolved";
        return First(
            (r.Hooks.Contains("CharonsAshes"), "Charon's Ashes never ran outside a card"),
            (a[1].Hp == a[1].MaxHp, $"opponent HP was {a[1].Hp}: the 3 damage should have gone into its block"),
            (a[1].Block == 2, $"opponent block was {a[1].Block}, expected 2 (5 minus Charon's Ashes' 3)"));
    }

    /// <summary>12 HP, only End turn: 6 after turn 1; Lizard Tail leaves 6 in turn 2; the third Strike kills; the real relic is then used up.</summary>
    public static string? Lizard(RunRecord r)
    {
        if (r.Mismatches.Count > 0) return "the screen did not match the duel: " + r.Mismatches[0];
        if (r.Networked) return null; // against another copy the bot numbers do not apply; hashes are compared by the run script
        if (r.Turn(3).After == null) return "turn 3 never resolved";
        return First(
            (r.Turn(1).After![0].Hp == 6, $"HP after turn 1 was {r.Turn(1).After![0].Hp}, expected 6"),
            (r.Turn(2).After![0].Hp == 6, $"HP after turn 2 was {r.Turn(2).After![0].Hp}, expected 6 (a lethal Strike, then Lizard Tail leaves half of 12)"),
            (r.Turn(3).After![0].Hp <= 0, $"HP after turn 3 was {r.Turn(3).After![0].Hp}, expected dead"),
            (r.Outcome == DuelOutcome.Player1Wins, $"outcome was {r.Outcome}, expected Player1Wins"),
            (r.LizardTailUsed == true, "the real Lizard Tail was not marked used after the duel (" + (r.LizardTailUsed?.ToString() ?? "no relic found") + ")"));
    }

    /// <summary>Stone Calendar's 52 on turn 7 (5 into the bot's block) kills the 45 HP opponent through the duel: turn 7 resolved, I took the bot's Strike on it, I was at 9 after turn 6.</summary>
    public static string? StoneCalendar(RunRecord r)
    {
        if (r.Mismatches.Count > 0) return "the screen did not match the duel: " + r.Mismatches[0];
        if (r.Networked) return null; // against another copy the bot numbers do not apply; hashes are compared by the run script
        if (r.Turn(7).After == null) return "turn 7 never resolved: the game killed the stand-in before the duel did";
        return First(
            (r.Turn(6).After![1].Hp == 45, $"opponent HP after turn 6 was {r.Turn(6).After![1].Hp}, expected 45"),
            (r.Turn(6).After![0].Hp == 9, $"my HP after turn 6 was {r.Turn(6).After![0].Hp}, expected 9 (45 minus six Strikes)"),
            (r.Turn(7).After![1].Hp <= 0, $"opponent HP after turn 7 was {r.Turn(7).After![1].Hp}, expected dead"),
            (r.Turn(7).After![0].Hp == 3, $"my HP after turn 7 was {r.Turn(7).After![0].Hp}, expected 3"),
            (r.Outcome == DuelOutcome.Player0Wins, $"outcome was {r.Outcome}, expected Player0Wins"));
    }

    /// <summary>Belt Buckle: turn 1 Defend 5 + 2 Dexterity absorbs the Strike; gaining a potion mid-card must not leave Dexterity behind, so turn 2's Defend (5) lets 1 through.</summary>
    public static string? BeltBuckle(RunRecord r)
    {
        if (r.Mismatches.Count > 0) return "the screen did not match the duel: " + r.Mismatches[0];
        if (r.Networked) return null; // against another copy the bot numbers do not apply; hashes are compared by the run script
        var (one, two) = (r.Turn(1).After, r.Turn(2).After);
        if (one == null || two == null) return "turn 2 never resolved";
        return First(
            (!r.Turn(1).Plays.SelectMany(p => p.Effects).OfType<ApplyPower>().Any(e => e.Power == Powers.Dexterity && e.Amount < 0), "a Dexterity loss was recorded when the potion was gained"),
            (one[0].Hp == one[0].MaxHp, $"HP after turn 1 was {one[0].Hp}: Defend 5 and the Buckle's 2 should have absorbed the Strike"),
            (one[0].Dexterity == 0 && two[0].Dexterity == 0, $"Dexterity after turn 1 / 2 was {one[0].Dexterity} / {two[0].Dexterity}, expected 0 / 0"),
            (two[0].Hp == two[0].MaxHp - 1, $"HP after turn 2 was {two[0].Hp}, expected {two[0].MaxHp - 1} (Defend 5 against the bot's 6)"));
    }

    /// <summary>Three No Escapes: Doom 10, 25, 45; the opponent (40 HP) dies once, at the end of turn 3, and I took 5 from each of three Strikes (Osty soaks 1).</summary>
    public static string? DoomOnce(RunRecord r)
    {
        if (r.Mismatches.Count > 0) return "the screen did not match the duel: " + r.Mismatches[0];
        if (r.Networked) return null; // against another copy the bot numbers do not apply; hashes are compared by the run script
        if (r.Turn(3).After == null) return "turn 3 never resolved";
        return First(
            (r.Turn(1).After![1].Doom == 10 && r.Turn(1).After![1].Hp == 40, $"after turn 1 the opponent had Doom {r.Turn(1).After![1].Doom}, HP {r.Turn(1).After![1].Hp}; expected 10 and 40"),
            (r.Turn(2).After![1].Doom == 25 && r.Turn(2).After![1].Hp == 40, $"after turn 2 the opponent had Doom {r.Turn(2).After![1].Doom}, HP {r.Turn(2).After![1].Hp}; expected 25 and 40"),
            (r.Turn(3).After![1].Hp <= 0, $"opponent HP after turn 3 was {r.Turn(3).After![1].Hp}, expected dead"),
            (r.Turn(3).After![0].Hp == 40 - 15, $"my HP after turn 3 was {r.Turn(3).After![0].Hp}, expected {40 - 15} (Osty soaks 1 of each Strike)"),
            (r.Outcome == DuelOutcome.Player0Wins, $"outcome was {r.Outcome}, expected Player0Wins"));
    }


    /// <summary>Centennial Puzzle, first HP loss from my own card: the first Bloodletting (HP loss 3) draws 3 cards (the hand grows by 2 once the card has left), the second draws none; the next turn opens with the usual 5.</summary>
    public static string? PuzzleSelf(RunRecord r)
    {
        if (r.Mismatches.Count > 0) return "the screen did not match the duel: " + r.Mismatches[0];
        if (r.Networked) return null;
        var t1 = r.Turn(1);
        if (t1.After == null || r.Turn(2).After == null) return "turn 2 never resolved";
        return First(
            (t1.Hand.Count == 2 && t1.Hand[0] == ("BLOODLETTING", 2) && t1.Hand[1] == ("BLOODLETTING", -1),
                "hand changes across the two Bloodlettings: " + string.Join(", ", t1.Hand.Select(h => $"{h.Card} {h.Delta:+#;-#;0}")) + "; expected +2 (3 drawn, the card left) then -1"),
            (t1.After[0].Hp == t1.After[0].MaxHp - 3 - 3 - 6, $"my HP after turn 1 was {t1.After[0].Hp}, expected {t1.After[0].MaxHp - 12} (two Bloodlettings and the Strike)"),
            (r.Turn(2).HandAtStart == 5, $"hand at the start of turn 2 was {r.Turn(2).HandAtStart}, expected 5"));
    }

    /// <summary>Centennial Puzzle, first HP loss from the opponent's attack: turn 1 resolves (my first loss), the 3 cards are drawn then and are still in hand when turn 2 opens (5 + 3), and not again later.</summary>
    public static string? PuzzleEnemy(RunRecord r)
    {
        if (r.Mismatches.Count > 0) return "the screen did not match the duel: " + r.Mismatches[0];
        if (r.Networked) return null;
        if (r.Turn(3).HandAtStart == 0 && r.Turn(3).After == null) return "turn 3 never resolved";
        return First(
            (r.Turn(1).HandAtStart == 5, $"hand at the start of turn 1 was {r.Turn(1).HandAtStart}, expected 5"),
            (r.Turn(2).HandAtStart == 8, $"hand at the start of turn 2 was {r.Turn(2).HandAtStart}, expected 8 (5 drawn plus the 3 from Centennial Puzzle after turn 1's hit)"),
            (r.Turn(3).HandAtStart == 5, $"hand at the start of turn 3 was {r.Turn(3).HandAtStart}, expected 5 (Centennial Puzzle acts once a combat)"));
    }

    public static string? Expect(RunRecord r, params Want[] wants)
    {
        if (r.Mismatches.Count > 0) return "the screen did not match the duel: " + r.Mismatches[0];
        if (r.Networked) return null; // two copies playing the same script: the numbers below are for the Strike+Defend bot; the run still passes only if both sides' hashes match (run-scenarios.ps1)
        foreach (var w in wants)
        {
            var after = r.Turn(w.Turn).After;
            if (after == null) return $"turn {w.Turn} never resolved";
            string? Bad(string what, int? want, int got) => want.HasValue && want.Value != got ? $"turn {w.Turn}: {what} was {got}, expected {want.Value}" : null;
            var bad = new[]
            {
                Bad("my HP", w.MyHp, after[0].Hp), Bad("opponent HP", w.OppHp, after[1].Hp), Bad("my block", w.MyBlock, after[0].Block), Bad("opponent block", w.OppBlock, after[1].Block),
                Bad("my Strength", w.MyStr, after[0].Strength), Bad("my Dexterity", w.MyDex, after[0].Dexterity), Bad("opponent Vulnerable", w.OppVuln, after[1].Vulnerable),
                Bad("opponent Weak", w.OppWeak, after[1].Weak), Bad("opponent Poison", w.OppPoison, after[1].Poison), Bad("opponent Doom", w.OppDoom, after[1].Doom),
                Bad("my Osty HP", w.MyOsty, after[0].OstyHp ?? 0),
            }.FirstOrDefault(x => x != null);
            if (bad != null) return bad;
        }
        return null;
    }

    private static string? First(params (bool Ok, string What)[] checks) => checks.FirstOrDefault(c => !c.Ok).What;

    private static bool Hits(TurnRecord t, int amount) => t.Plays.SelectMany(p => p.Effects).Any(e => e is Damage { Unpowered: true } d && d.Base == amount);
    private static bool TurnStartTrigger(TurnRecord t) => t.Plays.Any(p => p.TurnStart && p.Effects.Any(e => e is Damage or GainBlock));

    public static string? AimOsty(RunRecord r)
    {
        var turn = r.Turn(1);
        var opponent = turn.After![1];
        return First(
            (turn.Plays.SelectMany(p => p.Effects).Count(e => e is Damage { Target: DamageTarget.OpponentOsty }) == 2, "both Strikes should be recorded against Osty"),
            (opponent.Hp == opponent.MaxHp, $"the bot lost HP ({opponent.Hp}/{opponent.MaxHp}) to hits aimed at Osty"),
            (opponent.OstyHp == 3, $"Osty has {opponent.OstyHp} HP, expected 3: 10, less 12 damage, plus the bot's 5 block"));
    }

    /// <summary>
    /// Turn 1: one Strike at the player. Turn 2: three, which is more than Osty has left. The bot blocks 5 each turn, which planning can't see,
    /// and planning never shows Osty below 1 HP.
    /// </summary>
    public static string? OstyTank(RunRecord r)
    {
        var (one, two) = (r.Turn(1), r.Turn(2));
        var (a, b) = (one.After![1], two.After![1]);
        return First(
            (one.Plays.Concat(two.Plays).SelectMany(p => p.Effects).All(e => e is not Damage { Target: DamageTarget.OpponentOsty }), "the Strikes should be recorded against the player"),
            (one.PlannedHp == 200 && one.PlannedOstyHp == 4, $"planning turn 1 showed {one.PlannedHp} HP and Osty {one.PlannedOstyHp}, expected 200 and 4"),
            (a.Hp == 200 && a.OstyHp == 9, $"after turn 1 the bot has {a.Hp} HP and Osty {a.OstyHp}, expected 200 and 9"),
            (two.PlannedHp == 191 && two.PlannedOstyHp == 1, $"planning turn 2 showed {two.PlannedHp} HP and Osty {two.PlannedOstyHp}, expected 191 and 1"),
            (b.Hp == 196 && b.OstyHp == 0, $"after turn 2 the bot has {b.Hp} HP and Osty {b.OstyHp}, expected 196 and 0"));
    }

    public static string? OstyCycle(RunRecord r) => First(
        (r.Turn(1).OstyShown && !r.Turn(2).OstyShown && r.Turn(3).OstyShown && !r.Turn(4).OstyShown,
            $"Osty on screen on turns 1-4 should be yes, no, yes, no; was {string.Join(", ", new[] { 1, 2, 3, 4 }.Select(t => r.Turn(t).OstyShown ? "yes" : "no"))}"),
        (r.Turn(1).After![1].OstyHp == 0 && r.Turn(3).After![1].OstyHp == 0, "Osty should die on turns 1 and 3"),
        (r.Turn(2).After![1].OstyHp == 5, $"the summoned Osty has {r.Turn(2).After![1].OstyHp} HP, expected 5"));

    public static string? OstyDebuffs(RunRecord r)
    {
        var turn = r.Turn(1);
        var effects = turn.Plays.SelectMany(p => p.Effects).ToList();
        var opponent = turn.After![1];
        int hits = effects.OfType<Damage>().Sum(d => d.Hits);
        return First(
            (turn.OstyShown, "the opponent's Osty was not on screen"),
            (effects.OfType<Damage>().All(d => d.Target != DamageTarget.OpponentOsty), "a hit nobody aimed was recorded against Osty"),
            (hits == 4, $"{hits} hits recorded, expected 4: Thunderclap 1 and Sword Boomerang 3"),
            (opponent.Get(Powers.Poison) == 9, $"the opponent has {opponent.Get(Powers.Poison)} Poison, expected all 9 from Bouncing Flask"),
            (opponent.Vulnerable > 0, "Thunderclap's Vulnerable did not reach the opponent"));
    }

    public static string? Stacks(RunRecord r)
    {
        var (one, two) = (r.Turn(1).After!, r.Turn(2).After!);
        var draws = r.Turn(1).Hand.Concat(r.Turn(2).Hand).Where(h => h.Card == "BASH").ToList();
        return First(
            (one[0].Strength == 4, $"Strength after turn 1 was {one[0].Strength}, expected 4 (two Inflames in one turn)"),
            (one[1].Hp == one[1].MaxHp - 25, $"opponent HP after turn 1 was {one[1].Hp}, expected {one[1].MaxHp - 25} (two Bashes, Strength 4, 5 block)"),
            (one[1].Vulnerable == 4, $"opponent Vulnerable after turn 1 was {one[1].Vulnerable}, expected 4"),
            (two[0].Strength == 8, $"Strength after turn 2 was {two[0].Strength}, expected 8"),
            (two[1].Vulnerable >= one[1].Vulnerable + 3, $"opponent Vulnerable after turn 2 was {two[1].Vulnerable}: the later Bashes were not counted"),
            (draws.Count == 4 && draws.All(h => h.Delta == 0), "Vicious: every Bash should draw one card; hand changes " + string.Join(",", draws.Select(h => h.Delta))));
    }

    public static string? OrbPowers(RunRecord r)
    {
        var missing = new[] { "LoopPower", "CoolantPower", "HailstormPower", "ConsumingShadowPower", "Channel" }.Where(h => !r.Hooks.Contains(h)).ToList();
        return First((missing.Count == 0, "never ran outside a card: " + string.Join(", ", missing)));
    }

    public static string? Metronome(RunRecord r) =>
        First((Hits(r.Turn(1), 30) || Hits(r.Turn(2), 30), "the 7th orb never put Metronome's 30 damage into a play"));

    /// <summary>Turn 1 takes the bot's Strike; turns 2 to 6 block it, and Poison 1 put on in turn 3 ticks at the start of turn 4.</summary>
    public static string? EmotionChip(RunRecord r) => First(
        (TurnStartTrigger(r.Turn(2)), "no turn-start passive on turn 2, after being hit on turn 1"),
        (!TurnStartTrigger(r.Turn(3)), "a turn-start passive on turn 3, after a fully blocked turn"),
        (!TurnStartTrigger(r.Turn(4)), "a turn-start passive on turn 4: its own Poison tick counts only at turn 5"),
        (TurnStartTrigger(r.Turn(5)), "no turn-start passive on turn 5, after the Poison tick of turn 4"),
        (!TurnStartTrigger(r.Turn(6)), "a turn-start passive on turn 6, after an unhurt turn"));

    /// <summary>
    /// Turn 5 heals above half HP with a Blood Potion, then Strikes twice. After the heal the bot's Strike lands on me and two Strikes go
    /// into its 5 block; another copy instead plays the same turn as me: it heals too, has no block, and hits me with both Strikes.
    /// </summary>
    public static string? RedSkull(RunRecord r)
    {
        var (before, after) = (r.Turn(4).After!, r.Turn(5).After!);
        int taken = r.Networked ? 12 : 6, lost = r.Networked ? 12 - 8 : 7; // what my HP and the other side's HP pay
        return First(
            (before[0].Hp * 2 <= before[0].MaxHp, $"my HP before the heal was {before[0].Hp}, not at or below half"),
            (after[0].Hp == before[0].Hp + 8 - taken, $"my HP after turn 5 was {after[0].Hp}, expected {before[0].Hp + 8 - taken} (heal 8, then {taken} damage)"),
            (after[0].Strength == 0, $"Strength after the heal was {after[0].Strength}, expected 0"),
            (before[1].Hp - after[1].Hp == lost, $"the opponent's HP went down by {before[1].Hp - after[1].Hp}, expected {lost}"));
    }

    /// <summary>Orbs are published once the duel is on the turn, and in a network duel the two identical Defects see the same.</summary>
    public static string? InfusedCore(RunRecord r)
    {
        for (int turn = 1; turn <= 3; turn++)
        {
            var t = r.Turn(turn);
            if (t.MyOrbs is not { Count: > 0 }) return $"no orbs published while turn {turn} was being planned";
            if (r.Networked && (t.OpponentOrbs == null || !t.OpponentOrbs.SequenceEqual(t.MyOrbs)))
                return $"turn {turn}: opponent label [{string.Join(",", t.OpponentOrbs ?? new())}] does not match [{string.Join(",", t.MyOrbs)}]";
        }
        return null;
    }
}
