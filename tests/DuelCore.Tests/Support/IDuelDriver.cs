namespace DuelCore.Tests.Support;

public enum Outcome { InProgress, AWins, BWins, Draw }

public sealed record DuelSetup(int MaxHpA = 80, int MaxHpB = 80, int Energy = 99, int HandSize = 5, int DrawPileSize = 10);

/// <summary>
/// The only seam between the tests and DuelCore. Everything the tests ask of the engine goes through
/// here; EngineAdapter implements it against the real engine. Tests never reference engine types.
/// </summary>
public interface IDuelDriver
{
    void Start(DuelSetup setup);
    void SetHp(Who w, int hp);
    void SetTurn(int turn);
    void SetEnergy(Who w, int energy);
    void SetPiles(Who w, int hand, int draw);
    void SetOsty(Who w, int hp);
    void SetPower(Who w, string power, int stacks);

    /// <summary>Queue a card play during planning. Returns false if the engine rejects the play.</summary>
    bool Play(Who w, CardSpec card, Target target, bool isPotion = false);

    /// <summary>Both players end turn: run the resolution phase for the current turn (block, powers, chains, deaths, end-of-turn).</summary>
    void ResolveTurn();

    /// <summary>Start the next turn: turn counter +1, start-of-turn effects such as Poison and sudden-death HP loss.</summary>
    void BeginNextTurn();

    int Hp(Who w);
    int Block(Who w);
    int Power(Who w, string power);
    int Energy(Who w);
    int HandCount(Who w);
    int ExhaustCount(Who w);
    int? OstyHp(Who w);          // null when there is no Osty (or it is dead)
    int Turn { get; }
    Outcome Outcome { get; }

    /// <summary>Run the Act 3 tiebreaker: both at max HP, whole deck (N Strikes each) in hand, one turn. HP is readable afterwards.</summary>
    Outcome RunTiebreaker(int maxHp, int strikesA, int strikesB);

    string StateHash();
}
