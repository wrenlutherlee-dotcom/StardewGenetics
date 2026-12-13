using HarmonyLib;
using StardewValley;
using StardewValley.Menus;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private static ShopVariants shopVariants = null!;

    // 原版返回值用于决定是否下架。以手持物实际增加量识别成交，避免失败和重复购买重抽。
    [HarmonyPatch(typeof(ShopMenu), "tryToPurchaseItem")]
    private static class ShopPurchasePatch
    {
        private static void Prefix(ShopMenu __instance, ISalable __0, bool ____isStorageShop,
            out (string? Initial, Item? Held, int Count) __state)
        {
            __state = (null, null, -1);
            if (____isStorageShop || __0 is not Item stock) return;
            string? initial = __instance.buyBackItems.Contains(stock) ? null : InitialFor(stock);
            if (initial == null && !stock.modData.ContainsKey(GenomeKey) && stock.ItemId != GameteId) return;
            var held = __instance.heldItem as Item;
            __state = (initial, held, held?.Stack ?? 0);
        }

        private static void Postfix(ShopMenu __instance, ISalable __0,
            (string? Initial, Item? Held, int Count) __state)
        {
            if (__state.Count < 0 || __instance.heldItem is not Item item || ReferenceEquals(item, __0)
                || item.QualifiedItemId != __0.QualifiedItemId
                || __state.Held != null && !ReferenceEquals(item, __state.Held)) return;
            int purchased = item.Stack - __state.Count;
            if (purchased <= 0) return;
            // 回购及已有遗传数据的货物只补缺失的来源，不参加变异抽取。
            if (__state.Initial == null || __state.Held == null && (HasIdentity(item) || item.modData.ContainsKey(GenomeKey)))
            {
                if (Line(item) == null) BindItem(item, fromSave: true);
                return;
            }
            if (IsFixed(item) || item.modData.TryGetValue(GenomeKey, out var data) && data != __state.Initial) return;
            var variants = shopVariants.Roll(__state.Initial, purchased, settings.ShopChance(__instance.ShopId), Game1.random);
            int normal = item.Stack - variants.Values.Sum();
            if (normal > 0 && Line(item) == null) BindItem(item);
            if (variants.Count == 0) return;
            var groups = new List<Item>();
            foreach (var (genome, count) in variants)
            {
                var variant = item.getOne();
                variant.Stack = count;
                variant.modData[GenomeKey] = genome;
                variant.modData[OriginKey] = "fixed";
                SetLine(variant, Archive("商店变异", genome, false, ""));
                groups.Add(variant);
            }

            // 普通品留在手上。全为变异品时保留第一组，其他组交给背包。
            if (normal > 0) item.Stack = normal;
            else
            {
                __instance.heldItem = groups[0];
                groups.RemoveAt(0);
            }
            foreach (var group in groups)
            {
                var remaining = Game1.player.addItemToInventory(group);
                if (remaining == null) continue;
                Game1.createItemDebris(remaining, Game1.player.Position, -1, Game1.player.currentLocation);
                Game1.showRedMessage(L.T("ui.shop-full"));
            }
        }
    }
}
