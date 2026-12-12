using HarmonyLib;
using StardewValley;
using StardewValley.GameData.Machines;
using SObject = StardewValley.Object;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private static string? HarvestForSeed(string seedId) =>
        Crop.TryGetData(seedId, out var crop) ? crop.HarvestItemId : null;

    // 原版把咖啡豆和纤维连同普通材料一起排除。仅对有真实收获基因的输入，
    // 在本次匹配中去掉这一条标签限制，保留配方的条件、数量与其他标签。
    [HarmonyPatch(typeof(MachineDataUtility), nameof(MachineDataUtility.CanApplyOutput))]
    private static class SeedMakerHarvestPatch
    {
        private const string Exclusion = "!seedmaker_banned";

        private static void Prefix(SObject machine, ref MachineOutputRule rule, Item inputItem)
        {
            if (inputItem == null || machine == null || rule?.Triggers == null ||
                !inputItem.modData.ContainsKey(GenomeKey) ||
                !rule.Triggers.Any(t => t.RequiredTags?.Contains(Exclusion) == true) ||
                !inputItem.HasContextTag("seedmaker_banned"))
                return;
            bool maker = SeedProduction.IsMaker(machine.QualifiedItemId, null, settings.AdditionalSeedMakerIds)
                || rule.OutputItem?.Any(o => SeedProduction.IsMaker("", o.OutputMethod, null)) == true;
            if (!maker || !ReadHarvest(inputItem, out _))
                return;
            rule = new MachineOutputRule
            {
                Id = rule.Id,
                OutputItem = rule.OutputItem,
                Triggers = rule.Triggers.Select(t => t.RequiredTags?.Contains(Exclusion) != true ? t :
                    new MachineOutputTriggerRule
                    {
                        Id = t.Id, Trigger = t.Trigger, Condition = t.Condition,
                        RequiredCount = t.RequiredCount, RequiredItemId = t.RequiredItemId,
                        RequiredTags = t.RequiredTags.Where(tag => tag != Exclusion).ToList()
                    }).ToList()
            };
        }
    }

    private static SeedProduction? SeedFromHarvest(Item input, string? preferredSeed = null)
    {
        if (input is not SObject obj || obj.bigCraftable.Value || input.ItemId is AbnormalId or GameteId or CarrierId)
            return null;
        if (IsSeed(input) && !input.modData.ContainsKey(HarvestKey))
            return null;
        if (!input.modData.TryGetValue(GenomeKey, out string stored))
        {
            // 已有品系标记的数据缺失时不能用模板代替。
            if (input.modData.ContainsKey(OriginKey) || input.modData.ContainsKey(HarvestKey)
                || input.modData.ContainsKey(LabelKey))
                return null;
            preferredSeed ??= Game1.cropData.FirstOrDefault(p =>
                p.Value.HarvestItemId == input.ItemId || p.Value.HarvestItemId == input.QualifiedItemId).Key;
        }
        return SeedProduction.FromHarvest(binding, input.ItemId, stored, preferredSeed, HarvestForSeed);
    }

    private static Item? MakeSeed(SeedProduction batch, int count, Item? output = null)
    {
        if (output == null || output.QualifiedItemId != "(O)" + batch.SeedId)
        {
            var replacement = ItemRegistry.Create("(O)" + batch.SeedId, count, allowNull: true);
            if (replacement == null) return null;
            if (output != null)
            {
                replacement.Quality = output.Quality;
                foreach (var pair in output.modData.Pairs)
                    replacement.modData[pair.Key] = pair.Value;
            }
            output = replacement;
        }
        output.modData[GenomeKey] = batch.Genome;
        output.modData[OriginKey] = "fixed";
        output.modData.Remove(HarvestKey);
        return output;
    }

    // 原版和继承原版输出方法的升级机器共用此入口。保留按日期、位置和时间决定的 1–3 粒产量。
    [HarmonyPatch(typeof(SObject), nameof(SObject.OutputSeedMaker))]
    private static class SeedMakerPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static bool Prefix(SObject machine, Item inputItem, ref int? overrideMinutesUntilReady,
            ref Item? __result)
        {
            overrideMinutesUntilReady = null;
            __result = null;
            if (SeedFromHarvest(inputItem) is not { } batch) return false;
            var tile = machine.TileLocation;
            var random = Utility.CreateDaySaveRandom(tile.X, tile.Y * 77f, Game1.timeOfDay);
            __result = MakeSeed(batch, random.Next(1, 4));
            return false;
        }
    }

    private static Item? FinalizeSeed(SObject machine, string? method, Item input, SObject output)
    {
        if (output.bigCraftable.Value || ReferenceEquals(output, input)) return output;
        string? harvest = HarvestForSeed(output.ItemId);
        if (harvest == null && output.ItemId is not ("770" or "MixedFlowerSeeds")) return output;
        bool maker = SeedProduction.IsMaker(machine.QualifiedItemId, method, settings.AdditionalSeedMakerIds);
        if (!SeedProduction.HandlesOutput(maker, input.ItemId, output.ItemId, harvest))
            return output;
        string? preferred = harvest == input.ItemId || harvest == input.QualifiedItemId ? output.ItemId : null;
        var batch = SeedFromHarvest(input, preferred);
        return batch == null ? null : MakeSeed(batch, output.Stack, output);
    }

    // 独立输出规则和自定义委托在最终产物确定后处理，保留模组计算的数量、品质和耗时。
    [HarmonyPatch(typeof(MachineDataUtility), nameof(MachineDataUtility.GetOutputItem))]
    private static class MachineSeedOutputPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(SObject machine, MachineItemOutput outputData, Item inputItem, ref Item? __result)
        {
            // 返回空产物时，原版 OutputMachine 在扣除材料前失败。
            if (inputItem != null && __result is SObject output && machine != null && outputData != null)
                __result = FinalizeSeed(machine, outputData.OutputMethod, inputItem, output);
        }
    }

    // 有些升级模组在投料时直接写入 heldObject。只处理本次从空机生成的产物。
    [HarmonyPatch(typeof(SObject), nameof(SObject.performObjectDropInAction))]
    private static class DirectSeedOutputPatch
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(SObject __instance, bool probe, out bool __state) =>
            __state = !probe && __instance.bigCraftable.Value && __instance.heldObject.Value == null;

        [HarmonyPriority(Priority.Last)]
        private static void Postfix(SObject __instance, Item dropInItem, bool __state)
        {
            if (!__state || dropInItem == null || __instance.heldObject.Value is not SObject output)
                return;
            // 外部模组可能已经扣料，无法验证时保留其原产物。
            if (FinalizeSeed(__instance, null, dropInItem, output) is SObject seed && seed != output)
                __instance.heldObject.Value = seed;
        }
    }
}
