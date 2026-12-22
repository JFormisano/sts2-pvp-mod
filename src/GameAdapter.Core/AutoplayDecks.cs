using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

/// <summary>
/// Scripted scenarios with real cards, relics and potions (docs/autoplay.md, "Real decks"). Each one fixes the hand of every turn, so the
/// numbers a duel must reach can be worked out from the card values alone; the unit tests run the same script through DuelCore
/// (tests/GameAdapter.Core.Tests/ScenarioSimTests.cs). A "+" after a card id means the upgraded card.
/// Every opponent here is the test bot: each turn it plays a Strike (6) and a Defend (5 block).
/// </summary>
public static class AutoplayDecks
{
    private static string[] Ids(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    /// <summary>Give these cards, then play all of them in this order.</summary>
    private static ScriptTurn Hand(string cards) => new(Ids(cards), Ids(cards));
    /// <summary>Give <paramref name="give"/>, play <paramref name="play"/> (cards and potions) in this order.</summary>
    private static ScriptTurn Turn(string give, string play) => new(Ids(give), Ids(play));
    private static ScriptTurn[] Passes(int n) => Enumerable.Repeat(ScriptTurn.Pass, n).ToArray();

    public static readonly AutoplayScenario[] All =
    {
        // ---- A realistic mid-run deck for each character, with relics and upgrades ----------------------------------------------
        new AutoplayScenario("deck-ironclad", "Ironclad mid-run: Vajra, Bag of Marbles, Anchor; upgraded Inflame, Defend, Shrug It Off, Bash, Strike and Twin Strike on turn 1, then Uppercut, Iron Wave and Thunderclap, then Flame Barrier", 200, Array.Empty<string>(), null)
        {
            StartRelics = new[] { "VAJRA", "BAG_OF_MARBLES", "ANCHOR" },
            Script = new[]
            {
                Hand("INFLAME+ DEFEND_IRONCLAD+ SHRUG_IT_OFF+ BASH+ STRIKE_IRONCLAD+ TWIN_STRIKE+"),
                Hand("UPPERCUT IRON_WAVE+ THUNDERCLAP+"),
                Hand("FLAME_BARRIER+ STRIKE_IRONCLAD STRIKE_IRONCLAD"),
            },
            Verify = r => AutoplayChecks.Expect(r, DeckWants.Ironclad),
        },
        new AutoplayScenario("deck-silent", "Silent mid-run: Oddly Smooth Stone and Red Mask; upgraded Footwork, Defend, Leg Sweep, Neutralize, Deadly Poison, Backstab and Strike on turn 1, then Poison ticks", 200, Array.Empty<string>(), null)
        {
            Character = "SILENT", StartRelics = new[] { "ODDLY_SMOOTH_STONE", "RED_MASK" },
            Script = new[]
            {
                Hand("FOOTWORK+ DEFEND_SILENT+ LEG_SWEEP+ NEUTRALIZE+ DEADLY_POISON+ BACKSTAB+ STRIKE_SILENT+"),
                Hand("DEFEND_SILENT+ NEUTRALIZE+ STRIKE_SILENT"),
                Hand("DEFEND_SILENT+ DEFEND_SILENT"),
            },
            Verify = r => AutoplayChecks.Expect(r, DeckWants.Silent),
        },
        new AutoplayScenario("deck-defect", "Defect mid-run: Cracked Core removed so the only orb comes from Zap, Zap, Chill, upgraded Defend, Strike and Beam Cell, then Dualcast", 200, Array.Empty<string>(), null)
        {
            Character = "DEFECT", RemoveRelics = new[] { "CRACKED_CORE" },
            Script = new[]
            {
                Hand("ZAP+ DEFEND_DEFECT+ STRIKE_DEFECT+ BEAM_CELL+"),
                Hand("DUALCAST DEFEND_DEFECT STRIKE_DEFECT"),
                Hand("DEFEND_DEFECT+ DEFEND_DEFECT"),
            },
            Verify = r => AutoplayChecks.Expect(r, DeckWants.Defect),
        },
        new AutoplayScenario("deck-necro", "Necrobinder mid-run (Osty from the starter relic): upgraded Defend and Strike, Scourge, Countdown, then an upgraded Fear", 200, Array.Empty<string>(), null)
        {
            Character = "NECROBINDER",
            Script = new[]
            {
                Hand("DEFEND_NECROBINDER+ STRIKE_NECROBINDER+ SCOURGE COUNTDOWN+"),
                Hand("FEAR+ DEFEND_NECROBINDER"),
                Hand("DEFEND_NECROBINDER+ STRIKE_NECROBINDER"),
            },
            Verify = r => AutoplayChecks.Expect(r, DeckWants.Necro),
        },
        new AutoplayScenario("deck-regent", "Regent mid-run: Strength from Vajra, upgraded Strike, Defend and Kingly Punch, then Falling Star's debuffs", 200, Array.Empty<string>(), null)
        {
            Character = "REGENT", StartRelics = new[] { "VAJRA" },
            Script = new[]
            {
                Hand("STRIKE_REGENT+ DEFEND_REGENT+ KINGLY_PUNCH+"),
                Hand("STRIKE_REGENT DEFEND_REGENT+ KINGLY_PUNCH"),
                Hand("DEFEND_REGENT DEFEND_REGENT STRIKE_REGENT"),
            },
            Verify = r => AutoplayChecks.Expect(r, DeckWants.Regent),
        },

        // ---- Potions ------------------------------------------------------------------------------------------------------------
        new AutoplayScenario("potions", "Block, Strength and Fire potions, then Strikes on turn 1; a Vulnerable potion given and used with a Strike on turn 2 (potions are free, queued in play order)", 200, new[] { "BLOCK_POTION", "STRENGTH_POTION", "FIRE_POTION" }, null)
        {
            Script = new[]
            {
                Turn("STRIKE_IRONCLAD STRIKE_IRONCLAD", "BLOCK_POTION STRENGTH_POTION FIRE_POTION STRIKE_IRONCLAD STRIKE_IRONCLAD"),
                new ScriptTurn(Ids("STRIKE_IRONCLAD"), Ids("VULNERABLE_POTION STRIKE_IRONCLAD")) { GivePotions = new[] { "VULNERABLE_POTION" } },
            },
            Verify = r => AutoplayChecks.Expect(r, DeckWants.Potions),
        },
        new AutoplayScenario("ambergris", "Defect with an Ambergris potion: Zap and the potion on turn 1 give an extra turn right after it (turn 2); in a network duel the opponent's orbs must show during it", 200, new[] { "AMBERGRIS" }, null)
        {
            Character = "DEFECT",
            Script = new[] { Turn("ZAP", "ZAP AMBERGRIS"), Turn("ZAP", "ZAP"), ScriptTurn.Pass },
            Verify = AutoplayChecks.Ambergris,
        },

        // ---- Calculated cards, cards that play cards, triggers outside a play ----------------------------------------------------------
        new AutoplayScenario("calc-necro", "Necrobinder: No Escape then Time's Up, on turn 1 (Doom 10) and turn 2 (Doom 25): Time's Up deals the Doom the target has when it resolves", 200, Array.Empty<string>(), null)
        {
            Character = "NECROBINDER",
            Script = new[] { Hand("NO_ESCAPE TIMES_UP"), Hand("NO_ESCAPE TIMES_UP") },
            Verify = r => AutoplayChecks.Expect(r, DeckWants.CalcNecro),
        },
        new AutoplayScenario("calc-ironclad", "Ironclad: Bash, Bully (4 + 2 per Vulnerable), Uppercut, Rend (10 + 5 per debuff); the numbers are what the opponent has when each card resolves", 200, Array.Empty<string>(), null)
        {
            Script = new[] { Hand("BASH BULLY UPPERCUT REND") },
            Verify = r => AutoplayChecks.Expect(r, DeckWants.CalcIronclad),
        },
        new AutoplayScenario("nested", "Ironclad: a Strike+ is put on top of the draw pile and Havoc plays it; both plays must be queued and the Strike's 9 damage counted once", 200, Array.Empty<string>(), null)
        {
            Script = new[] { new ScriptTurn(Ids("HAVOC"), Ids("HAVOC")) { TopOfDraw = new[] { "STRIKE_IRONCLAD+" } } },
            Verify = AutoplayChecks.Nested,
        },
        new AutoplayScenario("outside-abacus", "Ironclad with The Abacus: the draw pile runs out and is shuffled at the start of a later turn; the 6 block comes from a hook outside any card and must absorb that turn's Strike", 200, Array.Empty<string>(), null)
        {
            StartRelics = new[] { "THE_ABACUS" }, Script = Passes(4), Verify = AutoplayChecks.Abacus,
        },
        new AutoplayScenario("outside-ethereal", "Necrobinder with Charon's Ashes: an unplayed Ethereal Lethality is exhausted at the end of turn 1, outside any card; the 3 damage must be queued (it takes the bot's Defend block down from 5 to 2)", 200, Array.Empty<string>(), null)
        {
            Character = "NECROBINDER", StartRelics = new[] { "CHARONS_ASHES" },
            Script = new[] { new ScriptTurn(Ids("LETHALITY"), Array.Empty<string>()) },
            Verify = AutoplayChecks.Ethereal,
        },

        // ---- One-offs ---------------------------------------------------------------------------------------------------------------
        new AutoplayScenario("lizard", "12 HP each with Lizard Tail and only End turn: the first lethal Strike leaves 6 HP, the next kills; afterwards the real relic must be marked used", 12, Array.Empty<string>(), DuelOutcome.Player1Wins)
        {
            StartRelics = new[] { "LIZARD_TAIL" }, Script = Passes(3), Verify = AutoplayChecks.Lizard,
        },
        new AutoplayScenario("stonecalendar", "45 HP each with Stone Calendar and only End turn: its 52 damage on turn 7 (5 into the bot's block, 47 into its HP) kills the opponent through the duel, with turn 7 resolved, not by the game ahead of it", 45, Array.Empty<string>(), DuelOutcome.Player0Wins)
        {
            StartRelics = new[] { "STONE_CALENDAR" }, Script = Passes(7), Verify = AutoplayChecks.StoneCalendar,
        },
        new AutoplayScenario("beltbuckle", "Silent with Belt Buckle and no potion: Defend then Alchemize (it gives a potion) on turn 1, then Defend on turn 2; the Buckle's 2 Dexterity lasts that one turn only", 200, Array.Empty<string>(), null)
        {
            Character = "SILENT", StartRelics = new[] { "BELT_BUCKLE" },
            Script = new[] { Hand("DEFEND_SILENT ALCHEMIZE"), Hand("DEFEND_SILENT") },
            Verify = AutoplayChecks.BeltBuckle,
        },
        new AutoplayScenario("poisononce", "Silent: one Deadly Poison, then only End turn; each tick counts once", 200, Array.Empty<string>(), null)
        {
            Character = "SILENT", Script = new[] { Hand("DEADLY_POISON"), ScriptTurn.Pass, ScriptTurn.Pass },
            Verify = r => AutoplayChecks.Expect(r, DeckWants.PoisonOnce),
        },
        new AutoplayScenario("doomonce", "Necrobinder, 40 HP each: three No Escapes (Doom 10, 25, 45); Doom kills the opponent once, at the end of turn 3", 40, Array.Empty<string>(), DuelOutcome.Player0Wins)
        {
            Character = "NECROBINDER", Script = new[] { Hand("NO_ESCAPE"), Hand("NO_ESCAPE"), Hand("NO_ESCAPE") },
            Verify = AutoplayChecks.DoomOnce,
        },

        // ---- Fixes since the first run: damage dealt, Belt Buckle, fresh Osty, earlier damage, Centennial Puzzle ----------------------------
        new AutoplayScenario("dealt-necro", "Necrobinder: Blight Strike+ then (turn 2) Fear and Blight Strike: its Doom equals the damage it dealt, block and Vulnerable included", 200, Array.Empty<string>(), null)
        {
            Character = "NECROBINDER", Script = new[] { Hand("BLIGHT_STRIKE+"), Hand("FEAR BLIGHT_STRIKE") },
            Verify = r => AutoplayChecks.Expect(r, DeckWants.DealtNecro),
        },
        new AutoplayScenario("dealt-ironclad", "Ironclad with Vajra: Fisticuffs gives block equal to the damage it dealt (turn 1), after a Bash so it hits a Vulnerable target (turn 2), upgraded (turn 3)", 200, Array.Empty<string>(), null)
        {
            StartRelics = new[] { "VAJRA" }, Script = new[] { Hand("FISTICUFFS"), Hand("BASH FISTICUFFS"), Hand("FISTICUFFS+") },
            Verify = r => AutoplayChecks.Expect(r, DeckWants.DealtIronclad),
        },
        new AutoplayScenario("buckle-last-potion", "Silent with Belt Buckle and one potion: Defend, drink the last potion (Strength Potion), Defend, Strike: the Buckle's 2 Dexterity counts for the second Defend; turn 2 Defend gets it too", 200, new[] { "STRENGTH_POTION" }, null)
        {
            Character = "SILENT", StartRelics = new[] { "BELT_BUCKLE" },
            Script = new[] { Turn("DEFEND_SILENT DEFEND_SILENT STRIKE_SILENT", "DEFEND_SILENT STRENGTH_POTION DEFEND_SILENT STRIKE_SILENT"), Hand("DEFEND_SILENT") },
            Verify = r => AutoplayChecks.Expect(r, DeckWants.BuckleLast),
        },
        new AutoplayScenario("osty-fresh", "Necrobinder with Phylactery Unbound instead of Bound Phylactery, only End turn: Osty starts the duel with 7 HP (5 + 2), soaks the Strikes and is summoned again with 2 each turn", 200, Array.Empty<string>(), null)
        {
            Character = "NECROBINDER", StartRelics = new[] { "PHYLACTERY_UNBOUND" }, RemoveRelics = new[] { "BOUND_PHYLACTERY" }, Script = Passes(3),
            Verify = r => AutoplayChecks.Expect(r, DeckWants.OstyFresh),
        },
        new AutoplayScenario("earlier-damage", "Ironclad: only End turn (the Strike costs HP), then Spite and Tear Asunder, then Bloodletting, Spite and Tear Asunder: cards that count HP lost count it as in the base game", 200, Array.Empty<string>(), null)
        {
            Script = new[] { ScriptTurn.Pass, Hand("SPITE TEAR_ASUNDER"), Hand("BLOODLETTING SPITE TEAR_ASUNDER") },
            Verify = r => AutoplayChecks.Expect(r, DeckWants.EarlierDamage),
        },
        new AutoplayScenario("beat-into-shape", "Regent: Strike, Beat Into Shape (Forge 5 + 5 per earlier hit this turn), then the Sovereign Blade it forged", 200, Array.Empty<string>(), null)
        {
            Character = "REGENT", Script = new[] { Turn("STRIKE_REGENT BEAT_INTO_SHAPE", "STRIKE_REGENT BEAT_INTO_SHAPE SOVEREIGN_BLADE") },
            Verify = r => AutoplayChecks.Expect(r, DeckWants.BeatIntoShape),
        },
        new AutoplayScenario("puzzle-self", "Ironclad with Centennial Puzzle: two Bloodlettings; the first HP loss draws 3 cards at once, the second none", 200, Array.Empty<string>(), null)
        {
            StartRelics = new[] { "CENTENNIAL_PUZZLE" }, Script = new[] { Hand("BLOODLETTING BLOODLETTING"), ScriptTurn.Pass }, Verify = AutoplayChecks.PuzzleSelf,
        },
        new AutoplayScenario("puzzle-enemy", "Ironclad with Centennial Puzzle and only End turn: the opponent's Strike is the first HP loss, so 3 cards are drawn during its turn and are still in hand when turn 2 opens (8 cards), and not again in turn 3", 200, Array.Empty<string>(), null)
        {
            StartRelics = new[] { "CENTENNIAL_PUZZLE" }, Script = Passes(3), Verify = AutoplayChecks.PuzzleEnemy,
        },
        new AutoplayScenario("kusarigama-bodyslam", "Ironclad with Kusarigama: Body Slam is the third Attack of the turn, so the opponent takes your Block as Body Slam damage plus Kusarigama's unpowered 6; turn 2 with Strength", 200, Array.Empty<string>(), null)
        {
            StartRelics = new[] { "KUSARIGAMA" },
            Script = new[] { Hand("DEFEND_IRONCLAD DEFEND_IRONCLAD STRIKE_IRONCLAD STRIKE_IRONCLAD BODY_SLAM"), Hand("INFLAME DEFEND_IRONCLAD STRIKE_IRONCLAD STRIKE_IRONCLAD BODY_SLAM") },
            Verify = r => AutoplayChecks.Expect(r, DeckWants.KusarigamaBodySlam),
        },
    };
}
