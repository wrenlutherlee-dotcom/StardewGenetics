using HarmonyLib;
using StardewValley;

namespace StardewGenetics.Host;

/// <summary>遗传物品的原版拾取入口；普通物品完全沿用原版行为。</summary>
internal static class SmapiGroundPickupHook
{
    private static Func<Debris,Farmer,bool>? callback;
    private static Func<Debris,GameLocation,bool>? retire;
    private static Func<Farmer,Item,bool>? canAccept;
    internal static void Install(Harmony harmony,Func<Debris,Farmer,bool> handle,
        Func<Debris,GameLocation,bool> handleRetirement,
        Func<Farmer,Item,bool>? canAcceptManagedItem=null)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        ArgumentNullException.ThrowIfNull(handle);
        var target=SmapiHarmonyTargets.Declared(typeof(Debris),nameof(Debris.collect));
        var update=SmapiHarmonyTargets.Declared(typeof(Debris),nameof(Debris.updateChunks));
        var accept=SmapiHarmonyTargets.Declared(typeof(Farmer),nameof(Farmer.couldInventoryAcceptThisItem),
            new[]{typeof(Item)});
        callback=handle;
        retire=handleRetirement??throw new ArgumentNullException(nameof(handleRetirement));
        canAccept=canAcceptManagedItem;
        harmony.Patch(target,prefix:new HarmonyMethod(typeof(SmapiGroundPickupHook),nameof(Prefix)),
            finalizer:new HarmonyMethod(typeof(SmapiGroundPickupHook),nameof(CollectFinalizer)));
        harmony.Patch(update,postfix:new HarmonyMethod(typeof(SmapiGroundPickupHook),nameof(UpdatePostfix)));
        if(canAccept!=null)
            harmony.Patch(accept,prefix:new HarmonyMethod(typeof(SmapiGroundPickupHook),nameof(AcceptPrefix)));
    }

    /// <summary>背包已满但存在兼容遗传堆叠时，让原版地面吸附预检按真实合并能力放行。</summary>
    private static bool AcceptPrefix(Farmer __instance,Item item,ref bool __result)
    {
        if(item==null||!item.modData.ContainsKey(SmapiMaterialBinding.Key))return true;
        if(canAccept?.Invoke(__instance,item)!=true)return true;
        __result=true;
        return false;
    }

    /// <summary>成功拾取已清空 Item；仅仍有遗传 Item 的原版自然清理请求需要生命周期提交。</summary>
    private static void UpdatePostfix(Debris __instance,GameLocation location,ref bool __result)
    {
        if(!__result||__instance.item is not Item item||!item.modData.ContainsKey(SmapiMaterialBinding.Key))
            return;
        __result=retire?.Invoke(__instance,location)??false;
    }

    private static bool Prefix(Debris __instance,Farmer farmer,ref bool __result,
        out SmapiHarvestSupplementHook.PickupState? __state)
    {
        __state=SmapiHarvestSupplementHook.BeginPickup(__instance,farmer);
        if(__instance.item is not Item item||!item.modData.ContainsKey(SmapiMaterialBinding.Key))
            return true;
        __result=callback?.Invoke(__instance,farmer)??false;
        return false;
    }
    private static Exception? CollectFinalizer(Exception? __exception,SmapiHarvestSupplementHook.PickupState? __state)
    {
        SmapiHarvestSupplementHook.EndPickup(__state);
        return __exception;
    }
}
