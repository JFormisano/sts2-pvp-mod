using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using CoreMapper = Sts2Pvp.GameAdapter.CommandMapper;
using Eff = Sts2Pvp.DuelCore.Effect;

namespace GameAdapter.Tests.Support;

/// <summary>Our test GameCommand to the real GameAdapter.Core mapper, and its MappedPlay back.</summary>
public sealed class RealMapper : Support.ICommandMapper
{
    readonly CoreMapper core = new();

    public static Sts2Pvp.GameAdapter.GameCommand Convert(Support.GameCommand c) => c switch
    {
        DamageCmd d => new(CommandKind.Damage, d.Amount, d.Hits, ToTarget(d.Target), Unblockable: d.Unblockable,
                           Source: d.AmountIsOwnBlock ? DamageSource.OwnBlock : DamageSource.Fixed),
        BlockCmd b => new(CommandKind.GainBlock, b.Amount, Target: CommandTarget.Self),
        PowerCmd p => new(CommandKind.ApplyPower, p.Amount, Target: ToTarget(p.Target), PowerId: p.PowerType),
        SummonOstyCmd s => new(CommandKind.SummonOsty, s.Hp),
        DrawCmd d => new(CommandKind.Now, d.Count, NowKind: NowKind.Draw),
        EnergyCmd e => new(CommandKind.Now, e.Amount, NowKind: NowKind.GainEnergy),
        DiscardCmd d => new(CommandKind.Now, d.Count, NowKind: NowKind.Discard),
        _ => throw new NotSupportedException(c.GetType().Name)
    };
    static CommandTarget ToTarget(CmdTarget t) => t switch
    {
        CmdTarget.Self => CommandTarget.Self, CmdTarget.OpponentOsty => CommandTarget.OpponentOsty,
        CmdTarget.OpponentAndOsty => CommandTarget.Both, _ => CommandTarget.Opponent
    };

    public MapResult Map(string cardName, IReadOnlyList<Support.GameCommand> commands)
    {
        var m = core.Map(new CardInfo(cardName.ToUpperInvariant(), cardName, commands.Select(Convert).ToList()));
        return new MapResult(m.Play, m.Warnings);
    }
}

/// <summary>
/// Binds the suite to the real HotSeatSession + CommandMapper. Hands, energy and card costs live in the game layer
/// (not in GameAdapter.Core), so this wrapper keeps them; everything else (phases, hidden plays, timer, preview,
/// resolution, outcome, hash) is the real session. Debug hooks must run before the first real action.
/// </summary>
public sealed class RealAdapter : IAdapterSession
{
    sealed record CardDef(string Name, int Cost, Support.GameCommand[] Commands);
    static readonly Dictionary<string, CardDef> Catalog = ReferenceAdapter.RawCatalog().ToDictionary(k => k.Key, k => new CardDef(k.Value.Name, k.Value.Cost, k.Value.Commands));

    readonly RealMapper mapper = new();
    public Support.ICommandMapper Mapper => mapper;

    HotSeatSession session = null!; SessionSetup setup = null!; Random rng = null!;
    List<string>[] hand = null!, draw = null!, discard = null!; int[] energy = null!; List<string>[] queued = null!;
    bool started; ResolutionLog? last; int turnStartedFor;
    readonly CoreMapper realCore = new();

    public void Start(SessionSetup s)
    {
        setup = s; rng = new Random(s.Seed); started = false; last = null;
        session = new HotSeatSession(new Fighter(s.MaxHp0), new Fighter(s.MaxHp1));
        hand = new[] { new List<string>(), new List<string>() }; discard = new[] { new List<string>(), new List<string>() };
        queued = new[] { new List<string>(), new List<string>() }; energy = new[] { 3, 3 };
        draw = new[] { Shuffle(ReferenceAdapter.StarterDeckFor(s.Class0)), Shuffle(ReferenceAdapter.StarterDeckFor(s.Class1)) };
        for (int i = 0; i < 2; i++) DealHand(i);
        session.TurnResolved += r => last = new ResolutionLog(session.State.Turn, r.Events, r.StateHash);
    }

    List<string> Shuffle(IEnumerable<string> c) => c.OrderBy(_ => rng.Next()).ToList();
    void DealHand(int i)
    {
        discard[i].AddRange(hand[i]); hand[i].Clear(); queued[i].Clear(); energy[i] = 3;
        for (int n = 0; n < 5; n++) Draw(i);
    }
    void Draw(int i)
    {
        if (draw[i].Count == 0) { draw[i] = Shuffle(discard[i]); discard[i].Clear(); }
        if (draw[i].Count == 0) return;
        hand[i].Add(draw[i][^1]); draw[i].RemoveAt(draw[i].Count - 1);
    }

    /// <summary>First real call after setup: the real session starts (turn 1, seat 0 planning).</summary>
    void Begin() { if (started) return; started = true; session.Start(); }
    void RequireNotStarted() { if (started) throw new InvalidOperationException("debug hooks must be used before the first action on the real adapter (the preview is built when planning starts)"); }

    /// <summary>The wrapper's "resolution screen" is instant: continue straight into the next turn and redeal.</summary>
    void AfterAction()
    {
        if (session.Phase == AdapterPhase.TurnResolved)
        {
            session.Continue();
            DealHand(0); DealHand(1);
        }
    }

    int Active => session.ActivePlayer;
    public Screen Screen { get { Begin(); return session.Phase switch { AdapterPhase.Planning => Screen.Planning, AdapterPhase.Handoff => Screen.Handoff, AdapterPhase.Over => Screen.Over, _ => Screen.Resolution }; } }
    public int ActiveSeat { get { Begin(); return session.Phase == AdapterPhase.Over ? -1 : Active; } }
    public int Turn { get { Begin(); return session.Turn; } }
    public double TimeLeft { get { Begin(); return session.TimeRemaining.TotalSeconds; } }
    public DuelResult Result { get { Begin(); return session.Outcome switch { DuelOutcome.Player0Wins => DuelResult.Seat0Wins, DuelOutcome.Player1Wins => DuelResult.Seat1Wins, DuelOutcome.Draw => DuelResult.Draw, _ => DuelResult.Ongoing }; } }
    public ResolutionLog? LastResolution => last;

    static FighterView FV(Fighter f) => new(f.Hp, f.MaxHp, f.Block, f.OstyAlive ? f.OstyHp : null, new Dictionary<string, int>(f.Powers));

    public SeatView View(int seat)
    {
        Begin();
        bool mine = session.Phase == AdapterPhase.Planning && Active == seat;
        var pv = mine ? session.Preview : null;
        var pending = session.PendingPlays(seat).Select(p => p.Label).ToList();
        var other = session.PendingPlays(1 - seat).Select(p => p.Label).ToList();   // the real session must return nothing here
        return new SeatView(Screen, mine ? hand[seat].ToList() : new List<string>(), mine ? energy[seat] : 0,
            FV(session.State[seat]), FV(pv?.Self ?? session.State[seat]), FV(pv?.Opponent ?? session.State[1 - seat]),
            pending, other, pv?.OpponentIntendsToAttack ?? DuelRules.OpponentIntendsToAttack);
    }

    public PlayAttempt Play(int seat, string card) => PlayCore(seat, card, false);
    public PlayAttempt UsePotion(int seat, string potion) => PlayCore(seat, potion, true);

    PlayAttempt PlayCore(int seat, string name, bool potion)
    {
        Begin();
        if (session.Phase != AdapterPhase.Planning) return new(false, "not in planning");
        if (seat != Active) return new(false, "not this seat's turn to plan");
        if (!Catalog.TryGetValue(name, out var def)) return new(false, "unknown card");
        if (potion) return new(false, "potions are not intercepted by the adapter yet (known gap)");
        if (!hand[seat].Contains(name)) return new(false, "not in hand");
        if (def.Cost > energy[seat]) return new(false, "not enough energy");
        var m = realCore.Map(new CardInfo(name.ToUpperInvariant(), name, def.Commands.Select(RealMapper.Convert).ToList()));
        hand[seat].Remove(name); discard[seat].Add(name); energy[seat] -= def.Cost;
        foreach (var e in m.Play.Effects.OfType<NowEffect>())      // game-side "now" effects
        {
            if (e.Kind == NowKind.Draw) for (int i = 0; i < e.Amount; i++) Draw(seat);
            else if (e.Kind == NowKind.GainEnergy) energy[seat] += e.Amount;
            else if (e.Kind == NowKind.Discard) for (int i = 0; i < e.Amount && hand[seat].Count > 0; i++) { discard[seat].Add(hand[seat][^1]); hand[seat].RemoveAt(hand[seat].Count - 1); }
        }
        session.AddPlay(m.Play); queued[seat].Add(name);
        return new(true);
    }

    public bool UndoLastPlay(int seat) => false;

    public void EndTurn(int seat)
    {
        Begin();
        if (session.Phase != AdapterPhase.Planning || seat != Active) return;
        session.EndPlanning(); AfterAction();
    }

    public void ConfirmHandoff() { Begin(); if (session.Phase == AdapterPhase.Handoff) session.ConfirmHandoff(); }

    public void AdvanceClock(double seconds) { Begin(); session.Tick(TimeSpan.FromSeconds(seconds)); AfterAction(); }

    public int RunHpAfterDuel(int seat) => seat == 0 ? setup.RunHp0 : setup.RunHp1;   // game-side: the duel never touches run HP
    public string StateHash() { Begin(); return session.State.ComputeHash(); }

    public void DebugSetHand(int seat, params string[] cards) { hand[seat] = cards.ToList(); }
    public void DebugSetEnergy(int seat, int e) { energy[seat] = e; }
    public void DebugSetHp(int seat, int hp) { RequireNotStartedOrLive(); session.State[seat].Hp = hp; }
    public void DebugSetTurn(int turn) { RequireNotStartedOrLive(); session.State.Turn = turn - 1; }
    public void DebugSetPower(int seat, string power, int stacks) { RequireNotStartedOrLive(); session.State[seat].Set(power, stacks); }
    public void DebugSetOsty(int seat, int hp) { RequireNotStartedOrLive(); session.State[seat].OstyHp = hp; session.State[seat].Set(Powers.DieForYou, 1); }
    void RequireNotStartedOrLive() { if (started) throw new InvalidOperationException("state debug hooks must run before the first action on the real adapter"); }
}
