using Reqnroll;
using Sts2Pvp.DuelCore;
using Xunit;
using Adapter = Sts2Pvp.GameAdapter;

namespace GameAdapter.Tests.Steps;

/// <summary>Orb scenarios run on the real hot-seat session, with orb commands as the game layer records them.</summary>
[Binding]
public sealed class OrbSteps
{
    Adapter.HotSeatSession s = null!;
    Fighter ann = null!, ben = null!;
    static int Seat(string who) => who == "Ann" ? 0 : 1;

    static Adapter.GameCommand Hit(int n) => new(Adapter.CommandKind.Damage, n) { Unpowered = true };
    void Record(string id, bool turnEnd, params Adapter.GameCommand[] cmds) =>
        s.AddPlay(new Adapter.CommandMapper().Map(new Adapter.CardInfo(id, id, cmds, TurnEnd: turnEnd)).Play);

    Adapter.HotSeatSession Open()
    {
        if (s == null) { s = new Adapter.HotSeatSession(ann, ben); s.Start(); }
        return s;
    }

    [Given(@"^an orb duel between Ann and Ben with (\d+) HP$")]
    public void Duel(int hp) { ann = new Fighter(hp); ben = new Fighter(hp); }

    [Given(@"^Ann has (\d+) Strength and Ben is Vulnerable in the orb duel$")]
    public void Powers_(int str) { ann.AddPower(Powers.Strength, str); ben.AddPower(Powers.Vulnerable, 2); }

    [Given(@"^(Ann|Ben) starts the turn holding (\w+)$")]
    public void Holding(string who, string orb) => Open().PublishOrbs(Seat(who), new[] { orb });

    [When(@"^Ann casts Dualcast evoking for (\d+)$")]
    public void Dualcast(int n) { Open(); Record("DUALCAST", false, Hit(n), Hit(n)); }

    [When(@"^Ann's Frost passive gives (\d+) block at the end of the turn$")]
    public void Frost(int n) { Open(); Record("ORB_PASSIVES_END", true, new Adapter.GameCommand(Adapter.CommandKind.GainBlock, n, Target: Adapter.CommandTarget.Self) { Unpowered = true }); }

    [When(@"^Ann's Lightning passive deals (\d+) at the end of the turn$")]
    public void Lightning(int n) { Open(); Record("ORB_PASSIVES_END", true, Hit(n)); }

    [When(@"^Ann passes the screen$")]
    public void Pass() { Open().EndPlanning(); s.ConfirmHandoff(); }

    [When(@"^Ben strikes for (\d+)$")]
    public void Strike(int n) => s.AddPlay(Cards.Strike(n));

    [When(@"^Ben finishes the orb turn$")]
    public void Finish() => s.EndPlanning();

    [Then(@"^Ben sees the orbs (\w+)$")]
    public void Sees(string orb) => Assert.Equal(new[] { orb }, s.OpponentOrbs);

    [Then(@"^(Ann|Ben) has (\d+) HP in the orb duel$")]
    public void Hp(string who, int hp) => Assert.Equal(hp, s.State[Seat(who)].Hp);
}
