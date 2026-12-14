using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Host;

/// <summary>原版速度计算后处理已绑定植株；仅主机执行。</summary>
internal static class SmapiGrowthHook
{
    private static Action<HoeDirt>? callback;
    internal static void Install(Harmony harmony,Action<HoeDirt> apply)
    {
        var method=AccessTools.Method(typeof(HoeDirt),nameof(HoeDirt.applySpeedIncreases),new[]{typeof(Farmer)});
        if(method==null)throw new InvalidOperationException("Vanilla growth method unavailable.");
        harmony.Patch(method,postfix:new HarmonyMethod(typeof(SmapiGrowthHook),nameof(Postfix)){priority=Priority.Last});
        callback=apply;
    }
    private static void Postfix(HoeDirt __instance)
    {
        if(Context.IsMainPlayer)callback?.Invoke(__instance);
    }
    internal static void Apply(HoeDirt dirt,GeneticsCore core,HostSaveSession save)
    {
        if(dirt.crop is not Crop crop||SmapiGrowthBaseline.Capture(crop)==null||
            !crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw))return;
        var snapshot=save.Store.Read();
        if(!core.TryRestoreSave(snapshot.SaveId,snapshot,out var state))return;
        var resolved=PlantBinding.Resolve(raw,snapshot.SaveId,"stardew",crop.netSeedIndex.Value,
            core.Bindings,state.Lifecycle.Find);
        if(resolved.Status!=PlantBindingStatus.Resolved)return;
        var id=resolved.Binding!.Material!.Record.MaterialId!;
        var plan=new PhenotypeEffectPlanning(core.Phenotypes,core.Effects)
            .Plan(id,GrowthActionSelection.Trigger,state.Lifecycle.Find);
        if(plan==null)return;
        var multiplier=GrowthActionSelection.Select(plan);
        if(multiplier==null||save.Store.Read().Revision!=snapshot.Revision)return;
        if(multiplier==1&&!crop.modData.ContainsKey(SmapiGrowthState.Key))return;
        SmapiGrowthState.TryApply(crop,snapshot.SaveId,id,multiplier.Value);
    }
}
