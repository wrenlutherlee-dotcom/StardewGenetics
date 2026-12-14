using HarmonyLib;
using StardewModdingAPI;
using StardewValley;

namespace StardewGenetics.Host;

/// <summary>在原版 Crop.newDay 完成后识别成熟转换。</summary>
internal static class SmapiMaturityHook
{
    private static Action<Crop,GameLocation,int,int>? callback;

    internal static void Install(Harmony harmony,Action<Crop,GameLocation,int,int> apply)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        ArgumentNullException.ThrowIfNull(apply);
        var target=AccessTools.Method(typeof(Crop),nameof(Crop.newDay),
            new[]{typeof(int),typeof(int),typeof(int),typeof(int),typeof(GameLocation)});
        if(target==null)
            throw new InvalidOperationException("Vanilla Crop.newDay(int,int,int,int,GameLocation) is unavailable.");
        callback=apply;
        harmony.Patch(target,postfix:new HarmonyMethod(
            typeof(SmapiMaturityHook),nameof(Postfix)){priority=Priority.Last});
    }

    private static void Postfix(Crop __instance,int __2,int __3,GameLocation __4)
    {
        if(Context.IsMainPlayer)callback?.Invoke(__instance,__4,__2,__3);
    }
}
