using Sts2Pvp.DuelCore;
using Eff = Sts2Pvp.DuelCore.Effect;

namespace GameAdapter.Tests.Support;

/// <summary>
/// Reference implementation of the seam, built on DuelCore. It exists so the suite can be checked
/// before (and alongside) the real adapter: if a test fails here, the test is wrong. It is NOT the
/// code under test. The real adapter is bound in AdapterBinding.
/// </summary>
public sealed class ReferenceMapper : ICommandMapper
{
    static readonly Dictionary<string, string> PowerNames = new()
    {
        ["StrengthPower"] = Powers.Strength, ["DexterityPower"] = Powers.Dexterity,
        ["VulnerablePower"] = Powers.Vulnerable, ["WeakPower"] = Powers.Weak, ["FrailPower"] = Powers.Frail,
        ["PoisonPower"] = Powers.Poison, ["DoomPower"] = Powers.Doom,
        ["DieForYouPower"] = Powers.DieForYou, ["BarricadePower"] = Powers.Barricade,
    };

    public MapResult Map(string cardName, IReadOnlyList<GameCommand> commands)
    {
        var effects = new List<Eff>(); var warnings = new List<string>();
        foreach (var c in commands)
        {
            switch (c)
            {
                case DamageCmd { Target: CmdTarget.Self } d: effects.Add(new LoseHp(d.Amount)); break;
                case DamageCmd d:
                    effects.Add(new Damage(d.AmountIsOwnBlock ? 0 : d.Amount, d.Hits,
                        d.Target switch { CmdTarget.OpponentOsty => DamageTarget.OpponentOsty, CmdTarget.OpponentAndOsty => DamageTarget.Both, _ => DamageTarget.Opponent },
                        d.Unblockable, d.AmountIsOwnBlock ? DamageSource.OwnBlock : DamageSource.Fixed));
                    break;
                case BlockCmd b: effects.Add(new GainBlock(b.Amount)); break;
                case PowerCmd p:
                    if (!PowerNames.TryGetValue(p.PowerType, out var name)) { warnings.Add($"{cardName}: power {p.PowerType} not modelled"); break; }
                    effects.Add(new ApplyPower(p.Target == CmdTarget.Self ? PowerTarget.Self : PowerTarget.Opponent, name, p.Amount)); break;
                case SummonOstyCmd s: effects.Add(new SummonOsty(s.Hp)); break;
                case DrawCmd d: effects.Add(new NowEffect(NowKind.Draw, d.Count)); break;
                case EnergyCmd e: effects.Add(new NowEffect(NowKind.GainEnergy, e.Amount)); break;
                case DiscardCmd d: effects.Add(new NowEffect(NowKind.Discard, d.Count)); break;
            }
        }
        return new MapResult(new Play(cardName, effects), warnings);
    }
}

public sealed class ReferenceAdapter : IAdapterSession
{
    sealed record CardDef(string Name, int Cost, GameCommand[] Commands);

    // Base-game values, written from the design (see tests/GameAdapter.Tests/README.md for the assumptions).
    static readonly Dictionary<string, CardDef> Catalog = new[]
    {
        new CardDef("Strike", 1, new GameCommand[] { new DamageCmd(CmdTarget.Opponent, 6) }),
        new CardDef("Defend", 1, new GameCommand[] { new BlockCmd(5) }),
        new CardDef("Bash", 2, new GameCommand[] { new DamageCmd(CmdTarget.Opponent, 8), new PowerCmd(CmdTarget.Opponent, "VulnerablePower", 2) }),
        new CardDef("Neutralize", 0, new GameCommand[] { new DamageCmd(CmdTarget.Opponent, 3), new PowerCmd(CmdTarget.Opponent, "WeakPower", 1) }),
        new CardDef("Survivor", 1, new GameCommand[] { new BlockCmd(8), new DiscardCmd(1) }),
        new CardDef("Inflame", 1, new GameCommand[] { new PowerCmd(CmdTarget.Self, "StrengthPower", 2) }),
        new CardDef("Body Slam", 1, new GameCommand[] { new DamageCmd(CmdTarget.Opponent, 0, AmountIsOwnBlock: true) }),
        new CardDef("Offering", 0, new GameCommand[] { new DamageCmd(CmdTarget.Self, 6, Unblockable: true), new EnergyCmd(2), new DrawCmd(3) }),
        new CardDef("Leg Sweep", 2, new GameCommand[] { new PowerCmd(CmdTarget.Opponent, "WeakPower", 2), new BlockCmd(11) }),
        new CardDef("Deadly Poison", 1, new GameCommand[] { new PowerCmd(CmdTarget.Opponent, "PoisonPower", 5) }),
        new CardDef("Doom 30", 1, new GameCommand[] { new PowerCmd(CmdTarget.Opponent, "DoomPower", 30) }),
        new CardDef("Quake", 1, new GameCommand[] { new DamageCmd(CmdTarget.OpponentAndOsty, 5) }),
        new CardDef("Mystery", 1, new GameCommand[] { new DamageCmd(CmdTarget.Opponent, 5), new PowerCmd(CmdTarget.Opponent, "PanachePower", 3) }),
        new CardDef("Fire Potion", 0, new GameCommand[] { new DamageCmd(CmdTarget.Opponent, 20) }),
        new CardDef("Vulnerable Potion", 0, new GameCommand[] { new PowerCmd(CmdTarget.Opponent, "VulnerablePower", 3) }),
    }.ToDictionary(c => c.Name);

    public static IEnumerable<string> StarterDeckFor(PlayerClass c) => StarterDeck(c);
    public static Dictionary<string, (string Name, int Cost, GameCommand[] Commands)> RawCatalog() => Catalog.ToDictionary(k => k.Key, k => (k.Value.Name, k.Value.Cost, k.Value.Commands));
    static IEnumerable<string> StarterDeck(PlayerClass c) => c switch
    {
        PlayerClass.Ironclad => Rep("Strike", 5).Concat(Rep("Defend", 4)).Append("Bash"),
        PlayerClass.Silent => Rep("Strike", 5).Concat(Rep("Defend", 5)).Append("Neutralize").Append("Survivor"),
        _ => Rep("Strike", 5).Concat(Rep("Defend", 5)),
    };
    static IEnumerable<string> Rep(string s, int n) => Enumerable.Repeat(s, n);

    sealed class Seat
    {
        public List<string> Hand = new(), Draw = new(), Discard = new();
        public List<Play> Queued = new(); public List<string> QueuedNames = new();
        public int Energy = 3; public bool Ended; public OpponentPreview Preview = null!;
        public int RunHp, MaxHp;
    }

    readonly ReferenceMapper mapper = new();
    public ICommandMapper Mapper => mapper;
    Duel duel = null!; Seat[] seats = null!; Random rng = null!;
    Screen screen; int active; double timeLeft; SessionSetup setup = null!;
    ResolutionLog? last;
    public ResolutionLog? LastResolution => last;

    public Screen Screen => screen;
    public int ActiveSeat => active;
    public int Turn => duel.State.Turn;
    public double TimeLeft => timeLeft;
    public DuelResult Result => duel.State.Outcome switch
    {
        DuelOutcome.Player0Wins => DuelResult.Seat0Wins, DuelOutcome.Player1Wins => DuelResult.Seat1Wins,
        DuelOutcome.Draw => DuelResult.Draw, _ => DuelResult.Ongoing
    };

    public void Start(SessionSetup s)
    {
        setup = s; rng = new Random(s.Seed);
        duel = new Duel(new Fighter(s.MaxHp0), new Fighter(s.MaxHp1)); // duel always starts at full max HP
        seats = new[] { new Seat { RunHp = s.RunHp0, MaxHp = s.MaxHp0 }, new Seat { RunHp = s.RunHp1, MaxHp = s.MaxHp1 } };
        for (int i = 0; i < 2; i++) { seats[i].Draw = Shuffle(StarterDeck(i == 0 ? s.Class0 : s.Class1)); }
        last = null;
        BeginTurn(first: true);
    }

    List<string> Shuffle(IEnumerable<string> cards) => cards.OrderBy(_ => rng.Next()).ToList();

    void BeginTurn(bool first = false)
    {
        duel.BeginTurn();
        foreach (var st in seats)
        {
            st.Discard.AddRange(st.Hand); st.Hand.Clear();
            st.Queued.Clear(); st.QueuedNames.Clear(); st.Energy = 3; st.Ended = false;
            DrawCards(st, 5);
            st.Preview = new OpponentPreview(duel.State, Array.IndexOf(seats, st));
        }
        if (duel.State.Outcome != DuelOutcome.Ongoing) { screen = Screen.Over; active = -1; return; }
        active = 0; timeLeft = DuelRules.TurnTimerSeconds;
        screen = first ? Screen.Planning : Screen.Handoff;   // turn 1 opens on seat 0 planning; later turns need the keyboard handed back
    }

    void DrawCards(Seat st, int n)
    {
        for (int i = 0; i < n; i++)
        {
            if (st.Draw.Count == 0) { st.Draw = Shuffle(st.Discard); st.Discard.Clear(); }
            if (st.Draw.Count == 0) return;
            st.Hand.Add(st.Draw[^1]); st.Draw.RemoveAt(st.Draw.Count - 1);
        }
    }

    static FighterView FV(Fighter f) => new(f.Hp, f.MaxHp, f.Block, f.OstyAlive ? f.OstyHp : null, new Dictionary<string, int>(f.Powers));

    public SeatView View(int seat)
    {
        var st = seats[seat]; bool mine = screen == Screen.Planning && active == seat;
        return new SeatView(screen, mine ? st.Hand.ToList() : new List<string>(), mine ? st.Energy : 0,
            FV(duel.State[seat]), FV(st.Preview.Self), FV(st.Preview.Opponent),
            mine ? st.QueuedNames.ToList() : new List<string>(), new List<string>(), DuelRules.OpponentIntendsToAttack);
    }

    public PlayAttempt Play(int seat, string card) => PlayCore(seat, card, potion: false);
    public PlayAttempt UsePotion(int seat, string potion) => PlayCore(seat, potion, potion: true);

    PlayAttempt PlayCore(int seat, string name, bool potion)
    {
        if (screen != Screen.Planning) return new(false, "not in planning");
        if (seat != active) return new(false, "not this seat's turn to plan");
        var st = seats[seat];
        if (st.Ended) return new(false, "already ended turn");
        if (!Catalog.TryGetValue(name, out var def)) return new(false, "unknown card");
        if (!potion)
        {
            if (!st.Hand.Contains(name)) return new(false, "not in hand");
            if (def.Cost > st.Energy) return new(false, "not enough energy");
        }
        var m = mapper.Map(def.Name, def.Commands);
        if (!potion) { st.Hand.Remove(name); st.Discard.Add(name); st.Energy -= def.Cost; }
        // "now" effects apply immediately to hand / energy; the board waits for resolution.
        foreach (var e in m.Play.Effects.OfType<NowEffect>())
        {
            if (e.Kind == NowKind.Draw) DrawCards(st, e.Amount);
            else if (e.Kind == NowKind.GainEnergy) st.Energy += e.Amount;
            else if (e.Kind == NowKind.Discard) for (int i = 0; i < e.Amount && st.Hand.Count > 0; i++) { st.Discard.Add(st.Hand[^1]); st.Hand.RemoveAt(st.Hand.Count - 1); }
        }
        st.Queued.Add(m.Play); st.QueuedNames.Add(name); st.Preview.Add(m.Play);
        return new(true);
    }

    public bool UndoLastPlay(int seat) => false;

    public void EndTurn(int seat)
    {
        if (screen != Screen.Planning || seat != active) return;
        seats[seat].Ended = true;
        if (seat == 0) { screen = Screen.Handoff; active = 1; timeLeft = DuelRules.TurnTimerSeconds; return; }
        Resolve();
    }

    public void ConfirmHandoff()
    {
        if (screen != Screen.Handoff) return;
        screen = Screen.Planning; timeLeft = DuelRules.TurnTimerSeconds;
    }

    void Resolve()
    {
        screen = Screen.Resolution; active = -1;
        var r = duel.ResolveTurn(seats[0].Queued, seats[1].Queued);
        last = new ResolutionLog(duel.State.Turn, r.Events, r.StateHash);
        if (r.Outcome != DuelOutcome.Ongoing) { screen = Screen.Over; return; }
        BeginTurn();
        if (screen == Screen.Handoff) { /* next turn starts with seat 0 after the resolution animation */ }
    }

    public void AdvanceClock(double seconds)
    {
        if (screen != Screen.Planning) return;
        timeLeft -= seconds;
        if (timeLeft <= 0) { timeLeft = 0; EndTurn(active); }
    }

    public int RunHpAfterDuel(int seat) => seats[seat].RunHp;
    public string StateHash() => duel.State.ComputeHash();

    public void DebugSetHand(int seat, params string[] cards) { seats[seat].Hand = cards.ToList(); }
    public void DebugSetHp(int seat, int hp) { duel.State[seat].Hp = hp; Refresh(); }
    public void DebugSetTurn(int turn) { duel.State.Turn = turn; Refresh(); }
    public void DebugSetPower(int seat, string power, int stacks) { duel.State[seat].Set(power, stacks); Refresh(); }
    public void DebugSetOsty(int seat, int hp) { duel.State[seat].OstyHp = hp; duel.State[seat].Set(Powers.DieForYou, 1); Refresh(); }
    public void DebugSetEnergy(int seat, int energy) { seats[seat].Energy = energy; }
    void Refresh() { for (int i = 0; i < 2; i++) seats[i].Preview = new OpponentPreview(duel.State, i); }
}

/// <summary>Chooses the implementation under test. Default is the REAL GameAdapter.Core; set STS2PVP_ADAPTER=reference to run the suite against the stand-in.</summary>
public static class AdapterBinding
{
    static bool Reference => string.Equals(Environment.GetEnvironmentVariable("STS2PVP_ADAPTER"), "reference", StringComparison.OrdinalIgnoreCase);
    public static IAdapterSession Create() => Reference ? new ReferenceAdapter() : new RealAdapter();
    public static ICommandMapper CreateMapper() => Reference ? new ReferenceMapper() : new RealMapper();
}
