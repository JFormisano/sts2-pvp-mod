using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

/// <summary>One scripted turn: cards generated into the hand, then cards (or potions) used in this order before ending the turn.</summary>
/// <param name="Poison">Poison put on me in the duel while planning this turn, so it ticks at the next turn's start.</param>
public sealed record ScriptTurn(string[] Give, string[] Play, int Poison = 0)
{
    public static ScriptTurn Pass => new(Array.Empty<string>(), Array.Empty<string>());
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
    public TurnRecord Turn(int turn) => _turns.TryGetValue(turn, out var t) ? t : _turns[turn] = new TurnRecord();
}

/// <summary>The checks of the scripted scenarios. Each returns what is wrong, or null.</summary>
public static class AutoplayChecks
{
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
