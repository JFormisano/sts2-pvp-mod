using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.Support;

public static class MatchFactory
{
    /// <summary>A connected, ready match. Switch this to the builder's code once it exists.</summary>
    public static IMatchPair Create(string seed = "SEED123") => new ReferencePair(seed);
}

/// <summary>
/// Test-owned reference of the agreed match rules over the real NetLink and DuelCore. It exists to prove the
/// scenarios are consistent before the real match flow is written. It is not product code.
/// </summary>
public sealed class ReferencePair : IMatchPair
{
    private readonly ManualClock _clock = new();
    private readonly ReferencePeer[] _peers;
    private readonly bool[] _frozen = new bool[2];

    public ReferencePair(string seed)
    {
        var (a, b) = LoopbackTransport.CreatePair();
        SessionOptions Options() => new() { GameVersion = "1", ModVersion = "1", Seed = seed, Clock = _clock };
        _peers = new[]
        {
            new ReferencePeer(new NetSession(a, true, Options()), Seat.Host),
            new ReferencePeer(new NetSession(b, false, Options()), Seat.Client),
        };
        _peers[1].Net.Start();
        Pump();
        foreach (var p in _peers) p.Net.SetReady();
        Pump();
    }

    public IMatchPeer Host => _peers[0];
    public IMatchPeer Client => _peers[1];

    public void Pump()
    {
        for (int i = 0; i < 12; i++)
            foreach (var p in _peers)
                if (!_frozen[(int)p.Me]) p.Pump();
    }

    public void Advance(TimeSpan time)
    {
        var step = TimeSpan.FromSeconds(1);
        for (var t = TimeSpan.Zero; t < time; t += step) { _clock.Advance(step); Pump(); }
    }

    public void Freeze(Seat seat) => _frozen[(int)seat] = true;
    public void Thaw(Seat seat) => _frozen[(int)seat] = false;
}

internal sealed class ReferencePeer : IMatchPeer
{
    public NetSession Net { get; }
    public Seat Me { get; }
    private readonly List<int> _rewards = new();
    private RunProgress _at = new(1, 0);
    private RunProgress? _myDeath, _theirDeath;
    private Duel? _duel;
    private Fighter[]? _tiebreak;
    private int _act;

    public ReferencePeer(NetSession net, Seat me)
    {
        Net = net; Me = me;
        net.DuelReady += OnDuelReady;
        net.DuelBegan += _ => NextTurn();
        net.TurnRevealed += OnRevealed;
        net.DuelResultAgreed += (_, _) => { if (Net.Phase == SessionPhase.DuelOver) Net.EndDuel(); };
        net.OpponentProgressChanged += OnOpponent;
        net.Disconnected += _ => End(Win(Me), EndReason.Forfeit);
    }

    public string Seed => Net.Seed ?? "";
    public Stage Stage { get; private set; } = Stage.Running;
    public MatchResult Result { get; private set; }
    public EndReason Reason { get; private set; }
    public IReadOnlyList<int> Rewards => _rewards;
    public int RunHp { get; private set; } = 80;
    public int RunMaxHp { get; private set; } = 80;

    public DuelView? Duel => Stage is Stage.Duel or Stage.Tiebreaker
        ? new DuelView(_act, _duel!.State.Turn,
            new[] { Fighter(0).Hp, Fighter(1).Hp }, new[] { Fighter(0).MaxHp, Fighter(1).MaxHp })
        : null;
    private Fighter Fighter(int i) => Stage == Stage.Tiebreaker ? _tiebreak![i] : _duel!.State[i];

    public void Pump() => Net.Pump();
    public void SetRunHp(int hp, int maxHp) { RunHp = hp; RunMaxHp = maxHp; }

    public void ReachFloor(int act, int floor)
    {
        if (Stage == Stage.Over) return;
        _at = new(act, floor);
        // Progress is only reported once the opponent is dead: see the NetLink stale ActFinished bug.
        if (_theirDeath is { } dead)
        {
            Net.ReportProgress(act, floor);
            if (MatchRules.SurvivorHasWon(dead, _at)) End(Win(Me), EndReason.Death);
        }
    }

    public void BeatBoss(int act, int floor)
    {
        if (Stage == Stage.Over) return;
        _at = new(act, floor);
        if (_theirDeath != null) { ReachFloor(act, floor); return; } // no opponent left to duel
        Stage = Stage.WaitingAtBoss;
        // NetLink has no field for max HP yet, so the reference packs it into the floor number.
        Net.FinishAct(act, RunMaxHp * 1000 + floor);
    }

    public void Die(int act, int floor)
    {
        if (Stage == Stage.Over) return;
        _myDeath = _at = new(act, floor);
        Net.ReportDeath(act, floor);
        if (_theirDeath is { } other) BothDead(other);
    }

    private void OnOpponent(OpponentProgress p)
    {
        if (Stage == Stage.Over) return;
        var where = new RunProgress(p.Act, p.Floor % 1000);
        if (p.Dead && _theirDeath == null)
        {
            _theirDeath = where;
            if (_myDeath != null) { BothDead(where); return; }
            if (Stage == Stage.WaitingAtBoss) Stage = Stage.Running;
            Net.ReportProgress(_at.Act, _at.Floor);
            if (MatchRules.SurvivorHasWon(where, _at)) End(Win(Me), EndReason.Death);
        }
        else if (!p.Dead && _myDeath is { } mine && MatchRules.SurvivorHasWon(mine, where))
            End(Win(Other), EndReason.Death);
    }

    private void BothDead(RunProgress other)
    {
        var (h, c) = Me == Seat.Host ? (_myDeath!.Value, other) : (other, _myDeath!.Value);
        End(ToResult(MatchRules.BothDied(h, c)), EndReason.Death);
    }

    private void OnDuelReady(int act)
    {
        _act = act;
        var theirs = Net.Opponent.Floor / 1000;
        var (host, client) = Me == Seat.Host ? (RunMaxHp, theirs) : (theirs, RunMaxHp);
        _duel = new Duel(new Fighter(host), new Fighter(client));
        _tiebreak = null;
        Stage = Stage.Duel;
        Net.BeginDuel(act, _duel.StateHash);
    }

    private void NextTurn()
    {
        _duel!.BeginTurn();
        Net.StartTurn(_duel.State.Turn);
    }

    public void EndTurn(params Play[] plays) => Net.EndTurn(plays.Select(p => PlayCodec.ToItem(p)));

    private void OnRevealed(TurnReveal reveal)
    {
        var mine = reveal.LocalPlays.Select(PlayCodec.FromItem).ToList();
        var theirs = reveal.OpponentPlays.Select(PlayCodec.FromItem).ToList();
        var (h, c) = Me == Seat.Host ? (mine, theirs) : (theirs, mine);

        if (Stage == Stage.Tiebreaker)
        {
            var t = Sts2Pvp.DuelCore.Duel.RunTiebreaker(_duel!.State[0], _duel.State[1], h, c);
            Net.ReportTurnHash($"tb:{t.Outcome}");
            Net.ReportDuelResult(NetDuelSession.ResultString(t.Outcome));
            End(ToResult(t.Outcome), EndReason.Tiebreaker);
            return;
        }

        var r = _duel!.ResolveTurn(h, c);
        Net.ReportTurnHash(r.StateHash);
        if (r.Outcome == DuelOutcome.Ongoing) { NextTurn(); return; }
        if (_act == 3 && r.Outcome == DuelOutcome.Draw)
        {
            _tiebreak = new[] { new Fighter(_duel.State[0].MaxHp), new Fighter(_duel.State[1].MaxHp) };
            Stage = Stage.Tiebreaker;
            Net.StartTurn(_duel.State.Turn + 1);
            return;
        }
        if (_act == 3) End(ToResult(r.Outcome), EndReason.FinalDuel);
        else
        {
            if (ToResult(r.Outcome) == Win(Me)) _rewards.Add(_act);
            Stage = Stage.Running;
        }
        Net.ReportDuelResult(NetDuelSession.ResultString(r.Outcome));
    }

    public void Quit()
    {
        End(Win(Other), EndReason.Forfeit);
        Net.Dispose();
    }

    private Seat Other => Me == Seat.Host ? Seat.Client : Seat.Host;
    private static MatchResult Win(Seat s) => s == Seat.Host ? MatchResult.HostWins : MatchResult.ClientWins;
    private static MatchResult ToResult(DuelOutcome o) => o switch
    {
        DuelOutcome.Player0Wins => MatchResult.HostWins,
        DuelOutcome.Player1Wins => MatchResult.ClientWins,
        DuelOutcome.Draw => MatchResult.Draw,
        _ => MatchResult.Ongoing,
    };

    /// <summary>The first result sticks.</summary>
    private void End(MatchResult result, EndReason reason)
    {
        if (Result != MatchResult.Ongoing) return;
        Result = result; Reason = reason; Stage = Stage.Over;
    }
}
