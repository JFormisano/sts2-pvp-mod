using MatchFlow.Tests.Support;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;

namespace MatchFlow.Tests.Unit;

/// <summary>
/// The time between both being ready and the duel, in which one player may still be choosing for their relics (still
/// <see cref="MatchPhase.InRun"/>) while the other already waits. And what the relics' max HP does to the fighters.
/// </summary>
public class PickUpReviewTests
{
    private static readonly CustomLoadout Starter = TestLoadout.Parse("cards=STRIKE*5,DEFEND*4,BASH");

    private sealed class Pair
    {
        public readonly SteppedLink Link = new();
        public readonly ManualClock Clock = new();
        public readonly NetMatchSession Host, Guest;
        public DuelSetupInfo? AtHost, AtGuest;

        public Pair(CustomDuelRules? rules = null, Func<string, LoadoutPool?>? pools = null)
        {
            NetMatchSession Session(int end, bool host) => new(
                new NetSession(Link.Ends[end], host, new SessionOptions { Seed = "S", Mode = MatchMode.CustomDuel, Clock = Clock, Rules = host ? rules?.Encode() : null }),
                pools: pools ?? (_ => LoadoutCheckTests.Pool));
            (Host, Guest) = (Session(0, true), Session(1, false));
            Host.DuelReady += i => AtHost = i;
            Guest.DuelReady += i => AtGuest = i;
            Host.Start(); Guest.Start(); Deliver();
            Host.Ready(); Guest.Ready(); Deliver();
        }

        public void Deliver() { for (int i = 0; i < 12; i++) { Host.Tick(); Guest.Tick(); } }

        public void Wait(int seconds, params NetMatchSession[] running)
        {
            for (int i = 0; i < seconds; i++)
            {
                Clock.Advance(TimeSpan.FromSeconds(1));
                foreach (var s in running) s.Tick();
            }
        }

        public NetMatchSession Side(bool host) => host ? Host : Guest;
    }

    private static void Report(NetMatchSession s, int maxHp = 80, int bonus = 0, CustomLoadout? build = null) =>
        s.BossDefeated(1, 1, new DuelLoadout(maxHp, Build: build ?? Starter, MaxHpBonus: bonus), maxHp);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_long_choice_times_nobody_out_and_the_duel_still_starts(bool hostChooses)
    {
        var p = new Pair();
        Report(p.Side(!hostChooses));
        p.Wait(45 * 60, p.Host, p.Guest);
        Assert.Equal((MatchPhase.InRun, MatchPhase.WaitingAtBoss), (p.Side(hostChooses).Phase, p.Side(!hostChooses).Phase));
        Report(p.Side(hostChooses));
        p.Deliver();
        Assert.Equal((MatchPhase.DuelStarting, MatchPhase.DuelStarting), (p.Host.Phase, p.Guest.Phase));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Quitting_while_choosing_loses_and_frees_the_one_waiting(bool hostChooses)
    {
        var p = new Pair();
        var (chooser, waiter) = (p.Side(hostChooses), p.Side(!hostChooses));
        Report(waiter);
        p.Deliver();
        chooser.Dispose();
        p.Wait(5, waiter);
        Assert.Equal((MatchVerdict.Win, MatchEndReason.Forfeit), (waiter.Result!.Verdict, waiter.Result.Reason));
        Assert.Null(waiter.Duel);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Forfeiting_while_the_other_chooses_ends_their_choice_as_a_win(bool hostChooses)
    {
        var p = new Pair();
        var (chooser, waiter) = (p.Side(hostChooses), p.Side(!hostChooses));
        Report(waiter);
        p.Deliver();
        waiter.Forfeit();
        p.Wait(5, chooser);
        Assert.Equal((MatchPhase.Over, MatchVerdict.Win), (chooser.Phase, chooser.Result!.Verdict));
        Report(chooser); // the game's task may still get here: it must be ignored, not throw
        Assert.Null(chooser.Duel);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void A_drop_while_choosing_leaves_nobody_waiting(bool hostChooses, bool silent)
    {
        var p = new Pair();
        var (chooser, waiter) = (p.Side(hostChooses), p.Side(!hostChooses));
        Report(waiter);
        p.Deliver();
        if (silent) p.Link.Cut();
        else p.Link.Crash(hostChooses ? Seat.Host : Seat.Client);
        p.Wait(60, waiter);
        if (silent) p.Wait(60, chooser);
        Assert.Equal((MatchVerdict.Abandoned, MatchEndReason.ConnectionLost), (waiter.Result!.Verdict, waiter.Result.Reason));
        if (silent) Assert.Equal(MatchEndReason.ConnectionLost, chooser.Result!.Reason);
    }

    [Theory]
    [InlineData(50, -70, 30, 1, 80)]        // more taken than the host gave: 1 HP, not an unusable fighter
    [InlineData(300, 10000, 0, 9999, 300)]
    public void Starting_health_with_relics_stays_in_range(int health, int hostBonus, int guestBonus, int hostHp, int guestHp)
    {
        var p = new Pair(new CustomDuelRules(StartingHealth: health));
        Report(p.Host, bonus: hostBonus);
        Report(p.Guest, bonus: guestBonus);
        p.Deliver();
        Assert.Equal((hostHp, guestHp), (p.AtHost!.Local.MaxHp, p.AtHost.Opponent.MaxHp));
        Assert.Equal((guestHp, hostHp), (p.AtGuest!.Local.MaxHp, p.AtGuest.Opponent.MaxHp));
    }

    [Fact]
    public void The_four_relics_that_need_setting_up_are_accepted_by_both_games()
    {
        string[] four = { "ARCHAIC_TOOTH", "DUSTY_TOME", "SEA_GLASS", "TOUCH_OF_OROBAS" };
        var pool = LoadoutCheckTests.Pool with { Relics = four.ToHashSet() };
        var p = new Pair(new CustomDuelRules(MaxRelics: 4), _ => pool);
        var build = TestLoadout.Parse("cards=STRIKE*5,DEFEND*4,BASH;relics=" + string.Join(",", four));
        Report(p.Host, build: build);
        Report(p.Guest, build: build);
        p.Deliver();
        Assert.Equal((MatchPhase.DuelStarting, MatchPhase.DuelStarting), (p.Host.Phase, p.Guest.Phase));
    }
}
