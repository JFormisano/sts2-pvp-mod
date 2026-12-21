namespace GameAdapter.Tests.Support;

/// <summary>Test helpers. Everything goes through IAdapterSession, never through implementation types.</summary>
public static class Fx
{
    public static IAdapterSession Started(SessionSetup? s = null)
    {
        var a = AdapterBinding.Create();
        a.Start(s ?? new SessionSetup());
        return a;
    }

    /// <summary>Plays one whole hot-seat turn: seat 0 plans and ends, hands over, seat 1 plans and ends. Hands and energy are overridden so the plays are always legal.</summary>
    public static void PlayTurn(this IAdapterSession a, string[] seat0, string[] seat1, bool potions0 = false)
    {
        a.DebugSetHand(0, seat0.Where(c => !IsPotion(c)).ToArray()); a.DebugSetEnergy(0, 20);
        a.DebugSetHand(1, seat1.Where(c => !IsPotion(c)).ToArray()); a.DebugSetEnergy(1, 20);
        a.ConfirmHandoff();
        foreach (var c in seat0) Ok(IsPotion(c) ? a.UsePotion(0, c) : a.Play(0, c), 0, c);
        a.EndTurn(0);
        a.ConfirmHandoff();
        foreach (var c in seat1) Ok(IsPotion(c) ? a.UsePotion(1, c) : a.Play(1, c), 1, c);
        a.EndTurn(1);
    }

    static bool IsPotion(string c) => c.EndsWith("Potion");
    static void Ok(PlayAttempt p, int seat, string card) { if (!p.Accepted) throw new InvalidOperationException($"seat {seat} could not play {card}: {p.Reason}"); }

    public static int Hp(this IAdapterSession a, int seat) => a.View(seat).Self.Hp;
    public static int Pow(this IAdapterSession a, int seat, string power) => a.View(seat).Self.Powers.TryGetValue(power, out var v) ? v : 0;
}
