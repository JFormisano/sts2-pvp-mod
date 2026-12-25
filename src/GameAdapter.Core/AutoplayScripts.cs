using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

public enum StepKind { Card, Potion, EndTurn, WaitForTimer }

public sealed record AutoStep(StepKind Kind, string Id = "");

public sealed record HandCard(string Id, int Cost);

/// <summary>A scripted, click-free duel for unattended checks. Pure data and rules: the game layer only executes the steps.</summary>
public sealed record AutoplayScenario(string Name, string Description, int Hp, string[] StartPotions, DuelOutcome? ExpectedOutcome)
{
    /// <summary>Relic ids (e.g. ANCHOR) granted before the fight, so they are held when turn 1 begins.</summary>
    public string[] StartRelics { get; init; } = Array.Empty<string>();
    /// <summary>IRONCLAD (default) or any other character id.</summary>
    public string Character { get; init; } = "IRONCLAD";
    /// <summary>Card ids generated into the hand on turn 1 (so a scenario can test cards the starter deck lacks).</summary>
    public string[] StartCards { get; init; } = Array.Empty<string>();
    /// <summary>Extra energy given on turn 1 so every generated card can be played.</summary>
    public int BonusEnergy { get; init; }
    /// <summary>Scripted turns. The run passes or fails on <see cref="Verify"/> once the last one resolves or the duel ends.</summary>
    public ScriptTurn[]? Script { get; init; }
    public Func<RunRecord, string?>? Verify { get; init; }
    /// <summary>Starter relics taken away before the fight.</summary>
    public string[] RemoveRelics { get; init; } = Array.Empty<string>();
    /// <summary>The bot's character, for a bot duel. Null leaves STS2PVP_OPPONENT_CHARACTER as it is.</summary>
    public string? OpponentCharacter { get; init; }
    /// <summary>Scripted cards that take an enemy target are aimed at the opponent's Osty.</summary>
    public bool AimAtOsty { get; init; }
    /// <summary>The bot duel's opponent also summons a 5 HP Osty on this turn.</summary>
    public int BotSummonsOnTurn { get; init; }
    /// <summary>
    /// Set for the held-display check: the damage total each turn must show. The game layer then also watches what the health bars
    /// and power icons draw while each turn is planned.
    /// </summary>
    public int[]? HeldDamage { get; init; }
    /// <summary>On turn 2 the game layer walks the opponent's played list and takes screenshots of it.</summary>
    public bool ShowsPlayedList { get; init; }
    /// <summary>Strength the bot gets as turn 1 ends, so that it starts turn 2 with it.</summary>
    public int BotStrength { get; init; }
}

public sealed record AutoVerdict(bool Pass, string Reason);

public static class AutoplayScripts
{
    private static ScriptTurn Turn(string give, string play, int poison = 0) =>
        new(give.Split(' ', StringSplitOptions.RemoveEmptyEntries), play.Split(' ', StringSplitOptions.RemoveEmptyEntries), poison);

    /// <summary>Give these, then play all of them in this order.</summary>
    private static ScriptTurn All_(string cards) => Turn(cards, cards);

    private static readonly ScriptTurn Guard = All_("DEFEND_DEFECT DEFEND_DEFECT");

    private static ScriptTurn[] Passes(int n) => Enumerable.Repeat(ScriptTurn.Pass, n).ToArray();

    private static readonly AutoplayScenario[] Scripted =
    {
        new AutoplayScenario("stacks", "Vicious, two Bashes and two Inflames on turn 1, the same again on turn 2 (the opponent already Vulnerable)", 200, Array.Empty<string>(), null)
        {
            Verify = AutoplayChecks.Stacks,
            // The Defend gives the other side the bot's 5 block in a two-copy run too, so the numbers are the same in both runs.
            Script = new[] { All_("VICIOUS BASH BASH INFLAME INFLAME DEFEND_IRONCLAD"), All_("BASH BASH INFLAME INFLAME") },
        },
        new AutoplayScenario("orbpowers", "All nine Defect orb power cards, then turns for their hooks to run", 300, Array.Empty<string>(), null)
        {
            Character = "DEFECT", Verify = AutoplayChecks.OrbPowers,
            Script = new[]
            {
                All_("STORM THUNDER LOOP HAILSTORM CHILL"),
                All_("COOLANT SPINNER TRASH_TO_TREASURE TURBO CONSUMING_SHADOW"),
                All_("LIGHTNING_ROD DUALCAST"),
            }.Concat(Passes(3)).ToArray(),
        },
        new AutoplayScenario("metronome", "Defect with Metronome channels seven orbs", 200, Array.Empty<string>(), null)
        {
            Character = "DEFECT", StartRelics = new[] { "METRONOME" }, Verify = AutoplayChecks.Metronome,
            Script = new[] { All_("ZAP ZAP ZAP ZAP ZAP"), All_("ZAP ZAP ZAP") },
        },
        new AutoplayScenario("emotionchip", "Defect with Emotion Chip: hit on turn 1, then blocking, with one Poison tick at turn 4", 200, Array.Empty<string>(), null)
        {
            Character = "DEFECT", StartRelics = new[] { "EMOTION_CHIP" }, Verify = AutoplayChecks.EmotionChip,
            Script = new[] { ScriptTurn.Pass, Guard, Guard with { Poison = 1 }, Guard, Guard, Guard },
        },
        new AutoplayScenario("redskull", "Red Skull: drop to half HP, heal above it with a Blood Potion, Strike twice", 40, new[] { "BLOOD_POTION" }, null)
        {
            StartRelics = new[] { "RED_SKULL" }, Verify = AutoplayChecks.RedSkull,
            // The Strikes of turns 1-4 are what takes another copy down to half HP: without them neither side would be hurt.
            Script = Enumerable.Repeat(All_("STRIKE_IRONCLAD"), 4).Append(Turn("STRIKE_IRONCLAD STRIKE_IRONCLAD", "BLOOD_POTION STRIKE_IRONCLAD STRIKE_IRONCLAD")).ToArray(),
        },
        new AutoplayScenario("infused", "Defect with Infused Core for three turns; run as host and join to compare the opponent's orb label", 200, Array.Empty<string>(), null)
        {
            Character = "DEFECT", StartRelics = new[] { "INFUSED_CORE" }, RemoveRelics = new[] { "CRACKED_CORE" }, Verify = AutoplayChecks.InfusedCore,
            Script = Passes(3),
        },
        new AutoplayScenario("readout", "For screenshots of the power icons and the opponent's list: Bronze Scales, Gorget and Akabeko, attacking until the bot dies", 30, Array.Empty<string>(), DuelOutcome.Player0Wins)
            { StartRelics = new[] { "BRONZE_SCALES", "GORGET", "AKABEKO" } },
        new AutoplayScenario("opponent", "For screenshots of the opponent's character: one passed turn. Set STS2PVP_OPPONENT_CHARACTER", 200, Array.Empty<string>(), null)
            { Script = Passes(1), Verify = _ => null },
        new AutoplayScenario("aimosty", "Two Strikes aimed at the opponent's Osty: he takes them past the bot's block and the bot takes nothing", 200, Array.Empty<string>(), null)
        {
            OpponentCharacter = "NECROBINDER", AimAtOsty = true, Verify = AutoplayChecks.AimOsty,
            Script = new[] { All_("STRIKE_IRONCLAD STRIKE_IRONCLAD") },
        },
        new AutoplayScenario("ostytank", "Strikes aimed at the player while their Osty lives: Osty takes them, in planning and when the turn resolves", 200, Array.Empty<string>(), null)
        {
            OpponentCharacter = "NECROBINDER", Verify = AutoplayChecks.OstyTank,
            Script = new[] { All_("STRIKE_IRONCLAD"), All_("STRIKE_IRONCLAD STRIKE_IRONCLAD STRIKE_IRONCLAD") },
        },
        new AutoplayScenario("ostycycle", "The opponent's Osty is killed, summoned again and killed again, each time while the turn resolves", 200, Array.Empty<string>(), null)
        {
            OpponentCharacter = "NECROBINDER", AimAtOsty = true, BotSummonsOnTurn = 2, Verify = AutoplayChecks.OstyCycle,
            Script = new[] { All_("STRIKE_IRONCLAD STRIKE_IRONCLAD STRIKE_IRONCLAD"), ScriptTurn.Pass, All_("STRIKE_IRONCLAD STRIKE_IRONCLAD"), ScriptTurn.Pass },
        },
        // Turn 1: Bash 8 (+2 Vulnerable), Bully (4 + 2x2) x1.5 = 12, Dismantle 12 twice = 24, No Escape 10 Doom,
        // Time's Up 10 x1.5 = 15, Rend (10 + 5 x 3 debuffs) x1.5 = 37: 96. Turn 2: Strike 6 x1.5 = 9.
        new AutoplayScenario("heldpreview", "Single run only. Bars and icons hold still while a turn is planned, with the damage total, block number and faded icons beside them; screenshots after every card (set STS2PVP_SHOTS)", 200, Array.Empty<string>(), null)
        {
            Character = "DEFECT", StartRelics = new[] { "CLOAK_CLASP" }, RemoveRelics = new[] { "CRACKED_CORE" }, OpponentCharacter = "NECROBINDER",
            HeldDamage = new[] { 96, 9 }, BotStrength = 9, Verify = r => r.Mismatches.FirstOrDefault(),
            Script = new[]
            {
                All_("STONE_ARMOR CHILL DEFEND_DEFECT BASH BULLY DISMANTLE DEADLY_POISON NO_ESCAPE TIMES_UP REND"),
                All_("DARK_SHACKLES STRIKE_DEFECT"),
            },
        },
        // Net only: the bot's cards carry no card id, so they have no card to show.
        new AutoplayScenario("playedlist", "Two copies only. Turn 1 plays a potion and cards that make more lines than the tablet holds; turn 2 walks the list with screenshots, then again under a long relic row (set STS2PVP_SHOTS)", 200, new[] { "FIRE_POTION" }, null)
        {
            ShowsPlayedList = true, Verify = r => r.Mismatches.FirstOrDefault(),
            Script = new[]
            {
                new ScriptTurn(
                    "STRIKE_IRONCLAD STRIKE_IRONCLAD STRIKE_IRONCLAD DEFEND_IRONCLAD+ BASH INFLAME SHRUG_IT_OFF DEFEND_IRONCLAD STRIKE_IRONCLAD+".Split(' '),
                    "STRIKE_IRONCLAD STRIKE_IRONCLAD STRIKE_IRONCLAD DEFEND_IRONCLAD+ FIRE_POTION BASH INFLAME SHRUG_IT_OFF DEFEND_IRONCLAD STRIKE_IRONCLAD+".Split(' '), 0),
                ScriptTurn.Pass,
            },
        },
        new AutoplayScenario("ostydebuffs", "Random and all-enemy cards against an opponent with Osty: every debuff and hit goes to the player", 200, Array.Empty<string>(), null)
        {
            OpponentCharacter = "NECROBINDER", Verify = AutoplayChecks.OstyDebuffs,
            Script = new[] { All_("BOUNCING_FLASK THUNDERCLAP SWORD_BOOMERANG") },
        },
    };

    public static readonly IReadOnlyList<AutoplayScenario> All = new AutoplayScenario[]
    {
        new AutoplayScenario("win", "Attack every turn against the Strike+Defend bot", 20, Array.Empty<string>(), DuelOutcome.Player0Wins),
        new AutoplayScenario("loss", "Only end turn; the bot kills you", 20, Array.Empty<string>(), DuelOutcome.Player1Wins),
        new AutoplayScenario("draw", "6 HP each; Bash+Strike kills the bot on the turn its Strike kills you", 6, Array.Empty<string>(), DuelOutcome.Draw),
        new AutoplayScenario("sudden", "Defend only until sudden death (turn 15+) ends it", 40, Array.Empty<string>(), null),
        new AutoplayScenario("timer", "Play one Strike, then let the 120 s planning timer end turn 1; then attack", 20, Array.Empty<string>(), null),
        new AutoplayScenario("idletimeout", "Do nothing on turns 1 and 2 so the planning timer ends both with no card choice open; then attack", 20, Array.Empty<string>(), null) { Character = "SILENT" },
        new AutoplayScenario("choicetimeout", "Play Survivor on turn 1 and leave its discard unanswered until the timer answers it; then attack", 20, Array.Empty<string>(), null)
            { Character = "SILENT", StartCards = new[] { "SURVIVOR" } },
        new AutoplayScenario("startchoice", "Play Tools of the Trade, then leave its turn-start discard on turn 2 unanswered until the timer answers it", 40, Array.Empty<string>(), null)
            { Character = "SILENT", StartCards = new[] { "TOOLS_OF_THE_TRADE" } },
        new AutoplayScenario("potion", "Use a Fire Potion then Strikes on turn 1 (free, queued in order)", 40, new[] { "FIRE_POTION" }, null),
        new AutoplayScenario("relic", "Anchor + Bag of Marbles on turn 1 (needs the relic-trigger build): Anchor's 10 block absorbs the bot's Strike", 20, Array.Empty<string>(), DuelOutcome.Player0Wins) { StartRelics = new[] { "ANCHOR", "BAG_OF_MARBLES" } },
        new AutoplayScenario("defect", "Defect with orbs: Zap, Dualcast, then attacks; orb evokes and end-of-turn passives must be recorded as plays", 20, Array.Empty<string>(), null) { Character = "DEFECT" },
        new AutoplayScenario("orbs", "Defect: generates Darkness, Glasswork, Fusion and Chill into the hand on turn 1 (plus Zap's Lightning), plays them all; Frost block, Lightning and Glass damage must show up as end-of-turn passives", 40, Array.Empty<string>(), null)
            { Character = "DEFECT", StartCards = new[] { "DARKNESS", "GLASSWORK", "FUSION", "CHILL" }, BonusEnergy = 10 },
        new AutoplayScenario("orichalcum", "Defect with Orichalcum + a Frost orb (Chill): Orichalcum must still give its 6 block (it checks block before the Frost passive adds any), so the bot's Strike does no damage", 20, Array.Empty<string>(), null)
            { Character = "DEFECT", StartRelics = new[] { "ORICHALCUM" }, StartCards = new[] { "CHILL" }, BonusEnergy = 5 },
        new AutoplayScenario("netorbs", "Two-instance Defect duel (STS2PVP_DUEL=host / join:<ip>): each side must see the other's start-of-turn orbs on screen/log", 20, Array.Empty<string>(), null) { Character = "DEFECT" },
        new AutoplayScenario("necro", "Necrobinder with Osty: Bodyguard (summon), Unleash (Osty attack), then attacks", 20, Array.Empty<string>(), null) { Character = "NECROBINDER" },
        new AutoplayScenario("net", "Network duel (STS2PVP_DUEL=host or join:<ip>): attack every turn; compare hashes across both logs", 20, Array.Empty<string>(), null),
    }.Concat(Scripted).Concat(AutoplayDecks.All).ToArray();

    public static AutoplayScenario? Find(string? name) =>
        All.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The steps for one planning phase. <paramref name="hand"/> is the real hand with energy costs.</summary>
    public static IReadOnlyList<AutoStep> PlanTurn(AutoplayScenario sc, int turn, IReadOnlyList<HandCard> hand, int energy, bool potionAvailable)
    {
        var steps = new List<AutoStep>();
        string[] priority = sc.Name switch
        {
            "loss" => Array.Empty<string>(),
            "sudden" => new[] { "DEFEND" },
            "potion" when turn == 1 => new[] { "STRIKE" },
            "timer" when turn == 1 => new[] { "STRIKE" },
            "draw" => new[] { "BASH", "STRIKE" },
            "idletimeout" when turn <= 2 => Array.Empty<string>(),
            "choicetimeout" when turn == 1 => new[] { "SURVIVOR" },
            "startchoice" when turn == 1 => new[] { "TOOLS_OF_THE_TRADE" },
            "defect" or "netorbs" => new[] { "ZAP", "DUALCAST", "STRIKE", "DEFEND" },
            "orichalcum" => new[] { "CHILL" },
            "orbs" when turn == 1 => new[] { "DARKNESS", "GLASSWORK", "FUSION", "CHILL", "ZAP" },
            "orbs" => new[] { "DUALCAST", "STRIKE", "DEFEND" },
            "necro" => new[] { "BODYGUARD", "UNLEASH", "STRIKE", "DEFEND" },
            _ => new[] { "BASH", "STRIKE", "DEFEND" },
        };
        if (sc.Name == "potion" && turn == 1 && potionAvailable) steps.Add(new AutoStep(StepKind.Potion, sc.StartPotions[0]));
        var left = hand.ToList();
        int e = energy, strikesCap = sc.Name == "timer" && turn == 1 ? 1 : int.MaxValue;
        foreach (var p in priority)
        {
            foreach (var c in left.Where(c => c.Id.StartsWith(p, StringComparison.Ordinal)).ToList())
            {
                if (c.Cost > e || strikesCap == 0) continue;
                steps.Add(new AutoStep(StepKind.Card, c.Id)); e -= c.Cost; left.Remove(c);
                if (strikesCap != int.MaxValue) strikesCap--;
            }
        }
        bool wait = (sc.Name is "timer" or "choicetimeout" && turn == 1) || (sc.Name == "idletimeout" && turn <= 2);
        steps.Add(new AutoStep(wait ? StepKind.WaitForTimer : StepKind.EndTurn));
        return steps;
    }

    /// <param name="hp0AfterTurn1">My HP after turn 1 resolved.</param>
    /// <param name="hp1AfterTurn1">The opponent's HP after turn 1 resolved.</param>
    /// <param name="strikesTurn1">Strikes played on turn 1 (potion scenario).</param>
    public static AutoVerdict Check(AutoplayScenario sc, DuelOutcome outcome, int lastTurn, int hp0AfterTurn1, int hp1AfterTurn1, int strikesTurn1, bool timerFired, bool potionUsed, string? fault, int orbPlays = 0, int summons = 0, int orbKinds = 0, int opponentOrbsSeen = 0)
    {
        if (fault != null) return new(false, "fault: " + fault);
        if (outcome == DuelOutcome.Ongoing) return new(false, "duel did not finish");
        if (sc.ExpectedOutcome is { } exp && outcome != exp) return new(false, $"expected {exp}, got {outcome}");
        switch (sc.Name)
        {
            case "sudden" when lastTurn < new DuelRules().SuddenDeathStartTurn:
                return new(false, $"ended on turn {lastTurn}, before sudden death");
            case "relic" when hp0AfterTurn1 != sc.Hp:
                return new(false, $"my HP after turn 1 was {hp0AfterTurn1}, expected {sc.Hp} (Anchor's 10 block should absorb the bot's Strike of 6)");
            case "defect" when orbPlays == 0:
                return new(false, "no orb effect was recorded as a play");
            case "orbs" when orbKinds != 3:
                return new(false, $"end-of-turn orb passives must include Unpowered damage (Lightning/Glass) and block (Frost); saw kinds={orbKinds}");
            case "orichalcum" when hp0AfterTurn1 != sc.Hp:
                return new(false, $"my HP after turn 1 was {hp0AfterTurn1}, expected {sc.Hp}: Orichalcum (6) + Frost passive (2) should absorb the bot's Strike of 6; if the orb play had been queued first Orichalcum would have given nothing");
            case "netorbs" when opponentOrbsSeen == 0:
                return new(false, "never saw the opponent's start-of-turn orbs");
            case "necro" when summons == 0:
                return new(false, "no Osty summon was recorded");
            case "timer" or "idletimeout" or "choicetimeout" when !timerFired:
                return new(false, "the planning timer never fired");
            case "potion":
                if (!potionUsed) return new(false, "the potion was not used");
                // Fire Potion 20 - 5 block from the bot's Defend, plus 6 per Strike (block is spent first).
                int expect = sc.Hp - 15 - 6 * strikesTurn1;
                if (hp1AfterTurn1 != expect) return new(false, $"opponent HP after turn 1 was {hp1AfterTurn1}, expected {expect}");
                break;
        }
        return new(true, "ok");
    }
}
