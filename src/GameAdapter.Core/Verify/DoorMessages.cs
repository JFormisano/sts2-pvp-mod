using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Sts2Pvp.GameAdapter.Verify;

/// <summary>What the CLI sends the game: one line of JSON for each command, on a connection of its own.</summary>
public sealed record DoorRequest(string Token, string Command, string[] Args);

/// <summary>The game's one-line answer.</summary>
public sealed record DoorReply(bool Ok, string? Error = null, JsonElement? Data = null);

/// <summary>
/// STS2PVP_VERIFY=&lt;port&gt;:&lt;token&gt; opens the test connection. Anything else, or nothing, leaves it closed.
/// </summary>
public sealed record DoorSetting(int Port, string Token)
{
    public const string Variable = "STS2PVP_VERIFY";

    public static DoorSetting? Parse(string? s)
    {
        var parts = (s ?? "").Split(':');
        return parts.Length == 2 && int.TryParse(parts[0], out var port) && port is > 1023 and < 65536 && parts[1].Length >= 16 ? new(port, parts[1]) : null;
    }

    public override string ToString() => $"{Port}:{Token}";

    /// <summary>
    /// Added to the version sent to the opponent, so a copy with the connection open can only play a copy that the same run of
    /// the CLI started. The opponent sees this, so it must not give the token away.
    /// </summary>
    public string VersionMark => "-verify-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Token)))[..8].ToLowerInvariant();
}
