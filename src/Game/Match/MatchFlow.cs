using MegaCrit.Sts2.Core.Debug;
using MegaCrit.Sts2.Core.Models;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink.Transport;

namespace Sts2Pvp.Game;

/// <summary>
/// Runs one match in the game: connect, ready up, climb the same seed, hold at each act boss, duel, reward, final result.
/// A custom duel goes straight from ready to its one duel.
/// The rules live in <see cref="NetMatchSession"/>; this class only tells it what happened in the run and does what it asks.
/// Match runs are never saved, and leaving one in any way (menu, abandon, closing the window) forfeits it.
/// </summary>
internal sealed partial class MatchFlow
{
    public static string ModVersion => BuildInfo.Id;

    /// <summary>The two versions the other side must match at connect.</summary>
    private static string LinkGameVersion => ReleaseInfoManager.Instance.ReleaseInfo?.Version ?? "unknown";
    private static string LinkModVersion => (IsTestRun ? ModVersion + "-test" : ModVersion) + Verify.GameVerify.VersionMark;
    public static string BuildMarker => FriendHosts.Marker(LinkGameVersion, LinkModVersion);

    /// <summary>The match from the moment the link is up until its run is left. Null outside a match.</summary>
    public static MatchFlow? Current { get; private set; }
    public static string? Setting => System.Environment.GetEnvironmentVariable("STS2PVP_MATCH");
    /// <summary>A test switch (boss skip or hands-free play) is on. The version sent to the opponent then differs, so such a copy can only play another one.</summary>
    public static bool IsTestRun => BossSkip.Enabled || MatchAutoplay.Enabled || GameLoadouts.TestSwitchOn;

    /// <summary>The match owns the run on screen (not just the lobby).</summary>
    public static bool RunActive => Current is { _runStarted: true };
    /// <summary>From entering the duel's combat room until the run is restored.</summary>
    public static bool InDuel { get; private set; }

    /// <summary>One-shot: true while the duel's combat room is loading.</summary>
    internal static bool TakeDuelRoom() { bool v = _duelRoomLoading; _duelRoomLoading = false; return v; }
    private static bool _duelRoomLoading;

    public IMatchSession Match { get; }
    /// <summary>Over Steam, the other account's Steam name, so the player sees who took the invite before readying up. Null over IP.</summary>
    public string? FriendName { get; private set; }
    /// <summary>The character the match started with.</summary>
    private CharacterModel Character => PortraitRow.ById(Match.LocalCharacter);
    private readonly bool _autoReady, _isHost;
    /// <summary>The seed the host typed, or null for a random one: a rematch follows the same choice.</summary>
    private readonly string? _typedSeed;
    private bool _runStarted, _closed, _passThrough, _rewardPending, _holding, _bossBeaten;
    private int _act = 1, _floor = 1;

    private MatchFlow(IMatchSession match, bool isHost, bool autoReady, string? typedSeed)
    {
        _isHost = isHost; _typedSeed = typedSeed;
        Match = match; _autoReady = autoReady;
        match.PhaseChanged += p => Log($"phase {p}");
        match.MatchStarted += seed => { Log($"seed {seed}"); _ = StartRunAsync(seed); };
        match.OpponentProgressChanged += p => Log($"opponent act {p.Act} floor {p.Floor} dead={p.Dead} actFinished={p.ActFinished}");
        match.DuelReady += i =>
        {
            Log($"duel ready: act {i.Act} final={i.IsFinal} max HP {i.Local.MaxHp} (Osty {i.Local.OstyHp?.ToString() ?? "none"}) vs {i.Opponent.MaxHp} (Osty {i.Opponent.OstyHp?.ToString() ?? "none"})");
        };
        match.DuelFinished += r => Log($"duel result: act {r.Act} Verdict={r.Verdict} final={r.IsFinal} tiebreaker={r.WasTiebreaker} reward={r.RewardEarned}");
        match.RewardEarned += act => { Log($"RewardEarned act {act}"); _rewardPending = true; };
        match.OpponentUnresponsive += t => { Log($"opponent unresponsive on turn {t}"); MatchUi.Notice("Your opponent has not ended their turn. The match goes on: you can keep waiting or quit."); };
        match.MatchEnded += r => { Log($"match over: Verdict={r.Verdict} Reason={r.Reason} Detail={r.Detail ?? "none"}"); _ = ShowResultAsync(r); };
    }

    public static void Log(string m) { ModEntry.Log.Info("[match] " + m); TestLog.Write("[match] " + m); }

    // ---------------------------------------------------------------- per frame

    // TEST: STS2PVP_READYDELAY=seconds keeps a copy that readies by itself in the lobby that long, so the lobby can be seen.
    private static readonly double ReadyDelay =
        double.TryParse(System.Environment.GetEnvironmentVariable("STS2PVP_READYDELAY"), out var s) ? s : 0;
    private double _lobbyFor;

    /// <summary>The only place that pumps the link during a match. Runs on loading screens too.</summary>
    internal void Tick(double delta)
    {
        // Every frame: written out so that an ordinary frame allocates nothing here.
        try { Match.Tick(); }
        catch (Exception e) { Fail("link", e); }
        if (LobbyCheck.Enabled || BuilderCheck.Enabled || RematchCheck.Enabled) RunChecks(delta);
        if (_autoReady && !(RematchCheck.Enabled && RematchCheck.HoldReady) && !(LobbyCheck.Enabled && LobbyCheck.HoldReady) && !(BuilderCheck.Enabled && BuilderCheck.HoldReady) && !Match.LocalReady && Match.CanReady && (_lobbyFor += delta) > ReadyDelay) Try("ready", Ready);
        try
        {
            MatchUi.Refresh(this);
            if (BossSkip.Enabled) BossSkip.Frame(this);
            if (MatchAutoplay.Enabled) MatchAutoplay.Frame(this, delta);
        }
        catch (Exception e) { ModEntry.Log.Error("[match] frame: " + e); } // display and test code only: the match goes on
    }

    /// <summary>TEST: the in-game checks. Apart from <see cref="Tick"/>, whose frames would otherwise all pay for their lambdas.</summary>
    private void RunChecks(double delta)
    {
        if (LobbyCheck.Enabled) Try("lobby check", () => LobbyCheck.Frame(this, delta, _isHost));
        if (BuilderCheck.Enabled) Try("builder check", () => BuilderCheck.Frame(this, delta, _isHost));
        if (RematchCheck.Enabled) Try("rematch check", () => RematchCheck.Frame(this, delta, _isHost));
    }

    /// <summary>Between leaving the act boss's rewards and the start of the next act.</summary>
    internal bool Holding => _holding;
    /// <summary>The run is on screen and can be played (it exists for a while before that).</summary>
    internal bool RunLoaded { get; private set; }
    public void Ready()
    {
        if (Match.LocalReady || !Match.CanReady || !LoadoutFits) return;
        Log("ready");
        Match.Ready();
    }

    public void Unready()
    {
        if (!Match.LocalReady) return;
        Log("ready taken back");
        Match.Unready();
    }

    /// <summary>The run is being torn down: main menu, save and quit, or the window closing.</summary>
    internal static void OnRunCleanUp()
    {
        if (!RunActive) return;
        Log("leaving the run");
        Close();
    }

    private static void Close()
    {
        var f = Current;
        if (f == null) return;
        f._closed = true;
        f.Try("dispose", f.Match.Dispose); // quitting while the match is running is a forfeit
        InDuel = false; _duelRoomLoading = false;
        DuelBridge.ResetDuel();
        MatchUi.CloseAll();
        Current = null;
    }

    private void Try(string what, Action a)
    {
        try { a(); }
        catch (Exception e) { Fail(what, e); }
    }

    /// <summary>The mod broke, which is nobody's fault: no result for both players, as with a crash.</summary>
    internal void Fail(string what, Exception e)
    {
        ModEntry.Log.Error($"[match] {what} failed: {e}");
        TestLog.Write($"[match] ERROR {what}: {e.Message}");
        try { Match.Abort($"{what} failed: {e.Message}"); }
        catch (Exception e2) { ModEntry.Log.Error("[match] aborting failed: " + e2); }
    }
}
