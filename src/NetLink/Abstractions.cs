namespace Sts2Pvp.NetLink;

/// <summary>Time source so timers are testable. Production uses <see cref="SystemClock"/>.</summary>
public interface IClock { TimeSpan Now { get; } }

public sealed class SystemClock : IClock
{
    private readonly System.Diagnostics.Stopwatch _sw = System.Diagnostics.Stopwatch.StartNew();
    public TimeSpan Now => _sw.Elapsed;
}

/// <summary>Manually advanced clock for tests.</summary>
public sealed class ManualClock : IClock
{
    public TimeSpan Now { get; private set; }
    public void Advance(TimeSpan d) => Now += d;
}

public enum SessionPhase
{
    /// <summary>Not connected, or the link was lost.</summary>
    Disconnected,
    /// <summary>Connected; handshake and ready-up in progress.</summary>
    Lobby,
    /// <summary>Match started; each player is playing their own run.</summary>
    Running,
    /// <summary>Local player finished the act; opponent has not. The waiting state.</summary>
    WaitingForOpponentAct,
    /// <summary>Both finished the act; exchanging the initial state hash.</summary>
    DuelStarting,
    /// <summary>Duel in progress, local player may plan and play.</summary>
    DuelPlanning,
    /// <summary>Local player ended turn; waiting for the opponent to end theirs (their plays stay hidden).</summary>
    DuelWaitingForOpponent,
    /// <summary>Plays revealed; adapter resolves and reports the state hash.</summary>
    DuelResolving,
    /// <summary>Duel finished for this act; back to <see cref="Running"/> after <see cref="DuelSession.EndDuel"/>.</summary>
    DuelOver,
    /// <summary>Unrecoverable mismatch; the match must be abandoned.</summary>
    Desynced,
}

public sealed record OpponentProgress(int Act, int Floor, bool ActFinished, bool Dead)
{
    /// <summary>Opaque duel setup the opponent sent with their last finished act (see <see cref="NetSession.FinishAct"/>).</summary>
    public string? Loadout { get; init; }
}

/// <summary>What the host is hosting. The guest learns it at the handshake.</summary>
public enum MatchMode
{
    /// <summary>Climb all three acts, with a duel after every act boss.</summary>
    Full,
    /// <summary>No climb: one duel decides the match.</summary>
    CustomDuel,
}

public sealed class SessionOptions
{
    public const int ProtocolVersion = 7;

    public string PlayerName { get; init; } = "Player";
    /// <summary>Id of the character this player has picked on connecting; <see cref="NetSession.SetCharacter"/> changes it in the lobby. Opaque to NetLink.</summary>
    public string Character { get; init; } = "";
    public string GameVersion { get; init; } = "unknown";
    public string ModVersion { get; init; } = "0.0.0";
    /// <summary>Host only: seed both players use. Ignored on the client.</summary>
    public string Seed { get; init; } = "";
    /// <summary>Host only: ignored on the client.</summary>
    public MatchMode Mode { get; init; } = MatchMode.Full;
    /// <summary>Host only: the host's settings for the match, as <see cref="NetSession.SetRules"/> changes them. Opaque to NetLink.</summary>
    public string? Rules { get; init; }
    public TimeSpan TurnTime { get; init; } = TimeSpan.FromSeconds(120);
    /// <summary>Extra time past the turn timer before the opponent is reported unresponsive.</summary>
    public TimeSpan TurnGrace { get; init; } = TimeSpan.FromSeconds(15);
    public TimeSpan PingInterval { get; init; } = TimeSpan.FromSeconds(3);
    /// <summary>No frame at all for this long = link considered dead.</summary>
    public TimeSpan LinkTimeout { get; init; } = TimeSpan.FromSeconds(20);
    /// <summary>Opponent connection loss during a duel/act wait is not auto-recovered in v1.</summary>
    public IClock Clock { get; init; } = new SystemClock();
    /// <summary>Set for a session that takes over the link of a finished match (see <see cref="NetSession.ReleaseForRematch"/>).</summary>
    public RematchStart Rematch { get; init; } = RematchStart.None;
}

public enum RematchStart
{
    /// <summary>A new link.</summary>
    None,
    /// <summary>We asked first: what the opponent still sends about the last match is dropped until they ask too.</summary>
    AskFirst,
    /// <summary>The opponent has already asked and is in the new lobby.</summary>
    OpponentAsked,
}

/// <summary>The link of a finished match, for the next one.</summary>
public sealed record RematchLink(Transport.ITransport Transport, RematchStart Start);

public sealed record TurnReveal(int Act, int Turn, IReadOnlyList<PlayItem> LocalPlays, IReadOnlyList<PlayItem> OpponentPlays);
public sealed record DesyncInfo(int Act, int Turn, string LocalHash, string RemoteHash, string What);
