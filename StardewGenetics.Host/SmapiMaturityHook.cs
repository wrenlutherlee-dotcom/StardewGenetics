using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;

namespace StardewGenetics.Host;

/// <summary>在原版田间日更新前后检测可收获状态首次出现的转换。</summary>
internal static class SmapiMaturityHook
{
    private sealed record DayState(Crop? Crop,bool WasMature);
    private static Action<HoeDirt,Crop>? callback;

    internal static void Install(Harmony harmony,Action<HoeDirt,Crop> onMatured)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        ArgumentNullException.ThrowIfNull(onMatured);
        var method=AccessTools.Method(typeof(HoeDirt),nameof(HoeDirt.dayUpdate),Type.EmptyTypes);
        if(method==null)throw new InvalidOperationException("Vanilla HoeDirt.dayUpdate() is unavailable.");
        callback=onMatured;
        harmony.Patch(method,
            prefix:new HarmonyMethod(typeof(SmapiMaturityHook),nameof(Prefix)),
            postfix:new HarmonyMethod(typeof(SmapiMaturityHook),nameof(Postfix)){priority=Priority.Last});
    }

    private static void Prefix(HoeDirt __instance,out DayState __state)
    {
        var crop=__instance.crop;
        __state=new DayState(crop,IsMature(crop));
    }

    private static void Postfix(HoeDirt __instance,DayState __state)
    {
        if(!Context.IsMainPlayer||__state.Crop==null||
            __state.WasMature||!ReferenceEquals(__instance.crop,__state.Crop)||
            !IsMature(__state.Crop))return;
        callback?.Invoke(__instance,__state.Crop);
    }

    internal static bool IsMature(Crop? crop)
        =>crop!=null&&!crop.dead.Value&&crop.phaseDays.Count>0&&
          crop.currentPhase.Value>=crop.phaseDays.Count-1&&
          (!crop.fullyGrown.Value||crop.dayOfCurrentPhase.Value<=0);
}
