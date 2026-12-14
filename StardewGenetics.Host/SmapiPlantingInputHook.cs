using HarmonyLib;
using StardewValley;
using SObject=StardewValley.Object;

namespace StardewGenetics.Host;

/// <summary>拦截原版 Object.placementAction，使受管理种子只经过遗传联合事务。</summary>
internal static class SmapiPlantingInputHook
{
    private static Func<SObject,GameLocation,int,int,Farmer?,bool>? intercept;

    /// <summary>安装普通种子放置前缀；返回 true 表示该次放置由遗传事务接管。</summary>
    internal static void Install(Harmony harmony,
        Func<SObject,GameLocation,int,int,Farmer?,bool> shouldIntercept)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        ArgumentNullException.ThrowIfNull(shouldIntercept);

        var target=AccessTools.Method(typeof(SObject),nameof(SObject.placementAction),
            new[]{typeof(GameLocation),typeof(int),typeof(int),typeof(Farmer)});
        if(target==null)
            throw new InvalidOperationException("Vanilla Object.placementAction(GameLocation,int,int,Farmer) is unavailable.");

        intercept=shouldIntercept;
        harmony.Patch(target,prefix:new HarmonyMethod(
            typeof(SmapiPlantingInputHook),nameof(Prefix)));
    }

    /// <summary>
    /// 遗传事务自行调用 HoeDirt.plant 并扣减精确背包槽。
    /// 向原版 placementAction 返回 false，令 Utility.tryToPlaceItem 跳过自己的扣种子分支。
    /// </summary>
    private static bool Prefix(SObject __instance,GameLocation location,int x,int y,
        Farmer? who,ref bool __result)
    {
        if(intercept==null||!intercept(__instance,location,x,y,who))
            return true;

        __result=HostPlantingInputPolicy.VanillaPlacementResultForInterceptedAttempt;
        return false;
    }
}
