using HarmonyLib;
using StardewValley;

namespace StardewGenetics.Host;

/// <summary>
/// 原版公共入库入口（Farmer.addItemToInventory）的遗传材料自动堆叠适配；
/// 非遗传物品与普通入库流程保持原版行为。
/// </summary>
internal static class SmapiInventoryAddHook
{
    internal delegate bool InventoryAddHandler(Farmer player,Item item,List<Item>? affected,out Item? result);

    private static InventoryAddHandler? handler;

    internal static void Install(Harmony harmony,InventoryAddHandler handle)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        handler=handle??throw new ArgumentNullException(nameof(handle));
        var target=SmapiHarmonyTargets.Declared(typeof(Farmer),nameof(Farmer.addItemToInventory),
            new[]{typeof(Item),typeof(List<Item>)});
        harmony.Patch(target,prefix:new HarmonyMethod(typeof(SmapiInventoryAddHook),nameof(Prefix)));
    }

    private static bool Prefix(Farmer __instance,Item item,List<Item>? affected_items_list,
        ref Item? __result)
    {
        SmapiHarvestSupplementHook.ObserveIncoming(__instance,item);
        if(handler!=null&&handler(__instance,item,affected_items_list,out var handled))
        {
            __result=handled;
            return false;
        }
        return true;
    }
}
