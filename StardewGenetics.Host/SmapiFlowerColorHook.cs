using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Host;

/// <summary>仅对已绑定且原版支持着色的活跃植株同步遗传花色。</summary>
internal static class SmapiFlowerColorHook
{
    private static Action<Crop>? callback;
    internal static void Install(Harmony harmony,Action<Crop> apply)
    {
        var methods=new[]{AccessTools.Method(typeof(Crop),nameof(Crop.newDay)),
            AccessTools.Method(typeof(Crop),nameof(Crop.growCompletely))};
        if(methods.Any(m=>m==null))throw new InvalidOperationException("Crop color lifecycle unavailable.");
        foreach(var method in methods)
            harmony.Patch(method,postfix:new HarmonyMethod(typeof(SmapiFlowerColorHook),nameof(Postfix)){priority=Priority.Last});
        callback=apply;
    }
    private static void Postfix(Crop __instance)
    {
        if(Context.IsMainPlayer)callback?.Invoke(__instance);
    }
    internal static void Apply(Crop crop,GeneticsCore core,HostSaveSession save)
    {
        if(crop.dead.Value||!crop.programColored.Value||
            !crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw))return;
        var snapshot=save.Store.Read();
        if(!core.TryRestoreSave(snapshot.SaveId,snapshot,out var state))return;
        var resolved=PlantBinding.Resolve(raw,snapshot.SaveId,"stardew",crop.netSeedIndex.Value,
            core.Bindings,state.Lifecycle.Find);
        if(resolved.Status!=PlantBindingStatus.Resolved)return;
        var id=resolved.Binding!.Material!.Record.MaterialId!;
        var plan=new PhenotypeEffectPlanning(core.Phenotypes,core.Effects)
            .Plan(id,FlowerColorSelection.Trigger,state.Lifecycle.Find);
        if(plan==null)return;
        var color=FlowerColorSelection.Select(plan);
        if(color==null||save.Store.Read().Revision!=snapshot.Revision)return;
        var target=new Color(color.Red,color.Green,color.Blue);
        if(crop.tintColor.Value==target)return;
        crop.tintColor.Value=target;
        if(crop.tintColor.Value!=target)throw new InvalidOperationException("Flower color verification failed.");
    }
}
