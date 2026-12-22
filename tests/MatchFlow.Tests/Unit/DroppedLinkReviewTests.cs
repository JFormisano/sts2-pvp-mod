using Sts2Pvp.GameAdapter;

namespace MatchFlow.Tests.Unit;

/// <summary>Review of bug 6 (PR #35): the cases <see cref="DecidingMomentTests"/> does not reach.</summary>
public class DroppedLinkReviewTests
{
    // ---- the link closes, and the run hook fires before the next Tick notices ----

    public enum Hook { FloorEntered, BossDefeated, PlayerDied }

    /// <summary>The other side never heard the move that would decide it, so this side must not win or lose by it.</summary>
    [Theory]
    [InlineData(Hook.FloorEntered)]
    [InlineData(Hook.BossDefeated)]
    [InlineData(Hook.PlayerDied)]
    public void AMoveMadeAfterTheLinkClosedDecidesNothing(Hook hook)
    {
        var link = new SteppedLink();
        var m = new RealPair("S", link.Ends[0], link.Ends[1]);
        if (hook == Hook.PlayerDied) m.Client.ReachFloor(1, 9); // the host dies behind them
        else m.Host.Die(1, hook == Hook.BossDefeated ? Drive.BossFloor : 5);
        m.Pump();
        var mover = hook == Hook.PlayerDied ? Seat.Host : Seat.Client;

        link.Crash(mover.Other());
        switch (hook)
        {
            case Hook.FloorEntered: m.Client.ReachFloor(1, 6); break;
            case Hook.BossDefeated: m.Client.BeatBoss(1, Drive.BossFloor); break;
            default: m.Host.Die(1, 5); break;
        }
        m.Freeze(mover.Other());
        m.Advance(TimeSpan.FromSeconds(30));

        var r = mover == Seat.Host ? m.Host.Result : m.Client.Result;
        Assert.Equal(MatchResult.NoResult, r);
    }

    // ---- winning at the act boss: the game must be held while the result is confirmed ----

    /// <summary>MatchFlow.HoldAtActEndAsync goes on to the next act when the phase is still InRun after BossDefeated.</summary>
    [Fact]
    public void BeatingTheBossOnTheDeathFloorHoldsTheRunUntilTheResultIsIn()
    {
        var link = new SteppedLink();
        var m = new RealPair("S", link.Ends[0], link.Ends[1]);
        m.Client.Die(1, Drive.BossFloor);
        m.Pump();
        link.Auto = false; // the answer is still on its way
        m.Host.BeatBoss(1, Drive.BossFloor);

        Assert.NotEqual(MatchPhase.InRun, m.Session(Seat.Host).Phase);
    }

    // ---- Poison death still to come, with the turn on screen: every state, every ending ----

    public enum Ending { Cut, Quit, CutThenQuit, Crash, Error }

    private enum Move { FromHost, FromClient, HostContinues, ClientContinues }

    private static (RealPair, SteppedLink) Poisoned()
    {
        var link = new SteppedLink();
        var m = new RealPair("S", link.Ends[0], link.Ends[1]);
        m.Act(1, null); m.Act(2, null);
        m.BothBoss(3);
        link.Auto = false;
        m.Client.EndTurn(new Play("Poison", new ApplyPower(PowerTarget.Opponent, Powers.Poison, 999)));
        m.Host.EndTurn();
        return (m, link);
    }

    private static bool Can(RealPair m, SteppedLink link, Move move)
    {
        if (move is Move.FromHost or Move.FromClient) return link.CanDeliver((Seat)move);
        var s = m.Session((Seat)(move - Move.HostContinues));
        return s.Phase == MatchPhase.Dueling && s.Duel!.Phase == AdapterPhase.TurnResolved;
    }

    private static void Do(RealPair m, SteppedLink link, Move move)
    {
        if (move is Move.FromHost or Move.FromClient)
        {
            link.Deliver((Seat)move);
            m.Session(((Seat)move).Other()).Tick();
        }
        else m.Session((Seat)(move - Move.HostContinues)).Duel!.Continue();
    }

    private static List<Move[]> Orders()
    {
        var all = new List<Move[]>();
        var seen = new HashSet<string>();
        var todo = new Stack<Move[]>();
        todo.Push(Array.Empty<Move>());
        while (todo.Count > 0)
        {
            var prefix = todo.Pop();
            // A side's state depends on what it has read and whether, and after how much reading, it continued.
            var key = string.Join("|", new[] { Seat.Host, Seat.Client }.Select(s =>
            {
                var from = (Move)(int)s.Other();
                int at = Array.IndexOf(prefix, Move.HostContinues + (int)s);
                return $"{prefix.Count(x => x == from)},{(at < 0 ? -1 : prefix.Take(at).Count(x => x == from))}";
            }));
            if (!seen.Add(key)) continue;
            Assert.True(seen.Count < 2000, "the two sides never stop talking");
            all.Add(prefix);
            var (m, link) = Poisoned();
            foreach (var move in prefix) Do(m, link, move);
            foreach (var move in Enum.GetValues<Move>())
                if (Can(m, link, move)) todo.Push(prefix.Append(move).ToArray());
        }
        return all;
    }

    public static IEnumerable<object[]> Cases() =>
        from e in Enum.GetValues<Ending>() from who in Enum.GetValues<Seat>()
        where e != Ending.Cut || who == Seat.Host
        select new object[] { e, who };

    [Theory]
    [MemberData(nameof(Cases))]
    public void PoisonDeathNeverGivesDifferentWinners(Ending ending, Seat who)
    {
        var truth = MatchResult.ClientWins;
        foreach (var order in Orders())
        {
            var (m, link) = Poisoned();
            foreach (var move in order) Do(m, link, move);
            switch (ending)
            {
                case Ending.Cut: link.Cut(); break;
                case Ending.Quit: m.Session(who).Forfeit(); break;
                case Ending.CutThenQuit: link.Cut(); m.Session(who).Forfeit(); break;
                case Ending.Crash: link.Crash(who); m.Freeze(who); break;
                case Ending.Error: m.Session(who).Abort("test"); break;
            }
            for (bool more = true; more;)
            {
                more = false;
                foreach (var from in Enum.GetValues<Seat>())
                    if (link.CanDeliver(from)) { link.Deliver(from); m.Pump(); more = true; }
            }
            link.Auto = true;
            m.Advance(TimeSpan.FromSeconds(30));

            var at = $"{ending} by {who} after [{string.Join(",", order)}]";
            MatchResult host = m.Host.Result, client = m.Client.Result;
            var (mine, theirs) = who == Seat.Host ? (host, client) : (client, host);
            var quitterLoses = Drive.Wins(who.Other());
            switch (ending)
            {
                case Ending.Cut:
                    foreach (var r in new[] { host, client }) Assert.True(r == truth || r == MatchResult.NoResult, $"{at}: {host}/{client}");
                    break;
                case Ending.Quit:
                    Assert.True(host == client && (host == truth || host == quitterLoses), $"{at}: {host}/{client}");
                    break;
                case Ending.CutThenQuit:
                    Assert.True((mine == truth || mine == quitterLoses) && (theirs == truth || theirs == MatchResult.NoResult), $"{at}: {host}/{client}");
                    break;
                case Ending.Crash:
                    Assert.True(theirs == truth || theirs == MatchResult.NoResult, $"{at}: {theirs}");
                    break;
                case Ending.Error:
                    Assert.True(host == client && (host == truth || host == MatchResult.NoResult), $"{at}: {host}/{client}");
                    break;
            }
        }
    }

    // ---- a connected opponent whose duel never moves on ----

    [Fact]
    public void AnOpponentStuckOnTheResolvedScreenCannotTurnTheResultIntoALoss()
    {
        var (m, link) = Poisoned();
        link.Auto = true;
        while (Can(m, link, Move.FromHost) || Can(m, link, Move.FromClient))
            foreach (var move in new[] { Move.FromHost, Move.FromClient })
                if (Can(m, link, move)) Do(m, link, move);
        m.Session(Seat.Client).Tick();
        m.Session(Seat.Client).Duel!.Continue(); // the client's screen moves on; the host's never does
        for (int i = 0; i < 6; i++) { m.Session(Seat.Host).Tick(); m.Session(Seat.Client).Tick(); }
        Assert.Null(m.Session(Seat.Client).Result); // waiting, for as long as the host stays connected

        m.Session(Seat.Client).Forfeit();
        m.Session(Seat.Host).Tick();

        Assert.Equal((MatchVerdict.Win, MatchVerdict.Loss), (m.Session(Seat.Client).Result!.Verdict, m.Session(Seat.Host).Result!.Verdict));
    }

    // ---- what a player can still do by dropping the link (allowed by the current rules, recorded for Jacob) ----

    /// <summary>A dead player who sees the survivor closing in cuts the link first: no result instead of a loss.</summary>
    [Fact]
    public void CuttingTheLinkBeforeTheDecidingMoveIsNoResult()
    {
        var link = new SteppedLink();
        var m = new RealPair("S", link.Ends[0], link.Ends[1]);
        m.Host.Die(1, 5);
        m.Client.ReachFloor(1, 5);
        m.Pump();
        link.Crash(Seat.Host); // the process is killed: no goodbye
        m.Freeze(Seat.Host);
        m.Advance(TimeSpan.FromSeconds(30));

        Assert.Equal(MatchResult.NoResult, m.Client.Result);
    }

    /// <summary>Until the 20 s timeout notices a silent link, moves still decide the run for the side that makes them.</summary>
    [Fact]
    public void ASilentLinkLeavesTheSurvivorAWinnerAndTheDeadPlayerWithNoResult()
    {
        var link = new SteppedLink();
        var m = new RealPair("S", link.Ends[0], link.Ends[1]);
        m.Host.Die(1, 5);
        m.Pump();
        link.Cut();
        m.Client.ReachFloor(1, 6);
        m.Advance(TimeSpan.FromSeconds(30));

        Assert.Equal((MatchResult.NoResult, MatchResult.ClientWins), (m.Host.Result, m.Client.Result));
    }

    // ---- a build without this fix (protocol 1) ----

    [Fact]
    public void ABuildWithoutTheDecidedMessageIsRefusedEvenWithTheSameModVersion()
    {
        var (a, b) = Sts2Pvp.NetLink.Transport.LoopbackTransport.CreatePair();
        var host = new Sts2Pvp.NetLink.NetSession(a, true, new Sts2Pvp.NetLink.SessionOptions { GameVersion = "1", ModVersion = "1" });
        b.Send(System.Text.Encoding.UTF8.GetBytes("""{"t":"hello","protocolVersion":1,"gameVersion":"1","modVersion":"1","playerName":"Old"}"""));
        host.Pump();

        Assert.False(host.HandshakeComplete);
        Assert.Equal(Sts2Pvp.NetLink.SessionPhase.Disconnected, host.Phase);
    }
}
