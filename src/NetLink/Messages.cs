using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sts2Pvp.NetLink;

/// <summary>One card or potion play. Opaque to NetLink; DuelCore/GameAdapter define the ids.</summary>
public sealed record PlayItem(string Id, int HandIndex = -1, int TargetIndex = -1, bool IsPotion = false, string? Extra = null);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "t")]
[JsonDerivedType(typeof(HelloMsg), "hello")]
[JsonDerivedType(typeof(WelcomeMsg), "welcome")]
[JsonDerivedType(typeof(RejectMsg), "reject")]
[JsonDerivedType(typeof(PickMsg), "pick")]
[JsonDerivedType(typeof(RulesMsg), "rules")]
[JsonDerivedType(typeof(ReadyMsg), "ready")]
[JsonDerivedType(typeof(StartMsg), "start")]
[JsonDerivedType(typeof(ProgressMsg), "progress")]
[JsonDerivedType(typeof(ActFinishedMsg), "actDone")]
[JsonDerivedType(typeof(PlayerDiedMsg), "died")]
[JsonDerivedType(typeof(DuelStartMsg), "duelStart")]
[JsonDerivedType(typeof(TurnCommitMsg), "commit")]
[JsonDerivedType(typeof(TurnRevealMsg), "reveal")]
[JsonDerivedType(typeof(TurnHashMsg), "hash")]
[JsonDerivedType(typeof(DuelResultMsg), "result")]
[JsonDerivedType(typeof(OrbsMsg), "orbs")]
[JsonDerivedType(typeof(PingMsg), "ping")]
[JsonDerivedType(typeof(ByeMsg), "bye")]
[JsonDerivedType(typeof(DecidedMsg), "decided")]
[JsonDerivedType(typeof(RematchMsg), "rematch")]
[JsonDerivedType(typeof(WatchedMsg), "watched")]
public abstract record Msg;

public sealed record HelloMsg(int ProtocolVersion, string GameVersion, string ModVersion, string PlayerName, string Character = "") : Msg;
public sealed record WelcomeMsg(string HostName, string Seed, string MatchId, string Character = "", MatchMode Mode = MatchMode.Full, string? Rules = null, int RulesRevision = 0) : Msg;
public sealed record RejectMsg(string Reason) : Msg;
/// <summary>The sender's character in the lobby changed.</summary>
public sealed record PickMsg(string Character) : Msg;
/// <summary>The sender is ready, or has taken Ready back. <paramref name="RulesRevision"/> is the last change to the rules they had seen.</summary>
public sealed record ReadyMsg(bool Ready = true, int RulesRevision = 0) : Msg;
/// <summary>Host to guest: the host changed the match's settings, which takes the guest's Ready back.</summary>
public sealed record RulesMsg(string Rules, int Revision) : Msg;
/// <summary>Host to guest: the match starts now, with these two characters. Only the host decides this.</summary>
public sealed record StartMsg(string HostCharacter, string GuestCharacter) : Msg;
public sealed record ProgressMsg(int Act, int Floor) : Msg;
public sealed record ActFinishedMsg(int Act, int Floor, string? Loadout = null) : Msg;
public sealed record PlayerDiedMsg(int Act, int Floor) : Msg;
public sealed record DuelStartMsg(int Act, string StateHash) : Msg;
public sealed record TurnCommitMsg(int Act, int Turn, string Commitment) : Msg;
public sealed record TurnRevealMsg(int Act, int Turn, string PlaysJson, string Nonce) : Msg;
public sealed record TurnHashMsg(int Act, int Turn, string StateHash) : Msg;
public sealed record DuelResultMsg(int Act, string Result) : Msg;
/// <summary>The orbs (by id, in queue order) a player holds at the START of a turn. Sent once at turn start; later changes are not sent, so the opponent sees them only after the turn resolves (next turn start).</summary>
public sealed record OrbsMsg(int Act, int Turn, string[] Orbs) : Msg;
/// <summary>The sender has watched (or skipped) a turn play out and is ready for the next one.</summary>
public sealed record WatchedMsg(int Act, int Turn) : Msg;
public sealed record PingMsg(long Ticks) : Msg;
public sealed record ByeMsg(string Reason) : Msg;
/// <summary>The sender has worked out who won the match.</summary>
public sealed record DecidedMsg : Msg;
/// <summary>The sender has gone back to the lobby for another match over the same link. Nothing it sends after this is about the last one.</summary>
public sealed record RematchMsg : Msg;

internal static class Codec
{
    private static readonly JsonSerializerOptions Opts = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static byte[] Encode(Msg m) => JsonSerializer.SerializeToUtf8Bytes(m, Opts);
    public static Msg? Decode(byte[] b)
    {
        // NotSupportedException: valid JSON with no "t" to say which message it is.
        try { return JsonSerializer.Deserialize<Msg>(b, Opts); }
        catch (Exception e) when (e is JsonException or NotSupportedException) { return null; }
    }
    public static string EncodePlays(IReadOnlyList<PlayItem> plays) => JsonSerializer.Serialize(plays, Opts);
    public static List<PlayItem>? DecodePlays(string json)
    {
        try { return JsonSerializer.Deserialize<List<PlayItem>>(json, Opts); } catch (JsonException) { return null; }
    }
}
