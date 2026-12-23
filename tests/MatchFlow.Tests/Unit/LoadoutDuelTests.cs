using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace MatchFlow.Tests.Unit;

/// <summary>Both games check both loadouts, and one that breaks the rules starts no duel.</summary>
public class LoadoutDuelTests
{
    private static readonly CustomLoadout Legal = Build("STRIKE*5,DEFEND*4,BASH");
    private static readonly CustomLoadout TooMany = Build("STRIKE*5,DEFEND*4,BASH,A*3,B*3,C*3,D*3");

    private static CustomLoadout Build(string cards) => TestLoadout.Parse("cards=" + cards);

    private static (NetMatchSession Host, NetMatchSession Guest, Action Deliver) Match(CustomDuelRules? rules = null, MatchMode mode = MatchMode.CustomDuel)
    {
        var (h, g) = LoopbackTransport.CreatePair();
        var clock = new ManualClock();
        NetMatchSession Session(ITransport t, bool host) =>
            new(new NetSession(t, host, new SessionOptions { Seed = "S", Mode = mode, Clock = clock, Rules = host ? rules?.Encode() : null }),
                pools: _ => LoadoutCheckTests.Pool);
        var (a, b) = (Session(h, true), Session(g, false));
        void Deliver() { for (int i = 0; i < 12; i++) { a.Tick(); b.Tick(); } }
        a.Start(); b.Start(); Deliver();
        a.Ready(); b.Ready(); Deliver();
        return (a, b, Deliver);
    }

    private static void Report(NetMatchSession s, CustomLoadout? build) => s.BossDefeated(1, 1, new DuelLoadout(80, Build: build), 80);

    [Fact]
    public void Two_legal_loadouts_start_the_duel()
    {
        var (host, guest, deliver) = Match();
        Report(host, Legal);
        Report(guest, null);
        deliver();
        Assert.Equal((MatchPhase.DuelStarting, MatchPhase.DuelStarting), (host.Phase, guest.Phase));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public void A_loadout_that_breaks_the_rules_starts_no_duel_on_either_game(bool hostCheats, bool cheaterReportsFirst)
    {
        var (host, guest, deliver) = Match();
        var (cheater, honest) = hostCheats ? (host, guest) : (guest, host);
        var (first, second) = cheaterReportsFirst ? (cheater, honest) : (honest, cheater);
        Report(first, first == cheater ? TooMany : Legal);
        deliver();
        Report(second, second == cheater ? TooMany : Legal);
        deliver();
        foreach (var s in new[] { host, guest })
        {
            Assert.Equal((MatchVerdict.Abandoned, MatchEndReason.BadLoadout), (s.Result!.Verdict, s.Result.Reason));
            Assert.Null(s.Duel);
        }
        Assert.StartsWith("Your loadout", cheater.Result!.Detail);
        Assert.StartsWith("Your opponent's loadout", honest.Result!.Detail);
    }

    [Fact]
    public void The_hosts_limits_apply()
    {
        var (host, guest, deliver) = Match(new CustomDuelRules(MinDeck: 11));
        Report(host, Legal);
        Report(guest, Legal);
        deliver();
        Assert.Equal(MatchEndReason.BadLoadout, host.Result!.Reason);
        Assert.Equal(MatchEndReason.BadLoadout, guest.Result!.Reason);
    }

    [Fact]
    public void A_deck_from_the_builder_reaches_both_games_as_it_was_built()
    {
        var (host, guest, deliver) = Match();
        var draft = new LoadoutDraft(LoadoutCheckTests.Pool);
        Assert.True(draft.Add("A", host.Rules));
        Assert.True(draft.Upgrade("BASH", host.Rules));
        CustomLoadout? hostGot = null, guestGot = null;
        host.DuelReady += i => hostGot = i.Local.Build;
        guest.DuelReady += i => guestGot = i.Opponent.Build;

        Report(host, draft.Loadout);
        Report(guest, null);
        deliver();

        Assert.Equal((MatchPhase.DuelStarting, MatchPhase.DuelStarting), (host.Phase, guest.Phase));
        Assert.Equal(draft.Cards, hostGot!.Cards);
        Assert.Equal(draft.Cards, guestGot!.Cards);
    }

    [Fact]
    public void A_full_match_has_no_loadout_rules()
    {
        var (host, guest, deliver) = Match(new CustomDuelRules(MinDeck: 40), MatchMode.Full);
        Report(host, null);
        Report(guest, null);
        deliver();
        Assert.Equal((MatchPhase.DuelStarting, MatchPhase.DuelStarting), (host.Phase, guest.Phase));
    }

    [Fact]
    public void Each_game_gets_the_others_whole_build_and_both_duels_agree()
    {
        var (host, guest, deliver) = Match(new CustomDuelRules(MaxRelics: 6, MaxPotions: 3));
        var hostBuild = TestLoadout.Parse("cards=STRIKE*5,DEFEND*4,BASH+,A+*3;relics=R1,R2,R3,R4,R5,R6;potions=P1*2,P2");
        DuelSetupInfo? atHost = null, atGuest = null;
        host.DuelReady += i => atHost = i;
        guest.DuelReady += i => atGuest = i;
        Report(host, hostBuild);
        Report(guest, Legal);
        deliver();
        Same(hostBuild, atGuest!.Opponent.Build);
        Same(Legal, atHost!.Opponent.Build);
        host.StartDuel(); guest.StartDuel(); deliver();
        Assert.Null(host.Result);
        Assert.Equal((AdapterPhase.Planning, AdapterPhase.Planning), (host.Duel!.Phase, guest.Duel!.Phase));

        static void Same(CustomLoadout sent, CustomLoadout? got)
        {
            Assert.Equal(sent.Cards, got!.Cards);
            Assert.Equal(sent.Relics, got.Relics);
            Assert.Equal(sent.Potions, got.Potions);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Both_games_hold_a_build_to_the_limits_the_host_set(bool hostReportsFirst)
    {
        // Legal under the starting limits, not under the host's.
        var (host, guest, deliver) = Match(new CustomDuelRules(MaxRelics: 0));
        var (first, second) = hostReportsFirst ? (host, guest) : (guest, host);
        Report(first, TestLoadout.Parse("cards=STRIKE*5,DEFEND*4,BASH;relics=R1"));
        deliver();
        Report(second, Legal);
        deliver();
        Assert.Equal((MatchEndReason.BadLoadout, MatchEndReason.BadLoadout), (host.Result!.Reason, guest.Result!.Reason));
    }

    [Fact]
    public void Each_loadout_is_checked_against_its_own_characters_cards()
    {
        var other = LoadoutCheckTests.Pool with
        {
            Cards = new Dictionary<string, bool> { ["ZAP"] = true },
            StarterDeck = Enumerable.Repeat("ZAP", 10).ToList(),
            Basics = new HashSet<string>(),
        };
        var (h, g) = LoopbackTransport.CreatePair();
        var clock = new ManualClock();
        NetMatchSession Session(ITransport t, bool host) => new(
            new NetSession(t, host, new SessionOptions { Seed = "S", Mode = MatchMode.CustomDuel, Clock = clock, Character = host ? "ONE" : "TWO" }),
            pools: id => id == "ONE" ? LoadoutCheckTests.Pool : other with { StarterDeck = new[] { "ZAP" }, Basics = new HashSet<string>() });
        var (a, b) = (Session(h, true), Session(g, false));
        void Deliver() { for (int i = 0; i < 12; i++) { a.Tick(); b.Tick(); } }
        a.Start(); b.Start(); Deliver();
        a.Ready(); b.Ready(); Deliver();
        Report(a, Legal);
        Report(b, Legal); // the first character's cards in the second character's deck
        Deliver();
        Assert.Equal((MatchEndReason.BadLoadout, MatchEndReason.BadLoadout), (a.Result!.Reason, b.Result!.Reason));
        Assert.StartsWith("Your loadout", b.Result.Detail);
    }

    [Fact]
    public void Nothing_can_be_sent_before_both_are_ready()
    {
        var (h, g) = LoopbackTransport.CreatePair();
        var clock = new ManualClock();
        NetMatchSession Session(ITransport t, bool host) =>
            new(new NetSession(t, host, new SessionOptions { Seed = "S", Mode = MatchMode.CustomDuel, Clock = clock }));
        var (a, b) = (Session(h, true), Session(g, false));
        void Deliver() { for (int i = 0; i < 12; i++) { a.Tick(); b.Tick(); } }
        a.Start(); b.Start(); Deliver();
        a.Ready(); Deliver();
        Assert.Throws<InvalidOperationException>(() => Report(a, Legal));
        Deliver();
        Assert.Null(b.Opponent.ActFinished ? "sent" : null);
    }

    [Theory]
    [InlineData(100, 114, 86)]
    [InlineData(null, 94, 66)] // Normal: each game's own max HP stands
    public void Relic_max_hp_goes_on_top_of_the_hosts_starting_health(int? health, int hostHp, int guestHp)
    {
        var (host, guest, deliver) = Match(new CustomDuelRules(StartingHealth: health));
        DuelSetupInfo? atHost = null, atGuest = null;
        host.DuelReady += i => atHost = i;
        guest.DuelReady += i => atGuest = i;
        host.BossDefeated(1, 1, new DuelLoadout(94, Build: Legal, MaxHpBonus: 14), 94);
        guest.BossDefeated(1, 1, new DuelLoadout(66, Build: Legal, MaxHpBonus: -14), 66);
        deliver();
        Assert.Equal((hostHp, guestHp), (atHost!.Local.MaxHp, atHost.Opponent.MaxHp));
        Assert.Equal((guestHp, hostHp), (atGuest!.Local.MaxHp, atGuest.Opponent.MaxHp));
    }

}

