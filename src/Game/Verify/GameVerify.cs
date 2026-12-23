using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using Sts2Pvp.GameAdapter.Verify;

namespace Sts2Pvp.Game.Verify;

/// <summary>
/// TEST-ONLY. What the verification CLI can ask of this game besides looking and clicking: facts to check (<c>state</c>), and
/// shortcuts (<c>skip</c>, <c>give</c>) that only save the way to a feature. The feature itself is tested with <see cref="Hands"/>.
/// </summary>
internal static class GameVerify
{
    private static readonly DoorSetting? Setting = DoorSetting.Parse(System.Environment.GetEnvironmentVariable(DoorSetting.Variable));
    private static VerifyDoor? _door;

    public static bool On => Setting != null;
    /// <summary>Such a copy can only play one that the same run of the CLI started.</summary>
    public static string VersionMark => Setting?.VersionMark ?? "";

    /// <summary>The main menu is up.</summary>
    public static void OnMainMenu()
    {
        if (Setting == null || _door != null || Engine.GetMainLoop() is not SceneTree tree) return;
        _door = new VerifyDoor(tree, Setting);
        _door.Screen.Units.UnionWith(new[] { "NCardHolder", "NCreature" });
        _door.Screen.ClickableTypes.Add("NClickableControl");
        _door.Screen.Name = c => c switch
        {
            NCreature { Entity: { } who } => who == DuelBridge.Opponent ? "opponent" : who.Player != null ? "me" : null,
            NCharacterSelectButton { Character: { } character } => character.Id.Entry, // the portraits have no text
            _ => null,
        };
        _door.On("hello", _ => Task.FromResult<object?>(new { Build = GameAdapter.BuildInfo.Id, Pid = System.Environment.ProcessId, SavedRun = SaveManager.Instance.HasRunSave || SaveManager.Instance.HasMultiplayerRunSave }));
        _door.On("state", _ => Task.FromResult<object?>(State()));
        _door.On("skip", async a => await SkipAsync(a));
        _door.On("give", async a => await GiveAsync(a));
        _door.Open();
        ModEntry.Log.Info($"[verify] test connection open on port {Setting.Port}");
    }

    /// <summary>Facts by name. A fact that does not apply right now is left out.</summary>
    private static SortedDictionary<string, object?> State()
    {
        var facts = new SortedDictionary<string, object?> { ["input"] = NControllerManager.Instance?.InputType.ToString() };
        if (MatchFlow.Current is { } flow)
        {
            var m = flow.Match;
            facts["match.phase"] = m.Phase.ToString();
            facts["match.mode"] = m.Mode.ToString();
            facts["match.seed"] = m.Seed;
            facts["match.character"] = m.LocalCharacter;
            facts["match.opponentCharacter"] = m.OpponentCharacter;
            facts["match.ready"] = m.LocalReady;
            facts["match.opponentReady"] = m.OpponentReady;
            facts["match.verdict"] = m.Result?.Verdict.ToString();
            facts["match.reason"] = m.Result?.Reason.ToString();
        }
        if (DuelBridge.Session is { } duel)
        {
            facts["duel.turn"] = duel.Turn;
            facts["duel.phase"] = duel.Phase.ToString();
            facts["duel.canPlay"] = duel.Phase == GameAdapter.AdapterPhase.Planning && DuelBridge.ReadyTurn == duel.Turn && CanPlay();
            facts["duel.plays"] = duel.Phase == GameAdapter.AdapterPhase.Planning ? duel.PendingPlays(DuelBridge.Me).Count : 0;
            facts["duel.outcome"] = duel.Outcome.ToString();
            facts["duel.hp"] = duel.State[DuelBridge.Me].Hp;
            facts["duel.opponentHp"] = duel.State[1 - DuelBridge.Me].Hp;
        }
        if (RunManager.Instance.DebugOnlyGetState() is { } run)
        {
            var me = run.Players[0];
            facts["run.act"] = run.CurrentActIndex + 1;
            facts["run.floor"] = run.ActFloor;
            facts["run.room"] = run.CurrentRoom?.RoomType.ToString();
            facts["run.hp"] = me.Creature.CurrentHp;
            facts["run.maxHp"] = me.Creature.MaxHp;
            facts["run.gold"] = me.Gold;
            facts["run.deck"] = Cards(me.Deck.Cards);
            facts["run.relics"] = string.Join(", ", me.Relics.Select(r => r.Id.Entry));
            facts["run.potions"] = string.Join(", ", me.Potions.Select(p => p.Id.Entry));
            facts["fight.on"] = CombatManager.Instance.IsInProgress;
            if (me.PlayerCombatState is { } fight)
            {
                facts["fight.hand"] = Cards(fight.Hand.Cards);
                facts["fight.energy"] = fight.Energy;
                facts["fight.canPlay"] = CanPlay();
            }
        }
        foreach (var name in facts.Where(f => f.Value == null).Select(f => f.Key).ToList()) facts.Remove(name);
        return facts;
    }

    private static string Cards(IEnumerable<CardModel> cards) => string.Join(", ", cards.Select(c => c.Id.Entry + (c.IsUpgraded ? "+" : "")));

    private static bool CanPlay() => RunManager.Instance.DebugOnlyGetState()?.Players[0].PlayerCombatState?.Phase == PlayerTurnPhase.Play;

    private static async Task<string> SkipAsync(string[] a)
    {
        switch (a.FirstOrDefault())
        {
            case "boss":
                InMatchRun();
                if (CombatManager.Instance.IsInProgress) throw new LocatorException("Finish the fight first (skip enemies helps).");
                await BossSkip.TravelAsync();
                return "at the act boss";
            case "enemies":
                InMatchRun();
                BossSkip.Weaken(Fight());
                return "every enemy is on 1 HP";
            case "hp" when a.Length == 2 && int.TryParse(a[1], out var hp) && hp > 0:
                InMatchRun();
                Me().Creature.SetCurrentHpInternal(Math.Min(hp, Me().Creature.MaxHp));
                return $"you are on {Me().Creature.CurrentHp} HP";
            default: throw new LocatorException("Use: skip boss | skip enemies | skip hp <number>");
        }
    }

    /// <summary>
    /// Shortcuts may only change a match's own run: any other run is the player's and gets saved. In a duel both games keep the
    /// same facts, so a change on one side would end the match as a desync.
    /// </summary>
    private static void InMatchRun()
    {
        if (MatchFlow.InDuel || DuelBridge.Session != null) throw new LocatorException("Not during a duel: the two games would no longer agree.");
        if (MatchFlow.Current is not { RunLoaded: true, Match.Phase: GameAdapter.MatchPhase.InRun }) throw new LocatorException("Only in the run of a PVP match, so the player's own runs stay as they are.");
    }

    private static async Task<string> GiveAsync(string[] a)
    {
        InMatchRun();
        var me = Me();
        string id = a.Length > 1 ? a[1].ToUpperInvariant() : "";
        switch (a.FirstOrDefault())
        {
            case "relic":
                var relic = ModelDb.AllRelics.FirstOrDefault(r => r.Id.Entry == id) ?? throw Unknown(id);
                await RelicCmd.Obtain(relic.ToMutable(), me);
                break;
            case "potion":
                var potion = ModelDb.AllPotions.FirstOrDefault(p => p.Id.Entry == id) ?? throw Unknown(id);
                await PotionCmd.TryToProcure(potion.ToMutable(), me);
                break;
            case "card":
                var card = ModelDb.AllCards.FirstOrDefault(c => c.Id.Entry == id) ?? throw Unknown(id);
                Fight(); // it goes to the hand, so there has to be one
                await CardPileCmd.AddGeneratedCardToCombat(me.Creature.CombatState!.CreateCard(card, me), PileType.Hand, me);
                break;
            case "energy" when int.TryParse(id, out var energy):
                Fight();
                await PlayerCmd.GainEnergy(energy, me);
                break;
            default: throw new LocatorException("Use: give relic|potion|card <ID> | give energy <number>. IDs look like FIRE_POTION; docs/coverage-table.md lists them.");
        }
        return $"gave {a[0]} {id}";
    }

    private static LocatorException Unknown(string id) => new($"No '{id}'. IDs look like FIRE_POTION; docs/coverage-table.md lists them.");
    private static Player Me() => RunManager.Instance.DebugOnlyGetState()?.Players[0] ?? throw new LocatorException("There is no run yet.");
    private static CombatState Fight() => (CombatManager.Instance.IsInProgress ? CombatManager.Instance.DebugOnlyGetState() : null) ?? throw new LocatorException("There is no fight on.");
}
