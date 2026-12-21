namespace DuelCore.Tests.Support;

public static class DriverFactory
{
    /// <summary>Single place that decides which engine the tests run against.</summary>
    public static IDuelDriver Create() => new EngineAdapter();
}

/// <summary>Per-scenario state: the live driver, plus a log of operations so a scenario can be replayed on a fresh duel.</summary>
public sealed class DuelContext
{
    readonly List<Action<IDuelDriver>> log = new();
    public IDuelDriver Driver { get; private set; } = DriverFactory.Create();
    public bool NextTurnPending { get; private set; }
    public bool? LastPlayAccepted { get; set; }
    public Outcome? TiebreakerResult { get; set; }
    public (int maxHp, int a, int b)? Tiebreaker { get; set; }

    public void Do(Action<IDuelDriver> op) { op(Driver); log.Add(op); }

    public void Start(DuelSetup s) => Do(d => d.Start(s));

    public bool Play(Who w, CardSpec c, Target t, bool potion = false)
    {
        BeginIfPending();
        bool ok = false;
        Do(d => ok = d.Play(w, c, t, potion));
        LastPlayAccepted = ok;
        return ok;
    }

    public void Resolve() { BeginIfPending(); Do(d => d.ResolveTurn()); NextTurnPending = true; }
    public void BeginIfPending() { if (NextTurnPending) { Do(d => d.BeginNextTurn()); NextTurnPending = false; } }

    /// <summary>Replay the logged operations on a brand-new driver, optionally adding extra operations first.</summary>
    public IDuelDriver Replay(Action<IDuelDriver>? extra = null)
    {
        var fresh = DriverFactory.Create();
        foreach (var op in log) op(fresh);
        extra?.Invoke(fresh);
        return fresh;
    }
}
