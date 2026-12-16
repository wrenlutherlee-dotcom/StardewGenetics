using HarmonyLib;
using StardewValley;

namespace StardewGenetics.Host;

/// <summary>遗传物品的原版拾取入口；普通物品完全沿用原版行为。</summary>
internal static class SmapiGroundPickupHook
{
    private static Func<Debris,Farmer,bool>? callback;
    private static Func<Debris,GameLocation,bool>? retire;
    internal static void Install(Harmony harmony,Func<Debris,Farmer,bool> handle,
        Func<Debris,GameLocation,bool> handleRetirement)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        ArgumentNullException.ThrowIfNull(handle);
        var target=AccessTools.Method(typeof(Debris),nameof(Debris.collect));
        var update=AccessTools.Method(typeof(Debris),nameof(Debris.updateChunks));
        if(target==null||update==null)throw new InvalidOperationException("Vanilla Debris methods unavailable.");
        callback=handle;
        retire=handleRetirement??throw new ArgumentNullException(nameof(handleRetirement));
        harmony.Patch(target,prefix:new HarmonyMethod(typeof(SmapiGroundPickupHook),nameof(Prefix)));
        harmony.Patch(update,postfix:new HarmonyMethod(typeof(SmapiGroundPickupHook),nameof(UpdatePostfix)));
    }

    /// <summary>成功拾取已清空 Item；仅仍有遗传 Item 的原版自然清理请求需要生命周期提交。</summary>
    private static void UpdatePostfix(Debris __instance,GameLocation location,ref bool __result)
    {
        if(!__result||__instance.item is not Item item||!item.modData.ContainsKey(SmapiMaterialBinding.Key))
            return;
        __result=retire?.Invoke(__instance,location)??false;
    }

    private static bool Prefix(Debris __instance,Farmer farmer,ref bool __result)
    {
        if(__instance.item is not Item item||!item.modData.ContainsKey(SmapiMaterialBinding.Key))
            return true;
        __result=callback?.Invoke(__instance,farmer)??false;
        return false;
    }
}
