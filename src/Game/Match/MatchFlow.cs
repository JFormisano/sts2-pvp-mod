using System.Net;
using System.Net.Sockets;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Debug;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Unlocks;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;
using Sts2Pvp.NetLink.Transport;

namespace Sts2Pvp.Game;

/// <summary>
/// Runs one match in the game: connect, ready up, climb the same seed, hold at each act boss, duel, reward, final result.
/// A custom duel goes straight from ready to its one duel.
/// The rules live in <see cref="NetMatchSession"/>; this class only tells it what happened in the run and does what it asks.
/// Match runs are never saved, and leaving one in any way (menu, abandon, closing the window) forfeits it.
/// </summary>
internal sealed class MatchFlow
{
    public static string ModVersion => BuildInfo.Id;

    /// <summary>The two versions the other side must match at connect.</summary>
    private static string LinkGameVersion => ReleaseInfoManager.Instance.ReleaseInfo?.Version ?? "unknown";
    private static string LinkModVersion => IsTestRun ? ModVersion + "-test" : ModVersion;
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

    // ---------------------------------------------------------------- lobby

    private static CancellationTokenSource? _connecting;
    public static bool Busy => Current != null || _connecting != null;
    /// <summary>The seed of the match being hosted, known before anyone has connected. Null when joining.</summary>
    public static string? HostSeed { get; private set; }
    /// <summary>The custom duel limits this player hosts with. Kept for a rematch and the next time they host.</summary>
    public static CustomDuelRules HostRules { get; private set; } =
        CustomDuelRules.Decode(System.Environment.GetEnvironmentVariable("STS2PVP_RULES")); // TEST-ONLY; unset gives the starting rules

    /// <summary>Host: change a limit in the lobby, before or after the other player has arrived.</summary>
    public static void ChangeRules(CustomDuelRules rules)
    {
        HostRules = rules;
        // A limit that leaves the host's own loadout over it takes the host's Ready back first.
        if (Current is { Match.LocalReady: true } f && f.Match.Mode == MatchMode.CustomDuel && LoadoutProblems(rules).Count > 0) f.Unready();
        Current?.Match.SetRules(rules);
    }

    /// <summary>Why the picked character's loadout can't be readied with these rules; empty if it can. The same check
    /// the duel itself makes. The test setting stands in for the builder and is not held back, so a refusal can be tested.</summary>
    public static IReadOnlyList<string> LoadoutProblems(CustomDuelRules rules) =>
        GameLoadouts.TestSwitchOn ? Array.Empty<string>()
            : GameLoadouts.Draft(PortraitRow.Picked.Id.Entry)?.Problems(rules, GameLoadouts.Name) ?? Array.Empty<string>();

    public bool LoadoutFits => Match.Mode != MatchMode.CustomDuel || LoadoutProblems(Match.Rules).Count == 0;

    /// <summary>Change character in the lobby, before or after the other player has arrived.</summary>
    public static void Pick(CharacterModel character)
    {
        PortraitRow.Picked = character;
        Current?.Match.PickCharacter(character.Id.Entry);
    }

    /// <param name="address">Null to host, else the host's address.</param>
    public static Task ConnectAsync(string? address, string? seed = null, bool autoReady = false, MatchMode mode = MatchMode.Full)
    {
        bool host = address == null;
        return ConnectAsync(host, host ? $"hosting on port {TcpTransport.DefaultPort}" : "joining", async ct => host
            ? await TcpTransport.AcceptAsync(TcpTransport.DefaultPort, ct)
            : await TcpTransport.ConnectAsync(address!, TcpTransport.DefaultPort, ct), seed, autoReady, SteamInvites.Available ? SteamInvites.MyName : "", mode);
    }

    /// <summary>The same match over Steam: null to host and invite a friend, else the Steam id of the friend who invited us.</summary>
    public static Task ConnectSteamAsync(ulong? inviter, string? seed = null, MatchMode mode = MatchMode.Full)
    {
        bool host = inviter == null;
        return ConnectAsync(host, host ? "hosting for a Steam friend" : "joining a Steam friend",
            ct => host ? SteamInvites.HostAsync(ct) : SteamInvites.JoinAsync(inviter!.Value, ct), seed, false, SteamInvites.MyName, mode);
    }

    private static async Task ConnectAsync(bool host, string what, Func<CancellationToken, Task<ITransport>> open,
        string? seed, bool autoReady, string name, MatchMode mode, RematchStart rematch = RematchStart.None)
    {
        if (Busy) return;
        if (rematch == RematchStart.None) GameLoadouts.ForgetDrafts(); // a rematch keeps what each player built
        var typed = string.IsNullOrWhiteSpace(seed) ? null : seed;
        HostSeed = host ? SeedHelper.CanonicalizeSeed(typed ?? SeedHelper.GetRandomSeed()) : null;
        FrameHook.Install();
        var cts = _connecting = new CancellationTokenSource();
        try
        {
            Log(what);
            ITransport transport = await open(cts.Token);
            if (cts.IsCancellationRequested) { transport.Close(); return; }
            var character = PortraitRow.Picked.Id.Entry; // may have changed while we waited
            var net = new NetSession(transport, host, new SessionOptions
            {
                PlayerName = name,
                Character = character,
                GameVersion = LinkGameVersion,
                ModVersion = LinkModVersion,
                Seed = HostSeed ?? "",
                Mode = mode,
                Rules = host ? HostRules.Encode() : null, // may have changed while we waited
                Rematch = rematch,
            });
            Current = new MatchFlow(new NetMatchSession(net, pools: GameLoadouts.Pool), host, autoReady, typed);
            if (transport is SteamTransport steam) Current.FriendName = SteamInvites.FriendName(steam.Peer);
            Log($"connected as {(host ? "host" : "client")}, playing {character}");
            Current.Match.Start();
        }
        catch (OperationCanceledException) { Log("connecting cancelled"); }
        catch (Exception e)
        {
            if (cts.IsCancellationRequested) { Log("connecting cancelled"); return; }
            Log("connecting failed: " + e.Message);
            MatchUi.ShowConnectFailed(e.Message);
        }
        finally { if (_connecting == cts) _connecting = null; cts.Dispose(); }
    }

    public static void CancelLobby()
    {
        var connecting = _connecting;
        _connecting = null; // free at once: the cancelled attempt finishes on a later frame
        connecting?.Cancel();
        if (Current is { _runStarted: false }) Close();
    }

    public static IEnumerable<string> LocalAddresses()
    {
        try { return Dns.GetHostAddresses(Dns.GetHostName()).Where(a => a.AddressFamily == AddressFamily.InterNetwork).Select(a => a.ToString()).ToList(); }
        catch (SocketException) { return Array.Empty<string>(); }
    }

    // ---------------------------------------------------------------- per frame

    // TEST: STS2PVP_READYDELAY=seconds keeps a copy that readies by itself in the lobby that long, so the lobby can be seen.
    private static readonly double ReadyDelay =
        double.TryParse(System.Environment.GetEnvironmentVariable("STS2PVP_READYDELAY"), out var s) ? s : 0;
    private double _lobbyFor;

    /// <summary>The only place that pumps the link during a match. Runs on loading screens too.</summary>
    internal void Tick(double delta)
    {
        Try("link", Match.Tick);
        if (LobbyCheck.Enabled) Try("lobby check", () => LobbyCheck.Frame(this, delta, _isHost));
        if (BuilderCheck.Enabled) Try("builder check", () => BuilderCheck.Frame(this, delta, _isHost));
        if (RematchCheck.Enabled) Try("rematch check", () => RematchCheck.Frame(this, delta, _isHost));
        if (_autoReady && !(RematchCheck.Enabled && RematchCheck.HoldReady) && !(LobbyCheck.Enabled && LobbyCheck.HoldReady) && !(BuilderCheck.Enabled && BuilderCheck.HoldReady) && !Match.LocalReady && Match.CanReady && (_lobbyFor += delta) > ReadyDelay) Try("ready", Ready);
        try
        {
            MatchUi.Refresh(this);
            if (BossSkip.Enabled) BossSkip.Frame(this);
            if (MatchAutoplay.Enabled) MatchAutoplay.Frame(this, delta);
        }
        catch (Exception e) { ModEntry.Log.Error("[match] frame: " + e); } // display and test code only: the match goes on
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

    // ---------------------------------------------------------------- run

    /// <summary>Both games build the run the same way: same seed, same acts, everything unlocked, ascension 0, never saved.</summary>
    private async Task StartRunAsync(string seed)
    {
        _runStarted = true;
        CombatWonHook.Install();
        try
        {
            var character = Character;
            PortraitRow.Picked = character; // the lobby may show a later pick that came too late
            MatchUi.FadeOutLobby();
            var unlocks = UnlockState.all;
            var acts = ActModel.GetRandomList(new Rng(StringHelper.GetDeterministicHashCode(seed), "act_selection"), unlocks, isMultiplayer: true);
            var player = Player.CreateForNewRun(character, unlocks, 1uL);
            var state = RunState.CreateForNewRun(new[] { player }, acts.Select(a => a.ToMutable()).ToList(), Array.Empty<ModifierModel>(), GameMode.Custom, 0, seed);
            await NGame.Instance!.Transition.FadeOut(0.8f, character.CharacterSelectTransitionPath);
            if (_closed) return;
            RunManager.Instance.SetUpNewSingleplayer(state, shouldSave: false);
            RunManager.Instance.CombatReplayWriter.IsEnabled = false;
            if (Match.Mode == MatchMode.CustomDuel) await LoadRunForDuelAsync(state);
            else await (Task)AccessTools.Method(typeof(NGame), "StartRun").Invoke(NGame.Instance, new object[] { state })!;
            if (_closed) return;
            RunLoaded = true;
            if (Match.DroppedCharacter is { } dropped)
            {
                Log($"late pick {dropped} dropped, playing {character.Id.Entry}");
                MatchUi.Notice($"Your opponent was already ready, so you're playing as {character.Title.GetFormattedText()}");
            }
            Log($"run started: {character.Id.Entry} vs {Match.OpponentCharacter}, acts {string.Join(", ", state.Acts.Select(a => a.Id.Entry))}");
            if (Match.Mode == MatchMode.CustomDuel) await DuelOnlyAsync(state, player);
        }
        catch (Exception e) { Fail("starting the run", e); }
    }

    /// <summary>
    /// The game's own run start without its last step, entering Act 1: no opening event and no map. The screen stays
    /// black until the duel's room is in.
    /// </summary>
    private static async Task LoadRunForDuelAsync(RunState state)
    {
        await PreloadManager.LoadRunAssets(state.Players.Select(p => p.Character));
        await PreloadManager.LoadActAssets(state.Acts[0]);
        await RunManager.Instance.FinalizeStartingRelics();
        RunManager.Instance.Launch();
        NGame.Instance!.RootSceneContainer.SetCurrentScene(NRun.Create(state));
        await RunManager.Instance.SetActInternal(0); // the run needs a map behind it even though nobody sees it
        // And a floor in its history: rewards write what was taken or skipped into it, and throw with none.
        state.AppendToMapPointHistory(MapPointType.Ancient, RoomType.Event, null);
    }

    /// <summary>A custom duel: the run is only there to bring a character, deck and relics into the one duel.</summary>
    private async Task DuelOnlyAsync(RunState state, Player me)
    {
        var build = GameLoadouts.FromSetting() ?? GameLoadouts.Draft(me.Character.Id.Entry)?.Loadout;
        if (build != null) GameLoadouts.Apply(build, Match.Rules, state, me);
        // The host's starting health goes in first, so that relic bonuses add to it.
        if (Match.Rules.StartingHealth is { } health)
        {
            me.Creature.SetMaxHpInternal(health);
            me.Creature.SetCurrentHpInternal(health);
        }
        int baseHp = me.Creature.MaxHp;
        bool StillOn() => !_closed && Match.Phase == MatchPhase.InRun;
        // The limits are for what was chosen. A build over them runs no pick-up effects: both games are about to refuse it.
        if (build is { Relics.Count: > 0 } && GameLoadouts.Pool(me.Character.Id.Entry) is { } pool
            && LoadoutCheck.Problems(build, pool, Match.Rules).Count == 0
            && !await PickUps.ObtainAsync(build.Relics, state, me, StillOn)) return;
        int bonus = me.Creature.MaxHp - baseHp;
        if (MatchAutoplay.Enabled) await MatchAutoplay.PrepareDuelAsync(state, me);
        if (!StillOn()) return;
        // After the relics are in: they decide max HP and Osty. Only now, with both ready, does the build leave this game.
        var loadout = new DuelLoadout(me.Creature.MaxHp, DuelSetup.StartingOsty(me), build, bonus);
        Log($"duel loadout: max HP {loadout.MaxHp} Osty {loadout.OstyHp?.ToString() ?? "none"}, {Describe(me)}");
        Match.BossDefeated(1, 1, loadout, me.Creature.CurrentHp); // act 1's duel is the deciding one in this mode
        await WaitThenDuelAsync();
    }

    internal void OnFloorEntered(int act, int floor)
    {
        _act = act; _floor = floor;
        Log($"floor entered: act {act} floor {floor}");
        Try("floor", () => Match.FloorEntered(act, floor));
    }

    /// <summary>CombatManager.CombatWon. A lost duel combat never raises it.</summary>
    internal void OnCombatWon(CombatRoom room)
    {
        var state = RunManager.Instance.DebugOnlyGetState();
        if (InDuel || state == null || room.RoomType != RoomType.Boss) return;
        var second = state.Map.SecondBossMapPoint;
        if (second != null && state.CurrentMapCoord != second.coord) { Log("first of two bosses beaten"); return; }
        _bossBeaten = true;
        Log($"boss beaten: act {_act} floor {_floor} max HP {state.Players[0].Creature.MaxHp}, rewards next");
    }

    /// <summary>Tell the match once the boss's rewards are taken: max HP gained from them counts in the duel.</summary>
    private void ReportBoss()
    {
        if (!_bossBeaten) return;
        _bossBeaten = false;
        var me = RunManager.Instance.DebugOnlyGetState()!.Players[0].Creature;
        var loadout = new DuelLoadout(MatchAutoplay.DuelMaxHp(_act) ?? me.MaxHp, DuelSetup.StartingOsty(me.Player!));
        Log($"boss defeated: act {_act} floor {_floor} max HP {loadout.MaxHp} run HP {me.CurrentHp} Osty {loadout.OstyHp?.ToString() ?? "none"}");
        Match.BossDefeated(_act, _floor, loadout, me.CurrentHp);
    }

    /// <summary>The run ended on the game's side. Returns true if the match handles it (no game over screen).</summary>
    internal bool OnRunEnded()
    {
        if (RunManager.Instance.IsAbandoned) { Log("run abandoned"); Try("forfeit", Match.Forfeit); return true; }
        if (Match.Phase != MatchPhase.InRun) return Match.Phase != MatchPhase.Over;
        Log($"died in the run: act {_act} floor {_floor}");
        Try("death", () => Match.PlayerDied(_act, _floor));
        if (Match.Phase == MatchPhase.Spectating) MatchUi.ShowSpectating(this);
        return true;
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

    // ---------------------------------------------------------------- act end, duel, reward

    /// <summary>Replaces RunManager.EnterNextAct: the next act starts only once the match lets the player go on.</summary>
    internal bool TryHoldNextAct(ref Task result)
    {
        if (_passThrough) return false;
        result = HoldAtActEndAsync();
        return true;
    }

    private async Task HoldAtActEndAsync()
    {
        _holding = true;
        try
        {
            ReportBoss();
            await WaitThenDuelAsync();
            if (_closed || Match.Phase != MatchPhase.InRun) return; // over: the result screen leads back to the menu
            Log($"entering the next act: {Describe(RunManager.Instance.DebugOnlyGetState()!.Players[0])}");
            _passThrough = true;
            try { await RunManager.Instance.EnterNextAct(); }
            finally { _passThrough = false; }
        }
        catch (Exception e) { Fail("act end", e); }
        finally { _holding = false; }
    }

    private async Task WaitThenDuelAsync()
    {
        if (Match.Phase == MatchPhase.WaitingAtBoss)
        {
            Log("waiting for the opponent");
            MatchUi.ShowWaiting(this);
            while (!_closed && Match.Phase == MatchPhase.WaitingAtBoss) await Task.Delay(50);
            if (_closed) return;
            if (Match.Phase != MatchPhase.Over) MatchUi.CloseModal();
        }
        if (Match.Phase == MatchPhase.DuelStarting) await PlayDuelAsync();
    }

    /// <summary>Called while the duel's combat room loads.</summary>
    internal void SetUpDuel() => DuelSetup.RunMatch(Match, _isHost);

    private async Task PlayDuelAsync()
    {
        var run = RunManager.Instance;
        var state = run.DebugOnlyGetState()!;
        var player = state.Players[0];
        var (hp, maxHp, gold) = (player.Creature.CurrentHp, player.Creature.MaxHp, player.Gold);
        var relics = RelicSnapshot.Take(player.Relics);

        Log($"run before the duel: {Describe(player)}");

        bool custom = Match.Mode == MatchMode.CustomDuel;
        if (!custom) await run.FadeOut(); // a custom duel is still black from the run loading
        if (_closed) return;
        NOverlayStack.Instance!.Clear();
        NCapstoneContainer.Instance!.Close();
        NMapScreen.Instance!.Close(animateOut: false);
        run.ActionExecutor.Pause();
        run.CombatStateSynchronizer.StartSync();
        await run.CombatStateSynchronizer.WaitForSync();
        if (_closed) return;
        InDuel = true;
        _duelRoomLoading = true;
        var room = new CombatRoom(ModelDb.Encounter<BowlbugsWeak>().ToMutable(), state); // its enemies are swapped for the opponent
        await run.EnterRoom(room);
        await run.FadeIn(showTransition: !custom);

        while (!_closed && !DuelBridge.Aborted
               && !(Match.Phase is MatchPhase.DuelFinished or MatchPhase.Over && !CombatManager.Instance.IsInProgress))
            await Task.Delay(50);
        if (_closed || Match.Phase != MatchPhase.DuelFinished) return; // the match is over: nothing to go back to

        await Task.Delay(1000); // let the last turn be seen
        if (_closed) return;
        var kills = DuelBridge.KillRewards.ToList();
        await RestoreRunAsync(room, player, hp, maxHp, gold, relics);
        if (_closed) return;
        // Feed, Hand of Greed: paid after the restore, or it would undo them. The Act 3 duel ends the match, so nothing is left to pay.
        if (Match.Phase == MatchPhase.DuelFinished) await PayKillsAsync(player, kills);

        if (Match.Phase == MatchPhase.DuelFinished)
        {
            bool closed = false;
            MatchUi.ShowDuelResult(this, Match.LastDuel!, () => closed = true);
            while (!_closed && !closed && Match.Phase == MatchPhase.DuelFinished) await Task.Delay(50);
            if (_closed || Match.Phase != MatchPhase.DuelFinished) return;
            MatchUi.CloseModal();
            Match.Continue();
        }
        if (Match.Phase != MatchPhase.InRun) return;
        bool elite = _rewardPending;
        _rewardPending = false;
        int hunts = kills.Count(k => k.Kind == KillReward.CardReward);
        if (elite || hunts > 0) await OfferRewardsAsync(player, elite, hunts);
    }

    // These count combats or act on the run itself when a fight ends; a duel is not one of the run's fights.
    private static readonly HashSet<string> RunCountingRelics = new()
    { "ChosenCheese", "FishingRod", "ToyBox", "PaelsTooth", "PumpkinCandle", "WongosMysteryTicket" };

    /// <summary>Take the duel's traces off the run. Potions used in the duel stay used.</summary>
    private static async Task RestoreRunAsync(CombatRoom room, Player player, int hp, int maxHp, int gold, List<RelicSnapshot> relics)
    {
        RunManager.Instance.ActionExecutor.Unpause();
        RunManager.Instance.ActionQueueSynchronizer.SetCombatState(ActionSynchronizerCombatState.NotInCombat);
        player.AfterCombatEnd();
        foreach (var relic in player.Relics.Where(r => !RunCountingRelics.Contains(r.GetType().Name)).ToList())
        {
            try { await relic.AfterCombatEnd(room); }
            catch (Exception e) { ModEntry.Log.Error($"[match] resetting {relic.Id.Entry} failed: {e}"); }
        }
        foreach (var relic in relics)
        {
            try { relic.Restore(); }
            catch (Exception e) { ModEntry.Log.Error($"[match] restoring {relic} failed: {e}"); }
        }
        Log("relics restored: " + string.Join(" ", relics));
        player.Creature.SetMaxHpInternal(maxHp);
        player.Creature.SetCurrentHpInternal(hp);
        player.Gold = gold;
        DuelBridge.ResetDuel();
        InDuel = false;
        Log($"run restored: {Describe(player)}");
    }

    private static string Describe(Player p) =>
        $"HP {p.Creature.CurrentHp}/{p.Creature.MaxHp}, gold {p.Gold}, deck {p.Deck.Cards.Count}, relics {p.Relics.Count}, potions {p.Potions.Count()}";

    private static async Task PayKillsAsync(Player player, List<(KillReward Kind, int Amount)> kills)
    {
        foreach (var (kind, amount) in kills)
        {
            try
            {
                if (kind == KillReward.MaxHp) await CreatureCmd.GainMaxHp(player.Creature, amount);
                else if (kind == KillReward.Gold) await PlayerCmd.GainGold(amount, player);
                Log($"kill reward: {kind} {amount}, {Describe(player)}");
            }
            catch (Exception e) { ModEntry.Log.Error($"[match] kill reward {kind} {amount} failed: {e}"); }
        }
    }

    /// <summary>The duel winner's elite reward, and The Hunt's extra card reward for a kill, on one screen.</summary>
    private static async Task OfferRewardsAsync(Player player, bool elite, int hunts)
    {
        try
        {
            var rewards = new List<Reward>();
            if (elite)
            {
                rewards.Add(new GoldReward(35, 45, player)); // the game's elite range
                rewards.Add(new RelicReward(player));
            }
            for (int i = 0; i < (elite ? 1 : 0) + hunts; i++)
                rewards.Add(new CardReward(CardCreationOptions.ForRoom(player, RoomType.Elite), 3, player));
            await new RewardsSet(player).WithCustomRewards(rewards).Offer();
            Log($"duel rewards done (elite {elite}, The Hunt {hunts}): {Describe(player)}");
        }
        catch (Exception e) { ModEntry.Log.Error("[match] duel rewards failed: " + e); }
    }

    private async Task ShowResultAsync(MatchResult r)
    {
        if (r.Reason is MatchEndReason.FinalDuel or MatchEndReason.Tiebreaker) await Task.Delay(1500); // let the last turn be seen
        for (var until = Godot.Time.GetTicksMsec() + 40_000; HeldDisplay.Playing && !_closed && Godot.Time.GetTicksMsec() < until;)
            await Task.Delay(50);
        if (_closed) return;
        if (_runStarted) MatchUi.ShowMatchResult(this, r, () => _ = LeaveAsync(), () => _ = RematchAsync());
        else { var friend = FriendName; Close(); MatchUi.ShowNotStarted(r.Detail, friend); }
    }

    private async Task LeaveAsync()
    {
        await NGame.Instance!.ReturnToMainMenuAfterRun(); // cleans up the run, which closes the match
        if (Current == this) Close();                     // unless the run never got that far
    }

    /// <summary>Leave the finished run and open a new lobby over the same link.</summary>
    private async Task RematchAsync()
    {
        if (Match.TakeRematchLink() is not { } link) { await LeaveAsync(); return; } // the link dropped as Rematch was pressed
        Log($"rematch: {link.Start}");
        var friend = FriendName;
        var mode = Match.Mode; // read before the old match goes
        try { await LeaveAsync(); }
        catch (Exception e)
        {
            ModEntry.Log.Error("[match] leaving for the rematch failed: " + e);
            link.Transport.Close();
            return;
        }
        if (Busy) { link.Transport.Close(); return; }
        MatchUi.ShowRematchLobby(friend, _isHost ? mode : null);
        _ = ConnectAsync(_isHost, "rematch over the same link", _ => Task.FromResult(link.Transport), _typedSeed, _autoReady,
            SteamInvites.Available ? SteamInvites.MyName : "", mode, link.Start);
        MatchUi.ShowLobbySeed(HostSeed);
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
