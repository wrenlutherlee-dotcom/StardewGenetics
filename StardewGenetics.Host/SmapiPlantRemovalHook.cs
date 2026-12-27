using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewValley.Characters;
using StardewValley.Tools;

namespace StardewGenetics.Host;

/// <summary>在原版工具破坏植株前执行联合移除；不确定时阻止原版清除受管理 Crop。</summary>
internal static class SmapiPlantRemovalHook
{
    private static Func<HoeDirt,Tool?,int,Vector2,SmapiPlantRemovalDecision>? callback;
    private static Func<Crop,int,int,HoeDirt,JunimoHarvester?,bool,bool>? harvestCallback;
    private static Func<Crop,HoeDirt,bool?>? ensureMappedCrop;
    [ThreadStatic] private static HoeDirt? authorizedDirt;
    [ThreadStatic] private static Crop? authorizedCrop;

    private sealed class RemovalAuthorization : IDisposable
    {
        private readonly HoeDirt? previousDirt;
        private readonly Crop? previousCrop;
        private bool disposed;
        internal RemovalAuthorization(HoeDirt dirt,Crop crop)
        {
            previousDirt=authorizedDirt;
            previousCrop=authorizedCrop;
            authorizedDirt=dirt;
            authorizedCrop=crop;
        }
        public void Dispose()
        {
            if(disposed)return;
            authorizedDirt=previousDirt;
            authorizedCrop=previousCrop;
            disposed=true;
        }
    }

    internal static IDisposable Authorize(HoeDirt dirt,Crop crop)
    {
        ArgumentNullException.ThrowIfNull(dirt);
        ArgumentNullException.ThrowIfNull(crop);
        return new RemovalAuthorization(dirt,crop);
    }

    internal static void Install(Harmony harmony,
        Func<HoeDirt,Tool?,int,Vector2,SmapiPlantRemovalDecision> handle,
        Func<Crop,int,int,HoeDirt,JunimoHarvester?,bool,bool> handleHarvest,IMonitor? monitor=null,Func<Crop,HoeDirt,bool?>? ensureMapped=null)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        ArgumentNullException.ThrowIfNull(handle);
        ArgumentNullException.ThrowIfNull(handleHarvest);
        var target=SmapiHarmonyTargets.Declared(typeof(HoeDirt),nameof(HoeDirt.performToolAction),
            new[]{typeof(Tool),typeof(int),typeof(Vector2)});
        var destroy=SmapiHarmonyTargets.Declared(typeof(HoeDirt),"destroyCrop",new[]{typeof(bool)});
        var harvest=SmapiHarmonyTargets.Declared(typeof(Crop),nameof(Crop.harvest),
            new[]{typeof(int),typeof(int),typeof(HoeDirt),typeof(JunimoHarvester),typeof(bool)});
        callback=handle;
        harvestCallback=handleHarvest;
        ensureMappedCrop=ensureMapped;
        SmapiHarvestSupplementHook.Install(harmony,monitor);
        harmony.Patch(target,prefix:new HarmonyMethod(
            typeof(SmapiPlantRemovalHook),nameof(Prefix)));
        harmony.Patch(destroy,prefix:new HarmonyMethod(
            typeof(SmapiPlantRemovalHook),nameof(DestroyCropPrefix)));
        harmony.Patch(harvest,prefix:new HarmonyMethod(
            typeof(SmapiPlantRemovalHook),nameof(HarvestPrefix)),finalizer:new HarmonyMethod(
            typeof(SmapiPlantRemovalHook),nameof(HarvestFinalizer)));
    }

    private static Exception? HarvestFinalizer(Exception? __exception,SmapiHarvestSupplementHook.ScopeState? __state)
    {
        SmapiHarvestSupplementHook.End(__state);
        return __exception;
    }

    /// <summary>禁止未经过联合事务授权的原版流程直接清除已绑定 Crop。</summary>
    private static bool DestroyCropPrefix(HoeDirt __instance)
    {
        if(__instance.crop is not Crop crop||
            !crop.modData.ContainsKey(SmapiMaterialBinding.Key))
            return true;
        if(ReferenceEquals(authorizedDirt,__instance)&&
            ReferenceEquals(authorizedCrop,crop))
            return true;
        if(SmapiCrowHook.TryHandleBoundCrop(__instance))
            return false;
        return false;
    }

    /// <summary>所有已绑定 Crop.harvest 调用均由 Host 事务接管；失败时阻止原版先产出再移除。</summary>
    private static bool HarvestPrefix(Crop __instance,int xTile,int yTile,HoeDirt soil,
        JunimoHarvester? junimoHarvester,bool isForcedScytheHarvest,ref bool __result,out SmapiHarvestSupplementHook.ScopeState? __state)
    {
        if(!__instance.modData.ContainsKey(SmapiMaterialBinding.Key))
        {
            bool? ready;
            try{ready=ensureMappedCrop?.Invoke(__instance,soil);}
            catch{ready=false;}
            if(ready==false)
            {
                __state=SmapiHarvestSupplementHook.Begin(__instance,false);
                __result=false;
                return false;
            }
        }
        __state=SmapiHarvestSupplementHook.Begin(__instance,junimoHarvester==null);
        if(!__instance.modData.ContainsKey(SmapiMaterialBinding.Key))
            return true;
        try
        {
            // 所有已绑定植株始终由 Host 接管；不支持或事务失败时返回 false，绝不回退原版产物路径。
            __result=harvestCallback?.Invoke(__instance,xTile,yTile,soil,
                junimoHarvester,isForcedScytheHarvest)??false;
        }
        catch
        {
            __result=false;
        }
        return false;
    }

    private static bool Prefix(HoeDirt __instance,Tool? t,int damage,
        Vector2 tileLocation,ref bool __result)
    {
        if(__instance.crop==null)
            return true;

        bool dead=__instance.crop.dead.Value;
        bool destructiveTool=t!=null&&t.isHeavyHitter()&&
            t is not Hoe&&t is not MeleeWeapon;
        bool destructiveDamage=t==null&&damage>0&&damage!=50;
        bool deadCropScythe=t!=null&&t.isScythe()&&dead;
        if(!destructiveTool&&!destructiveDamage&&!deadCropScythe)
            return true;

        // 已绑定植株始终经过权威回调；客机回调只提交意图并阻止原版清除。
        if(!__instance.crop.modData.ContainsKey(SmapiMaterialBinding.Key))
            return true;
        if(callback==null)
        {
            __result=false;
            return false;
        }
        var decision=callback(__instance,t,damage,tileLocation);
        if(decision==SmapiPlantRemovalDecision.NotManaged)
            return true;

        // 联合事务已经移除 Crop；不再执行原版分支，避免 Pickaxe 将 HoeDirt 本身一并移除。
        __result=false;
        return false;
    }
}
