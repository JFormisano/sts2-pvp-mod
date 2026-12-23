using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

public sealed class CommandMapper : ICommandMapper
{
    private static readonly Dictionary<string, string> PowerNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Strength"] = Powers.Strength, ["Dexterity"] = Powers.Dexterity, ["Vulnerable"] = Powers.Vulnerable,
        ["Weak"] = Powers.Weak, ["Frail"] = Powers.Frail, ["Poison"] = Powers.Poison, ["Doom"] = Powers.Doom,
        ["DieForYou"] = Powers.DieForYou, ["Barricade"] = Powers.Barricade,
        ["Metallicize"] = Powers.Metallicize, ["Plating"] = Powers.Plating, ["BlockNextTurn"] = Powers.BlockNextTurn,
        ["Intangible"] = Powers.Intangible, ["Buffer"] = Powers.Buffer, ["Thorns"] = Powers.Thorns, ["Vigor"] = Powers.Vigor,
        ["DemonForm"] = Powers.DemonForm, ["Ritual"] = Powers.Ritual, ["NoxiousFumes"] = Powers.NoxiousFumes,
        ["WraithForm"] = Powers.WraithForm, ["FlexPotion"] = Powers.FlexPotion,
        ["SetupStrike"] = Powers.FlexPotion, ["FeedingFrenzy"] = Powers.FlexPotion,
        ["SpeedPotion"] = Powers.TempDexterity, ["Anticipate"] = Powers.TempDexterity, ["BeltBuckle"] = Powers.BeltBuckle,
        ["DarkShackles"] = Powers.StrengthSap, ["PiercingWail"] = Powers.StrengthSap, ["ShacklingPotion"] = Powers.StrengthSap,
        ["EnfeeblingTouch"] = Powers.StrengthSap, ["Mangle"] = Powers.StrengthSap, ["CrushUnder"] = Powers.StrengthSap, ["DyingStar"] = Powers.StrengthSap,
        ["Blur"] = Powers.Blur, ["Regen"] = Powers.Regen, ["FlameBarrier"] = Powers.FlameBarrier, ["Envenom"] = Powers.Envenom,
        ["SummonNextTurn"] = Powers.SummonNextTurn,
        ["Countdown"] = Powers.Countdown, ["PrepTime"] = Powers.PrepTime, ["Neurosurge"] = Powers.Neurosurge, ["CrimsonMantle"] = Powers.CrimsonMantle, ["Inferno"] = Powers.Inferno, ["RollingBoulder"] = Powers.RollingBoulder, ["ShadowStep"] = Powers.ShadowStep, ["Gigantification"] = Powers.Gigantification, ["Lethality"] = Powers.Lethality, ["Cruelty"] = Powers.Cruelty, ["Tracking"] = Powers.Tracking, ["Shrink"] = Powers.Shrink, ["Debilitate"] = Powers.Debilitate, ["Colossus"] = Powers.Colossus, ["NoBlock"] = Powers.NoBlock, ["Shadowmeld"] = Powers.Shadowmeld, ["Reflect"] = Powers.Reflect, ["TheGambit"] = Powers.TheGambit, ["ReaperForm"] = Powers.ReaperForm, ["MonarchsGaze"] = Powers.MonarchsGaze, ["Strangle"] = Powers.Strangle, ["Oblivion"] = Powers.Oblivion, ["SleightOfFlesh"] = Powers.SleightOfFlesh, ["Shroud"] = Powers.Shroud, ["Rupture"] = Powers.Rupture, ["Juggernaut"] = Powers.Juggernaut, ["Demise"] = Powers.Demise, ["TheBomb"] = Powers.TheBomb, ["SelfFormingClay"] = Powers.SelfFormingClay, ["Accelerant"] = Powers.Accelerant, ["Ambergris"] = Powers.ExtraTurnLater,
        ["Fasten"] = Powers.Fasten, ["Unmovable"] = Powers.Unmovable, ["PhantomBlades"] = Powers.PhantomBlades, ["Calcify"] = Powers.Calcify, ["Hang"] = Powers.Hang, ["Conqueror"] = Powers.Conqueror, ["Parry"] = Powers.Parry, ["SicEm"] = Powers.SicEm, ["NecroMastery"] = Powers.NecroMastery, ["Monologue"] = Powers.Monologue, ["ToricToughness"] = Powers.ToricToughness,
    };

    /// <summary>
    /// Self powers that only touch the owner's own hand, deck, energy or orbs. They are "Now": the game applies them at play time
    /// and the duel engine never sees them (no warning). Matched like <see cref="MapPower"/>.
    /// </summary>
    private static readonly HashSet<string> PassThrough = new(StringComparer.OrdinalIgnoreCase)
    {
        "EnergyNextTurn", "DrawCardsNextTurn", "StarNextTurn", "RetainHand", "NoDraw", "Confused", "Automation",
        "Accuracy", "Focus", "BiasedCognition", "Burst", "FocusedStrike", "Hotfix", "Synchronize", "HyperbeamFocusDown",
        // Card generation, draw, cost, energy, stars and replay counts: the game runs them, and any card they play is recorded.
        "Aggression", "CallOfTheVoid", "Clarity", "Corruption", "CreativeAi", "DarkEmbrace", "Demesne", "Duplication", "EchoForm",
        "Entropy", "ForegoneConclusion", "Free", "FreeAttack", "FreeSkill", "Friendship", "Genesis", "HelloWorld", "Hellraiser",
        "InfiniteBlades", "Iteration", "MachineLearning", "MasterPlanner", "Mayhem", "Nightmare", "Nostalgia", "OneTwoPunch",
        "Orbit", "Radiance", "Rebound", "SignalBoost", "SpectrumShift", "Stampede", "Stratagem", "ToolsOfTheTrade", "Tyranny",
        "Veilpiercer", "VoidForm", "WellLaidPlans",
        // Card-triggered powers: the game runs them, and the damage, block and powers they issue during a card are recorded.
        "Afterimage", "Rage", "Panache", "SerpentForm", "FeelNoPain", "DanseMacabre", "SpiritOfAsh", "Haunt", "Smokestack",
        "PillarOfCreation", "Arsenal", "BlackHole", "ChildOfTheStars", "DevourLife", "Speedster",
        // Forge, stars, card and cost powers.
        "Furnace", "SwordSage", "SentryMode", "Feral", "FreePower", "Pagestorm", "Juggling", "TheSealedThrone", "Subroutine",
        "BorrowedTime", "Pyre", "FanOfKnives", "SeekingEdge",
        // Trigger on draws or cards played; the game runs them and the play records what they issue.
        "Calamity", "CorrosiveWave", "PaleBlueDot",
        // Vicious draws and Defect's orb powers: the game runs them. What they do to the board is recorded (src/Game/DuelCardHooks.cs).
        "Vicious", "Loop", "Storm", "Hailstorm", "Thunder", "Spinner", "Coolant", "LightningRod", "ConsumingShadow", "TrashToTreasure",
    };

    /// <summary>Powers the game also needs for a hand effect (Phantom Blades' Retain): recorded and applied.</summary>
    public static bool IsAlsoAppliedInGame(string gamePowerId) => !string.IsNullOrEmpty(gamePowerId) && Normalize(gamePowerId).Equals("PhantomBlades", StringComparison.OrdinalIgnoreCase);

    /// <summary>The traits an id alone tells us; the game layer adds tags, upgrades and enchantments.</summary>
    private static PlayTraits TraitsOfId(string id) => Normalize(id).ToUpperInvariant() switch
    {
        "SOVEREIGNBLADE" => PlayTraits.SovereignBlade,
        "HANG" => PlayTraits.Hang,
        "SHIV" => PlayTraits.Shiv,
        var s when s.StartsWith("STRIKE", StringComparison.Ordinal) => PlayTraits.Strike,
        var s when s.StartsWith("DEFEND", StringComparison.Ordinal) => PlayTraits.Defend,
        var s when s.StartsWith("MINION", StringComparison.Ordinal) => PlayTraits.Minion,
        _ => PlayTraits.None,
    };

    /// <summary>
    /// Cards whose amount reads the duel board, with their v0.111.1 base values. Stack and Squeeze are calculated too, but from
    /// your own discard pile and deck, so the game's number is right for them.
    /// </summary>
    private static readonly Dictionary<string, (CommandKind Kind, FormulaSource Source, int Base, int Per, int Step)> Calculated = new(StringComparer.OrdinalIgnoreCase)
    {
        ["TIMES_UP"] = (CommandKind.Damage, FormulaSource.TargetDoom, 0, 1, 1),
        ["NO_ESCAPE"] = (CommandKind.ApplyPower, FormulaSource.TargetDoom, 10, 5, 10),
        ["BULLY"] = (CommandKind.Damage, FormulaSource.TargetVulnerable, 4, 2, 1),
        ["REND"] = (CommandKind.Damage, FormulaSource.TargetDebuffs, 10, 5, 1),
        ["MIRAGE"] = (CommandKind.GainBlock, FormulaSource.TargetPoison, 0, 1, 1),
        ["MIMIC"] = (CommandKind.GainBlock, FormulaSource.OwnCurrentBlock, 0, 1, 1),
        ["SACRIFICE"] = (CommandKind.GainBlock, FormulaSource.OstyMaxHp, 0, 3, 1),
        ["PROTECTOR"] = (CommandKind.Damage, FormulaSource.OstyMaxHp, 10, 1, 1),
        ["UNLEASH"] = (CommandKind.Damage, FormulaSource.OstyHp, 6, 1, 1),
        ["AMBERGRIS"] = (CommandKind.Heal, FormulaSource.OwnMaxHp, 0, 1, 2), // half your max HP
    };

    /// <summary>
    /// Cards that give something equal to the damage they dealt. In a duel nothing has been dealt yet when the card is played, so
    /// the game records that follow-up with amount 0; the duel drops it and works it out at resolution.
    /// </summary>
    private static readonly Dictionary<string, DamageRider> Riders = new(StringComparer.OrdinalIgnoreCase)
    {
        ["BLIGHT_STRIKE"] = DamageRider.Doom,
        ["FISTICUFFS"] = DamageRider.Block,
    };

    /// <summary>Cards that pay out if their hit kills, with their v0.111.1 base amounts. The game passes the card's own number.</summary>
    private static readonly Dictionary<string, (KillReward Kind, int Base)> OnKill = new(StringComparer.OrdinalIgnoreCase)
    {
        ["FEED"] = (KillReward.MaxHp, 3),
        ["HAND_OF_GREED"] = (KillReward.Gold, 20),
        ["THE_HUNT"] = (KillReward.CardReward, 1),
    };

    /// <summary>The card's own variable holding what a kill pays, or null if it pays nothing or a fixed amount.</summary>
    public static string? KillAmountVar(string cardId) => !OnKill.TryGetValue(cardId, out var r) ? null
        : r.Kind == KillReward.MaxHp ? "MaxHp" : r.Kind == KillReward.Gold ? "Gold" : null;

    public static bool IsCalculated(string cardId) => Calculated.ContainsKey(cardId);

    private static string Normalize(string id)
    {
        var s = id;
        int dot = s.LastIndexOf('.');
        if (dot >= 0) s = s[(dot + 1)..];
        s = s.Replace("_", "");
        if (s.EndsWith("Power", StringComparison.OrdinalIgnoreCase) && s.Length > 5) s = s[..^5];
        return s;
    }

    public static bool IsPassThroughPower(string gamePowerId) => !string.IsNullOrEmpty(gamePowerId) && PassThrough.Contains(Normalize(gamePowerId));

    /// <summary>Strips an optional "POWER." category prefix and a trailing "Power", then matches ignoring case and underscores.</summary>
    public string? MapPower(string gamePowerId)
    {
        if (string.IsNullOrEmpty(gamePowerId)) return null;
        var s = gamePowerId;
        int dot = s.LastIndexOf('.');
        if (dot >= 0) s = s[(dot + 1)..];
        s = s.Replace("_", "");
        if (s.EndsWith("Power", StringComparison.OrdinalIgnoreCase) && s.Length > 5) s = s[..^5];
        return PowerNames.TryGetValue(s, out var name) ? name : null;
    }

    public MappedPlay Map(CardInfo card)
    {
        var effects = new List<Effect>();
        var warnings = new List<string>();
        bool bodySlam = Normalize(card.Id).Equals("BodySlam", StringComparison.OrdinalIgnoreCase);
        bool calculated = Calculated.TryGetValue(card.Id, out var calc);
        foreach (var command in card.Commands)
        {
            // Body Slam's damage is your Block when the chains resolve, not whatever Block you had when you played it.
            // A relic's hit during the play (Kusarigama) is unpowered and keeps its own number.
            var c = bodySlam && command is { Kind: CommandKind.Damage, Unpowered: false } ? command with { Amount = 0, Source = DamageSource.OwnBlock } : command;
            switch (c.Kind)
            {
                case CommandKind.Damage:
                    {
                        var target = c.Target switch
                        {
                            CommandTarget.OpponentOsty => DamageTarget.OpponentOsty,
                            CommandTarget.Both => DamageTarget.Both,
                            _ => DamageTarget.Opponent,
                        };
                        if (c.Target == CommandTarget.Self) { warnings.Add($"{card.Label}: damage to self mapped to LoseHp"); effects.Add(new LoseHp(c.Amount * Math.Max(1, c.Hits))); break; }
                        // Merge consecutive identical single hits (the game issues one Damage call per hit).
                        if (effects.Count > 0 && effects[^1] is Damage prev && prev.Target == target && prev.Base == c.Amount
                            && prev.Unblockable == c.Unblockable && prev.Unpowered == c.Unpowered && prev.Source == c.Source && prev.StrengthMultiplier == c.StrengthMultiplier)
                            effects[^1] = prev with { Hits = prev.Hits + Math.Max(1, c.Hits) };
                        else
                            effects.Add(new Damage(c.Amount, Math.Max(1, c.Hits), target, c.Unblockable, c.Source, c.StrengthMultiplier, c.Unpowered));
                        break;
                    }
                case CommandKind.GainBlock:
                    if (c.Target == CommandTarget.Self) effects.Add(new GainBlock(c.Amount, c.Unpowered));
                    else warnings.Add($"{card.Label}: block on the opponent ignored");
                    break;
                case CommandKind.ApplyPower:
                    {
                        var name = MapPower(c.PowerId ?? "");
                        if (name == null && c.Target == CommandTarget.Self && IsPassThroughPower(c.PowerId ?? ""))
                        { effects.Add(new NowEffect(NowKind.Other, c.Amount)); break; }
                        if (name == null) { warnings.Add($"{card.Label}: power '{c.PowerId}' is not modelled in duels and was ignored"); break; }
                        effects.Add(new ApplyPower(c.Target == CommandTarget.Self ? PowerTarget.Self : PowerTarget.Opponent, name, c.Amount));
                        break;
                    }
                case CommandKind.LoseHp: effects.Add(new LoseHp(c.Amount)); break;
                case CommandKind.Heal: effects.Add(c.Target == CommandTarget.SelfOsty ? new HealOsty(c.Amount) : new Heal(c.Amount)); break;
                case CommandKind.SummonOsty: effects.Add(new SummonOsty(c.Amount)); break;
                case CommandKind.Now: effects.Add(new NowEffect(c.NowKind, c.Amount)); break;
            }
        }
        if (Riders.TryGetValue(card.Id, out var rider))
        {
            // Only the card's own empty follow-up goes: block or Doom a relic or power added during the play stays.
            effects.RemoveAll(e => rider == DamageRider.Doom ? e is ApplyPower { Power: Powers.Doom, Amount: 0 } : e is GainBlock { Amount: 0 });
            // Every attack of the card, so a replayed card pays out twice.
            for (int i = 0; i < effects.Count; i++)
                if (effects[i] is Damage { Unpowered: false } hit) effects[i] = hit with { Then = rider };
        }
        if (OnKill.TryGetValue(card.Id, out var reward))
        {
            // The game applies The Hunt's power only after a kill, which it can't see in a duel; the reward replaces it.
            if (reward.Kind == KillReward.CardReward) warnings.RemoveAll(w => w.Contains("TheHuntPower", StringComparison.OrdinalIgnoreCase));
            for (int i = 0; i < effects.Count; i++)
                if (effects[i] is Damage { Unpowered: false } hit) effects[i] = hit with { OnKill = reward.Kind, OnKillAmount = card.KillAmount ?? reward.Base };
        }
        if (calculated)
        {
            // The game's own number reads a board that may be stale, so the duel works it out from the card's two values.
            var formula = new Formula(calc.Source, card.FormulaBase ?? calc.Base, card.FormulaPer ?? calc.Per, calc.Step);
            int i = effects.FindIndex(e => calc.Kind switch { CommandKind.Heal => e is Heal, CommandKind.Damage => e is Damage, CommandKind.GainBlock => e is GainBlock, _ => e is ApplyPower { Power: Powers.Doom } });
            if (i >= 0) effects[i] = effects[i] with { Formula = formula };
            if (Normalize(card.Id).Equals("SACRIFICE", StringComparison.OrdinalIgnoreCase)) effects.Add(new KillOsty());
        }
        return new MappedPlay(new Play(card.Label, effects) { TurnEnd = card.TurnEnd, TurnStart = card.TurnStart, Traits = card.Traits | TraitsOfId(card.Id), CardId = card.Id }, warnings);
    }
}
