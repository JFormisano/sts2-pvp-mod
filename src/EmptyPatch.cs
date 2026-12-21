using HarmonyLib;

namespace Sts2Pvp;

// Placeholder: proves PatchAll runs. Targets nothing yet (a class with no
// HarmonyPatch target attribute is a no-op); real patches come in later milestones.
[HarmonyPatch]
internal static class EmptyPatch
{
    [HarmonyTargetMethods]
    static IEnumerable<System.Reflection.MethodBase> TargetMethods() => Array.Empty<System.Reflection.MethodBase>();
}
