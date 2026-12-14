using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using StardewGenetics.Persistence;
using StardewValley;
using StardewValley.Menus;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    [ThreadStatic] private static (Item? Held, Item? Slot) click;

    private static bool ManualPair(Item a,Item b) =>
        ReferenceEquals(click.Held,a) && ReferenceEquals(click.Slot,b) ||
        ReferenceEquals(click.Held,b) && ReferenceEquals(click.Slot,a);

    // 仅放行手持物与指定格子，嵌套回调、自动整理及箱子批量转移不共享宽松策略。
    [HarmonyPatch]
    private static class ManualStackPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() =>
            AccessTools.GetDeclaredMethods(typeof(InventoryMenu)).Where(m=>m.Name is "leftClick" or "rightClick");

        private static void Prefix(InventoryMenu __instance,int __0,int __1,Item? __2,out (Item?,Item?) __state)
        {
            __state = click;
            click = (__2,__2 == null ? null : __instance.getItemAt(__0,__1));
        }

        private static void Finalizer((Item?,Item?) __state) => click = __state;
    }

    // 只读推导尚未入包的初始物品。预检和部分转移均不得写回供体。
    private static string? StackLine(Item item)
    {
        if (Line(item) is string id) return id;
        if (item.modData.TryGetValue(GenomeKey,out var stored))
            return item.modData.TryGetValue(OriginKey,out var origin) && origin == "initial"
                ? FamilyNode.Initial(stored,"",item.modData.TryGetValue(LabelKey,out var label) ? label : "").Key()
                : FamilyStack.Unknown;
        if (item.ItemId == GameteId) return FamilyStack.Unknown;
        return InitialFor(item) is string data ? FamilyNode.Initial(data,"").Key() : null;
    }

    // 仅在实际转入后初始化目标，商店原型保持只读。
    private static void MergeOrigin(Item target, Item source, int before)
    {
        int moved = target.Stack - before;
        if (moved <= 0 || ReferenceEquals(target, source)) return;
        if (target.ItemId != GameteId && !target.modData.ContainsKey(GenomeKey))
            BindItem(target);
        if (target.ItemId != GameteId && !target.modData.ContainsKey(GenomeKey)) return;
        string? left = StackLine(target), right = StackLine(source);
        string? merged = FamilyStack.Merge(left,right,moved);
        if (merged != left) SetLine(target,merged);
        if (target.modData.ContainsKey(GenomeKey) &&
            (merged == FamilyStack.Mixed || merged == FamilyStack.Unknown && left != right || IsFixed(source)))
            target.modData[OriginKey] = "fixed";
    }

    [HarmonyPatch(typeof(Item), nameof(Item.addToStack))]
    private static class TransferPatch
    {
        private static void Prefix(Item __instance, out int __state) => __state = __instance.Stack;

        private static void Postfix(Item __instance, Item __0, int __state)
        {
            if (__0 != null) MergeOrigin(__instance, __0, __state);
        }
    }

    // 原版右键和 Shift 右键直接增加手持数量，再从背包扣减。
    [HarmonyPatch(typeof(InventoryMenu), nameof(InventoryMenu.rightClick))]
    private static class RightClickTransferPatch
    {
        private static void Prefix(InventoryMenu __instance, int __0, int __1, Item? __2,
            out (Item? Source, int Before) __state) =>
            __state = __2 == null ? default : (__instance.getItemAt(__0, __1), __2.Stack);

        private static void Postfix(Item? __2, (Item? Source, int Before) __state)
        {
            if (__2 != null && __state.Source != null) MergeOrigin(__2, __state.Source, __state.Before);
        }
    }

    // 以下原版菜单直接修改数量，无法统一确定接收方，保留同来源限制。
    [HarmonyPatch]
    private static class DirectStackPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var (type, name) in new[] {
                (typeof(ShopMenu), "AddBuybackItem"), (typeof(ShopMenu), "tryToPurchaseItem"),
                (typeof(CraftingPage), "clickCraftingRecipe"), (typeof(DyeMenu), "_DyePotClicked"),
                (typeof(StardewValley.Event), "onGrangeChange") })
                foreach (var method in AccessTools.GetDeclaredMethods(type).Where(m => m.Name == name))
                    yield return method;
        }

        private static bool SameSource(ISalable a, ISalable b)
        {
            if (!a.canStackWith(b)) return false;
            if (a is not Item left || b is not Item right) return true;
            string? first = Line(left), second = Line(right);
            if (first == second) return true;
            if (first != null && second != null) return false;
            // 连续购买时，一方为只读的商店原型，不能为它写入家系。
            return InitialFor(first == null ? left : right) is string data &&
                FamilyNode.Initial(data, "").Key() == (first ?? second);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var code in instructions)
            {
                if (code.opcode == OpCodes.Callvirt && code.operand is MethodInfo method &&
                    method.Name == nameof(Item.canStackWith) &&
                    (method.DeclaringType == typeof(Item) || method.DeclaringType == typeof(ISalable)))
                {
                    code.opcode = OpCodes.Call;
                    code.operand = AccessTools.Method(typeof(DirectStackPatch), nameof(SameSource));
                }
                yield return code;
            }
        }
    }
}
