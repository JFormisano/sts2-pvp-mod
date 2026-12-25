using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Orbs;
using Sts2Pvp.DuelCore;
using Sts2Pvp.GameAdapter;
using Sts2Pvp.GameAdapter.Coverage;

namespace Sts2Pvp.Game;

/// <summary>Opponent for a single-machine test: plays a Strike and a Defend every turn.</summary>
public sealed class BotOpponent
{
    public void PlayTurn(IAdapterSession s)
    {
        if (s.Phase == AdapterPhase.Handoff) s.ConfirmHandoff();
        if (s.Phase != AdapterPhase.Planning) return;
        s.AddPlay(Cards.Strike() with { CardId = "STRIKE_DEFECT" }); s.AddPlay(Cards.Defend() with { CardId = "DEFEND_DEFECT" });
        if (Autoplay.Scenario is { } scenario && scenario.BotSummonsOnTurn == s.Turn) s.AddPlay(new Play("Bodyguard", new SummonOsty(5)));
        s.EndPlanning();
    }
}
