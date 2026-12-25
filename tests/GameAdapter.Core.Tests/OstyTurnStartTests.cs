using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.GameAdapter.Coverage;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;
using Xunit;

public class OstyTurnStartTests
{
    [Fact]
    public void Both_screens_show_the_same_Osty_from_the_start_of_the_turn()
    {
        var (a, b) = LoopbackTransport.CreatePair();
        SessionOptions Options(string n) => new() { PlayerName = n, Seed = "S", Clock = new ManualClock() };
        var h = new NetSession(a, true, Options("h")); var c = new NetSession(b, false, Options("c"));
        void Pump() { for (int i = 0; i < 10; i++) { h.Pump(); c.Pump(); } }
        c.Start(); h.Start(); Pump(); h.SetReady(); c.SetReady(); Pump();
        h.FinishAct(1, 16); c.FinishAct(1, 16); Pump();
        var relics = new[] { "BOUND_PHYLACTERY" };
        var copies = new[] { h, c }.Select(n => new NetDuelSession(n, 1,
            new DuelLoadout(80, RelicTriggers.StartingOsty(relics), OstyEachTurn: RelicTriggers.OstyEachTurn(relics)).ToFighter(), new Fighter(80))).ToArray();
        foreach (var copy in copies) copy.Start();
        Pump();
        for (int turn = 1; turn <= 2; turn++)
        {
            foreach (var play in RelicTriggers.For(relics, turn)) copies[0].AddPlay(play);
            Assert.Equal(turn, copies[1].State[0].OstyHp);
            // The owner's screen is live while planning; the opponent's holds the start-of-turn numbers.
            Assert.Equal(copies[0].Preview!.Self.OstyHp, copies[1].State[0].OstyHp);
            copies[0].EndPlanning(); copies[1].EndPlanning(); Pump();
            foreach (var copy in copies) copy.Continue();
            Pump();
        }
    }
}
