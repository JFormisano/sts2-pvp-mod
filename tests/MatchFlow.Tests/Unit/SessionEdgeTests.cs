using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.Unit;

/// <summary>Behaviour that only the real session exposes: phases, result screens, and odd timings.</summary>
public class SessionEdgeTests
{
    private static RealPair New(DuelRules? clientRules = null) => new("S", clientRules: clientRules);

    [Fact]
    public void ADeadPlayerSpectatesUntilDecided()
    {
        var m = New();
        m.Die(Seat.Host, 1, 8);
        Assert.Equal(MatchPhase.Spectating, m.Session(Seat.Host).Phase);
        Assert.Equal(MatchPhase.InRun, m.Session(Seat.Client).Phase);
    }

    [Fact]
    public void SurvivorBehindSkipsDuelsAndWinsFurtherOn()
    {
        var m = New();
        m.Die(Seat.Client, 2, 5);
        m.Boss(Seat.Host, 1);
        m.Floor(Seat.Host, 2, 5);
        m.AssertOngoing();
        m.Floor(Seat.Host, 2, 6);
        m.AssertResult(MatchResult.HostWins, EndReason.Death);
        Assert.Empty(m.Host.Rewards);
    }

    [Fact]
    public void BossKillAndDeathOnTheSameFloorCrossingOnTheWireAgree()
    {
        var m = New();
        m.Host.BeatBoss(1, Drive.BossFloor);
        m.Client.Die(1, Drive.BossFloor);
        m.Pump();
        m.AssertResult(MatchResult.HostWins, EndReason.Death);
    }

    [Fact]
    public void ADeadPlayerWhoLeavesHandsOverTheMatch()
    {
        var m = New();
        m.Die(Seat.Client, 2, 5);
        m.Client.Quit(); m.Pump();
        Assert.Equal((MatchResult.HostWins, EndReason.Forfeit), (m.Host.Result, m.Host.Reason));
    }

    [Fact]
    public void BothLeavingAtOnceIsALossForEachQuitter()
    {
        var m = New();
        m.Host.Quit(); m.Client.Quit(); m.Pump();
        Assert.Equal(MatchResult.ClientWins, m.Host.Result);
        Assert.Equal(MatchResult.HostWins, m.Client.Result);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void BothDyingToPoisonAtTurnStartIsADrawnDuel(int act)
    {
        var m = New();
        for (int a = 1; a < act; a++) m.Act(a, null);
        m.BothBoss(act);
        var poison = new Play("Poison", new ApplyPower(PowerTarget.Opponent, Powers.Poison, 999));
        m.Turn(new[] { poison }, new[] { poison });
        m.AssertOngoing();
        Assert.Equal(act == 3 ? Stage.Tiebreaker : Stage.Running, m.Host.Stage);
        Assert.Equal(m.Host.Stage, m.Client.Stage);
        if (act != 3) return;
        Assert.Equal(new[] { 80, 80 }, m.Host.Duel!.Hp);
        m.Turn(new[] { Drive.Hit(5) }, Array.Empty<Play>());
        m.AssertResult(MatchResult.HostWins, EndReason.Tiebreaker);
    }

    [Fact]
    public void TurnTimerEndsAnUnattendedTiebreaker()
    {
        var m = New();
        m.Act(1, null); m.Act(2, null); m.Act(3, null);
        m.Client.EndTurn(Drive.Hit(5));
        m.Advance(TimeSpan.FromSeconds(125));
        m.AssertResult(MatchResult.ClientWins, EndReason.Tiebreaker);
    }

    [Fact]
    public void OstyComesIntoTheDuel()
    {
        var m = New();
        m.Session(Seat.Host).BossDefeated(1, 17, new DuelLoadout(70, OstyHp: 12), 30);
        m.Boss(Seat.Client, 1);
        Assert.Equal(12, m.Session(Seat.Client).Duel!.State[0].OstyHp);
        m.Turn(Array.Empty<Play>(), new[] { Drive.Hit(10) });
        Assert.Equal(new[] { 70, 80 }, m.Host.Duel!.Hp);
    }

    [Fact]
    public void GamesThatDisagreeAbandonTheMatchWithNoWinner()
    {
        var m = New(clientRules: new DuelRules { VulnerableMultiplier = 3 });
        m.BothBoss(1);
        var bash = new Play("Bash", new ApplyPower(PowerTarget.Opponent, Powers.Vulnerable, 2), new Damage(10));
        m.Turn(new[] { bash }, Array.Empty<Play>());
        // Both games close the result screen at once here, as the in-game hooks do at the next turn start.
        m.Advance(TimeSpan.FromSeconds(5));
        foreach (var s in new[] { Seat.Host, Seat.Client })
        {
            Assert.True(m.Session(s).Result != null, $"{s} never learned of the desync, phase {m.Session(s).Phase}");
            Assert.Equal((MatchVerdict.Abandoned, MatchEndReason.Desync), (m.Session(s).Result!.Verdict, m.Session(s).Result!.Reason));
        }
    }

    [Theory]
    [InlineData("2", "1")]
    [InlineData("1", "2")]
    public void VersionMismatchOrLeavingTheLobbyHasNoWinner(string clientGame, string clientMod)
    {
        var (a, b) = LoopbackTransport.CreatePair();
        var clock = new ManualClock();
        var host = new NetMatchSession(new NetSession(a, true, new() { GameVersion = "1", ModVersion = "1", Clock = clock }));
        var client = new NetMatchSession(new NetSession(b, false, new() { GameVersion = clientGame, ModVersion = clientMod, Clock = clock }));
        host.Start(); client.Start();
        for (int i = 0; i < 10; i++) { host.Tick(); client.Tick(); }
        Assert.Equal(MatchVerdict.Abandoned, host.Result?.Verdict);
        Assert.Equal(MatchVerdict.Abandoned, client.Result?.Verdict);
    }

    [Fact]
    public async Task AWholeMatchPlaysOverARealSocket()
    {
        var probe = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        probe.Start();
        int port = ((System.Net.IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        var accept = TcpTransport.AcceptAsync(port);
        using var client = await TcpTransport.ConnectAsync("127.0.0.1", port);
        using var host = await accept;

        var m = new RealPair("TCP", host, client);
        m.Act(1, Seat.Host);
        m.Act(2, Seat.Client);
        m.Act(3, null);
        m.Turn(new[] { Drive.Hit(5) }, new[] { Drive.Hit(6) });
        m.AssertResult(MatchResult.ClientWins, EndReason.Tiebreaker);
        Assert.Equal(new[] { 1 }, m.Host.Rewards);
        Assert.Equal(new[] { 2 }, m.Client.Rewards);
    }
}
