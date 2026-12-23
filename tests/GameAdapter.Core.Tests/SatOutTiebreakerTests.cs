using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;
using Xunit;

namespace Sts2Pvp.GameAdapter.Core.Tests;

/// <summary>Bug 87.</summary>
public class SatOutTiebreakerTests
{
    /// <summary>
    /// The guest sits out the host's Ambergris turn, and both die as that turn starts (the host's Inferno). The tiebreaker opens inside
    /// the loop of DuelBridge.ResolveTurnAsync, which runs during the enemy's turn: the guest's game has not given them a turn to play in.
    /// </summary>
    [Fact]
    public void A_tiebreaker_never_opens_while_a_player_sits_out_an_extra_turn()
    {
        var clock = new ManualClock();
        var (a, b) = LoopbackTransport.CreatePair();
        SessionOptions O(string n) => new() { PlayerName = n, Seed = "S", Clock = clock };
        var h = new NetSession(a, true, O("h")); var c = new NetSession(b, false, O("c"));
        void Pump() { for (int i = 0; i < 10; i++) { h.Pump(); c.Pump(); } }
        c.Start(); h.Start(); Pump(); h.SetReady(); c.SetReady(); Pump(); h.FinishAct(3, 48); c.FinishAct(3, 48); Pump();
        Fighter Host() => new(50) { Hp = 1 };
        Fighter Guest() => new(50) { Hp = 6 };
        var hs = new NetDuelSession(h, 3, Host(), Guest(), tiebreakOnDraw: true);
        var cs = new NetDuelSession(c, 3, Host(), Guest(), tiebreakOnDraw: true);
        hs.Start(); cs.Start(); Pump();

        hs.AddPlay(new Play("Ambergris", new ApplyPower(PowerTarget.Self, Powers.ExtraTurnLater, 1)) { Traits = PlayTraits.Potion });
        hs.AddPlay(new Play("Inferno", new ApplyPower(PowerTarget.Self, Powers.Inferno, 6)));
        hs.EndPlanning(); cs.EndPlanning(); Pump();
        Assert.Equal(AdapterPhase.TurnResolved, cs.Phase);
        Assert.True(cs.State.ExtraNext(0) && !cs.State.ExtraNext(1));

        // The loop of DuelBridge.ResolveTurnAsync on the guest's side.
        bool openedInTheEnemysTurn = false;
        while (cs.Phase == AdapterPhase.TurnResolved && cs.State.ExtraNext(0) && !cs.State.ExtraNext(1))
        {
            cs.Continue();
            openedInTheEnemysTurn |= cs.Phase == AdapterPhase.Planning; // ShowResolvedAsync now waits for the turn to resolve
        }
        Assert.True(cs.IsTiebreaker); // the case above really is the tiebreaker
        Assert.False(openedInTheEnemysTurn, "the guest's tiebreaker turn is open while their game is still in the enemy's turn");

        // The host can finish its tiebreaker turn before the guest's game reaches its own turn start.
        hs.Continue(); Pump();
        hs.EndPlanning(); Pump();
        Assert.True(cs.TiebreakerWaiting);
        cs.Continue(); Pump();
        Assert.Equal(AdapterPhase.Planning, cs.Phase);
        cs.EndPlanning(); Pump();
        Assert.Equal(AdapterPhase.Over, hs.Phase);
        Assert.Equal(AdapterPhase.Over, cs.Phase);
        Assert.Equal(hs.Outcome, cs.Outcome);
    }
}
