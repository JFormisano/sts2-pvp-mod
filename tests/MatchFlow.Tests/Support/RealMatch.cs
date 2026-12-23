using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;
using Real = Sts2Pvp.GameAdapter;

namespace MatchFlow.Tests.Support;

public static class MatchFactory
{
    /// <summary>Two real <see cref="NetMatchSession"/>s, connected and ready.</summary>
    public static IMatchPair Create(string seed = "SEED123") => new RealPair(seed);
}

/// <summary>Binds the test contract to the builder's match flow. It also plays the game hooks' part:
/// starts the duel combat when asked and closes result screens.</summary>
public sealed class RealPair : IMatchPair
{
    private readonly ManualClock _clock = new();
    private readonly RealPeer[] _peers;
    private readonly bool[] _frozen = new bool[2];

    private readonly bool _socket;
    private readonly ITransport _hostLink, _clientLink;

    /// <summary>Pass both transports to run over something other than the in-memory link.</summary>
    public RealPair(string seed, ITransport? host = null, ITransport? client = null, DuelRules? clientRules = null, MatchMode mode = MatchMode.Full)
    {
        _socket = host is TcpTransport;
        if (host == null || client == null) (host, client) = LoopbackTransport.CreatePair();
        (_hostLink, _clientLink) = (host, client);
        SessionOptions Options(string s) => new() { GameVersion = "1", ModVersion = "1", Seed = s, Clock = _clock, Mode = mode };
        _peers = new[]
        {
            new RealPeer(new NetMatchSession(new NetSession(host, true, Options(seed))), Seat.Host),
            new RealPeer(new NetMatchSession(new NetSession(client, false, Options("ignored")), clientRules), Seat.Client),
        };
        foreach (var p in _peers) p.Match.Start();
        Pump();
        foreach (var p in _peers) p.Match.Ready();
        Pump();
    }

    public IMatchPeer Host => _peers[0];
    public IMatchPeer Client => _peers[1];
    public IMatchSession Session(Seat s) => _peers[(int)s].Match;

    public void Pump()
    {
        for (int i = 0; i < (_socket ? 40 : 12); i++)
        {
            if (_socket) Thread.Sleep(2); // let the socket threads deliver
            foreach (var p in _peers)
                if (!_frozen[(int)p.Me]) p.Pump();
        }
    }

    /// <summary>One frame on one side only, so messages can be left in flight.</summary>
    public void PumpOne(Seat seat) => _peers[(int)seat].Pump();

    public void Advance(TimeSpan time)
    {
        var step = TimeSpan.FromSeconds(1);
        for (var t = TimeSpan.Zero; t < time; t += step) { _clock.Advance(step); Pump(); }
    }

    public void CutLink()
    {
        ((LoopbackTransport)_hostLink).DropOutgoing = true;
        ((LoopbackTransport)_clientLink).DropOutgoing = true;
    }

    /// <summary>One side's socket closes with no goodbye, as when the game crashes.</summary>
    public void CloseSocket(Seat seat) => (seat == Seat.Host ? _hostLink : _clientLink).Close();

    public void Freeze(Seat seat) => _frozen[(int)seat] = true;
    public void Thaw(Seat seat) => _frozen[(int)seat] = false;
}

internal sealed class RealPeer : IMatchPeer
{
    public NetMatchSession Match { get; }
    public Seat Me { get; }
    private readonly List<int> _rewards = new();
    private int _act;

    public RealPeer(NetMatchSession match, Seat me)
    {
        Match = match; Me = me;
        match.DuelReady += info => _act = info.Act;
        match.DuelFinished += report => RunHp = report.RunHp; // as the game is told to do
        match.RewardEarned += _rewards.Add;
    }

    public void Pump()
    {
        Match.Tick();
        if (Match.Phase == MatchPhase.DuelStarting) Match.StartDuel();
        if (Match.Phase == MatchPhase.Dueling && Match.Duel!.Phase == AdapterPhase.TurnResolved) Match.Duel.Continue();
        if (Match.Phase == MatchPhase.DuelFinished) Match.Continue();
    }

    public string Seed => Match.Seed ?? "";

    public Stage Stage => Match.Phase switch
    {
        MatchPhase.InRun or MatchPhase.Spectating or MatchPhase.DuelFinished => Stage.Running,
        MatchPhase.WaitingAtBoss => Stage.WaitingAtBoss,
        MatchPhase.DuelStarting or MatchPhase.Dueling => Match.Duel!.IsTiebreaker ? Stage.Tiebreaker : Stage.Duel,
        MatchPhase.Over => Stage.Over,
        var other => throw new InvalidOperationException($"Unexpected phase {other}"),
    };

    public MatchResult Result => Match.Result?.Verdict switch
    {
        null => MatchResult.Ongoing,
        MatchVerdict.Win => Drive.Wins(Me),
        MatchVerdict.Loss => Drive.Wins(Me.Other()),
        MatchVerdict.Draw => MatchResult.Draw,
        _ => MatchResult.NoResult,
    };

    public EndReason Reason => Match.Result is { Verdict: MatchVerdict.Abandoned } ? EndReason.ConnectionLost : Match.Result?.Reason switch
    {
        null => EndReason.None,
        MatchEndReason.FinalDuel => EndReason.FinalDuel,
        MatchEndReason.Tiebreaker => EndReason.Tiebreaker,
        MatchEndReason.RunDeath => EndReason.Death,
        MatchEndReason.Forfeit => EndReason.Forfeit,
        var r => throw new InvalidOperationException($"Match ended by {r}: {Match.Result!.Detail}"),
    };

    public DuelView? Duel => Stage is Stage.Duel or Stage.Tiebreaker
        ? new DuelView(_act, Match.Duel!.Turn,
            new[] { Match.Duel.State[0].Hp, Match.Duel.State[1].Hp },
            new[] { Match.Duel.State[0].MaxHp, Match.Duel.State[1].MaxHp })
        : null;

    public IReadOnlyList<int> Rewards => _rewards;
    public int RunHp { get; private set; } = 80;
    public int RunMaxHp { get; private set; } = 80;
    public void SetRunHp(int hp, int maxHp) { RunHp = hp; RunMaxHp = maxHp; }

    public void ReachFloor(int act, int floor) => Match.FloorEntered(act, floor);
    public void BeatBoss(int act, int floor) => Match.BossDefeated(act, floor, new DuelLoadout(RunMaxHp), RunHp);
    public void Die(int act, int floor) => Match.PlayerDied(act, floor);

    public void EndTurn(params Play[] plays)
    {
        foreach (var p in plays) Match.Duel!.AddPlay(p);
        Match.Duel!.EndPlanning();
    }

    public void Quit() => Match.Forfeit();
}
