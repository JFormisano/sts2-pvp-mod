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
    /// Oddly Smooth Stone: Dexterity 1; Footwork+ 3 more, and as in the base game it counts for the block played after it: Dexterity 4 for the rest.
    /// T1: Defend+ 8+4 and Leg Sweep+ 14+4 = 30, minus the Strike weakened by Red Mask to 4 = 26. Attacks: Neutralize+ 4, Backstab+ 15, Strike+ 9 = 28 - 5 = 23: 177. Poison 7; Weak 1+3+2 less one tick = 5.
    /// T2: Poison ticks 7 (block does not stop it), then Neutralize+ 4 + Strike 6 - 5 = 5: 165; Defend+ 8+4 = 12 - 4 = 8; Weak 5+2-1 = 6, Poison 6.
    /// T3: Poison 6: 159; blocks 12 + 9 = 21 - 4 = 17; the bot's 5 block is untouched.
    /// </summary>
    public static readonly Want[] Silent =
    {
        new(1, MyHp: 200, OppHp: 177, MyBlock: 26, MyDex: 4, OppWeak: 5, OppPoison: 7),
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

    /// <summary>
    /// Blight Strike+ (10): the bot's Defend takes 5 and 5 gets through, so it dealt 10 and gives Doom 10: Doom 10, opponent 195. Osty (1 HP, fresh each turn) soaks 1 of the Strike: I lose 5.
    /// T2: Fear 7 (5 into the block, 2 HP) puts Vulnerable on, then Blight Strike (8 x 1.5 = 12, all HP) gives Doom 12: Doom 22, opponent 195 - 2 - 12 = 181.
    /// </summary>
    public static readonly Want[] DealtNecro =
    {
        new(1, MyHp: 195, OppHp: 195, OppDoom: 10),
        new(2, MyHp: 190, OppHp: 181, OppDoom: 22, OppVuln: 1),
    };

    /// <summary>
    /// Vajra (+1). Fisticuffs 7+1 = 8: 5 into the bot's block, 3 into its HP: block 8 for me, the Strike takes 6: 2 left, opponent 197.
    /// T2: Bash 9 (5 block, 4 HP) puts Vulnerable 2 on, Fisticuffs (7+1)*1.5 = 12 (all HP) gives block 12, minus 6 = 6: opponent 197 - 4 - 12 = 181.
    /// T3: Fisticuffs+ (9+1)*1.5 = 15 (5 into the block, 10 HP) gives block 15, minus 6 = 9: opponent 171; Vulnerable 2 less one tick = 1.
    /// </summary>
    public static readonly Want[] DealtIronclad =
    {
        new(1, MyHp: 200, MyBlock: 2, MyStr: 1, OppHp: 197),
        new(2, MyHp: 200, MyBlock: 6, OppHp: 181, OppVuln: 2),
        new(3, MyHp: 200, MyBlock: 9, OppHp: 171, OppVuln: 1),
    };

    /// <summary>
    /// Belt Buckle with one potion held: no Dexterity yet. Defend 5, then the last potion (Strength 2) is drunk and the Buckle gives its 2 Dexterity at once: Defend 5+2 = 7, Strike 6+2 = 8.
    /// Block 5 + 7 = 12 minus the Strike 6 = 6; the Strike takes 5 of the bot's block and 3 HP: 197. Turn 2 (no potion left): Defend 5+2 = 7, minus 6 = 1.
    /// </summary>
    public static readonly Want[] BuckleLast =
    {
        new(1, MyHp: 200, MyBlock: 6, MyStr: 2, OppHp: 197),
        new(2, MyHp: 200, MyBlock: 1, MyStr: 2, OppHp: 197),
    };

    /// <summary>
    /// Phylactery Unbound: Osty 5 at combat start and 2 more at the start of turn 1: 7. The Strike (6, no block) lands on Osty: 1 left, I lose nothing.
    /// T2: Osty 1+2 = 3: the Strike kills him and 3 gets through: 197. T3: a new Osty with 2: 4 gets through: 193.
    /// </summary>
    public static readonly Want[] OstyFresh =
    {
        new(1, MyHp: 200, MyOsty: 1),
        new(2, MyHp: 197, MyOsty: 0),
        new(3, MyHp: 193, MyOsty: 0),
    };

    /// <summary>
    /// T1: only End turn: the Strike costs me HP (194), which Tear Asunder (one more hit for every time I lost HP this combat) counts later; it is not "this turn" for Spite in turn 2.
    /// T2: Spite 1 hit (5), Tear Asunder 1+1 = 2 hits (10): 15 - 5 block = 10: 190; me 188.
    /// T3: Bloodletting costs 3 HP at once, so Spite hits twice (10) and Tear Asunder 1+3 = 4 times (20): 30 - 5 = 25: 165; me 188 - 3 - 6 = 179.
    /// </summary>
    public static readonly Want[] EarlierDamage =
    {
        new(1, MyHp: 194, OppHp: 200),
        new(2, MyHp: 188, OppHp: 190),
        new(3, MyHp: 179, OppHp: 165),
    };

    /// <summary>
    /// Strike 6, then Beat Into Shape 5 and Forge 5 + 5 per earlier hit this turn = 10, then Sovereign Blade 10 + 10 = 20: 31 - 5 block = 26: 174; the Strike costs me 6.
    /// </summary>
    public static readonly Want[] BeatIntoShape = { new(1, MyHp: 194, OppHp: 174) };

    /// <summary>
    /// T1: Defend x2 = block 10; Strike 6, Strike 6, Body Slam (the third Attack) = my Block 10, and Kusarigama's unpowered 6 after it: 6+6+10+6 = 28, 5 into the bot's block: 177.
    /// The bot's Strike takes 6 of my 10 block: 4 left.
    /// T2: Inflame +2; Defend 5; Strike 8, Strike 8, Body Slam 5 + 2 Strength = 7, Kusarigama 6: 29 - 5 = 24: 153. My block 5 against the Strike: 1 gets through: 199.
    /// </summary>
    public static readonly Want[] KusarigamaBodySlam =
    {
        new(1, MyHp: 200, MyBlock: 4, OppHp: 177),
        new(2, MyHp: 199, MyBlock: 0, MyStr: 2, OppHp: 153),
    };
}
