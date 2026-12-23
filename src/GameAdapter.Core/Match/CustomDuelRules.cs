using System.Text.Json;

namespace Sts2Pvp.GameAdapter;

/// <summary>The settings in <see cref="CustomDuelRules"/>, in the order the lobby lists them.</summary>
public enum RuleId { MaxDeck, MinDeck, MaxCopies, MaxUpgrades, MaxRelics, MaxPotions, StartingHealth }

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
    int? StartingHealth = null)
{
    /// <summary>What the host can step through; null is Normal.</summary>
    private static readonly int?[] HealthSteps = { null, 50, 75, 100, 150, 200, 300 };

    /// <summary>One press of minus or plus. At the end of a setting's range the same rules come back.</summary>
    public CustomDuelRules Step(RuleId id, int direction)
    {
        int By(int value) => value + Math.Sign(direction);
        return (id switch
        {
            // The least can't go above the most, from either side.
            RuleId.MaxDeck => this with { MaxDeck = Math.Max(By(MaxDeck), MinDeck) },
            RuleId.MinDeck => this with { MinDeck = Math.Min(By(MinDeck), MaxDeck) },
            RuleId.MaxCopies => this with { MaxCopies = By(MaxCopies) },
            RuleId.MaxUpgrades => this with { MaxUpgrades = By(MaxUpgrades) },
            RuleId.MaxRelics => this with { MaxRelics = By(MaxRelics) },
            RuleId.MaxPotions => this with { MaxPotions = By(MaxPotions) },
            RuleId.StartingHealth => this with
            {
                StartingHealth = HealthSteps[Math.Clamp(Array.IndexOf(HealthSteps, StartingHealth) + Math.Sign(direction), 0, HealthSteps.Length - 1)],
            },
            _ => this,
        }).InRange();
    }

    public string Text(RuleId id) => id switch
    {
        RuleId.MaxDeck => MaxDeck.ToString(),
        RuleId.MinDeck => MinDeck.ToString(),
        RuleId.MaxCopies => MaxCopies.ToString(),
        RuleId.MaxUpgrades => MaxUpgrades.ToString(),
        RuleId.MaxRelics => MaxRelics.ToString(),
        RuleId.MaxPotions => MaxPotions.ToString(),
        _ => StartingHealth?.ToString() ?? "Normal",
    };

    private CustomDuelRules InRange()
    {
        int max = Math.Clamp(MaxDeck, 1, 50);
        return new(max, Math.Clamp(MinDeck, 1, max), Math.Clamp(MaxCopies, 1, 10), Math.Clamp(MaxUpgrades, 0, 30),
            Math.Clamp(MaxRelics, 0, 20), Math.Clamp(MaxPotions, 0, 5), StartingHealth is { } hp ? Math.Clamp(hp, 1, 999) : null);
    }

    /// <summary>The form the rules travel in over the link.</summary>
    public string Encode() => JsonSerializer.Serialize(this);

    /// <summary>The starting rules for nothing or for text that is not rules; numbers out of range are pulled back in.</summary>
    public static CustomDuelRules Decode(string? text)
    {
        try { return JsonSerializer.Deserialize<CustomDuelRules>(text ?? "{}")?.InRange() ?? new(); }
        catch (JsonException) { return new(); }
    }
}
