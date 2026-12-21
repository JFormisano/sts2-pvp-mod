using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace NetLink.Tests.Support;

/// <summary>One side of a match: a NetSession plus a log of everything it raised.</summary>
public sealed class Peer
{
    public NetSession S { get; }
    public List<string> Log { get; } = new();
    public List<SessionPhase> Phases { get; } = new();
    public List<TurnReveal> Reveals { get; } = new();
    public List<DesyncInfo> Desyncs { get; } = new();
    public List<string> Disconnects { get; } = new();
    public List<string> Rejections { get; } = new();
    public List<int> TimerExpired { get; } = new();
    public List<int> Unresponsive { get; } = new();
    public List<int> HashAgreed { get; } = new();
    public List<(int Act, string Result)> Results { get; } = new();
    public List<OpponentProgress> OppProgress { get; } = new();
    public int MatchStartedCount, HandshakeCount, DuelReadyAct = -1, DuelBeganAct = -1;

    public Peer(ITransport t, bool host, SessionOptions o)
    {
        S = new NetSession(t, host, o);
        S.PhaseChanged += p => Phases.Add(p);
        S.HandshakeCompleted += () => { HandshakeCount++; Log.Add("handshake"); };
        S.Rejected += r => Rejections.Add(r);
        S.MatchStarted += () => MatchStartedCount++;
        S.OpponentProgressChanged += p => OppProgress.Add(p);
        S.DuelReady += a => DuelReadyAct = a;
        S.DuelBegan += a => DuelBeganAct = a;
        S.TurnRevealed += r => Reveals.Add(r);
        S.TurnHashAgreed += t2 => HashAgreed.Add(t2);
        S.DesyncDetected += d => Desyncs.Add(d);
        S.TurnTimerExpired += t2 => TimerExpired.Add(t2);
        S.OpponentUnresponsive += t2 => Unresponsive.Add(t2);
        S.DuelResultAgreed += (a, r) => Results.Add((a, r));
        S.Disconnected += r => Disconnects.Add(r);
    }
}

/// <summary>Two in-process peers joined by an in-memory link and one shared manual clock.</summary>
public sealed class Match
{
    public ManualClock Clock { get; } = new();
    public LoopbackTransport HostLink { get; }
    public LoopbackTransport ClientLink { get; }
    public Peer Host { get; }
    public Peer Client { get; }

    public Match(string hostGame = "1.0", string clientGame = "1.0", string hostMod = "0.1", string clientMod = "0.1",
                 string seed = "SEED123", TimeSpan? turnTime = null, TimeSpan? grace = null, TimeSpan? linkTimeout = null)
    {
        (HostLink, ClientLink) = LoopbackTransport.CreatePair();
        SessionOptions Opt(string name, string game, string mod) => new()
        {
            PlayerName = name, GameVersion = game, ModVersion = mod, Seed = seed, Clock = Clock,
            TurnTime = turnTime ?? TimeSpan.FromSeconds(120), TurnGrace = grace ?? TimeSpan.FromSeconds(15),
            LinkTimeout = linkTimeout ?? TimeSpan.FromSeconds(20),
        };
        Host = new Peer(HostLink, true, Opt("Hosty", hostGame, hostMod));
        Client = new Peer(ClientLink, false, Opt("Clienty", clientGame, clientMod));
    }

    /// <summary>Pump both sides until no more frames flow.</summary>
    public void Pump(int rounds = 10)
    {
        for (int i = 0; i < rounds; i++) { Host.S.Pump(); Client.S.Pump(); }
    }

    public void Advance(TimeSpan d) { Clock.Advance(d); Pump(); }

    public Match Connect() { Client.S.Start(); Host.S.Start(); Pump(); return this; }

    public Match ReadyUp() { Host.S.SetReady(); Client.S.SetReady(); Pump(); return this; }

    /// <summary>Handshake + ready: both Running.</summary>
    public Match StartRunning() => Connect().ReadyUp();

    /// <summary>Both finish the act; both begin the duel with the same hash; turn 1 is planning.</summary>
    public Match StartDuel(int act = 1, string hash = "H0")
    {
        Host.S.FinishAct(act, 16); Pump();
        Client.S.FinishAct(act, 17); Pump();
        Host.S.BeginDuel(act, hash); Client.S.BeginDuel(act, hash); Pump();
        Host.S.StartTurn(1); Client.S.StartTurn(1);
        return this;
    }

    /// <summary>Both end turn and report a matching hash. Leaves both Resolving->hash agreed.</summary>
    public Match PlayTurn(IEnumerable<PlayItem> host, IEnumerable<PlayItem> client, string hash)
    {
        Host.S.EndTurn(host); Client.S.EndTurn(client); Pump();
        Host.S.ReportTurnHash(hash); Client.S.ReportTurnHash(hash); Pump();
        return this;
    }

    public static PlayItem Card(string id, int hand = 0, int target = -1) => new(id, hand, target);
}
