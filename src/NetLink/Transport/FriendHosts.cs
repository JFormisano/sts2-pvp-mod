namespace Sts2Pvp.NetLink.Transport;

/// <summary>What Steam shows of a friend who is in the game: their name and the two rich presence values a host sets.</summary>
public readonly record struct FriendPresence(ulong Id, string Name, string Connect, string Build);

/// <summary>A friend waiting for an opponent, on the same game and mod build as ours.</summary>
public readonly record struct HostingFriend(ulong Id, string Name);

/// <summary>
/// The list on the Join screen. A host marks itself with its build under <see cref="BuildKey"/> beside the invite text,
/// only while its slot is open. No Steam lobby is involved: friends in the same game can read each other's rich presence.
/// </summary>
public static class FriendHosts
{
    public const string BuildKey = "sts2pvp";

    /// <summary>Both have to match at connect, so both are in the marker.</summary>
    public static string Marker(string gameVersion, string modVersion) => $"{gameVersion}|{modVersion}";

    /// <summary>Friends to offer, by name. A friend is listed only if their invite text names themselves.</summary>
    public static IReadOnlyList<HostingFriend> From(IEnumerable<FriendPresence> friends, string marker) => friends
        .Where(f => f.Build == marker && SteamInvite.TryParse(f.Connect, out var host) && host == f.Id)
        .Select(f => new HostingFriend(f.Id, f.Name))
        .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase).ThenBy(f => f.Id)
        .ToList();
}
