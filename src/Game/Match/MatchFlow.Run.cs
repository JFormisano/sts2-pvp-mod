using HarmonyLib;
using MegaCrit.Sts2.Core.Assets;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Unlocks;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.NetLink;

namespace Sts2Pvp.Game;

internal sealed partial class MatchFlow
{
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
        var loadout = new DuelLoadout(me.Creature.MaxHp, DuelSetup.StartingOsty(me), build, bonus, DuelSetup.OstyEachTurn(me));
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
        var loadout = new DuelLoadout(MatchAutoplay.DuelMaxHp(_act) ?? me.MaxHp, DuelSetup.StartingOsty(me.Player!), OstyEachTurn: DuelSetup.OstyEachTurn(me.Player!));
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
}
