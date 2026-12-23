namespace Sts2Pvp.GameAdapter;

/// <summary>Where the duel sign hangs, in the game's 1920x1080 space.</summary>
public static class DuelSignPlace
{
    /// <summary>Its usual place, just under the top bar.</summary>
    public const float Top = 76;
    /// <summary>The lowest it goes: two rows of relics fit above it, and the fighters stay below it.</summary>
    public const float Lowest = 240;
    /// <summary>Where a room's own things start: the shop's cards, an event's title, the rest site's choices below them.</summary>
    public const float ChoicesFrom = 238;
    private const float Gap = 4;

    /// <summary>
    /// The sign's top edge: under every relic that reaches across the sign's width, but never below <see cref="Lowest"/>.
    /// With more relic rows than that, the relics are drawn over the sign.
    /// </summary>
    public static float TopFor(float signLeft, float signRight, IEnumerable<(float Left, float Right, float Bottom)> relics) =>
        Math.Min(Lowest, relics.Where(r => r.Right > signLeft && r.Left < signRight)
            .Select(r => r.Bottom + Gap).Append(Top).Max());

    /// <summary>A sign hanging this low is over what a rest site, an event or the open shop offers.</summary>
    public static bool CoversChoices(float signBottom) => signBottom > ChoicesFrom;
}
