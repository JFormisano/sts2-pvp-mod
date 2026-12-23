using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Encounters;
using MegaCrit.Sts2.Core.Models.Potions;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;

namespace Sts2Pvp.Game;

/// <summary>
/// TEST-ONLY. Off unless STS2PVP_AUTOPLAY=&lt;scenario&gt; is set (scenarios: <see cref="AutoplayScripts.All"/>).
/// From the main menu it starts a throwaway Ironclad run that is never saved (shouldSave: false), enters a fight, and plays the scripted
/// duel through the real game actions with no clicks. It refuses to start at all when a saved run exists, so an existing run is never touched.
/// It logs one line per step and a final <c>[autoplay] RESULT scenario=... pass=...</c>, then quits the game
/// (set STS2PVP_AUTOPLAY_QUIT=0 to keep it open).
/// Net scenario: also set STS2PVP_DUEL=host / join:&lt;ip&gt; (both instances run their own throwaway run).
/// </summary>
public static partial class Autoplay
{
    public static string? Setting => System.Environment.GetEnvironmentVariable("STS2PVP_AUTOPLAY");
    public static AutoplayScenario? Scenario { get; private set; }
    public static bool Enabled => Scenario != null;
    private static bool QuitWhenDone => System.Environment.GetEnvironmentVariable("STS2PVP_AUTOPLAY_QUIT") != "0";
    private static void Log(string m) { ModEntry.Log.Info("[autoplay] " + m); TestLog.Write("[autoplay] " + m); }

    private static int _actedTurn = -1;
    private static bool _acting, _finished, _timerFired, _potionUsed;
    private static string? _fault;
    private static int _hp0AfterTurn1 = -1, _hp1AfterTurn1 = -1, _strikesTurn1, _lastTurn;
    private static double _idle;

    /// <summary>Called once from the mod entry: reads the environment and prepares the duel settings.</summary>
    internal static void Init()
    {
        if (string.IsNullOrEmpty(Setting) || Setting == "0") return;
        Scenario = AutoplayScripts.Find(Setting);
        if (Scenario == null) { Log($"unknown scenario '{Setting}', autoplay off. Known: {string.Join(", ", AutoplayScripts.All.Select(s => s.Name))}"); return; }
        if (string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("STS2PVP_DUEL"))) System.Environment.SetEnvironmentVariable("STS2PVP_DUEL", "1");
        System.Environment.SetEnvironmentVariable("STS2PVP_HP", Scenario.Hp.ToString());
        if (Scenario.OpponentCharacter is { } opponent) System.Environment.SetEnvironmentVariable("STS2PVP_OPPONENT_CHARACTER", opponent);
        Log($"scenario '{Scenario.Name}' armed: {Scenario.Description}");
    }

    /// <summary>Main menu is up: start the throwaway run and enter a fight.</summary>
    internal static async Task StartAsync()
    {
        try
        {
            await Task.Delay(3000);
            if (SaveManager.Instance.HasRunSave || SaveManager.Instance.HasMultiplayerRunSave)
            {
                Finish(false, "a saved run exists; autoplay refuses to start so it cannot touch it");
                return;
            }
            Log($"starting an unsaved {System.Environment.GetEnvironmentVariable("STS2PVP_AUTOPLAY_CHARACTER") ?? Scenario!.Character} run");
            var runState = await NGame.Instance!.StartNewSingleplayerRun(CharacterFor(System.Environment.GetEnvironmentVariable("STS2PVP_AUTOPLAY_CHARACTER") ?? Scenario!.Character), shouldSave: false, ActModel.GetDefaultList(),
                Array.Empty<ModifierModel>(), "STS2PVP-AUTOPLAY", GameMode.Standard);
            var player = runState.Players[0];
            foreach (var id in Scenario!.StartRelics)
            {
                var relic = ModelDb.AllRelics.FirstOrDefault(r => r.Id.Entry == id);
                if (relic == null) { Log($"unknown relic {id}"); continue; }
                await RelicCmd.Obtain(relic.ToMutable(), player);
                Log($"granted relic {id}");
            }
            foreach (var relic in player.Relics.Where(r => Scenario.RemoveRelics.Contains(r.Id.Entry)).ToList())
            {
                await RelicCmd.Remove(relic);
                Log($"removed relic {relic.Id.Entry}");
            }
            // Belt Buckle looks at the potions held when the turn opens, so a scenario with one gives them before the fight.
            if (Scenario.Script != null && Scenario.StartRelics.Contains("BELT_BUCKLE"))
                foreach (var id in Scenario.StartPotions)
                {
                    var potion = ModelDb.AllPotions.FirstOrDefault(p => p.Id.Entry == id);
                    if (potion != null) { await PotionCmd.TryToProcure(potion.ToMutable(), player); Log($"granted potion {id} before the fight"); }
                }
            CheckPatchedByName();
            await RunManager.Instance.EnterRoomDebug(RoomType.Monster, model: ModelDb.Encounter<BowlbugsWeak>().ToMutable());
            Log("entered the fight");
        }
        catch (Exception e) { Finish(false, "start failed: " + e.Message); ModEntry.Log.Error("[autoplay] " + e); }
    }

    private static int _orbPlays, _summons, _orbKinds, _oppOrbsSeen;
    internal static void NoteOpponentOrbs(int count) { if (count > 0) _oppOrbsSeen++; }
    /// <summary>A play was queued: count orb-derived plays and Osty summons for the defect and necro scenarios.</summary>
    internal static void NotePlay(DuelCore.Play play)
    {
        Record?.Turn(DuelBridge.Session!.Turn).Plays.Add(play);
        bool orbPassive = play.Label.StartsWith("Orb passives");
        if (orbPassive) _orbPlays++;
        else if (play.Effects.Any(e => e is DuelCore.SummonOsty)) _summons++;
        // Evokes and channel overflows made by a card travel inside that card's play: count cards that put Unpowered damage or block in.
        else if (play.Effects.Any(e => e is DuelCore.Damage { Unpowered: true } or DuelCore.GainBlock { Unpowered: true })) _orbPlays++;
        if (orbPassive || !play.TurnStart)
        {
            foreach (var e in play.Effects)
            {
                if (e is DuelCore.Damage { Unpowered: true } && orbPassive) _orbKinds |= 1;
                if (e is DuelCore.GainBlock { Unpowered: true } && orbPassive) _orbKinds |= 2;
            }
        }
    }

    internal static void NoteFault(string m) { _fault ??= m; }
    private static MegaCrit.Sts2.Core.Models.CharacterModel CharacterFor(string name) =>
        ModelDb.AllCharacters.FirstOrDefault(c => string.Equals(c.Id.Entry, name, StringComparison.OrdinalIgnoreCase)) ?? ModelDb.Character<Ironclad>();

    internal static void NoteTimer() { _timerFired = true; Log("planning timer fired"); }

    internal static void OnResolved(DuelState state, TurnResult result)
    {
        CheckHeldBlock(state, result);
        _lastTurn = state.Turn;
        if (Record != null) Record.Turn(state.Turn).After = state.Clone();
        Shot($"turn{state.Turn}-resolved", 1.5);
        if (state.Turn == 1) { _hp0AfterTurn1 = state[DuelBridge.Me].Hp; _hp1AfterTurn1 = state[1 - DuelBridge.Me].Hp; }
        if (Scenario!.Script is { } script && state.Turn >= script.Length && state.Outcome == DuelOutcome.Ongoing) FinishScript(null);
    }

    private static int _duelsPlayed;
    private static int DuelsToPlay => int.TryParse(System.Environment.GetEnvironmentVariable("STS2PVP_AUTOPLAY_DUELS"), out var n) && n > 0 ? n : 1;

    internal static void OnDuelOver(DuelOutcome outcome)
    {
        var sc = Scenario!;
        Shot("duel-over-early", 0.5); Shot("duel-over-late", 2.5);
        if (sc.Script != null) { FinishScript(outcome); return; }
        var v = AutoplayScripts.Check(sc, outcome, _lastTurn, _hp0AfterTurn1, _hp1AfterTurn1, _strikesTurn1, _timerFired, _potionUsed, _fault, _orbPlays, _summons, _orbKinds, _oppOrbsSeen);
        _duelsPlayed++;
        Log($"duel {_duelsPlayed} of {DuelsToPlay}: pass={v.Pass.ToString().ToLowerInvariant()} outcome={outcome} turns={_lastTurn} reason={v.Reason}");
        if (!v.Pass || _duelsPlayed >= DuelsToPlay) { Finish(v.Pass, v.Reason, outcome); return; }
        _ = NextDuelAsync();
    }

    /// <summary>Several duels in one game session: proves a later duel starts clean (no state left by the previous one).</summary>
    private static async Task NextDuelAsync()
    {
        try
        {
            _actedTurn = -1; _acting = false; _lastTurn = 0; _hp0AfterTurn1 = _hp1AfterTurn1 = -1; _strikesTurn1 = 0;
            _timerFired = _potionUsed = false; _orbPlays = _summons = _orbKinds = _oppOrbsSeen = 0; _idle = 0;
            await Task.Delay(4000);
            Log("starting the next duel in the same session");
            await RunManager.Instance.EnterRoomDebug(RoomType.Monster, model: ModelDb.Encounter<BowlbugsWeak>().ToMutable());
        }
        catch (Exception e) { Finish(false, "next duel failed: " + e.Message); ModEntry.Log.Error("[autoplay] " + e); }
    }

    private static void Finish(bool pass, string reason, DuelOutcome? outcome = null)
    {
        if (_finished) return;
        _finished = true;
        Log($"RESULT scenario={Scenario?.Name} pass={pass.ToString().ToLowerInvariant()} outcome={outcome?.ToString() ?? "none"} turns={_lastTurn} reason={reason}");
        if (QuitWhenDone && Engine.GetMainLoop() is SceneTree tree)
            tree.CreateTimer(3.0).Timeout += () => tree.Quit(pass ? 0 : 1);
    }

    /// <summary>Per frame, from the duel's frame hook.</summary>
    internal static void Frame(double dt)
    {
        if (!Enabled || _finished) return;
        var s = DuelBridge.Session;
        if (s == null || !DuelBridge.Active) { return; }
        NoteOpponentOrbIds(s);
        WatchHeldBars(s);
        if (s.Phase == AdapterPhase.Planning && s.Turn == DuelBridge.ReadyTurn && s.Turn != _actedTurn && !_acting)
        {
            _actedTurn = s.Turn; _acting = true; _idle = 0;
            _ = ActAsync(s);
        }
        // Watchdog: a duel that makes no progress for 4 minutes fails instead of hanging forever.
        _idle += dt;
        if (_idle > 240) Finish(false, "no progress for 240 s");
    }

    private static async Task ActAsync(IAdapterSession s)
    {
        try
        {
            var me = DuelBridge.Local!.Player!; var opp = DuelBridge.Opponent!;
            var sc = Scenario!;
            if (sc.Script != null) { await ActScriptedAsync(s, me); return; }
            if (s.Turn == 1 && sc.StartPotions.Contains("FIRE_POTION")) await PotionCmd.TryToProcure<FirePotion>(me);
            if (s.Turn == 1 && sc.StartCards.Length > 0)
            {
                foreach (var name in sc.StartCards)
                {
                    var model = ModelDb.AllCards.FirstOrDefault(c => c.Id.Entry == name);
                    if (model == null) { Log($"unknown card {name}"); continue; }
                    await CardPileCmd.AddGeneratedCardToCombat(me.Creature.CombatState!.CreateCard(model, me), MegaCrit.Sts2.Core.Entities.Cards.PileType.Hand, me);
                    Log($"generated {name} into the hand");
                }
                if (sc.BonusEnergy > 0) await PlayerCmd.GainEnergy(sc.BonusEnergy, me);
                await Task.Delay(1500);
            }
            var hand = me.PlayerCombatState!.Hand.Cards.Select(c => new HandCard(c.Id.Entry, c.EnergyCost.GetAmountToSpend())).ToList();
            bool hasPotion = me.Potions.Any();
            var steps = AutoplayScripts.PlanTurn(sc, s.Turn, hand, me.PlayerCombatState.Energy, hasPotion);
            Log($"turn {s.Turn} plan: {string.Join(", ", steps.Select(x => x.Kind == StepKind.EndTurn || x.Kind == StepKind.WaitForTimer ? x.Kind.ToString() : x.Id))}");
            foreach (var step in steps)
            {
                int before = s.PendingPlays(DuelBridge.Me).Count;
                if (step.Kind == StepKind.Card)
                {
                    var card = me.PlayerCombatState.Hand.Cards.FirstOrDefault(c => c.Id.Entry == step.Id);
                    if (card == null) continue;
                    var target = card.TargetType == MegaCrit.Sts2.Core.Entities.Cards.TargetType.AnyEnemy ? opp : null;
                    if (!card.TryManualPlay(target)) { Log($"could not play {step.Id}"); continue; }
                    if (!await Until(() => s.PendingPlays(DuelBridge.Me).Count > before, 8)) { Log($"{step.Id} never queued"); continue; }
                    if (s.Turn == 1 && step.Id.StartsWith("STRIKE")) _strikesTurn1++;
                }
                else if (step.Kind == StepKind.Potion)
                {
                    var potion = me.Potions.FirstOrDefault();
                    if (potion == null) { Log("no potion to use"); continue; }
                    potion.EnqueueManualUse(opp);
                    if (await Until(() => s.PendingPlays(DuelBridge.Me).Count > before, 8)) _potionUsed = true; else Log("potion never queued");
                }
                else if (step.Kind == StepKind.EndTurn)
                {
                    RunManager.Instance.ActionQueueSynchronizer.RequestEnqueue(new EndPlayerTurnAction(me, me.PlayerCombatState.TurnNumber));
                }
                if (step.Kind == StepKind.EndTurn) { await Task.Delay(100); Shot($"turn{s.Turn}-ending", 0); }
                // WaitForTimer: do nothing; the duel's own 120 s timer ends the turn.
            }
        }
        catch (Exception e) { ModEntry.Log.Error("[autoplay] act failed: " + e); NoteFault("act failed: " + e.Message); }
        finally { _acting = false; }
    }

    private static async Task<bool> Until(Func<bool> cond, double seconds)
    {
        for (double t = 0; t < seconds; t += 0.05) { if (cond()) return true; await Task.Delay(50); }
        return cond();
    }
}

[HarmonyPatch(typeof(NMainMenu), nameof(NMainMenu._Ready))]
internal static class AutoplayMainMenuPatch
{
    private static bool _started;
    static void Postfix()
    {
        if (!Autoplay.Enabled || _started) return;
        _started = true;
        _ = Autoplay.StartAsync();
    }
}

// Autoplay fights must not write profile progress or replays. Active only while STS2PVP_AUTOPLAY names a scenario.
[HarmonyPatch(typeof(MegaCrit.Sts2.Core.Saves.Managers.ProgressSaveManager), nameof(MegaCrit.Sts2.Core.Saves.Managers.ProgressSaveManager.SaveProgress))]
internal static class AutoplaySkipProgressSave
{
    static bool Prefix() => !Autoplay.Enabled;
}

[HarmonyPatch(typeof(MegaCrit.Sts2.Core.Multiplayer.Replay.CombatReplayWriter), nameof(MegaCrit.Sts2.Core.Multiplayer.Replay.CombatReplayWriter.WriteReplay))]
internal static class AutoplaySkipReplay
{
    static bool Prefix() => !Autoplay.Enabled;
}
