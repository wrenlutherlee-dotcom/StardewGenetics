using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.TerrainFeatures;

namespace StardewGenetics.Host;

/// <summary>
/// B1-R2 初版临时兼容策略：候选巨型作物范围内存在受遗传管理的 Crop 时阻止原版巨型化，
/// 不修改任何遗传材料或 Core 状态；完整巨型作物遗传支持留待未来独立拓展。
/// </summary>
internal static class SmapiGiantCropHook
{
    private static Action<Crop>? blocked;

    internal static void Install(Harmony harmony,Action<Crop>? onBlocked=null)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        var method=AccessTools.Method(typeof(Crop),nameof(Crop.TryGrowGiantCrop),
            new[]{typeof(bool),typeof(Random)});
        if(method==null)
            throw new InvalidOperationException("Vanilla Crop.TryGrowGiantCrop(bool, Random) is unavailable.");
        blocked=onBlocked;
        harmony.Patch(method,prefix:new HarmonyMethod(typeof(SmapiGiantCropHook),nameof(Prefix)));
    }

    private static bool Prefix(Crop __instance,ref bool __result)
    {
        if(__instance==null||!__instance.TryGetGiantCrops(out var giantCrops)||
            giantCrops==null||giantCrops.Count==0)
            return true;
        var location=__instance.Dirt?.Location??__instance.currentLocation;
        if(location==null)return true;
        foreach(var entry in giantCrops)
        {
            var tileSize=entry.Value?.TileSize??Point.Zero;
            var range=__instance.tilePosition;
            if(!HostGiantCropGate.ShouldBlock(tileSize.X,tileSize.Y,(dx,dy)=>
                HasManagedCrop(location,range+new Vector2(dx,dy))))
                continue;
            __result=false;
            try{blocked?.Invoke(__instance);}catch{/* 日志回调失败不得改变原版返回结果。 */}
            return false;
        }
        return true;
    }

    private static bool HasManagedCrop(GameLocation location,Vector2 tile)
    {
        if(!location.terrainFeatures.TryGetValue(tile,out var feature)||feature is not HoeDirt dirt||
            dirt.crop is not Crop crop)return false;
        return crop.modData.ContainsKey(SmapiMaterialBinding.Key);
    }
}
