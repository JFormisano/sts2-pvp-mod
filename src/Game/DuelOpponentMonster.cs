using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.MonsterMoves.Intents;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;

namespace Sts2Pvp.Game;

/// <summary>
/// The opponent as an enemy-side monster. It mirrors the other player's DuelCore state (HP, block, powers) and does nothing of its own:
/// its single move is the "resolution step" that runs when the local player ends their turn (see <see cref="DuelBridge.ResolveTurnAsync"/>).
/// Registered with ModelDb.Inject the first time a duel combat loads.
/// </summary>
public sealed class DuelOpponentMonster : MonsterModel
{
    public override LocString Title => L10NMonsterLookup("BIG_DUMMY.name"); // placeholder name until we ship our own localisation
    protected override string VisualsPath => SceneHelper.GetScenePath("creature_visuals/defect");
    public override int MinInitialHp => DuelBridge.DuelMaxHp;
    public override int MaxInitialHp => DuelBridge.DuelMaxHp;
    public override bool ShouldShowInCompendium => false;
    public override bool HasDeathSfx => false;
    public override bool ShouldFadeAfterDeath => true;

    protected override MonsterMoveStateMachine GenerateMoveStateMachine()
    {
        var states = new List<MonsterState>();
        var wait = new MoveState("DUEL_RESOLVE", ResolveMove, new HiddenIntent());
        wait.FollowUpState = wait;
        states.Add(wait);
        return new MonsterMoveStateMachine(states, wait);
    }

    private static Task ResolveMove(IReadOnlyList<Creature> targets) => DuelBridge.ResolveTurnAsync();
}
