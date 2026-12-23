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
    [ThreadStatic] private static HoeDirt? authorizedDirt;
    [ThreadStatic] private static Crop? authorizedCrop;
    [ThreadStatic] private static Crop? managedHarvestCrop;
    private static Func<double>? levelUpExtraCropChance;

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
        Func<Crop,int,int,HoeDirt,JunimoHarvester?,bool,bool> handleHarvest,IMonitor? monitor=null)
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
        InstallLevelUpCompatibility(harmony,harvest,monitor);
        harmony.Patch(target,prefix:new HarmonyMethod(
            typeof(SmapiPlantRemovalHook),nameof(Prefix)));
        harmony.Patch(destroy,prefix:new HarmonyMethod(
            typeof(SmapiPlantRemovalHook),nameof(DestroyCropPrefix)));
        harmony.Patch(harvest,prefix:new HarmonyMethod(
            typeof(SmapiPlantRemovalHook),nameof(HarvestPrefix)),finalizer:new HarmonyMethod(
            typeof(SmapiPlantRemovalHook),nameof(HarvestFinalizer)));
    }

    /// <summary>Level Up 的额外产物必须在 Host 收获计划中兑现，不能在 Crop.harvest 后置补丁中另造无绑定物品。</summary>
    private static void InstallLevelUpCompatibility(Harmony harmony,System.Reflection.MethodBase harvest,IMonitor? monitor)
    {
        levelUpExtraCropChance=null;
        var postfix=Harmony.GetPatchInfo(harvest)?.Postfixes.FirstOrDefault(patch=>
            patch.owner=="skint007.LevelUp"&&patch.PatchMethod.Name=="Harvest_Postfix"&&
            patch.PatchMethod.DeclaringType?.FullName=="LevelUp.Patches.CropPatches");
        if(postfix==null)return;
        try
        {
            var method=postfix.PatchMethod;
            var parameters=method.GetParameters();
            if(!method.IsStatic||method.ReturnType!=typeof(void)||parameters.Length!=6||
                parameters[0].ParameterType!=typeof(Crop))
                throw new InvalidOperationException("Unexpected Level Up harvest postfix signature.");
            var field=AccessTools.Field(method.DeclaringType,"_bonusApplier");
            var property=field==null?null:AccessTools.Property(field.FieldType,"CurrentExtraCropChance");
            if(field==null||!field.IsStatic||property==null||property.PropertyType!=typeof(float)||
                property.GetGetMethod()==null)
                throw new InvalidOperationException("Level Up harvest bonus accessor unavailable.");
            // 仅包裹明确识别的后置补丁方法；不卸载第三方 Harmony 补丁，不改变未绑定作物。
            // 先安装此门禁，再重建本模组的 Crop.harvest 补丁链。
            harmony.Patch(method,prefix:new HarmonyMethod(typeof(SmapiPlantRemovalHook),
                nameof(LevelUpHarvestPostfixPrefix)));
            levelUpExtraCropChance=()=>field.GetValue(null) is object applier&&
                property.GetValue(applier) is float chance&&float.IsFinite(chance)&&chance>0f?chance:0d;
            monitor?.Log("Level Up harvest compatibility enabled: managed bonus crops use Host harvest transactions.",LogLevel.Info);
        }
        catch(Exception ex)
        {
            monitor?.Log($"Level Up harvest compatibility unavailable; bonus crops may lack genetic binding: {ex.Message}",LogLevel.Warn);
        }
    }

    /// <summary>读取第三方当前奖励概率；未安装或不可读取时不增加产量。</summary>
    internal static double LevelUpExtraCropChance()
    {
        try{return levelUpExtraCropChance?.Invoke()??0d;}
        catch{return 0d;}
    }

    private static bool LevelUpHarvestPostfixPrefix(Crop __0)
        =>__0==null||(!ReferenceEquals(managedHarvestCrop,__0)&&
            !__0.modData.ContainsKey(SmapiMaterialBinding.Key));

    private static Exception? HarvestFinalizer(Exception? __exception,Crop? __state)
    {
        managedHarvestCrop=__state;
        return __exception;
    }

    /// <summary>禁止未经过联合事务授权的原版流程直接清除已绑定 Crop。</summary>
    private static bool DestroyCropPrefix(HoeDirt __instance)
    {
        if(__instance.crop is not Crop crop||
            !crop.modData.ContainsKey(SmapiMaterialBinding.Key))
            return true;
        return ReferenceEquals(authorizedDirt,__instance)&&
            ReferenceEquals(authorizedCrop,crop);
    }

    /// <summary>所有已绑定 Crop.harvest 调用均由 Host 事务接管；失败时阻止原版先产出再移除。</summary>
    private static bool HarvestPrefix(Crop __instance,int xTile,int yTile,HoeDirt soil,
        JunimoHarvester? junimoHarvester,bool isForcedScytheHarvest,ref bool __result,out Crop? __state)
    {
        __state=managedHarvestCrop;
        if(!__instance.modData.ContainsKey(SmapiMaterialBinding.Key))
            return true;
        managedHarvestCrop=__instance;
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
