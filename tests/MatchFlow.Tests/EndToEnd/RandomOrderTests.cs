using Sts2Pvp.GameAdapter;

namespace MatchFlow.Tests.EndToEnd;

/// <summary>Seeded random matches with messages left in flight. Whatever the timing, both games must agree and neither may get stuck.</summary>
public class RandomOrderTests
{
    [Fact]
    public void RandomMatchesAlwaysEndTheSameOnBothSides()
    {
        var seen = new HashSet<EndReason>();
        for (int seed = 0; seed < 3000; seed++)
        {
            try { seen.Add(Run(new Random(seed))); }
            catch (Exception e) { Assert.Fail($"seed {seed}: {e.Message}"); }
        }
        // Guard against the generator drifting into only one kind of ending.
        Assert.Superset(new HashSet<EndReason> { EndReason.Death, EndReason.FinalDuel, EndReason.Tiebreaker }, seen);
    }

    [Fact]
    public void ACutAtAnyMomentNeverProducesContradictingResults()
    {
        for (int seed = 0; seed < 1500; seed++)
        {
            var rng = new Random(seed);
            Run(rng, cutAt: rng.Next(200), seed);
        }
    }

    [Fact]
    public void AQuitAtAnyMomentNeverLetsBothSidesClaimTheWin()
    {
        for (int seed = 0; seed < 4000; seed++)
        {
            var rng = new Random(seed);
            Run(rng, quitAt: rng.Next(200), seed: seed);
        }
    }

    private static EndReason Run(Random rng, int cutAt = -1, int seed = 0, int quitAt = -1)
    {
        var m = new RealPair("R");
        var spot = new[] { (Act: 1, Floor: 0), (Act: 1, Floor: 0) };
        var nextBoss = new[] { 1, 1 };
        var died = new (int, int)?[2];
        const int Boss = 4; // short acts make ties and crossings common

        for (int step = 0; step < 600; step++)
        {
            if (step == quitAt)
            {
                var quitter = (Seat)rng.Next(2);
                m.Peer(quitter).Quit(); // whatever is still in flight stays unread until now
                m.Pump();
                m.Advance(TimeSpan.FromSeconds(30));
                var (h1, c1) = (m.Host.Result, m.Client.Result);
                Assert.True(h1 != MatchResult.Ongoing && c1 != MatchResult.Ongoing, $"seed {seed}: left running {h1}/{c1}");
                Assert.False(h1 == MatchResult.HostWins && c1 == MatchResult.ClientWins, $"seed {seed}: both claim the win");
                // The quitter may not have heard the deciding message yet. Then each side holds a loss for itself
                // (see LinkBreakLimitTests), so the quitter must be on the losing end of any disagreement.
                if (h1 != c1 && h1 != MatchResult.NoResult && c1 != MatchResult.NoResult)
                    Assert.Equal(Drive.Wins(quitter.Other()), quitter == Seat.Host ? h1 : c1);
                return EndReason.Forfeit;
            }
            if (step == cutAt)
            {
                m.CutLink();
                m.Advance(TimeSpan.FromSeconds(30));
                // The last message can always be lost, so one side may know a result the other never heard.
                // What must never happen: two different decided results, or a side left in a match.
                var (h0, c0) = (m.Host.Result, m.Client.Result);
                Assert.True(h0 != MatchResult.Ongoing && c0 != MatchResult.Ongoing, $"seed {seed}: left running {h0}/{c0}");
                Assert.True(h0 == c0 || h0 == MatchResult.NoResult || c0 == MatchResult.NoResult, $"seed {seed}: {h0} vs {c0}");
                return EndReason.ConnectionLost;
            }
            var s = (Seat)rng.Next(2);
            int i = (int)s;
            var session = m.Session(s);
            if (rng.Next(3) == 0) { m.PumpOne(s); continue; }

            if (session.Phase == MatchPhase.InRun)
            {
                var (act, floor) = spot[i];
                if (floor == Boss && nextBoss[i] > act && act < 3) { act++; floor = 0; }
                if (floor == Boss) continue;
                if (rng.Next(25) == 0)
                {
                    spot[i] = (act, floor + 1);
                    died[i] = spot[i];
                    m.Peer(s).Die(act, floor + 1);
                }
                else if (floor + 1 == Boss)
                {
                    spot[i] = (act, Boss);
                    nextBoss[i] = act + 1;
                    m.Peer(s).BeatBoss(act, Boss);
                }
                else
                {
                    spot[i] = (act, floor + 1);
                    m.Peer(s).ReachFloor(act, floor + 1);
                }
            }
            else if (session.Phase == MatchPhase.Dueling && session.Duel!.Phase == AdapterPhase.Planning)
            {
                m.Peer(s).EndTurn(rng.Next(3) == 0 ? new[] { Drive.Kill } : Array.Empty<Play>());
            }
        }

        // Finish any duel nobody happened to finish, then deliver everything.
        for (int n = 0; n < 40; n++)
        {
            m.Pump();
            foreach (var s in new[] { Seat.Host, Seat.Client })
                if (m.Session(s).Phase == MatchPhase.Dueling && m.Session(s).Duel!.Phase == AdapterPhase.Planning)
                    m.Peer(s).EndTurn(s == Seat.Host ? new[] { Drive.Kill } : Array.Empty<Play>());
        }
        m.Pump();

        Assert.Equal(m.Host.Result, m.Client.Result);
        Assert.Equal(m.Host.Reason, m.Client.Reason);
        if (m.Host.Result == MatchResult.Ongoing)
        {
            // Not decided is fine only if someone can still play on.
            Assert.True(new[] { Seat.Host, Seat.Client }.Any(s =>
                m.Session(s).Phase == MatchPhase.InRun && spot[(int)s] != (3, Boss)),
                $"stuck: {m.Session(Seat.Host).Phase} at {spot[0]}, {m.Session(Seat.Client).Phase} at {spot[1]}");
            return EndReason.None;
        }
        if (m.Host.Reason != EndReason.Death) return m.Host.Reason;
        if (died[0] is { } h && died[1] is { } c)
        {
            var expected = h.CompareTo(c) > 0 ? MatchResult.HostWins : h.CompareTo(c) < 0 ? MatchResult.ClientWins : MatchResult.Draw;
            // A death after the match was already decided on the other side does not reopen it.
            if (expected == m.Host.Result) return EndReason.Death;
        }
        Assert.NotEqual(MatchResult.Draw, m.Host.Result);
        int winner = m.Host.Result == MatchResult.HostWins ? 0 : 1;
        var lost = died[1 - winner];
        Assert.NotNull(lost);
        Assert.True(spot[winner].CompareTo(lost!.Value) >= 0, $"winner at {spot[winner]} never passed {lost}");
        return EndReason.Death;
    }
}
