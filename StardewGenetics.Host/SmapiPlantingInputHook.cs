using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.Diagnostics;
using SObject=StardewValley.Object;

namespace StardewGenetics.Host;

/// <summary>拦截原版 Object.placementAction / IndoorPot 投料，使受管理种子只经过遗传联合事务。</summary>
internal static class SmapiPlantingInputHook
{
    internal const string UnmanagedSeedOriginKey="StardewGenetics.Host/unmanaged-seed-origin";
    private const int VanillaPlacementState=1;
    private const int MixedSeedPlacementState=2;
    private static Func<SObject,GameLocation,int,int,Farmer?,bool>? intercept;
    private static PotHandler? potIntercept;
    private static Func<string,bool>? mappedSeed;
    [ThreadStatic] private static (HoeDirt Dirt,string Seed,Farmer Player,bool AllowSeasonExtension)? authorizedPlanting;
    [ThreadStatic] private static int vanillaPlantingDepth;
    [ThreadStatic] private static int mixedSeedPlantingDepth;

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
        harmony.Patch(target,prefix:new HarmonyMethod(typeof(SmapiPlantingInputHook),nameof(Prefix)),
            finalizer:new HarmonyMethod(typeof(SmapiPlantingInputHook),nameof(Finalizer)));
        var pot=SmapiHarmonyTargets.Declared(typeof(IndoorPot),nameof(IndoorPot.performObjectDropInAction),
            new[]{typeof(Item),typeof(bool),typeof(Farmer),typeof(bool)});
        harmony.Patch(pot,prefix:new HarmonyMethod(typeof(SmapiPlantingInputHook),nameof(PotPrefix)),
            finalizer:new HarmonyMethod(typeof(SmapiPlantingInputHook),nameof(Finalizer)));
        if(mappedSeed!=null)
        {
            var plant=SmapiHarmonyTargets.Declared(typeof(HoeDirt),nameof(HoeDirt.plant),
                new[]{typeof(string),typeof(Farmer),typeof(bool)});
            harmony.Patch(plant,prefix:new HarmonyMethod(typeof(SmapiPlantingInputHook),nameof(PlantPrefix)),
                postfix:new HarmonyMethod(typeof(SmapiPlantingInputHook),nameof(PlantPostfix)));
        }
    }

    /// <summary>仅 Host 原版种植适配器可授权精确耕地、种子及玩家进行受管种植。</summary>
    internal static IDisposable AuthorizePlanting(HoeDirt dirt,string seed,Farmer player,
        bool allowSeasonExtension=false)
        =>new PlantingAuthorization(dirt,seed,player,allowSeasonExtension);

    /// <summary>仅由 Host 已校验表型的精确种植调用临时允许跨季播种；其他原版调用保持原约束。</summary>
    internal static bool IsSeasonExtensionAuthorized()=>
        Context.IsMainPlayer&&authorizedPlanting is {AllowSeasonExtension:true};

    private sealed class PlantingAuthorization:IDisposable
    {
        private readonly (HoeDirt Dirt,string Seed,Farmer Player,bool AllowSeasonExtension)? previous=authorizedPlanting;
        private bool disposed;
        internal PlantingAuthorization(HoeDirt dirt,string seed,Farmer player,bool allowSeasonExtension)
            =>authorizedPlanting=(dirt,seed,player,allowSeasonExtension);
        public void Dispose()
        {
            if(disposed)return;
            authorizedPlanting=previous;
            disposed=true;
        }
    }

    private static bool PlantPrefix(HoeDirt __instance,string __0,Farmer __1,bool __2,ref bool __result)
    {
        // 肥料、混合/野种等未显式登记的输入仍完整走原版。混合种子在 placementAction 内会先
        // 由 Crop.ResolveSeedId 选出实际种子再直接调用 HoeDirt.plant；该调用处于已放行的原版
        // 放置/花盆流程中时也属于原版路径，不能误判为绕过。
        if(__2||string.IsNullOrWhiteSpace(__0)||mappedSeed?.Invoke(__0)!=true)return true;
        if(vanillaPlantingDepth>0)return true;
        if(authorizedPlanting is { } authorization&&ReferenceEquals(__instance,authorization.Dirt)&&
            __0==authorization.Seed&&ReferenceEquals(__1,authorization.Player))return true;
        PerformanceDiagnostics.Increment("host.planting.direct_bypass_blocked");
        __result=false;
        return false;
    }

    /// <summary>混合种子/混合花种经原版成功种下后，给作物标记永久非遗传来源，避免后续自动补登记。</summary>
    private static void PlantPostfix(HoeDirt __instance,bool __result)
    {
        if(!__result||mixedSeedPlantingDepth<=0||__instance.crop is not Crop crop)return;
        try{crop.modData[UnmanagedSeedOriginKey]="mixed";}
        catch(Exception){}
    }

    /// <summary>
    /// 遗传事务自行调用 HoeDirt.plant 并扣减精确背包槽。
    /// 向原版 placementAction 返回 false，令 Utility.tryToPlaceItem 跳过自己的扣种子分支。
    /// </summary>
    private static bool Prefix(SObject __instance,GameLocation location,int x,int y,
        Farmer? who,ref bool __result,out int __state)
    {
        __state=0;
        if(intercept==null||!intercept(__instance,location,x,y,who))
        {
            // 保持原有的混合/野种/肥料等未接管放置流程，允许原版随后内部调用 HoeDirt.plant。
            __state=BeginVanillaPlacement(__instance.QualifiedItemId);
            vanillaPlantingDepth++;
            return true;
        }

        __result=HostPlantingInputPolicy.VanillaPlacementResultForInterceptedAttempt;
        return false;
    }

    private static bool PotPrefix(IndoorPot __instance,Item dropInItem,bool probe,Farmer? who,
        bool returnFalseIfItemConsumed,ref bool __result,out int __state)
    {
        __state=0;
        if(potIntercept==null||dropInItem==null||
            !potIntercept(__instance,dropInItem,probe,who,returnFalseIfItemConsumed,out var result))
        {
            // 花盆原版投料同样可能把混合种子解析为具体种子后再调用 HoeDirt.plant。
            __state=BeginVanillaPlacement(dropInItem?.QualifiedItemId);
            vanillaPlantingDepth++;
            return true;
        }
        __result=result;
        return false;
    }

    private static int BeginVanillaPlacement(string? qualifiedItemId)
    {
        if(qualifiedItemId is "(O)770" or "(O)MixedFlowerSeeds")mixedSeedPlantingDepth++;
        return VanillaPlacementState|
            (qualifiedItemId is "(O)770" or "(O)MixedFlowerSeeds"?MixedSeedPlacementState:0);
    }

    /// <summary>与 Prefix/PotPrefix 的放行 increment 成对复位原版放置上下文，即使原方法抛出异常。</summary>
    private static Exception? Finalizer(Exception? __exception,int __state)
    {
        if((__state&VanillaPlacementState)!=0&&vanillaPlantingDepth>0)vanillaPlantingDepth--;
        if((__state&MixedSeedPlacementState)!=0&&mixedSeedPlantingDepth>0)mixedSeedPlantingDepth--;
        return __exception;
    }
}
