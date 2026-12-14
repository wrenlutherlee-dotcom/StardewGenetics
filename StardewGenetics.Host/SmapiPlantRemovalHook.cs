using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewValley.Tools;

namespace StardewGenetics.Host;

/// <summary>在原版工具破坏植株前执行联合移除；不确定时阻止原版清除受管理 Crop。</summary>
internal static class SmapiPlantRemovalHook
{
    private static Func<HoeDirt,Tool?,int,Vector2,SmapiPlantRemovalDecision>? callback;

    internal static void Install(Harmony harmony,
        Func<HoeDirt,Tool?,int,Vector2,SmapiPlantRemovalDecision> handle)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        ArgumentNullException.ThrowIfNull(handle);
        var target=AccessTools.Method(typeof(HoeDirt),nameof(HoeDirt.performToolAction),
            new[]{typeof(Tool),typeof(int),typeof(Vector2)});
        if(target==null)
            throw new InvalidOperationException("Vanilla HoeDirt.performToolAction(Tool,int,Vector2) is unavailable.");
        callback=handle;
        harmony.Patch(target,prefix:new HarmonyMethod(
            typeof(SmapiPlantRemovalHook),nameof(Prefix)));
    }

    private static bool Prefix(HoeDirt __instance,Tool? t,int damage,
        Vector2 tileLocation,ref bool __result)
    {
        if(callback==null||!Context.IsMainPlayer||__instance.crop==null)
            return true;

        bool dead=__instance.crop.dead.Value;
        bool destructiveTool=t!=null&&t.isHeavyHitter()&&
            t is not Hoe&&t is not MeleeWeapon;
        bool destructiveDamage=t==null&&damage>0&&damage!=50;
        bool deadCropScythe=t!=null&&t.isScythe()&&dead;
        if(!destructiveTool&&!destructiveDamage&&!deadCropScythe)
            return true;

        var reason=dead?StardewGenetics.Core.Integration.PlantRemovalReason.Death:
            StardewGenetics.Core.Integration.PlantRemovalReason.Destruction;
        var decision=callback(__instance,t,damage,tileLocation);
        if(decision==SmapiPlantRemovalDecision.NotManaged)
            return true;

        // 联合事务已经移除 Crop；不再执行原版分支，避免 Pickaxe 将 HoeDirt 本身一并移除。
        __result=false;
        return false;
    }
}
