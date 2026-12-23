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
    public const int MostCards = 300, MostRelics = 50, MostPotions = 5, MostHealth = 5000, MostCopies = 10, MostUpgrades = 30;
    /// <summary>Copies of a card or upgraded cards with no limit of their own (the deck size still holds).</summary>
    public const int Unlimited = int.MaxValue;
    /// <summary>Where plus goes from Normal. Minus from 1 goes back to Normal.</summary>
    private const int FirstHealth = 80;

    /// <summary>
    /// One press of minus or plus. An <paramref name="amount"/> above 1 goes to the next multiple of it. At the end of a
    /// setting's range the same rules come back.
    /// </summary>
    public CustomDuelRules Step(RuleId id, int direction, int amount = 1)
    {
        int By(int value) => direction > 0 ? (value / amount + 1) * amount : (value - 1) / amount * amount;
        // Unlimited sits one press past the top number.
        int OrUnlimited(int value, int top) => value == Unlimited ? (direction > 0 ? Unlimited : top)
            : direction > 0 && value >= top ? Unlimited : By(value);
        return (id switch
        {
            // The least can't go above the most, from either side.
            RuleId.MaxDeck => this with { MaxDeck = Math.Max(By(MaxDeck), MinDeck) },
            RuleId.MinDeck => this with { MinDeck = Math.Min(By(MinDeck), MaxDeck) },
            RuleId.MaxCopies => this with { MaxCopies = OrUnlimited(MaxCopies, MostCopies) },
            RuleId.MaxUpgrades => this with { MaxUpgrades = OrUnlimited(MaxUpgrades, MostUpgrades) },
            RuleId.MaxRelics => this with { MaxRelics = By(MaxRelics) },
            RuleId.MaxPotions => this with { MaxPotions = By(MaxPotions) },
            RuleId.StartingHealth => this with
            {
                StartingHealth = StartingHealth is { } hp
                    ? direction < 0 && hp <= 1 ? null : Math.Max(By(hp), 1)
                    : direction > 0 ? FirstHealth : null,
            },
            _ => this,
        }).InRange();
    }

    /// <summary>How far one repeat of a held button goes: further the longer it is held, up to what suits the setting's range.</summary>
    public static int HoldAmount(RuleId id, int repeats) => Math.Min(repeats < 10 ? 1 : repeats < 25 ? 10 : 100, id switch
    {
        RuleId.StartingHealth => 100,
        RuleId.MaxDeck or RuleId.MinDeck or RuleId.MaxRelics => 10,
        _ => 1,
    });

    /// <summary>The starting health the host typed. Nothing or "Normal" is Normal; other text that is no number changes nothing.</summary>
    public CustomDuelRules WithTypedHealth(string text)
    {
        text = text.Trim();
        if (text.Length == 0 || text.Equals("Normal", StringComparison.OrdinalIgnoreCase)) return this with { StartingHealth = null };
        return int.TryParse(text, out var hp) ? (this with { StartingHealth = hp }).InRange() : this;
    }

    public string Text(RuleId id) => id switch
    {
        RuleId.MaxDeck => MaxDeck.ToString(),
        RuleId.MinDeck => MinDeck.ToString(),
        RuleId.MaxCopies => MaxCopies == Unlimited ? "Unlimited" : MaxCopies.ToString(),
        RuleId.MaxUpgrades => MaxUpgrades == Unlimited ? "Unlimited" : MaxUpgrades.ToString(),
        RuleId.MaxRelics => MaxRelics.ToString(),
        RuleId.MaxPotions => MaxPotions.ToString(),
        _ => StartingHealth?.ToString() ?? "Normal",
    };

    private CustomDuelRules InRange()
    {
        int max = Math.Clamp(MaxDeck, 1, MostCards);
        int copies = MaxCopies == Unlimited ? Unlimited : Math.Clamp(MaxCopies, 1, MostCopies);
        int upgrades = MaxUpgrades == Unlimited ? Unlimited : Math.Clamp(MaxUpgrades, 0, MostUpgrades);
        return new(max, Math.Clamp(MinDeck, 1, max), copies, upgrades,
            Math.Clamp(MaxRelics, 0, MostRelics), Math.Clamp(MaxPotions, 0, MostPotions), StartingHealth is { } hp ? Math.Clamp(hp, 1, MostHealth) : null);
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
