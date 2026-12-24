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

/// <summary>Optional second log: when STS2PVP_LOGFILE is set, [duel] and [autoplay] lines are also appended there. Two game instances share godot.log, so this keeps their logs apart.</summary>
internal static class TestLog
{
    private static readonly string? Path = System.Environment.GetEnvironmentVariable("STS2PVP_LOGFILE");
    private static readonly object Gate = new();
    public static void Write(string line)
    {
        if (string.IsNullOrEmpty(Path)) return;
        try { lock (Gate) File.AppendAllText(Path, line + "\n"); } catch { }
    }
}
