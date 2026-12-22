using MegaCrit.Sts2.Core.Animation;
using MegaCrit.Sts2.Core.Bindings.MegaSpine;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Monsters;
using MegaCrit.Sts2.Core.MonsterMoves.MonsterMoveStateMachine;

namespace Sts2Pvp.Game;

/// <summary>The opponent's Osty on the enemy side. A target with a health bar; it never acts. Registered with ModelDb.Inject when first shown.</summary>
public sealed class DuelOstyMonster : MonsterModel
{
    public override LocString Title => L10NMonsterLookup("OSTY.name");
    protected override string VisualsPath => SceneHelper.GetScenePath("creature_visuals/osty");
    public override int MinInitialHp => 1;
    public override int MaxInitialHp => 1;
    public override bool ShouldShowInCompendium => false;
    public override bool HasDeathSfx => false;
    public override CreatureAnimator GenerateAnimator(MegaSprite controller) => ModelDb.Monster<Osty>().GenerateAnimator(controller);

    protected override MonsterMoveStateMachine GenerateMoveStateMachine()
    {
        var wait = new MoveState("DUEL_OSTY_WAIT", (IReadOnlyList<Creature> _) => Task.CompletedTask);
        wait.FollowUpState = wait;
        return new MonsterMoveStateMachine(new List<MonsterState> { wait }, wait);
    }
}
