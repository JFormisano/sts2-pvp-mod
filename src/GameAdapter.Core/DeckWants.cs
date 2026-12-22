namespace Sts2Pvp.GameAdapter;

/// <summary>
/// The numbers each deck scenario must reach after each turn, worked out by hand from the v0.111.1 card values and the base rules
/// (Vulnerable x1.5, Weak x0.75, damage rounded down per hit), then checked against DuelCore by ScenarioSimTests.
/// The opponent is the test bot: each turn a Strike (6) and a Defend (5 block). Block numbers are what is left after the bot's Strike.
/// </summary>
internal static class DeckWants
{
    /// <summary>
    /// Vajra (+1 Str) and Inflame+ (+3): Strength 4. T1 block: Anchor 10 + Defend+ 8 + Shrug It Off+ 11 = 29, minus the Strike = 23.
    /// Opponent T1: Vulnerable 1 from Bag of Marbles. Bash+ (10+4)*1.5=21, Strike+ (9+4)*1.5=19, Twin Strike+ 2 x (7+4)*1.5=16 each: 72, minus its 5 block = 67: 133. Vulnerable 1+3 less one tick = 3.
    /// T2: Uppercut (13+4)*1.5=25, Iron Wave+ 16, Thunderclap+ 16: 57 - 5 = 52: 81; Vulnerable 3+1+1-1 = 4, Weak 1; Iron Wave+ block 7 - 6 = 1.
    /// T3: Strikes (6+4)*1.5=15 each: 30 - 5 = 25, Flame Barrier+ gives back 6: 50; my block 16 - the Strike weakened to 4 = 12.
    /// </summary>
    public static readonly Want[] Ironclad =
    {
        new(1, MyHp: 200, OppHp: 133, MyBlock: 23, MyStr: 4, OppVuln: 3),
        new(2, MyHp: 200, OppHp: 81, MyBlock: 1, OppVuln: 4, OppWeak: 1),
        new(3, MyHp: 200, OppHp: 50, MyBlock: 12, OppVuln: 3),
    };

    /// <summary>
    /// Oddly Smooth Stone: Dexterity 1; Footwork+ 3 more, but Dexterity gained this turn does not boost this turn's block (PROPOSED engine rule, docs/duelcore-api.md), so Dexterity is 4 afterwards.
    /// T1: Defend+ 8+1 and Leg Sweep+ 14+1 = 24, minus the Strike weakened by Red Mask to 4 = 20. Attacks: Neutralize+ 4, Backstab+ 15, Strike+ 9 = 28 - 5 = 23: 177. Poison 7; Weak 1+3+2 less one tick = 5.
    /// T2: Poison ticks 7 (block does not stop it), then Neutralize+ 4 + Strike 6 - 5 = 5: 165; Defend+ 8+4 = 12 - 4 = 8; Weak 5+2-1 = 6, Poison 6.
    /// T3: Poison 6: 159; blocks 12 + 9 = 21 - 4 = 17; the bot's 5 block is untouched.
    /// </summary>
    public static readonly Want[] Silent =
    {
        new(1, MyHp: 200, OppHp: 177, MyBlock: 20, MyDex: 4, OppWeak: 5, OppPoison: 7),
        new(2, MyHp: 200, OppHp: 165, MyBlock: 8, OppWeak: 6, OppPoison: 6),
        new(3, MyHp: 200, OppHp: 159, MyBlock: 17, OppBlock: 5, OppWeak: 5, OppPoison: 5),
    };

    /// <summary>Zap+'s orb damage joins the opponent's HP, so only what the orbs do not touch is checked. Defend+ 8 - 6 = 2; Defend 5 lets 1 through; Defend+ and Defend: 13 - 6 = 7. Beam Cell+ Vulnerable 2, 1 after a tick.</summary>
    public static readonly Want[] Defect =
    {
        new(1, MyHp: 200, MyBlock: 2, OppVuln: 2),
        new(2, MyHp: 199, MyBlock: 0, OppVuln: 1),
        new(3, MyHp: 199, MyBlock: 7, OppVuln: 0),
    };

    /// <summary>
    /// Osty comes with the starter relic, one HP a turn: a hit that gets past the block first hits Osty.
    /// T1: Defend+ 8 - 6 = 2. Strike+ 9 - 5 = 4: 196; Scourge Doom 13. T2: Countdown+ adds Doom 9 at the start: 22; Fear+ 8 - 5 = 3: 193, Vulnerable 2; Defend 5 - 6: the 1 left over hits Osty.
    /// T3: Doom 31; Vulnerable 1: Strike 6*1.5 = 9 - 5 = 4: 189; Defend+ 8 - 6 = 2.
    /// </summary>
    public static readonly Want[] Necro =
    {
        new(1, MyHp: 200, OppHp: 196, MyBlock: 2, OppDoom: 13),
        new(2, MyHp: 200, OppHp: 193, MyBlock: 0, OppDoom: 22, OppVuln: 2),
        new(3, MyHp: 200, OppHp: 189, MyBlock: 2, OppDoom: 31, OppVuln: 1),
    };

    /// <summary>Vajra: Strength 1. T1: Strike+ 10 + Kingly Punch+ 11 = 21 - 5 = 16: 184; Defend+ 8 - 6 = 2. T2: 7 + 9 = 16 - 5: 173. T3: Strike 7 - 5 = 2: 171; blocks 10 - 6 = 4.</summary>
    public static readonly Want[] Regent =
    {
        new(1, MyHp: 200, OppHp: 184, MyBlock: 2, MyStr: 1),
        new(2, MyHp: 200, OppHp: 173, MyBlock: 2),
        new(3, MyHp: 200, OppHp: 171, MyBlock: 4),
    };

    /// <summary>
    /// T1: Block Potion 12 - 6 = 6; Strength Potion 2; Fire Potion 20 first into the 5 block = 15, then two Strikes (6+2) = 16: 169.
    /// T2: Vulnerable Potion 3, then Strike 8*1.5 = 12 - 5 = 7: 162; no block, so the Strike costs me 6.
    /// </summary>
    public static readonly Want[] Potions =
    {
        new(1, MyHp: 200, OppHp: 169, MyBlock: 6, MyStr: 2),
        new(2, MyHp: 194, OppHp: 162, OppVuln: 3),
    };

    /// <summary>
    /// Time's Up deals the Doom the target has when it is played. T1: No Escape Doom 10, then Time's Up 10 - 5 block = 5: 195. T2: No Escape 10 + 5 per 10 Doom = 15: Doom 25, Time's Up 25 - 5 = 20: 175.
    /// Osty (1 HP a turn) soaks 1 of the bot's Strike: I lose 5 a turn.
    /// </summary>
    public static readonly Want[] CalcNecro =
    {
        new(1, MyHp: 195, OppHp: 195, OppDoom: 10),
        new(2, MyHp: 190, OppHp: 175, OppDoom: 25),
    };

    /// <summary>
    /// Bash 8 (Vulnerable 2), Bully 4+2*2 = 8 (x1.5 = 12), Uppercut 13 (x1.5 = 19, Weak 1, Vulnerable 1 more), Rend 10 + 5 per debuff (Weak, Vulnerable) = 20 (x1.5 = 30).
    /// 8+12+19+30 = 69 - 5 block = 64: 136. Vulnerable 3, Weak 1. No block of mine: the Strike costs 6.
    /// </summary>
    public static readonly Want[] CalcIronclad = { new(1, MyHp: 194, OppHp: 136, OppVuln: 3, OppWeak: 1) };

    /// <summary>Deadly Poison 5: nothing on turn 1 but the Poison; the tick (5, then 4) lands at the start of turns 2 and 3, and the bot's Defend does not stop it. I lose 6 a turn.</summary>
    public static readonly Want[] PoisonOnce =
    {
        new(1, MyHp: 194, OppHp: 200, OppPoison: 5),
        new(2, MyHp: 188, OppHp: 195, OppPoison: 4),
        new(3, MyHp: 182, OppHp: 191, OppPoison: 3),
    };
}
