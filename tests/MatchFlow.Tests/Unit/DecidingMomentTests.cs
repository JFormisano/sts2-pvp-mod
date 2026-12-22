using Sts2Pvp.GameAdapter;

namespace MatchFlow.Tests.Unit;

/// <summary>
/// Cuts the link, quits, crashes or breaks a game after every message around the deciding moment, on both sides and in
/// every order the two directions can arrive in.
/// </summary>
public class DecidingMomentTests
{
    public enum Ending { Cut, Quit, CutThenQuit, Crash, Error }

    public enum Scenario
    {
        FinalDuelHostWins, FinalDuelClientWins, Tiebreaker,
        DeadThenPassed, DiedBehind, BossOnTheDeathFloor, BothDied,
    }

    private sealed record Game(RealPair Match, SteppedLink Link, MatchResult Truth);

    private static Game Start(Scenario s)
    {
        var link = new SteppedLink();
        var m = new RealPair("S", link.Ends[0], link.Ends[1]);
        MatchResult truth;
        if (s <= Scenario.Tiebreaker)
        {
            m.Act(1, null); m.Act(2, null);
            m.BothBoss(3);
            if (s == Scenario.Tiebreaker) m.Decide(null);
            link.Auto = false;
            Play[] none = Array.Empty<Play>(), kill = { Drive.Kill }, hit = { Drive.Hit(5) };
            var (host, client, result) = s switch
            {
                Scenario.FinalDuelHostWins => (kill, none, MatchResult.HostWins),
                Scenario.FinalDuelClientWins => (none, kill, MatchResult.ClientWins),
                _ => (none, hit, MatchResult.ClientWins),
            };
            m.Host.EndTurn(host); m.Client.EndTurn(client);
            truth = result;
        }
        else
        {
            link.Auto = false;
            switch (s)
            {
                case Scenario.DeadThenPassed: m.Host.Die(1, 5); m.Client.ReachFloor(1, 6); truth = MatchResult.ClientWins; break;
                case Scenario.DiedBehind: m.Client.ReachFloor(1, 9); m.Host.Die(1, 5); truth = MatchResult.ClientWins; break;
                case Scenario.BossOnTheDeathFloor: m.Client.Die(1, Drive.BossFloor); m.Host.BeatBoss(1, Drive.BossFloor); truth = MatchResult.HostWins; break;
                default: m.Host.Die(1, 9); m.Client.Die(1, 5); truth = MatchResult.HostWins; break;
            }
        }
        return new Game(m, link, truth);
    }

    public static IEnumerable<object[]> Cases() =>
        from s in Enum.GetValues<Scenario>() from e in Enum.GetValues<Ending>() from who in Enum.GetValues<Seat>()
        where e != Ending.Cut || who == Seat.Host
        select new object[] { s, e, who };

    /// <summary>
    /// One delivery order to every state the two sides can be in. A side's state depends only on how many of the other's
    /// frames it has read, so orders that read the same two counts are the same case.
    /// </summary>
    private static List<Seat[]> Orders(Scenario s)
    {
        var all = new List<Seat[]>();
        var seen = new HashSet<(int, int)>();
        var todo = new Stack<Seat[]>();
        todo.Push(Array.Empty<Seat>());
        while (todo.Count > 0)
        {
            var prefix = todo.Pop();
            if (!seen.Add((prefix.Count(x => x == Seat.Host), prefix.Count(x => x == Seat.Client)))) continue;
            Assert.True(seen.Count < 500, "the two sides never stop talking");
            all.Add(prefix);
            var g = Start(s);
            Play(g, prefix);
            foreach (var from in Enum.GetValues<Seat>())
                if (g.Link.CanDeliver(from)) todo.Push(prefix.Append(from).ToArray());
        }
        return all;
    }

    private static void Play(Game g, Seat[] order)
    {
        foreach (var from in order)
        {
            g.Link.Deliver(from);
            g.Match.PumpOne(from.Other());
        }
    }

    private static bool HasResult(Game g, Seat s)
    {
        var session = g.Match.Session(s);
        return session.Result != null || session.Duel is { Outcome: not Sts2Pvp.DuelCore.DuelOutcome.Ongoing };
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void EndingAtAnyStepNeverGivesTwoWinnersOrUndoesAResult(Scenario scenario, Ending ending, Seat who)
    {
        foreach (var order in Orders(scenario))
        {
            var g = Start(scenario);
            Play(g, order);
            var had = new[] { HasResult(g, Seat.Host), HasResult(g, Seat.Client) };
            var m = g.Match;
            switch (ending)
            {
                case Ending.Cut: g.Link.Cut(); break;
                case Ending.Quit: m.Session(who).Forfeit(); break;
                case Ending.CutThenQuit: g.Link.Cut(); m.Session(who).Forfeit(); break;
                case Ending.Crash: g.Link.Crash(who); m.Freeze(who); break;
                case Ending.Error: m.Session(who).Abort("test"); break;
            }
            // Whatever is still on its way arrives, then silence long enough for the link to time out.
            for (bool more = true; more;)
            {
                more = false;
                foreach (var from in Enum.GetValues<Seat>())
                    if (g.Link.CanDeliver(from)) { g.Link.Deliver(from); m.Pump(); more = true; }
            }
            g.Link.Auto = true;
            m.Advance(TimeSpan.FromSeconds(30));

            var at = $"{scenario} {ending} by {who} after [{string.Join(",", order)}]";
            MatchResult host = m.Host.Result, client = m.Client.Result;
            var (mine, theirs) = who == Seat.Host ? (host, client) : (client, host);
            var quitterLoses = Drive.Wins(who.Other());
            Assert.False(host == MatchResult.HostWins && client == MatchResult.ClientWins, at + ": two winners");

            switch (ending)
            {
                case Ending.Cut:
                    foreach (var r in new[] { host, client }) Assert.True(r == g.Truth || r == MatchResult.NoResult, $"{at}: {host}/{client}");
                    if (had[0]) Assert.True(host == g.Truth, $"{at}: host lost its result, {host}");
                    if (had[1]) Assert.True(client == g.Truth, $"{at}: client lost its result, {client}");
                    break;
                case Ending.Quit:
                    Assert.True(host == client, $"{at}: {host}/{client}");
                    Assert.True(host == g.Truth || host == quitterLoses, $"{at}: {host}");
                    if (had[(int)who]) Assert.True(host == g.Truth, $"{at}: quitting undid a result, {host}");
                    break;
                case Ending.CutThenQuit:
                    Assert.True(mine == g.Truth || mine == quitterLoses, $"{at}: quitter {mine}");
                    Assert.True(theirs == g.Truth || theirs == MatchResult.NoResult, $"{at}: other {theirs}");
                    break;
                case Ending.Crash:
                    Assert.True(theirs == g.Truth || theirs == MatchResult.NoResult, $"{at}: {theirs}");
                    if (had[1 - (int)who]) Assert.True(theirs == g.Truth, $"{at}: survivor lost its result, {theirs}");
                    break;
                case Ending.Error:
                    Assert.True(host == client, $"{at}: {host}/{client}");
                    Assert.True(host == g.Truth || host == MatchResult.NoResult, $"{at}: {host}");
                    break;
            }
        }
    }

    [Theory]
    [MemberData(nameof(All))]
    public void WithNothingGoingWrongBothGetTheResult(Scenario scenario)
    {
        foreach (var order in Orders(scenario))
        {
            var g = Start(scenario);
            Play(g, order);
            if (g.Link.CanDeliver(Seat.Host) || g.Link.CanDeliver(Seat.Client)) continue;
            g.Link.Auto = true;
            g.Match.Pump();
            Assert.Equal((g.Truth, g.Truth), (g.Match.Host.Result, g.Match.Client.Result));
        }
    }

    public static IEnumerable<object[]> All() => Enum.GetValues<Scenario>().Select(s => new object[] { s });

    // ---- a death by Poison at the next turn start, while the deciding turn is still on screen ----

    private static (RealPair, SteppedLink) PoisonedOnScreen()
    {
        var link = new SteppedLink();
        var m = new RealPair("S", link.Ends[0], link.Ends[1]);
        m.Act(1, null); m.Act(2, null);
        m.BothBoss(3);
        m.Client.EndTurn(new Play("Poison", new ApplyPower(PowerTarget.Opponent, Powers.Poison, 999)));
        m.Host.EndTurn();
        Tick(m); // the reveals arrive; neither result screen has been closed
        Assert.Equal((MatchPhase.Dueling, MatchPhase.Dueling), (m.Session(Seat.Host).Phase, m.Session(Seat.Client).Phase));
        return (m, link);
    }

    private static void Tick(RealPair m)
    {
        for (int i = 0; i < 6; i++) { m.Session(Seat.Host).Tick(); m.Session(Seat.Client).Tick(); }
    }

    private static void AssertClientWon(RealPair m)
    {
        foreach (var (s, v) in new[] { (Seat.Host, MatchVerdict.Loss), (Seat.Client, MatchVerdict.Win) })
            Assert.Equal((v, MatchEndReason.FinalDuel), (m.Session(s).Result!.Verdict, m.Session(s).Result!.Reason));
    }

    [Fact]
    public void ACutOnTheResolvedScreenKeepsTheDeathThatIsComing()
    {
        var (m, link) = PoisonedOnScreen();
        link.Cut();
        m.Advance(TimeSpan.FromSeconds(30));
        AssertClientWon(m);
    }

    [Theory]
    [InlineData(Seat.Host)]
    [InlineData(Seat.Client)]
    public void QuittingOnTheResolvedScreenKeepsTheDeathThatIsComing(Seat quitter)
    {
        var (m, _) = PoisonedOnScreen();
        m.Session(quitter).Forfeit();
        Tick(m);
        AssertClientWon(m);
    }

    [Theory]
    [InlineData(Seat.Host)]
    [InlineData(Seat.Client)]
    public void ClosingTheResultScreenFirstWaitsForTheOtherSide(Seat first)
    {
        var (m, _) = PoisonedOnScreen();
        m.Session(first).Duel!.Continue();
        Tick(m);
        m.Session(first.Other()).Duel!.Continue();
        Tick(m);
        AssertClientWon(m);
    }
}
