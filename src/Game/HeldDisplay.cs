using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.sts2.Core.Nodes.TopBar;
using Sts2Pvp.DuelCore;

namespace Sts2Pvp.Game;

/// <summary>
/// Keeps the health bars and power icons at the start-of-turn numbers until the turn resolves. The creatures underneath still hold
/// the preview (<see cref="StateSync.ApplyPreviewAsync"/>), which is what cards read; only while a bar or icon is being drawn are
/// the held numbers swapped in, without events or hooks. Held: the opponent's HP, max HP, block and powers, their Osty's HP, and
/// your powers. Your own HP stays live, and your block reads what you will have when the attacks start. A playback moves your HP
/// too, on your bar and in the top bar.
/// </summary>
internal static class HeldDisplay
{
    private static Fighter? _me, _opp;
    private static int _depth;
    private static readonly List<Action> _restore = new();

    private static readonly AccessTools.FieldRef<Creature, int> CurrentHp = AccessTools.FieldRefAccess<Creature, int>("_currentHp");
    private static readonly AccessTools.FieldRef<Creature, int> MaxHp = AccessTools.FieldRefAccess<Creature, int>("_maxHp");
    private static readonly AccessTools.FieldRef<Creature, int> Block = AccessTools.FieldRefAccess<Creature, int>("_block");
    private static readonly AccessTools.FieldRef<PowerModel, int> Amount = AccessTools.FieldRefAccess<PowerModel, int>("_amount");

    /// <summary>Your block when the attacks start, once it has been worked out.</summary>
    public static int? MyBlock { get; set; }

    /// <summary>A resolved turn is being played out (<see cref="PlaybackView"/>): everything drawn comes from it, on both sides.</summary>
    public static bool Playing { get; private set; }

    /// <summary>Draws both fighters as given, until the creatures get the truth (<see cref="Release"/>).</summary>
    public static void ShowPlayback(Fighter me, Fighter opp)
    {
        (_me, _opp, MyBlock, Playing) = (me, opp, null, true);
        Redraw();
    }

    public static Fighter? Me => _me;
    public static Fighter? Opponent => _opp;

    /// <summary>Call before the preview first touches the creatures. Later calls in the same turn keep the first numbers.</summary>
    public static void Hold(DuelState state)
    {
        if (_opp != null) return;
        _me = state[DuelBridge.Me].Clone();
        _opp = state[1 - DuelBridge.Me].Clone();
    }

    /// <summary>The creatures show the truth again: draw them as they are.</summary>
    public static void Release()
    {
        if (_opp == null && MyBlock == null) return;
        _me = _opp = null;
        MyBlock = null;
        Playing = false;
        Redraw();
    }

    public static void Reset() { _me = _opp = null; MyBlock = null; Playing = false; }

    /// <summary>The powers <see cref="StateSync"/> puts on a creature, which are the ones a preview can move.</summary>
    private static string? Synced(PowerModel p) => p switch
    {
        StrengthPower => Powers.Strength,
        DexterityPower => Powers.Dexterity,
        VulnerablePower => Powers.Vulnerable,
        WeakPower => Powers.Weak,
        FrailPower => Powers.Frail,
        PoisonPower => Powers.Poison,
        DoomPower => Powers.Doom,
        BarricadePower => Powers.Barricade,
        _ => null,
    };

    private static void Swap(AccessTools.FieldRef<Creature, int> field, Creature c, int value)
    {
        int real = field(c);
        field(c) = value;
        _restore.Add(() => field(c) = real);
    }

    private static void SwapPowers(Creature c, Fighter f)
    {
        foreach (var power in c.Powers)
        {
            if (Synced(power) is not { } name) continue;
            var p = power;
            int real = Amount(p);
            Amount(p) = f.Get(name);
            _restore.Add(() => Amount(p) = real);
        }
    }

    /// <summary>Swaps the held numbers in. Every call needs its <see cref="End"/>.</summary>
    internal static void Begin()
    {
        if (_depth++ > 0 || _opp is not { } opp || _me is not { } me) return;
        if (DuelBridge.Local is not { } local || DuelBridge.Opponent is not { } enemy) return;
        // A preview never kills, and before a tiebreaker both can be at 0 HP while the fight goes on.
        Swap(CurrentHp, enemy, Math.Max(Playing ? 0 : 1, opp.Hp));
        Swap(MaxHp, enemy, opp.MaxHp);
        Swap(Block, enemy, opp.Block);
        SwapPowers(enemy, opp);
        SwapPowers(local, me);
        if (MyBlock is { } block) Swap(Block, local, block);
        if (Playing)
        {
            // Your own side is live while you plan; in a playback it goes hit by hit too.
            Swap(CurrentHp, local, me.Hp);
            Swap(MaxHp, local, me.MaxHp);
            Swap(Block, local, me.Block);
            if (local.Player?.Osty is { } mine && me.OstyHp is { } hp)
            {
                Swap(CurrentHp, mine, hp);
                Swap(MaxHp, mine, me.OstyMaxHp);
            }
        }
        if (OpponentLook.Osty is { } osty && (opp.OstyAlive || Playing))
        {
            Swap(CurrentHp, osty, opp.OstyHp ?? 0);
            Swap(MaxHp, osty, opp.OstyMaxHp);
        }
    }

    internal static void End()
    {
        if (--_depth > 0) return;
        _depth = 0;
        for (int i = _restore.Count - 1; i >= 0; i--) _restore[i]();
        _restore.Clear();
    }

    /// <summary>Runs <paramref name="read"/> with the numbers as they are drawn.</summary>
    public static T AsDrawn<T>(Func<T> read)
    {
        try { Begin(); return read(); }
        finally { End(); }
    }

    /// <summary>
    /// The creature had this power when the turn started, so its icon stays even if the preview takes it down to 0
    /// (<see cref="DropEmptied"/> removes it once the turn has resolved).
    /// </summary>
    public static bool Keeps(Creature c, string power) =>
        ((c == DuelBridge.Local ? _me : c == DuelBridge.Opponent ? _opp : null)?.Get(power) ?? 0) != 0;

    /// <summary>Removes the powers kept at 0 for their icon's sake.</summary>
    public static void DropEmptied()
    {
        foreach (var creature in new[] { DuelBridge.Local, DuelBridge.Opponent })
            foreach (var power in creature?.Powers.Where(p => Synced(p) != null && p.Amount == 0).ToList() ?? new List<PowerModel>())
                power.RemoveInternal();
    }

    /// <summary>A debuff or buff the creature only has in the preview: its icon waits until the turn resolves.</summary>
    internal static bool NotYetThere(PowerModel power) =>
        // The game's shared models, which card tooltips read, have no owner: asking one for it throws.
        power.IsMutable && _opp != null && Synced(power) != null && power.Amount == 0 && (power.Owner == DuelBridge.Local || power.Owner == DuelBridge.Opponent);

    internal static bool IsHeld(PowerModel power) =>
        power.IsMutable && _opp != null && Synced(power) != null && (power.Owner == DuelBridge.Local || power.Owner == DuelBridge.Opponent);

    private static readonly System.Reflection.MethodInfo RefreshAmount = AccessTools.Method(typeof(NPower), "RefreshAmount");

    private static readonly System.Reflection.MethodInfo UpdateTopBar = AccessTools.Method(typeof(NTopBarHp), "UpdateHealth");

    /// <summary>Draws both sides' health bars and power icons again; nothing else would, as their creatures didn't change.</summary>
    public static void Redraw()
    {
        try
        {
            if (NCombatRoom.Instance is not { } room) return;
            foreach (var creature in new[] { DuelBridge.Local, DuelBridge.Opponent, DuelBridge.Local?.Player?.Osty, OpponentLook.Osty })
                if (creature != null && room.GetCreatureNode(creature) is { } node)
                    Redraw(node);
            // Your HP is in the top bar too, which only draws when the creature's changes.
            if (NRun.Instance?.GlobalUi?.TopBar?.Hp is { } top && top.IsNodeReady()) UpdateTopBar.Invoke(top, new object[] { 0, 0 });
        }
        catch (Exception e) { ModEntry.Log.Error("[duel] held display: " + e.Message); }
    }

    private static void Redraw(Node node)
    {
        if (node is NHealthBar bar && bar.IsNodeReady()) bar.RefreshValues();
        else if (node is NPower icon && icon.IsNodeReady() && !icon.IsQueuedForDeletion()) RefreshAmount.Invoke(icon, null);
        foreach (var child in node.GetChildren()) Redraw(child);
    }
}

/// <summary>Everything that draws a health bar's numbers (the top bar's too), and the power hover texts, reads the held numbers.</summary>
[HarmonyPatch]
internal static class HeldDrawPatch
{
    internal static IEnumerable<System.Reflection.MethodBase> TargetMethods() => new[]
    {
        AccessTools.Method(typeof(NHealthBar), nameof(NHealthBar.RefreshValues)),
        AccessTools.Method(typeof(NTopBarHp), "UpdateHealth"),
        AccessTools.Method(typeof(NHealthBar), nameof(NHealthBar.SetCreature)),
        AccessTools.Method(typeof(NHealthBar), "SetHpBarContainerSizeWithOffsetsImmediately"),
        AccessTools.Method(typeof(NHealthBar), nameof(NHealthBar.UpdateWidthRelativeToReferenceValue)),
        AccessTools.Method(typeof(NPower), "OnHovered"),
        AccessTools.Method(typeof(NPower), "ShowPowerHoverTips"),
        // Hovering the creature lists its powers' texts. Patch only the list: the hover itself also gives the targeted card its
        // preview, which has to read the real numbers.
        AccessTools.PropertyGetter(typeof(Creature), nameof(Creature.HoverTips)),
    };

    static void Prefix() => HeldDisplay.Begin();
    static void Finalizer() => HeldDisplay.End();
}

[HarmonyPatch(typeof(NPower), "RefreshAmount")]
internal static class HeldPowerIconPatch
{
    static void Prefix() => HeldDisplay.Begin();

    static void Postfix(NPower __instance) =>
        __instance.Visible = !HeldDisplay.NotYetThere(__instance.Model) && !ReadoutDisplay.Replaced(__instance.Model);

    static void Finalizer() => HeldDisplay.End();
}

/// <summary>A held icon's number doesn't move, so it doesn't flash either.</summary>
[HarmonyPatch(typeof(PowerModel), nameof(PowerModel.HoverTips), MethodType.Getter)]
internal static class HeldPowerTipsPatch
{
    // A power the turn did not start with reads 0 while held: it has no tip yet, as it has no icon yet.
    static void Postfix(PowerModel __instance, ref IEnumerable<IHoverTip> __result)
    {
        if (HeldDisplay.NotYetThere(__instance)) __result = Array.Empty<IHoverTip>();
    }
}

[HarmonyPatch(typeof(NPower), "FlashPower")]
internal static class HeldPowerFlashPatch
{
    static bool Prefix(NPower __instance) => !HeldDisplay.IsHeld(__instance.Model);
}
