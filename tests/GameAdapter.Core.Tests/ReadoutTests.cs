using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter.Coverage;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;
using Xunit;

namespace Sts2Pvp.GameAdapter.Core.Tests;

public class ReadoutTests
{
    private static readonly Play Strike = new("Strike", new Damage(6));
    private static readonly Play Potion = new("FIRE_POTION", new Damage(20, Unpowered: true)) { Traits = PlayTraits.Potion };

    [Fact]
    public void Every_counting_power_is_listed_with_its_amount()
    {
        var f = new Fighter(50, ostyHp: 5);
        f.Set(Powers.Thorns, 3); f.Set(Powers.Intangible, 1); f.Set(Powers.DemonForm, 2); f.Set(Powers.Plating, 4); f.Set(Powers.PenNib, 4);
        Assert.Equal(new[] { (Powers.DemonForm, 2), (Powers.Intangible, 1), (Powers.PenNib, 3), (Powers.Plating, 4), (Powers.Thorns, 3) },
            DuelReadout.ShownPowers(f));
    }

    [Fact]
    public void Only_cards_and_potions_count_as_played()
    {
        var relic = new Play("ANCHOR", new GainBlock(10)) { TurnStart = true };
        var orbs = new Play("Orb passives (end of turn)", new GainBlock(2)) { TurnEnd = true };
        var trigger = new Play("Trigger", new GainBlock(1)) { Traits = PlayTraits.Trigger };
        Assert.Equal(new[] { Strike, Potion }, DuelReadout.Played(new[] { relic, Strike, trigger, Potion, orbs }));
    }

    [Fact]
    public void Hot_seat_shows_the_other_players_plays_only_after_the_turn_resolves()
    {
        var s = new HotSeatSession(new Fighter(50), new Fighter(50));
        s.Start();
        s.AddPlay(Strike); s.EndPlanning(); s.ConfirmHandoff();
        Assert.Null(s.OpponentLastPlayed);
        s.AddPlay(Potion); s.EndPlanning(); s.Continue(); s.ConfirmHandoff();
        Assert.Equal("FIRE_POTION", Assert.Single(s.OpponentLastPlayed!).Label);
    }

    [Fact]
    public void Network_opponent_plays_appear_at_the_reveal_and_stay_until_the_next_one()
    {
        var clock = new ManualClock();
        var (a, b) = LoopbackTransport.CreatePair();
        SessionOptions O(string n) => new() { PlayerName = n, Seed = "S", Clock = clock };
        var h = new NetSession(a, true, O("h")); var c = new NetSession(b, false, O("c"));
        void Pump() { for (int i = 0; i < 10; i++) { h.Pump(); c.Pump(); } }
        c.Start(); h.Start(); Pump(); h.SetReady(); c.SetReady(); Pump();
        h.FinishAct(1, 16); c.FinishAct(1, 16); Pump();
        var hs = new NetDuelSession(h, 1, new Fighter(50), new Fighter(50));
        var cs = new NetDuelSession(c, 1, new Fighter(50), new Fighter(50));
        hs.Start(); cs.Start(); Pump();

        cs.AddPlay(Strike); cs.EndPlanning(); Pump();
        Assert.Null(hs.OpponentLastPlayed); // they have ended, we have not
        hs.EndPlanning(); Pump();
        Assert.Equal("Strike", Assert.Single(hs.OpponentLastPlayed!).Label);
        Assert.Empty(cs.OpponentLastPlayed!);

        hs.Continue(); cs.Continue(); Pump();
        cs.AddPlay(Potion);
        Assert.Equal("Strike", Assert.Single(hs.OpponentLastPlayed!).Label);
    }

    private static readonly Play Ambergris = new("AMBERGRIS", new ApplyPower(PowerTarget.Self, Powers.ExtraTurnLater, 1)) { Traits = PlayTraits.Potion };

    private sealed class Net
    {
        public readonly NetDuelSession Host, Client;
        private readonly NetSession _h, _c;

        public Net(int hp = 50, bool tiebreak = false)
        {
            var clock = new ManualClock();
            var (a, b) = LoopbackTransport.CreatePair();
            SessionOptions O(string n) => new() { PlayerName = n, Seed = "S", Clock = clock };
            _h = new NetSession(a, true, O("h")); _c = new NetSession(b, false, O("c"));
            _c.Start(); _h.Start(); Pump(); _h.SetReady(); _c.SetReady(); Pump();
            _h.FinishAct(1, 16); _c.FinishAct(1, 16); Pump();
            Host = new NetDuelSession(_h, 1, new Fighter(hp), new Fighter(hp), tiebreakOnDraw: tiebreak);
            Client = new NetDuelSession(_c, 1, new Fighter(hp), new Fighter(hp), tiebreakOnDraw: tiebreak);
            Host.Start(); Client.Start(); Pump();
        }

        public void Pump() { for (int i = 0; i < 10; i++) { _h.Pump(); _c.Pump(); } }
        public void End(NetDuelSession s, params Play[] plays) { foreach (var p in plays) s.AddPlay(p); s.EndPlanning(); Pump(); }
        public void Continue() { Host.Continue(); Client.Continue(); Pump(); }
    }

    private static IEnumerable<string>? Labels(IAdapterSession s) => s.OpponentLastPlayed?.Select(p => p.Label);

    [Fact]
    public void Every_named_power_is_shown_except_the_bookkeeping_ones()
    {
        var names = typeof(Powers).GetFields().Where(x => x.IsLiteral).Select(x => (string)x.GetRawConstantValue()!).ToList();
        var f = new Fighter(50) { Hp = 20 }; // set before the loop: Beating Remnant would limit the loss
        foreach (var n in names) f.Set(n, 2);
        // The relic markers only show while their relic does something.
        f.Set(Powers.PaelsLegion, 1);
        var foe = new Fighter(50) { Hp = 2 }; foe.Set(Powers.Doom, 2);
        var shown = DuelReadout.ShownPowers(f, foe).Select(p => p.Power).ToList();
        Assert.Equal(new[] { Powers.DieForYou, Powers.SummonEachTurn, Powers.ToricToughnessLater, Powers.BeltBuckle }.Order(), names.Except(shown).Order());
    }

    [Fact]
    public void Negative_stats_show_with_their_sign_and_an_adapter_added_power_still_shows()
    {
        var f = new Fighter(50);
        f.Set(Powers.Strength, -3); f.Set(Powers.Dexterity, -1); f.Set("SomethingNew", 7);
        Assert.Equal(new[] { (Powers.Dexterity, -1), ("SomethingNew", 7), (Powers.Strength, -3) }, DuelReadout.ShownPowers(f));
    }

    [Fact]
    public void Over_the_network_only_cards_and_potions_are_listed_in_play_order()
    {
        var net = new Net();
        var relic = new Play("ANCHOR", new GainBlock(10)) { TurnStart = true };
        var clasp = new Play("CLOAK_CLASP", new GainBlock(2)) { TurnEnd = true };
        var trigger = new Play("Trigger", new GainBlock(1)) { Traits = PlayTraits.Trigger };
        var nothing = new Play("Backflip"); // a card with no board effect was still played
        net.End(net.Client, relic, Potion, trigger, nothing, Strike, clasp);
        net.End(net.Host);
        Assert.Equal(new[] { "FIRE_POTION", "Backflip", "Strike" }, Labels(net.Host));
        Assert.True(net.Host.OpponentLastPlayed![0].Has(PlayTraits.Potion));
    }

    [Fact]
    public void An_undone_card_is_not_listed()
    {
        var net = new Net();
        net.Client.AddPlay(Strike); net.Client.AddPlay(Potion); net.Client.UndoLast();
        net.End(net.Client);
        net.End(net.Host);
        Assert.Equal(new[] { "Strike" }, Labels(net.Host));
    }

    [Fact]
    public void The_opponents_extra_turn_is_added_to_the_list_and_the_drinker_sees_an_empty_one()
    {
        var net = new Net(hp: 200);
        net.End(net.Client, Ambergris, Strike);
        net.End(net.Host, new Play("Defend", new GainBlock(5)));
        net.Continue(); // the client's extra turn: the host sits it out
        Assert.Equal(new[] { "AMBERGRIS", "Strike" }, Labels(net.Host));
        net.End(net.Client, new Play("Bash", new Damage(8)));
        Assert.Equal(new[] { "AMBERGRIS", "Strike", "Bash" }, Labels(net.Host));
        Assert.Empty(net.Client.OpponentLastPlayed!); // the host played nothing in the drinker's extra turn

        net.Continue(); // back to a normal turn, which replaces the list
        net.End(net.Client, Strike);
        net.End(net.Host);
        Assert.Equal(new[] { "Strike" }, Labels(net.Host));
    }

    [Fact]
    public void Tiebreaker_plays_stay_hidden_until_both_have_ended_it()
    {
        var net = new Net(hp: 6, tiebreak: true);
        net.End(net.Client, Strike);
        net.End(net.Host, new Play("Bash", new Damage(8)));
        Assert.True(net.Host.TiebreakerPending);
        net.Continue();
        net.End(net.Client, Potion);
        Assert.Equal(new[] { "Strike" }, Labels(net.Host));
        net.End(net.Host);
        Assert.Equal(new[] { "FIRE_POTION" }, Labels(net.Host));
    }

    [Fact]
    public void Hot_seat_second_player_does_not_see_the_turn_the_first_has_just_planned()
    {
        var s = new HotSeatSession(new Fighter(200), new Fighter(200));
        s.Start();
        s.AddPlay(Strike); s.EndPlanning(); s.ConfirmHandoff();
        s.AddPlay(Potion); s.EndPlanning(); s.Continue(); s.ConfirmHandoff();
        s.AddPlay(new Play("Bash", new Damage(8))); s.EndPlanning(); s.ConfirmHandoff();
        Assert.Equal(new[] { "Strike" }, Labels(s)); // player 1 still sees only last turn's card
    }

    [Fact]
    public void A_bot_duels_player_sees_the_bots_plays_while_the_turn_resolves()
    {
        IAdapterSession s = new HotSeatSession(new Fighter(50), new Fighter(50));
        s.Start();
        s.AddPlay(Strike); s.EndPlanning(); s.ConfirmHandoff();
        s.AddPlay(Potion); s.EndPlanning();
        Assert.Equal(AdapterPhase.TurnResolved, s.Phase);
        Assert.Equal("FIRE_POTION", Assert.Single(s.LastPlayedAgainst(0)!).Label);
    }

    [Fact]
    public void A_game_icon_only_replaces_the_duel_icon_when_its_number_matches()
    {
        var f = new Fighter(50);
        f.Set(Powers.Strength, 2); f.Set(Powers.Thorns, 6); f.Set(Powers.Plating, 4);
        var game = new Dictionary<string, int> { [Powers.Strength] = 2, [Powers.Thorns] = 3 };
        Assert.Equal(new[] { (Powers.Plating, 4), (Powers.Thorns, 6) }, DuelReadout.NeedingIcon(f, n => game.TryGetValue(n, out var a) ? a : null));
    }

    [Theory]
    [InlineData("BRONZE_SCALES", Powers.Thorns, 3)]
    [InlineData("GORGET", Powers.Plating, 4)]
    [InlineData("AKABEKO", Powers.Vigor, 8)]
    public void A_relic_power_the_game_already_shows_is_not_shown_as_coming(string relic, string power, int amount)
    {
        IAdapterSession s = new HotSeatSession(new Fighter(50), new Fighter(50));
        s.Start();
        foreach (var play in RelicTriggers.For(new[] { relic }, 1)) s.AddPlay(play);
        var forecast = TurnForecast.For(s, 0, Array.Empty<Play>())!;
        var game = new Dictionary<string, int> { [power] = amount };
        Assert.Empty(DuelReadout.NotYetShown(forecast.Mine, s.State[0], forecast.FromTurnStart, n => game.TryGetValue(n, out var a) ? a : null));
    }

    [Fact]
    public void A_potion_on_top_of_a_relic_power_shows_only_the_potions_part_as_coming()
    {
        IAdapterSession s = new HotSeatSession(new Fighter(50), new Fighter(50));
        s.Start();
        foreach (var play in RelicTriggers.For(new[] { "BRONZE_SCALES" }, 1)) s.AddPlay(play);
        s.AddPlay(new Play("LIQUID_BRONZE", new ApplyPower(PowerTarget.Self, Powers.Thorns, 3)) { Traits = PlayTraits.Potion });
        var forecast = TurnForecast.For(s, 0, Array.Empty<Play>())!;
        Assert.Equal(new[] { (Powers.Thorns, 3) },
            DuelReadout.NotYetShown(forecast.Mine, s.State[0], forecast.FromTurnStart, n => n == Powers.Thorns ? 3 : null));
    }

    [Fact]
    public void A_relic_power_the_game_does_not_show_stays_coming()
    {
        var coming = new[] { (Powers.Thorns, 3) };
        Assert.Equal(coming, DuelReadout.NotYetShown(coming, new Fighter(50), coming, _ => null));
    }

    [Fact]
    public void The_killing_turns_plays_are_there_to_show_once_the_duel_is_over()
    {
        IAdapterSession s = new HotSeatSession(new Fighter(6), new Fighter(6));
        s.Start();
        s.AddPlay(new Play("Defend", new GainBlock(5))); s.EndPlanning(); s.ConfirmHandoff();
        s.AddPlay(Potion); s.EndPlanning();
        Assert.Equal(AdapterPhase.Over, s.Phase);
        Assert.Equal("FIRE_POTION", Assert.Single(s.LastPlayedAgainst(0)!).Label);

        var net = new Net(hp: 6);
        net.End(net.Client, Strike);
        net.End(net.Host);
        Assert.Equal(AdapterPhase.Over, net.Host.Phase);
        Assert.Equal("Strike", Assert.Single(((IAdapterSession)net.Host).LastPlayedAgainst(0)!).Label);
    }

    [Fact]
    public void A_fixed_viewer_never_sees_the_turn_being_planned()
    {
        IAdapterSession s = new HotSeatSession(new Fighter(200), new Fighter(200));
        s.Start();
        s.AddPlay(Strike); s.EndPlanning(); s.ConfirmHandoff();
        Assert.Null(s.LastPlayedAgainst(1)); // player 0 has planned, nothing has resolved
        s.AddPlay(Potion); s.EndPlanning(); s.Continue(); s.ConfirmHandoff();
        s.AddPlay(new Play("Bash", new Damage(8))); s.EndPlanning(); s.ConfirmHandoff();
        Assert.Equal("Strike", Assert.Single(s.LastPlayedAgainst(1)!).Label);
    }

    [Fact]
    public void Matching_numbers_need_no_duel_icon_for_negative_stats_and_the_pen_nib_count()
    {
        var f = new Fighter(50);
        f.Set(Powers.Strength, -2); f.Set(Powers.PenNib, 4);
        var game = new Dictionary<string, int> { [Powers.Strength] = -2, [Powers.PenNib] = 3 };
        Assert.Empty(DuelReadout.NeedingIcon(f, n => game.TryGetValue(n, out var a) ? a : null));
    }

    [Theory]
    [InlineData(Powers.RedSkull, 24, 1, 0, false)] // above half of 40
    [InlineData(Powers.RedSkull, 20, 1, 0, true)]
    [InlineData(Powers.PaelsLegion, 40, 1, 0, true)]
    [InlineData(Powers.PaelsLegion, 40, 3, 0, false)] // cooling down
    [InlineData(Powers.UndyingSigil, 40, 1, 39, false)]
    [InlineData(Powers.UndyingSigil, 40, 1, 40, true)] // the other fighter is doomed
    public void A_relic_marker_shows_only_while_the_relic_does_something(string marker, int hp, int stacks, int foeDoom, bool shown)
    {
        var f = new Fighter(40) { Hp = hp }; f.Set(marker, stacks);
        var foe = new Fighter(40); foe.Set(Powers.Doom, foeDoom);
        Assert.Equal(shown, DuelReadout.ShownPowers(f, foe).Any());
    }

    [Fact]
    public void After_the_duel_the_games_own_icon_takes_the_duels_number()
    {
        var f = new Fighter(40); f.Set(Powers.Plating, 2);
        Assert.Equal(2, DuelReadout.FinalAmount(f, "PLATING"));
        Assert.Equal(0, DuelReadout.FinalAmount(f, "THORNS"));
        Assert.Null(DuelReadout.FinalAmount(f, "DIEFORYOU"));
        Assert.Null(DuelReadout.FinalAmount(f, "SURROUNDED"));
    }

    [Theory]
    [InlineData(0, 3, 0, 0)]
    [InlineData(5, 3, 5, 0)] // the row is wide enough for six icons
    [InlineData(6, 3, 0, 1)]
    [InlineData(6, 16, 6, 0)] // the game has widened its own row to eight
    public void Icons_after_the_games_follow_its_rows(int index, int gameIcons, int column, int row) =>
        Assert.Equal((column, row), DuelReadout.RowSlot(index, 40, 230, gameIcons));
}
