using HarmonyLib;
using StardewValley;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.Diagnostics;
using SObject=StardewValley.Object;

namespace StardewGenetics.Host;

/// <summary>拦截原版 Object.placementAction / IndoorPot 投料，使受管理种子只经过遗传联合事务。</summary>
internal static class SmapiPlantingInputHook
{
    private static Func<SObject,GameLocation,int,int,Farmer?,bool>? intercept;
    private static PotHandler? potIntercept;
    private static Func<string,bool>? mappedSeed;
    [ThreadStatic] private static (HoeDirt Dirt,string Seed,Farmer Player)? authorizedPlanting;

    internal delegate bool PotHandler(IndoorPot pot,Item dropInItem,bool probe,Farmer? who,
        bool returnFalseIfItemConsumed,out bool result);

    /// <summary>安装普通种子放置前缀；返回 true 表示该次放置由遗传事务接管。</summary>
    internal static void Install(Harmony harmony,
        Func<SObject,GameLocation,int,int,Farmer?,bool> shouldIntercept,
        PotHandler? shouldInterceptPot=null,Func<string,bool>? isMappedSeed=null)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        ArgumentNullException.ThrowIfNull(shouldIntercept);

        var target=SmapiHarmonyTargets.Declared(typeof(SObject),nameof(SObject.placementAction),
            new[]{typeof(GameLocation),typeof(int),typeof(int),typeof(Farmer)});

        intercept=shouldIntercept;
        potIntercept=shouldInterceptPot;
        mappedSeed=isMappedSeed;
        harmony.Patch(target,prefix:new HarmonyMethod(typeof(SmapiPlantingInputHook),nameof(Prefix)));
        var pot=SmapiHarmonyTargets.Declared(typeof(IndoorPot),nameof(IndoorPot.performObjectDropInAction),
            new[]{typeof(Item),typeof(bool),typeof(Farmer),typeof(bool)});
        harmony.Patch(pot,prefix:new HarmonyMethod(typeof(SmapiPlantingInputHook),nameof(PotPrefix)));
        if(mappedSeed!=null)
        {
            var plant=SmapiHarmonyTargets.Declared(typeof(HoeDirt),nameof(HoeDirt.plant),
                new[]{typeof(string),typeof(Farmer),typeof(bool)});
            harmony.Patch(plant,prefix:new HarmonyMethod(typeof(SmapiPlantingInputHook),nameof(PlantPrefix)));
        }
    }

    /// <summary>仅 Host 原版种植适配器可授权精确耕地、种子及玩家进行受管种植。</summary>
    internal static IDisposable AuthorizePlanting(HoeDirt dirt,string seed,Farmer player)
        =>new PlantingAuthorization(dirt,seed,player);

    private sealed class PlantingAuthorization:IDisposable
    {
        private readonly (HoeDirt Dirt,string Seed,Farmer Player)? previous=authorizedPlanting;
        private bool disposed;
        internal PlantingAuthorization(HoeDirt dirt,string seed,Farmer player)
            =>authorizedPlanting=(dirt,seed,player);
        public void Dispose()
        {
            if(disposed)return;
            authorizedPlanting=previous;
            disposed=true;
        }
    }

    private static bool PlantPrefix(HoeDirt __instance,string __0,Farmer __1,bool __2,ref bool __result)
    {
        // 肥料、混合/野种等未显式登记的输入仍完整走原版。
        if(__2||string.IsNullOrWhiteSpace(__0)||mappedSeed?.Invoke(__0)!=true)return true;
        if(authorizedPlanting is { } authorization&&ReferenceEquals(__instance,authorization.Dirt)&&
            __0==authorization.Seed&&ReferenceEquals(__1,authorization.Player))return true;
        PerformanceDiagnostics.Increment("host.planting.direct_bypass_blocked");
        __result=false;
        return false;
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
