using HarmonyLib;
using StardewValley;

namespace StardewGenetics.Host;

/// <summary>遗传物品的原版拾取入口；普通物品完全沿用原版行为。</summary>
internal static class SmapiGroundPickupHook
{
    private static Func<Debris,Farmer,bool>? callback;
    internal static void Install(Harmony harmony,Func<Debris,Farmer,bool> handle)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        ArgumentNullException.ThrowIfNull(handle);
        var target=AccessTools.Method(typeof(Debris),nameof(Debris.collect));
        if(target==null)throw new InvalidOperationException("Vanilla Debris.collect unavailable.");
        callback=handle;
        harmony.Patch(target,prefix:new HarmonyMethod(typeof(SmapiGroundPickupHook),nameof(Prefix)));
    }

    private static bool Prefix(Debris __instance,Farmer farmer,ref bool __result)
    {
        if(__instance.item is not Item item||!item.modData.ContainsKey(SmapiMaterialBinding.Key))
            return true;
        __result=callback?.Invoke(__instance,farmer)??false;
        return false;
    }
}
