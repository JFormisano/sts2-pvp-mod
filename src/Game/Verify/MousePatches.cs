using System.Reflection;
using Godot;
using HarmonyLib;

namespace Sts2Pvp.Game.Verify;

/// <summary>
/// Godot answers "where is the mouse" with the PC's own mouse, which <see cref="Hands"/> does not move. A dragged card asks that, so
/// while Hands is at work the game is told where its mouse is instead. Not patched at all unless the test connection is on.
/// </summary>
[HarmonyPatch]
internal static class MousePatches
{
    static bool Prepare() => GameAdapter.Verify.DoorSetting.Parse(System.Environment.GetEnvironmentVariable(GameAdapter.Verify.DoorSetting.Variable)) != null;

    static IEnumerable<MethodBase> TargetMethods() => new MethodBase[]
    {
        AccessTools.Method(typeof(Viewport), nameof(Viewport.GetMousePosition)),
        AccessTools.Method(typeof(CanvasItem), nameof(CanvasItem.GetGlobalMousePosition)),
        AccessTools.Method(typeof(CanvasItem), nameof(CanvasItem.GetLocalMousePosition)),
    };

    static bool Prefix(GodotObject __instance, MethodBase __originalMethod, ref Vector2 __result)
    {
        if (Hands.Mouse is not { } mouse) return true;
        if (__instance is Viewport viewport)
        {
            if (viewport is not Window) return true;
            __result = mouse;
            return false;
        }
        var item = (CanvasItem)__instance;
        if (item.GetViewport() is not Window) return true;
        __result = (__originalMethod.Name == nameof(CanvasItem.GetLocalMousePosition) ? item.GetGlobalTransformWithCanvas() : item.GetCanvasTransform()).AffineInverse() * mouse;
        return false;
    }
}
