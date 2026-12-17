using HarmonyLib;
using StardewValley;
using StardewValley.Objects;
using SObject=StardewValley.Object;

namespace StardewGenetics.Host;

/// <summary>拦截原版 Object.placementAction / IndoorPot 投料，使受管理种子只经过遗传联合事务。</summary>
internal static class SmapiPlantingInputHook
{
    private static Func<SObject,GameLocation,int,int,Farmer?,bool>? intercept;
    private static PotHandler? potIntercept;

    internal delegate bool PotHandler(IndoorPot pot,Item dropInItem,bool probe,Farmer? who,
        bool returnFalseIfItemConsumed,out bool result);

    /// <summary>安装普通种子放置前缀；返回 true 表示该次放置由遗传事务接管。</summary>
    internal static void Install(Harmony harmony,
        Func<SObject,GameLocation,int,int,Farmer?,bool> shouldIntercept,
        PotHandler? shouldInterceptPot=null)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        ArgumentNullException.ThrowIfNull(shouldIntercept);

        var target=AccessTools.Method(typeof(SObject),nameof(SObject.placementAction),
            new[]{typeof(GameLocation),typeof(int),typeof(int),typeof(Farmer)});
        if(target==null)
            throw new InvalidOperationException("Vanilla Object.placementAction(GameLocation,int,int,Farmer) is unavailable.");

        intercept=shouldIntercept;
        potIntercept=shouldInterceptPot;
        harmony.Patch(target,prefix:new HarmonyMethod(typeof(SmapiPlantingInputHook),nameof(Prefix)));
        var pot=AccessTools.Method(typeof(IndoorPot),nameof(IndoorPot.performObjectDropInAction),
            new[]{typeof(Item),typeof(bool),typeof(Farmer),typeof(bool)});
        if(pot==null)
            throw new InvalidOperationException("Vanilla IndoorPot.performObjectDropInAction is unavailable.");
        harmony.Patch(pot,prefix:new HarmonyMethod(typeof(SmapiPlantingInputHook),nameof(PotPrefix)));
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

    private static bool PotPrefix(IndoorPot __instance,Item dropInItem,bool probe,Farmer? who,
        bool returnFalseIfItemConsumed,ref bool __result)
    {
        if(potIntercept==null||dropInItem==null||
            !potIntercept(__instance,dropInItem,probe,who,returnFalseIfItemConsumed,out var result))
            return true;
        __result=result;
        return false;
    }
}
