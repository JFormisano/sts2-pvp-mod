using MatchFlow.Tests.Support;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Xunit;

namespace MatchFlow.Tests.EndToEnd;

/// <summary>Random picks, Ready presses and take-backs, with messages delivered one at a time in either direction.</summary>
public class RandomLobbyTests
{
    private static readonly string[] Characters = { "IRONCLAD", "SILENT", "DEFECT" };

    [Fact]
    public void Both_games_start_together_with_the_same_two_characters_or_not_at_all()
    {
        int started = 0, guestOverruled = 0;
        for (int seed = 0; seed < 5000; seed++)
        {
            var random = new Random(seed);
            var link = new SteppedLink();
            var sides = new NetMatchSession[2];
            var starts = new List<(string Seed, string Mine, string Theirs)>[] { new(), new() };
            for (int i = 0; i < 2; i++)
            {
                int me = i;
                var s = sides[i] = new NetMatchSession(new NetSession(link.Ends[i], i == 0,
                    new SessionOptions { Seed = i == 0 ? "SEED" : "", Character = "IRONCLAD", Clock = new ManualClock() }));
                s.MatchStarted += m => starts[me].Add((m, s.LocalCharacter, s.OpponentCharacter!));
            }
            sides[0].Start(); sides[1].Start();
            for (int i = 0; i < 3; i++) { sides[0].Tick(); sides[1].Tick(); }
            link.Auto = false;

            void Deliver(int from)
            {
                if (!link.CanDeliver((Seat)from)) return;
                link.Deliver((Seat)from);
                sides[1 - from].Tick();
            }

            var guestPick = "IRONCLAD";
            for (int step = 0; step < 60; step++)
            {
                int who = random.Next(2);
                var side = sides[who];
                switch (random.Next(5))
                {
                    case 0:
                        var pick = Characters[random.Next(3)];
                        side.PickCharacter(pick);
                        if (who == 1 && !side.LocalReady) guestPick = pick; // what the guest's screen shows
                        break;
                    case 1: if (side.CanReady) side.Ready(); break;
                    case 2: side.Unready(); break;
                    default: Deliver(who); break;
                }
            }
            while (link.CanDeliver(Seat.Host) || link.CanDeliver(Seat.Client)) { Deliver(0); Deliver(1); }

            var (host, guest) = (sides[0], sides[1]);
            var why = $"seed {seed}";
            Assert.True(starts[0].Count == starts[1].Count && starts[0].Count <= 1, why);
            if (starts[0].Count == 1)
            {
                started++;
                var (h, g) = (starts[0][0], starts[1][0]);
                Assert.True(h.Seed == "SEED" && g.Seed == "SEED" && h.Mine == g.Theirs && h.Theirs == g.Mine, why);
                Assert.True(host.LocalCharacter == guest.OpponentCharacter && guest.LocalCharacter == host.OpponentCharacter, why);
                if (g.Mine != guestPick) guestOverruled++;
            }
            else
            {
                // Nothing left in flight: each side's idea of the other is right, and two ready players do not sit waiting.
                Assert.True(host.OpponentReady == guest.LocalReady && guest.OpponentReady == host.LocalReady, why);
                Assert.True(host.OpponentCharacter == guest.LocalCharacter && guest.OpponentCharacter == host.LocalCharacter, why);
                Assert.False(host.LocalReady && guest.LocalReady, why);
            }
        }
        Assert.True(started > 1000);
        Assert.True(guestOverruled > 0); // the window exists: the guest can be started with a pick they had just changed
    }
}
