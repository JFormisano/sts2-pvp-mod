using System.Reflection;

namespace Sts2Pvp.GameAdapter;

/// <summary>
/// Names this build of the mod, so two different builds refuse each other at connect.
/// Looks like "0.4.0-7be2e1d.3fa9c1": version, commit, and a fingerprint of the compiled dll.
/// The fingerprint follows the sources (builds are deterministic), so uncommitted changes get their own id too.
/// </summary>
public static class BuildInfo
{
    /// <summary>The id of the assembly this is compiled into: in the game, Sts2Pvp.dll itself.</summary>
    public static string Id { get; } = Of(typeof(BuildInfo).Assembly);

    public static string Of(Assembly assembly) => Format(
        assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
        assembly.ManifestModule.ModuleVersionId);

    /// <param name="informational">"1.2.3+&lt;commit&gt;" as the SDK writes it, or just "1.2.3" when built outside git.</param>
    public static string Format(string? informational, Guid module)
    {
        var parts = (informational ?? "0.0.0").Split('+', 2);
        var commit = parts.Length == 2 && parts[1].Length >= 7 ? parts[1][..7] : "nogit";
        return $"{parts[0]}-{commit}.{module.ToString("N")[..6]}";
    }
}
