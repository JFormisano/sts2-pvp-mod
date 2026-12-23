using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Runs;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// TEST-ONLY. Off unless STS2PVP_AUTOMATCH=win|lose|draw|die is set together with STS2PVP_MATCH. Plays a whole match with no clicks:
/// travels to each act boss, kills it with real card plays (enemies on 1 HP), presses the real proceed buttons and plays each duel.
/// win plays every card it can; lose and draw only end their turns (draw on both sides reaches the tiebreaker, where it plays every card);
/// die walks into the first boss and lets it win. STS2PVP_REMATCH=&lt;seconds&gt; presses Rematch that long after the first result and plays
/// a second match (STS2PVP_REMATCHES=n: n times in a row); STS2PVP_REMATCH=menu presses Main menu after 15 s instead,
/// so a copy that presses Rematch sooner is already waiting, and quits 30 s after that. Logs <c>[match] RESULT ...</c> and quits the game (STS2PVP_AUTOPLAY_QUIT=0 keeps it open).
/// </summary>
internal static class MatchAutoplay
{
    public static string? Mode { get; } = System.Environment.GetEnvironmentVariable("STS2PVP_AUTOMATCH")?.ToLowerInvariant();
    public static bool Enabled => !string.IsNullOrEmpty(Mode) && Mode != "0";

    // STS2PVP_PICKS=hand: leaves the screens of a custom duel's pick-up effects (reward screens too) to whoever is testing.
    private static readonly bool PickByHand = System.Environment.GetEnvironmentVariable("STS2PVP_PICKS") == "hand";

    private const double StallSeconds = 420; // longer than the wait for an opponent who plays 15 turns into sudden death
    private static bool _busy, _finished, _padded;
    private static double _wait = 3, _idle;
    private static string _last = "";
    private static NRewardsScreen? _pressed;
    private static (NetDuelSession?, bool, int) _plannedTurn;
    private static readonly string? AfterResult = System.Environment.GetEnvironmentVariable("STS2PVP_REMATCH");
    private static readonly int Rematches = int.TryParse(System.Environment.GetEnvironmentVariable("STS2PVP_REMATCHES"), out var n) && n > 0 ? n : 1;
    private static MatchFlow? _flow;
    private static int _matches;

    // STS2PVP_SHOTS=<folder>: a screenshot shortly after every phase change and before every reward screen is closed.
    private static readonly string? Shots = System.Environment.GetEnvironmentVariable("STS2PVP_SHOTS");
    private static int _shot;
    private static double _shotIn = -1, _shotEarly = -1;
    private static string _shotPhase = "";

    // STS2PVP_BURST=1 (with STS2PVP_SHOTS): a half-size picture about every 0.1 s from the lobby until 2 s into the duel,
    // so that anything that flashes by on the way there shows.
    private static readonly bool Burst = System.Environment.GetEnvironmentVariable("STS2PVP_BURST") == "1";
    private static double _burstWait, _duelFor;

    private static void BurstFrame(MatchFlow flow, double dt)
    {
        if (!Burst || string.IsNullOrEmpty(Shots) || _duelFor > 2 || Engine.GetMainLoop() is not SceneTree tree) return;
        var phase = flow.Match.Phase;
        if (phase == MatchPhase.Dueling) _duelFor += dt;
        if ((_burstWait -= dt) > 0) return;
        _burstWait = 0.1;
        try
        {
            var image = tree.Root.GetTexture().GetImage();
            image.Resize(image.GetWidth() / 2, image.GetHeight() / 2);
            var path = Path.Combine(Shots, $"burst{_matches}-{Godot.Time.GetTicksMsec():0000000}-{phase}.jpg");
            _ = Task.Run(() => image.SaveJpg(path));
        }
        catch (Exception e) { ModEntry.Log.Error("[match] screenshot: " + e.Message); }
    }

    public static void Shot(string name)
    {
        if (string.IsNullOrEmpty(Shots) || Engine.GetMainLoop() is not SceneTree tree) return;
        try { tree.Root.GetTexture().GetImage().SavePng(Path.Combine(Shots, $"{++_shot:00}-{name}.png")); }
        catch (Exception e) { ModEntry.Log.Error("[match] screenshot: " + e.Message); }
    }

    private static void ShotOnChange(string what, double dt)
    {
        if (what != _shotPhase) { _shotPhase = what; _shotIn = 2.5; _shotEarly = what.EndsWith("-duel") ? 0.6 : -1; }
        else if (_shotIn > 0 && (_shotIn -= dt) <= 0) Shot(what);
        // The Battle Start banner is up only a moment: one more picture early in a duel.
        if (_shotEarly > 0 && (_shotEarly -= dt) <= 0) Shot(what + "-early");
    }

    public static void Frame(MatchFlow flow, double dt)
    {
        if (!ReferenceEquals(flow, _flow))
        {
            _flow = flow; _matches++;
            _finished = _padded = false;
            _pressed = null; _plannedTurn = default; _duelRef = null; _duelNo = 0;
            _wait = 3; _idle = 0; _last = "";
            _burstWait = _duelFor = 0;
        }
        BurstFrame(flow, dt);
        ShotOnChange(flow.Match.Phase + (Tiebreaker.Active ? "-tiebreaker" : "") + (MatchFlow.InDuel ? "-duel" : ""), dt);
        if (_finished) return;
        var m = flow.Match;
        if (m.Result is { } r)
        {
            _finished = true;
            MatchFlow.Log($"RESULT mode={Mode} Verdict={r.Verdict} Reason={r.Reason}");
            if (Engine.GetMainLoop() is SceneTree tree) AfterMatch(tree);
            return;
        }
        var state = RunManager.Instance.DebugOnlyGetState();
        var now = $"{m.Phase} {m.Duel?.Phase} {m.Duel?.Turn} {state?.CurrentActIndex} {state?.CurrentRoom?.RoomType} {CombatManager.Instance.DebugOnlyGetState()?.RoundNumber}";
        if (now != _last) { _last = now; _idle = 0; }
        if ((_idle += dt) > StallSeconds)
        {
            _finished = true;
            MatchFlow.Log($"RESULT mode={Mode} Verdict=none Reason=Stalled at {now}");
            return;
        }
        if (_busy || (_wait -= dt) > 0 || state == null || !flow.RunLoaded) return;
        _wait = 0.5;
        _ = StepAsync(flow, state);
    }

    private static void AfterMatch(SceneTree tree)
    {
        // The result screen is up by then, and stays long enough for a picture.
        if (_matches <= Rematches && double.TryParse(AfterResult, out var delay))
        {
            tree.CreateTimer(Math.Max(delay, 5)).Timeout += () => { Shot("result"); MatchFlow.Log($"test: pressed Rematch: {MatchUi.PressPrimary()}"); };
            return;
        }
        double quitIn = 8;
        if (AfterResult == "menu")
        {
            tree.CreateTimer(15).Timeout += () => { Shot("result"); MatchFlow.Log($"test: pressed Main menu: {MatchUi.PressRed()}"); };
            quitIn = 45;
        }
        if (System.Environment.GetEnvironmentVariable("STS2PVP_AUTOPLAY_QUIT") != "0")
            tree.CreateTimer(quitIn).Timeout += () => tree.Quit();
    }

    private static object? _fightLogged;
    private static object? _duelRef;
    private static int _duelNo;

    /// <summary>STS2PVP_DUELMAXHP=A|B|C: the max HP this copy takes into the duel of act 1, 2 and 3 (empty entry: the run's own), without playing the run at that HP.</summary>
    public static int? DuelMaxHp(int act)
    {
        var list = (System.Environment.GetEnvironmentVariable("STS2PVP_DUELMAXHP") ?? "").Split('|');
        return act >= 1 && act <= list.Length && int.TryParse(list[act - 1], out int hp) && hp > 0 ? hp : null;
    }

    /// <summary>
    /// STS2PVP_DUELCARDS=A|B|C: what this copy plays first on turn 1 of the 1st, 2nd and 3rd duel (empty entry: none): card or potion ids,
    /// comma separated, generated into the hand or belt. A kill with Feed, Hand of Greed or The Hunt in a match, against a small STS2PVP_MAXHP.
    /// </summary>
    private static async Task PlayDuelCardsAsync(Player me, NetDuelSession d)
    {
        if (!ReferenceEquals(_duelRef, d)) { _duelRef = d; _duelNo++; }
        var list = (System.Environment.GetEnvironmentVariable("STS2PVP_DUELCARDS") ?? "").Split('|');
        if (_duelNo > list.Length || string.IsNullOrWhiteSpace(list[_duelNo - 1])) return;
        foreach (var id in list[_duelNo - 1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            await PlayDuelItemAsync(me, d, id);
    }

    private static async Task PlayDuelItemAsync(Player me, NetDuelSession d, string id)
    {
        var potion = MegaCrit.Sts2.Core.Models.ModelDb.AllPotions.FirstOrDefault(p => p.Id.Entry == id);
        if (potion != null)
        {
            await PotionCmd.TryToProcure(potion.ToMutable(), me);
            var held = me.Potions.FirstOrDefault(p => p.Id.Entry == id);
            int queued = d.PendingPlays(DuelBridge.Me).Count;
            held?.EnqueueManualUse(held.TargetType == TargetType.AnyEnemy ? DuelBridge.Opponent : me.Creature);
            for (double t = 0; t < 8 && held != null && d.PendingPlays(DuelBridge.Me).Count <= queued; t += 0.05) await Task.Delay(50);
            MatchFlow.Log($"test: duel {_duelNo} turn 1: drank {id} (queued={d.PendingPlays(DuelBridge.Me).Count > queued})");
            await Task.Delay(500);
            return;
        }
        var model = MegaCrit.Sts2.Core.Models.ModelDb.AllCards.FirstOrDefault(c => c.Id.Entry == id);
        if (model == null) { MatchFlow.Log("test: unknown duel card " + id); return; }
        await PlayerCmd.GainEnergy(10, me);
        var card = me.Creature.CombatState!.CreateCard(model, me);
        await CardPileCmd.AddGeneratedCardToCombat(card, PileType.Hand, me);
        await Task.Delay(1000);
        int before = d.PendingPlays(DuelBridge.Me).Count;
        bool played = card.TryManualPlay(card.TargetType == TargetType.AnyEnemy ? DuelBridge.Opponent : null);
        for (double t = 0; t < 8 && played && d.PendingPlays(DuelBridge.Me).Count <= before; t += 0.05) await Task.Delay(50);
        MatchFlow.Log($"test: duel {_duelNo} turn 1: played {id} first (played={played})");
        await Task.Delay(500);
    }

    /// <summary>A custom duel sends its loadout as soon as the run is loaded, so the test relics and cards go in before that.</summary>
    public static Task PrepareDuelAsync(RunState state, Player player) => PadDeckAsync(state, player);

    /// <summary>STS2PVP_DECK=n: fills the deck up to n cards with copies of its own, to try big tiebreaker hands.</summary>
    private static async Task PadDeckAsync(RunState state, Player player)
    {
        if (_padded) return;
        _padded = true;
        // STS2PVP_MAXHP=n: a small run max HP, so one card can kill in a duel.
        if (int.TryParse(System.Environment.GetEnvironmentVariable("STS2PVP_MAXHP"), out int maxHp) && maxHp > 0)
        {
            player.Creature.SetMaxHpInternal(maxHp);
            player.Creature.SetCurrentHpInternal(maxHp);
            MatchFlow.Log($"test: run max HP set to {maxHp}");
        }
        // STS2PVP_RELIC=VAJRA,...: relics granted to this copy before its first fight (a tiebreaker that one side wins: Strength makes the same three Strikes hit harder).
        foreach (var id in (System.Environment.GetEnvironmentVariable("STS2PVP_RELIC") ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var relic = MegaCrit.Sts2.Core.Models.ModelDb.AllRelics.FirstOrDefault(r => r.Id.Entry == id);
            if (relic == null) { MatchFlow.Log("test: unknown relic " + id); continue; }
            await MegaCrit.Sts2.Core.Commands.RelicCmd.Obtain(relic.ToMutable(), player);
            MatchFlow.Log("test: granted relic " + id);
        }
        if (!int.TryParse(System.Environment.GetEnvironmentVariable("STS2PVP_DECK"), out int size)) return;
        var own = player.Deck.Cards.ToList();
        for (int i = 0; player.Deck.Cards.Count < Math.Min(size, 60); i++)
            await CardPileCmd.Add(state.CreateCard(own[i % own.Count].CanonicalInstance, player), PileType.Deck, skipVisuals: true);
        MatchFlow.Log($"test: deck filled to {player.Deck.Cards.Count} cards");
    }

    private static async Task StepAsync(MatchFlow flow, RunState state)
    {
        _busy = true;
        try
        {
            var m = flow.Match;
            var player = state.Players[0];
            // A custom duel pads in PrepareDuelAsync, after the relics: here it would run while their pick-up effects do.
            if (m.Mode != Sts2Pvp.NetLink.MatchMode.CustomDuel) await PadDeckAsync(state, player);
            if (m.Phase == MatchPhase.DuelFinished) { if (MatchUi.PressPrimary()) _wait = 2; return; }
            if (m.Phase == MatchPhase.Dueling)
            {
                if (m.Duel is not { Phase: AdapterPhase.Planning } d || d.Turn != DuelBridge.ReadyTurn || !CanPlay(player)) return;
                var turn = ((NetDuelSession?)d, d.IsTiebreaker, d.Turn);
                if (turn.Equals(_plannedTurn)) return;
                _plannedTurn = turn;
                if (d.IsTiebreaker) { await Task.Delay(1500); Shot("tiebreaker-hand"); }
                else if (d.Turn == 1)
                {
                    await PlayDuelCardsAsync(player, d);
                    var opp = DuelBridge.Opponent;
                    MatchFlow.Log($"test: duel turn 1: my HP {player.Creature.CurrentHp}/{player.Creature.MaxHp}, Strength {player.Creature.GetPowerAmount<MegaCrit.Sts2.Core.Models.Powers.StrengthPower>()}, opponent HP {opp?.CurrentHp}/{opp?.MaxHp}");
                }
                await PlayTurnAsync(player, attack: Mode == "win" || (Mode == "draw" && d.IsTiebreaker));
                return;
            }
            bool picking = m.Mode == Sts2Pvp.NetLink.MatchMode.CustomDuel && m.Phase == MatchPhase.InRun;
            if (picking && PickByHand) return;
            if (NOverlayStack.Instance?.Peek() is NRewardsScreen rewards && rewards != _pressed) { await PressProceedAsync(rewards); _wait = 3; return; }
            if (m.Phase != MatchPhase.InRun || m.Mode == Sts2Pvp.NetLink.MatchMode.CustomDuel) return; // nothing to climb
            if (!CombatManager.Instance.IsInProgress)
            {
                if (flow.Holding || CombatManager.Instance.IsStarting) return;
                await BossSkip.TravelAsync();
                _wait = 3;
                return;
            }
            if (!CanPlay(player)) return;
            var fight = CombatManager.Instance.DebugOnlyGetState()!;
            // With STS2PVP_RUNHP (a hurt run): what this normal fight starts with, once per fight (Red Skull must work here, after a duel too).
            if (!ReferenceEquals(fight, _fightLogged) && System.Environment.GetEnvironmentVariable("STS2PVP_RUNHP") != null)
            {
                _fightLogged = fight;
                MatchFlow.Log($"test: fight: my HP {player.Creature.CurrentHp}/{player.Creature.MaxHp}, Strength {player.Creature.GetPowerAmount<MegaCrit.Sts2.Core.Models.Powers.StrengthPower>()}");
            }
            if (Mode == "die") player.Creature.SetCurrentHpInternal(1);
            else
            {
                // STS2PVP_RUNHP=n: stay hurt (n HP) through the run, so the duel opens with a hurt run and must still show full HP.
                int runHp = int.TryParse(System.Environment.GetEnvironmentVariable("STS2PVP_RUNHP"), out var rh) && rh > 0 ? Math.Min(rh, player.Creature.MaxHp) : player.Creature.MaxHp;
                player.Creature.SetCurrentHpInternal(runHp);
                BossSkip.Weaken(fight);
            }
            await PlayTurnAsync(player, attack: Mode != "die");
        }
        catch (Exception e) { ModEntry.Log.Error("[match] automatch: " + e); MatchFlow.Log("automatch step failed: " + e.Message); }
        finally { _busy = false; }
    }

    private static bool CanPlay(Player p) => p.PlayerCombatState?.Phase == PlayerTurnPhase.Play;

    private static async Task PlayTurnAsync(Player me, bool attack)
    {
        var pcs = me.PlayerCombatState!;
        int turn = pcs.TurnNumber;
        if (attack)
        {
            foreach (var card in pcs.Hand.Cards.OrderBy(c => c.Type == CardType.Attack ? 0 : 1).ToList())
            {
                if (!CanPlay(me) || pcs.TurnNumber != turn) return;
                var target = CombatManager.Instance.DebugOnlyGetState()?.Enemies.FirstOrDefault(e => e.IsHittable);
                if (target == null) break;
                if (card.Pile?.Type != PileType.Hand || !card.TryManualPlay(card.TargetType == TargetType.AnyEnemy ? target : null)) continue;
                for (double t = 0; t < 8 && card.Pile?.Type is PileType.Hand or PileType.Play; t += 0.05) await Task.Delay(50);
                await Task.Delay(200);
            }
        }
        if (Tiebreaker.Active)
        {
            MatchFlow.Log($"test: tiebreaker after plays: {pcs.Hand.Cards.Count} in hand, {pcs.DrawPile.Cards.Count} in the draw pile");
            Shot("tiebreaker-after-plays");
        }
        if (CanPlay(me) && pcs.TurnNumber == turn)
            RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(me, turn));
        await Task.Delay(1000); // the phase changes a moment after the action runs
    }

    private static async Task PressProceedAsync(NRewardsScreen screen)
    {
        _pressed = screen; // the act boss's rewards stay up while we wait for the opponent
        var set = AccessTools.FieldRefAccess<NRewardsScreen, RewardsSet>("_rewardsSet")(screen);
        Shot("rewards");
        MatchFlow.Log($"rewards offered: {string.Join(", ", set.Rewards.Select(r => r.GetType().Name))}");
        foreach (var gold in set.Rewards.OfType<GoldReward>().ToList()) await RunManager.Instance.RewardsSetSynchronizer.SelectLocalReward(gold);
        foreach (var relic in set.Rewards.OfType<RelicReward>().ToList())
            await Task.WhenAny(RunManager.Instance.RewardsSetSynchronizer.SelectLocalReward(relic), Task.Delay(5000)); // some relics ask for a choice
        // Taking every reward completes the set. A pick-up's screen then has nothing to proceed from (a click would have
        // closed it), and pressing proceed would skip the next relic's set instead.
        if (RunManager.Instance.RewardsSetSynchronizer.IsRewardsSetCompleted(set) && !AccessTools.FieldRefAccess<NRewardsScreen, bool>("_isTerminal")(screen))
            NOverlayStack.Instance!.Remove(screen);
        else
            AccessTools.Method(typeof(NRewardsScreen), "OnProceedButtonPressed").Invoke(screen, new object?[] { null });
    }
}
