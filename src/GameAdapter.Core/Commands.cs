using Sts2Pvp.DuelCore;

namespace Sts2Pvp.GameAdapter;

public enum CommandKind { Damage, GainBlock, ApplyPower, LoseHp, Heal, SummonOsty, Now }

/// <summary>Who a game command was aimed at, from the card player's point of view.</summary>
public enum CommandTarget { Self, Opponent, OpponentOsty, Both, SelfOsty }

/// <summary>
/// One command a card issued while being played (what the game's DamageCmd / GainBlock / PowerCmd would have done),
/// recorded by the Harmony patches instead of being executed. Amounts are BASE values: DuelCore applies Strength, Weak, Vulnerable, Dexterity and Frail itself.
/// </summary>
public sealed record GameCommand(
    CommandKind Kind,
    int Amount,
    int Hits = 1,
    CommandTarget Target = CommandTarget.Opponent,
    string? PowerId = null,
    bool Unblockable = false,
    NowKind NowKind = NowKind.Other,
    DamageSource Source = DamageSource.Fixed,
    int StrengthMultiplier = 1,
    bool Unpowered = false);

/// <summary>A card or potion play as the game saw it: an id, a display label, and the commands its OnPlay issued, in order.</summary>
public sealed record CardInfo(string Id, string Label, IReadOnlyList<GameCommand> Commands, bool TurnEnd = false, PlayTraits Traits = PlayTraits.None,
    int? FormulaBase = null, int? FormulaPer = null, bool TurnStart = false, int? KillAmount = null);

public sealed record MappedPlay(Play Play, IReadOnlyList<string> Warnings);

/// <summary>Maps recorded game commands to a DuelCore <see cref="Play"/>.</summary>
public interface ICommandMapper
{
    MappedPlay Map(CardInfo card);
    /// <summary>Game power id (e.g. "POWER.VULNERABLE" or "VulnerablePower") to a DuelCore power name, or null if the duel doesn't model it.</summary>
    string? MapPower(string gamePowerId);
}
