using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;

namespace StardewGenetics.Host;

/// <summary>阻止原版容器销毁/倾倒路径丢弃受管理遗传材料；空容器原版行为不变。</summary>
internal static class SmapiContainerHook
{
    private static Action<string>? log;
    internal static void Install(Harmony harmony,Action<string>? report=null)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        log=report;
        var destroy=AccessTools.Method(typeof(GameLocation),"checkDestroyItem",
            new[]{typeof(StardewValley.Object),typeof(Microsoft.Xna.Framework.Vector2),typeof(bool)});
        var dump=AccessTools.Method(typeof(Chest),nameof(Chest.destroyAndDropContents),
            new[]{typeof(Microsoft.Xna.Framework.Vector2)});
        if(destroy==null||dump==null)
            throw new InvalidOperationException("Vanilla chest destruction methods unavailable.");
        harmony.Patch(destroy,prefix:new HarmonyMethod(typeof(SmapiContainerHook),nameof(CheckDestroyPrefix)));
        harmony.Patch(dump,prefix:new HarmonyMethod(typeof(SmapiContainerHook),nameof(DestroyContentsPrefix)));
    }

    private static bool HasManaged(Chest chest)
    {
        if(chest==null)return false;
        foreach(var item in chest.Items)
            if(SmapiBatchHook.IsManaged(item))return true;
        if(chest.SpecialChestType==Chest.SpecialChestTypes.MiniShippingBin)
            foreach(var wallet in chest.separateWalletItems.Values)
                foreach(var item in wallet)
                    if(SmapiBatchHook.IsManaged(item))return true;
        return false;
    }

    private static bool CheckDestroyPrefix(StardewValley.Object o,ref bool __result)
    {
        if(o is IndoorPot pot&&pot.hoeDirt?.Value?.crop is Crop crop&&
            crop.modData.ContainsKey(SmapiMaterialBinding.Key))
        {
            __result=false;
            log?.Invoke("Blocked destruction of a flower pot holding a managed genetic crop.");
            return false;
        }
        if(o is StardewValley.Object machine&&machine is not Chest&&
            machine.heldObject?.Value is Item held&&SmapiBatchHook.IsManaged(held))
        {
            __result=false;
            log?.Invoke("Blocked destruction of a machine holding managed genetic output.");
            return false;
        }
        if(o is not Chest chest||!HasManaged(chest))return true;
        __result=false;
        log?.Invoke("Blocked destruction of a container holding managed genetic material; transfer or explicitly destroy the contents first.");
        return false;
    }

    private static bool DestroyContentsPrefix(Chest __instance)
    {
        if(!HasManaged(__instance))return true;
        log?.Invoke("Blocked chest content dump containing managed genetic material.");
        return false;
    }
}
