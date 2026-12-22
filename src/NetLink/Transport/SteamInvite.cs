namespace Sts2Pvp.NetLink.Transport;

/// <summary>
/// The invite text Steam carries from host to friend: "+sts2pvp &lt;host's Steam id&gt;".
/// Steam hands it to a running game in a callback, or puts it on the command line of a game it starts.
/// The game's own co-op invites use lobbies ("+connect_lobby"), so the two never mix.
/// </summary>
public static class SteamInvite
{
    public const string Key = "+sts2pvp";

    public static string Format(ulong host) => $"{Key} {host}";

    public static bool TryParse(string? connect, out ulong host) =>
        TryParse((connect ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries), out host);

    public static bool TryParse(IReadOnlyList<string> args, out ulong host)
    {
        host = 0;
        for (int i = 0; i + 1 < args.Count; i++)
            if (args[i] == Key) return ulong.TryParse(args[i + 1], out host) && host != 0;
        return false;
    }
}
