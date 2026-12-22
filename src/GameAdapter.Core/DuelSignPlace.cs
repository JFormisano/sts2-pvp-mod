namespace Sts2Pvp.GameAdapter;

/// <summary>Where the duel sign hangs, in the game's 1920x1080 space.</summary>
public static class DuelSignPlace
{
    /// <summary>Its usual place, just under the top bar.</summary>
    public const float Top = 76;
    /// <summary>The lowest it goes: two rows of relics fit above it, and the fighters stay below it.</summary>
    public const float Lowest = 240;
    private const float Gap = 4;

    /// <summary>
    /// The sign's top edge: under every relic that reaches across the sign's width, but never below <see cref="Lowest"/>.
    /// With more relic rows than that, the relics are drawn over the sign.
    /// </summary>
    public static float TopFor(float signLeft, float signRight, IEnumerable<(float Left, float Right, float Bottom)> relics) =>
        Math.Min(Lowest, relics.Where(r => r.Right > signLeft && r.Left < signRight)
            .Select(r => r.Bottom + Gap).Append(Top).Max());
}
