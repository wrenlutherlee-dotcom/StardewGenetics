using HarmonyLib;
using StardewGenetics.Core;
using System.Runtime.CompilerServices;
using StardewValley;
using StardewValley.GameData.Machines;
using SObject = StardewValley.Object;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private static string? HarvestForSeed(string seedId) =>
        genetics.IsAsexualProduct(seedId) ? seedId : Crop.TryGetData(seedId, out var crop) ? crop.HarvestItemId : null;

    // 原版把咖啡豆和纤维连同普通材料一起排除。仅对有真实收获基因的输入，
    // 在本次匹配中去掉这一条标签限制，保留配方的条件、数量与其他标签。
    [HarmonyPatch(typeof(MachineDataUtility), nameof(MachineDataUtility.CanApplyOutput))]
    private static class SeedMakerHarvestPatch
    {
        private const string Exclusion = "!seedmaker_banned";

        private static void Prefix(SObject machine, ref MachineOutputRule rule, Item inputItem)
        {
            if (machine?.QualifiedItemId == "(BC)25" && inputItem != null && genetics.IsAsexualProduct(inputItem.ItemId)
                && rule?.Triggers != null && rule.OutputItem?.Any(o => SeedProduction.IsMaker("", o.OutputMethod, null)) == true
                && SeedFromHarvest(inputItem) != null)
            {
                rule = new MachineOutputRule
                {
                    Id = rule.Id, OutputItem = rule.OutputItem,
                    Triggers = rule.Triggers.Select(t => new MachineOutputTriggerRule
                    {
                        Id = t.Id, Trigger = t.Trigger, Condition = t.Condition,
                        RequiredCount = t.RequiredCount, RequiredItemId = inputItem.QualifiedItemId
                    }).ToList()
                };
                return;
            }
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
            if (HasIdentity(input))
                return null;
            preferredSeed ??= ItemTemplates.Source(input.ItemId);
        }
        return SeedProduction.FromHarvest(binding, input.ItemId, stored, preferredSeed, HarvestForSeed);
    }

    // 输出方法、机器规则和直接投料补丁会依次看到同一个物品。
    private static readonly ConditionalWeakTable<Item, object> ProcessedSeeds = new();

    private static Item? MakeSeed(SeedProduction batch, Item input, int count, Item? output = null)
    {
        if (output != null && ProcessedSeeds.TryGetValue(output, out _)) return output;
        bool asexual = genetics.IsAsexual(batch.SeedId);
        bool clone = asexual || settings.Clones(batch.SeedId);
        string id = batch.SeedId, data = batch.Genome;
        if (asexual)
        {
            if (!binding.TryDecodeViable(data, out var original)) return null;
            data = binding.Encode(genetics.PropagateAsexually(original));
        }
        else if (!clone)
        {
            if (!binding.TryDecodeViable(data, out var parent)) return null;
            var result = genetics.TryBreed(parent, parent, out var child);
            if (child == null)
            {
                // 失败回退到原版混合种子，不生成伪造的受精卵。
                var mixed = ItemRegistry.Create("(O)770");
                ProcessedSeeds.GetOrCreateValue(mixed);
                return mixed;
            }
            if (result == BreedingResult.Nonviable) id = AbnormalId;
            data = binding.Encode(child);
            count = 1;
        }
        if (output == null || output.QualifiedItemId != "(O)" + id)
        {
            var replacement = ItemRegistry.Create("(O)" + id, count, allowNull: true);
            if (replacement == null) return null;
            if (output != null)
            {
                replacement.Quality = output.Quality;
                foreach (var pair in output.modData.Pairs)
                    replacement.modData[pair.Key] = pair.Value;
            }
            output = replacement;
        }
        output.Stack = count;
        ProcessedSeeds.GetOrCreateValue(output);
        output.modData[GenomeKey] = data;
        output.modData[OriginKey] = "fixed";
        string family = input.modData.ContainsKey(GenomeKey) ? FamilyOf(input) : InitialFamily(batch.Genome);
        if (asexual && !binding.CanStack(data, batch.Genome)) Link(output, "无性变异", family);
        else if (clone) SetLine(output, family);
        else Link(output, "制种自交", family, family);
        if (Protected(input)) output.modData[ProtectionKey] = "1";
        else output.modData.Remove(ProtectionKey);
        output.modData.Remove(HarvestKey);
        return output;
    }

    // 原版和继承原版输出方法的升级机器共用此入口。克隆保留原产量，自交每批只生成一粒。
    [HarmonyPatch(typeof(SObject), nameof(SObject.OutputSeedMaker))]
    private static class SeedMakerPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static bool Prefix(SObject machine, Item inputItem, bool probe, ref int? overrideMinutesUntilReady,
            ref Item? __result)
        {
            overrideMinutesUntilReady = null;
            __result = null;
            if (SeedFromHarvest(inputItem) is not { } batch) return false;
            if (probe)
            {
                __result = ItemRegistry.Create("(O)" + batch.SeedId, allowNull: true);
                return false;
            }
            var tile = machine.TileLocation;
            var random = Utility.CreateDaySaveRandom(tile.X, tile.Y * 77f, Game1.timeOfDay);
            __result = MakeSeed(batch, inputItem, random.Next(1, 4));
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
        return batch == null ? null : MakeSeed(batch, input, output.Stack, output);
    }

    // 独立输出规则和自定义委托在最终产物确定后处理，克隆保留模组计算的数量。
    [HarmonyPatch(typeof(MachineDataUtility), nameof(MachineDataUtility.GetOutputItem))]
    private static class MachineSeedOutputPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(SObject machine, MachineItemOutput outputData, Item inputItem, bool probe, ref Item? __result)
        {
            // 返回空产物时，原版 OutputMachine 在扣除材料前失败。
            if (!probe && inputItem != null && __result is SObject output && machine != null && outputData != null)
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
