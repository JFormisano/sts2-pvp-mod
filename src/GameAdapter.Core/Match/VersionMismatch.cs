using System.Text.RegularExpressions;

namespace Sts2Pvp.GameAdapter;

/// <summary>
/// The two versions named in the sentence a host sends when it turns a guest away, so a screen can put them side by side.
/// </summary>
public static class VersionMismatch
{
    /// <param name="Mod">True when the mod builds differ, false when the game versions do.</param>
    public sealed record Sides(bool Mod, string Host, string Guest);

    private static readonly Regex Sentence = new(
        @"^Your (mod builds|game versions) don't match\. The host has (?:build )?(.+?) and the guest has (?:build )?(.+?)\. (?:Both )");

    public static Sides? TryParse(string? reason) =>
        reason != null && Sentence.Match(reason) is { Success: true } m
            ? new Sides(m.Groups[1].Value == "mod builds", m.Groups[2].Value, m.Groups[3].Value)
            : null;
}
