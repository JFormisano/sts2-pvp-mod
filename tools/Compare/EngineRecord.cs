using System.Diagnostics;
using System.Text;
using Sts2Pvp.DuelCore;

namespace Sts2Pvp.Compare;

/// <summary>Plays the random duels and writes down everything the engine says about each one.</summary>
internal static class EngineRecord
{
    private const int MaxTurns = 30;

    public static string Trace(int seed)
    {
        var r = new Random(seed);
        var sb = new StringBuilder();
        try
        {
            var duel = RandomDuels.Start(r);
            for (int t = 0; t < MaxTurns && duel.Outcome == DuelOutcome.Ongoing; t++)
            {
                Turn(sb, "begin", duel.BeginTurn(), duel);
                if (duel.Outcome != DuelOutcome.Ongoing) break;
                var a = Queue(sb, duel, 0, RandomDuels.RandomPlays(r));
                var b = Queue(sb, duel, 1, RandomDuels.RandomPlays(r));
                Turn(sb, "resolve", duel.ResolveTurn(a, b), duel);
            }
            if (seed % 7 == 0)
            {
                var tb = Duel.RunTiebreaker(duel.State[0], duel.State[1], RandomDuels.RandomPlays(r), RandomDuels.RandomPlays(r), duel.Rules);
                sb.Append("tiebreaker ").Append(Dump.Of(tb)).Append('\n');
            }
        }
        catch (Exception e) { sb.Append("threw ").Append(e.GetType().Name).Append(' ').Append(e.Message).Append('\n'); }
        return sb.ToString();
    }

    /// <summary>What the planning screen shows as each card is queued, with calculated amounts fixed as the game fixes them.</summary>
    private static Play[] Queue(StringBuilder sb, Duel duel, int me, Play[] plays)
    {
        var preview = new OpponentPreview(duel.State, me, duel.Rules);
        foreach (var play in plays)
        {
            preview.Add(Formulas.Fix(play, preview.Self, preview.Opponent));
            sb.Append("preview").Append(me).Append(' ').Append(preview.State.ComputeHash())
              .Append(" damage=").Append(preview.DamageDealt).Append(" losses=").Append(preview.SelfHpLosses)
              .Append(" block=").Append(preview.BlockWhenAttacksStart(Array.Empty<Play>())).Append('\n');
        }
        return preview.Plays.ToArray();
    }

    private static void Turn(StringBuilder sb, string what, TurnResult result, Duel duel)
    {
        sb.Append(what).Append(" turn=").Append(duel.State.Turn).Append(" outcome=").Append(result.Outcome).Append(" hash=").Append(result.StateHash).Append('\n');
        foreach (var e in result.Events) sb.Append("  ").Append(e).Append('\n');
        for (int p = 0; p < 2; p++) sb.Append("  fighter").Append(p).Append(' ').Append(Dump.Of(duel.State[p])).Append('\n');
    }

    public static IEnumerable<string> Lines(int count)
    {
        var digests = new string[count];
        Parallel.For(0, count, seed => digests[seed] = Dump.Digest(Trace(seed)));
        return digests.Select((d, seed) => $"engine {seed} {d}");
    }

    /// <summary>Time and memory for a fixed set of duels, engine only (the plays are made before the clock starts).</summary>
    public static string Speed(int duels = 20000, int repeats = 9)
    {
        var times = new List<double>();
        long bytes = 0, turns = 0;
        for (int run = 0; run <= repeats; run++)
        {
            var set = new (Duel Duel, List<(Play[] A, Play[] B)> Turns)[duels];
            for (int seed = 0; seed < duels; seed++)
            {
                var r = new Random(seed);
                var duel = RandomDuels.Start(r);
                set[seed] = (duel, Enumerable.Range(0, MaxTurns).Select(_ => (RandomDuels.RandomPlays(r), RandomDuels.RandomPlays(r))).ToList());
            }
            GC.Collect();
            long before = GC.GetAllocatedBytesForCurrentThread();
            var clock = Stopwatch.StartNew();
            turns = 0;
            foreach (var (duel, plays) in set)
                foreach (var (a, b) in plays)
                {
                    if (duel.Outcome != DuelOutcome.Ongoing) break;
                    duel.BeginTurn();
                    if (duel.Outcome != DuelOutcome.Ongoing) break;
                    duel.ResolveTurn(a, b);
                    turns++;
                }
            clock.Stop();
            if (run == 0) continue; // warm-up
            bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            times.Add(clock.Elapsed.TotalMilliseconds);
        }
        times.Sort();
        return FormattableString.Invariant(
            $"{duels} duels, {turns} turns: median {times[times.Count / 2]:F0} ms (fastest {times[0]:F0}, slowest {times[^1]:F0}, {repeats} runs), {bytes / Math.Max(1, turns)} bytes allocated per turn");
    }
}
