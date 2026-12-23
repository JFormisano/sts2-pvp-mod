namespace Sts2Pvp.GameAdapter;

/// <summary>
/// The limits the host sets for a custom duel. Not <see cref="Sts2Pvp.DuelCore.DuelRules"/>, which holds how a duel plays.
/// </summary>
/// <param name="StartingHealth">Max HP both players duel with; null means each character's own.</param>
public sealed record CustomDuelRules(
    int MaxDeck = 20,
    int MinDeck = 10,
    int MaxCopies = 3,
    int MaxUpgrades = 5,
    int MaxRelics = 5,
    int MaxPotions = 2,
    int? StartingHealth = null);
