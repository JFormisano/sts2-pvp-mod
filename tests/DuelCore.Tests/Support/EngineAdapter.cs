namespace DuelCore.Tests.Support;

/// <summary>
/// Maps IDuelDriver onto the real DuelCore engine. Filled in once the engine's public API exists.
/// Until then every call fails loudly so no test can pass vacuously.
/// </summary>
public sealed class EngineAdapter : IDuelDriver
{
    static NotImplementedException Pending() => new("EngineAdapter is not wired to DuelCore yet.");
    public void Start(DuelSetup setup) => throw Pending();
    public void SetHp(Who w, int hp) => throw Pending();
    public void SetPower(Who w, string power, int stacks) => throw Pending();
    public bool Play(Who w, CardSpec card, Target target, bool isPotion = false) => throw Pending();
    public void SetTurn(int turn) => throw Pending();
    public void SetEnergy(Who w, int energy) => throw Pending();
    public void SetPiles(Who w, int hand, int draw) => throw Pending();
    public void SetOsty(Who w, int hp) => throw Pending();
    public void ResolveTurn() => throw Pending();
    public void BeginNextTurn() => throw Pending();
    public int Hp(Who w) => throw Pending();
    public int Block(Who w) => throw Pending();
    public int Power(Who w, string power) => throw Pending();
    public int Energy(Who w) => throw Pending();
    public int HandCount(Who w) => throw Pending();
    public int ExhaustCount(Who w) => throw Pending();
    public int? OstyHp(Who w) => throw Pending();
    public int Turn => throw Pending();
    public Outcome Outcome => throw Pending();
    public Outcome RunTiebreaker(int maxHp, int strikesA, int strikesB) => throw Pending();
    public string StateHash() => throw Pending();
}
