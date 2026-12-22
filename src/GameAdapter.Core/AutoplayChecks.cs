using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

/// <summary>One scripted turn: cards generated into the hand, then cards (or potions) used in this order before ending the turn.</summary>
/// <param name="Poison">Poison put on me in the duel while planning this turn, so it ticks at the next turn's start.</param>
public sealed record ScriptTurn(string[] Give, string[] Play, int Poison = 0)
{
    public static ScriptTurn Pass => new(Array.Empty<string>(), Array.Empty<string>());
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
    /// <summary>The duel after this turn resolved.</summary>
    public DuelState? After { get; set; }
}

/// <summary>What a scripted run saw. <see cref="Turn"/> is 1-based.</summary>
public sealed class RunRecord
{
    private readonly Dictionary<int, TurnRecord> _turns = new();
    public HashSet<string> Hooks { get; } = new();
    public bool Networked { get; set; }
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
    int? OppVuln = null, int? OppWeak = null, int? OppPoison = null, int? OppDoom = null);

/// <summary>The checks of the scripted scenarios. Each returns what is wrong, or null.</summary>
public static class AutoplayChecks
{
    /// <summary>The duel's state after each listed turn against the numbers worked out by hand from the cards (see the scenario's comments).</summary>
    public static string? Expect(RunRecord r, params Want[] wants)
    {
        if (r.Mismatches.Count > 0) return "the screen did not match the duel: " + r.Mismatches[0];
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
            }.FirstOrDefault(x => x != null);
            if (bad != null) return bad;
        }
        return null;
    }

    private static string? First(params (bool Ok, string What)[] checks) => checks.FirstOrDefault(c => !c.Ok).What;

    private static bool Hits(TurnRecord t, int amount) => t.Plays.SelectMany(p => p.Effects).Any(e => e is Damage { Unpowered: true } d && d.Base == amount);
    private static bool TurnStartTrigger(TurnRecord t) => t.Plays.Any(p => p.TurnStart && p.Effects.Any(e => e is Damage or GainBlock));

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

    /// <summary>Turn 5 heals above half HP with a Blood Potion, then Strikes twice; the bot's Strike lands after the heal.</summary>
    public static string? RedSkull(RunRecord r)
    {
        var (before, after) = (r.Turn(4).After!, r.Turn(5).After!);
        return First(
            (before[0].Hp * 2 <= before[0].MaxHp, $"my HP before the heal was {before[0].Hp}, not at or below half"),
            (after[0].Hp == before[0].Hp + 8 - 6, $"my HP after turn 5 was {after[0].Hp}, expected {before[0].Hp + 2} (heal 8, then a 6 hit)"),
            (after[0].Strength == 0, $"Strength after the heal was {after[0].Strength}, expected 0"),
            (before[1].Hp - after[1].Hp == 7, $"two Strikes into 5 block took {before[1].Hp - after[1].Hp}, expected 7"));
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
