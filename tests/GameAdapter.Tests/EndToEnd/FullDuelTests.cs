using GameAdapter.Tests.Support;

namespace GameAdapter.Tests.EndToEnd;

/// <summary>M2 "done when": a full duel played to a win, a loss and a draw, through the adapter only.</summary>
public class FullDuelTests
{
    /// <summary>Ends the turn for both seats with whatever the policy chooses from the real, drawn hands.</summary>
    static void Turn(IAdapterSession a, Func<IReadOnlyList<string>, string?> pick0, Func<IReadOnlyList<string>, string?> pick1)
    {
        a.ConfirmHandoff();
        for (string? c; (c = pick0(a.View(0).Hand)) != null && a.Play(0, c).Accepted;) { }
        a.EndTurn(0); a.ConfirmHandoff();
        for (string? c; (c = pick1(a.View(1).Hand)) != null && a.Play(1, c).Accepted;) { }
        a.EndTurn(1);
    }

    static string? Attack(IReadOnlyList<string> h) => h.FirstOrDefault(c => c is "Bash" or "Strike");
    static string? Nothing(IReadOnlyList<string> h) => null;

    [Fact]
    public void Aggressor_beats_a_passive_player_with_real_starter_decks()
    {
        var a = Fx.Started(new SessionSetup(MaxHp0: 40, MaxHp1: 40, Seed: 99));
        int guard = 0;
        while (a.Result == DuelResult.Ongoing && guard++ < 30) Turn(a, Attack, Nothing);
        Assert.Equal(DuelResult.Seat0Wins, a.Result); Assert.Equal(Screen.Over, a.Screen);
        Assert.True(a.Turn <= 6, $"a 40 HP passive player should fall within a few turns, took {a.Turn}");
    }

    [Fact]
    public void Same_run_mirrored_gives_the_opposite_winner()
    {
        var a = Fx.Started(new SessionSetup(MaxHp0: 40, MaxHp1: 40, Seed: 99));
        for (int g = 0; a.Result == DuelResult.Ongoing && g < 30; g++) Turn(a, Nothing, Attack);
        Assert.Equal(DuelResult.Seat1Wins, a.Result);
    }

    [Fact]
    public void Two_identical_aggressors_with_the_same_hp_trade_blows_and_the_hash_agrees_every_turn()
    {
        var a = Fx.Started(new SessionSetup(MaxHp0: 30, MaxHp1: 30, Class0: PlayerClass.Silent, Class1: PlayerClass.Silent, Seed: 5));
        var hashes = new List<string>();
        for (int g = 0; a.Result == DuelResult.Ongoing && g < 40; g++) { Turn(a, Attack, Attack); hashes.Add(a.StateHash()); }
        Assert.NotEqual(DuelResult.Ongoing, a.Result);
        var b = Fx.Started(new SessionSetup(MaxHp0: 30, MaxHp1: 30, Class0: PlayerClass.Silent, Class1: PlayerClass.Silent, Seed: 5));
        var again = new List<string>();
        for (int g = 0; b.Result == DuelResult.Ongoing && g < 40; g++) { Turn(b, Attack, Attack); again.Add(b.StateHash()); }
        Assert.Equal(hashes, again);                          // deterministic replay
        Assert.Equal(a.Result, b.Result);
    }

    [Fact]
    public void Draw_by_mutual_knockout()
    {
        var a = Fx.Started(); a.DebugSetHp(0, 6); a.DebugSetHp(1, 6);
        a.PlayTurn(new[] { "Strike" }, new[] { "Strike" });
        Assert.Equal(DuelResult.Draw, a.Result);
    }

    [Fact]
    public void Passive_stalemate_ends_through_sudden_death_with_a_draw_on_equal_hp()
    {
        var a = Fx.Started(new SessionSetup(MaxHp0: 40, MaxHp1: 40));
        int guard = 0;
        while (a.Result == DuelResult.Ongoing && guard++ < 60) { a.ConfirmHandoff(); a.EndTurn(0); a.ConfirmHandoff(); a.EndTurn(1); }
        // 15: -5 (35), 18: -10 (25), 21: -15 (10), 24: -20 (dead) for both at once
        Assert.Equal(DuelResult.Draw, a.Result);
        Assert.Equal(24, a.LastResolution!.Turn);
    }

    [Fact]
    public void Sudden_death_hp_loss_can_decide_a_duel_when_one_player_is_lower()
    {
        var a = Fx.Started(new SessionSetup(MaxHp0: 40, MaxHp1: 40));
        a.DebugSetHp(1, 20);
        int guard = 0;
        while (a.Result == DuelResult.Ongoing && guard++ < 60) { a.ConfirmHandoff(); a.EndTurn(0); a.ConfirmHandoff(); a.EndTurn(1); }
        Assert.Equal(DuelResult.Seat0Wins, a.Result);          // seat 1 hits 0 first (turn 21: 20-5-10-15)
        Assert.Equal(21, a.LastResolution!.Turn);
    }

    [Fact]
    public void Random_legal_play_never_breaks_invariants()
    {
        for (int seed = 1; seed <= 40; seed++)
        {
            var rng = new Random(seed);
            var a = Fx.Started(new SessionSetup(Seed: seed, Class0: seed % 2 == 0 ? PlayerClass.Silent : PlayerClass.Ironclad));
            for (int g = 0; a.Result == DuelResult.Ongoing && g < 40; g++)
            {
                for (int s = 0; s < 2; s++)
                {
                    a.ConfirmHandoff();
                    Assert.Equal(s, a.ActiveSeat);
                    int oppHpBefore = a.View(1 - s).Self.Hp;
                    foreach (var c in a.View(s).Hand.OrderBy(_ => rng.Next()).ToList()) if (rng.Next(3) > 0) a.Play(s, c);
                    var v = a.View(s);
                    Assert.True(v.Energy >= 0 && v.Energy <= 3);
                    Assert.Empty(v.OpponentPlaysVisible);
                    Assert.Equal(oppHpBefore, a.View(1 - s).Self.Hp);   // the live opponent never changes while planning
                    a.EndTurn(s);
                }
            }
            Assert.True(a.Result != DuelResult.Ongoing || a.Turn >= 40);
            Assert.True(a.Hp(0) <= 80 && a.Hp(1) <= 80);
            Assert.Equal(40, a.RunHpAfterDuel(0));
        }
    }
}
