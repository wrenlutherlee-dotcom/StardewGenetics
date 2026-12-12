using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Persistence;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Characters;
using StardewValley.GameData.Crops;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using SObject = StardewValley.Object;

namespace StardewGenetics.Game;

/// <summary>在游戏的种植、成熟、收获及堆叠边界传递遗传信息。</summary>
internal static partial class CropBinding
{
    private const string OriginKey = "StardewGenetics.Core/Origin";
    private const string GenomeKey = "StardewGenetics.Core/Genome";
    private const string PendingKey = "StardewGenetics.Core/PendingHarvest";
    private static GenomeBinding binding = null!;
    private static GeneticsService genetics = null!;
    private static IMonitor log = null!;

    private static void UseRules(ModEntry mod, GeneticsConfig config)
    {
        genetics = mod.Genetics;
        settings = mod.Settings;
        display = new GeneticDisplay(genetics, settings);
        binding = new GenomeBinding(genetics);
        gametes = new GameteBinding(genetics);
        guidePages = display.BuildGuide(config).ToArray();
        TooltipPatch.ClearCache();
    }

    internal static void Register(ModEntry mod, GeneticsConfig config)
    {
        UseRules(mod, config);
        log = mod.Monitor;
        var harmony = new Harmony(mod.ModManifest.UniqueID);
        try
        {
            harmony.PatchAll(typeof(CropBinding).Assembly);
        }
        catch
        {
            harmony.UnpatchAll(harmony.Id);
            throw;
        }

        mod.Helper.Events.Content.AssetRequested += StationAssets;
        mod.Helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            try
            {
                UseRules(mod, mod.LoadRules());
            }
            catch (Exception error)
            {
                log.Log($"重新加载遗传设置失败，保留上次有效设置：{error.Message}", LogLevel.Error);
            }
            EnterSave();
        };
        mod.Helper.Events.GameLoop.DayStarted += (_, _) => GiveStation();
        mod.Helper.Events.Player.InventoryChanged += (_, e) =>
        {
            if (e.IsLocalPlayer && Context.IsWorldReady)
            {
                BindSeeds(e.Added);
                if (e.Removed.Any() && Context.IsPlayerFree)
                    GiveStation();
            }
        };
        mod.Helper.ConsoleCommands.Add("sg_inspect", "检查手持物及脚下作物的遗传数据，不修改存档。", Inspect);
        RegisterBreeding(mod);
    }

    private static void Inspect(string command, string[] args)
    {
        if (!Context.IsWorldReady)
        {
            log.Log("请先进入存档。", LogLevel.Info);
            return;
        }

        if (Game1.player.CurrentItem is Item item)
        {
            // 数量不计入校验码，拆堆或只取回一件时也能比对。
            var metadata = item.modData.Keys.Where(k => k.StartsWith("StardewGenetics.Core/", StringComparison.Ordinal))
                .OrderBy(k => k, StringComparer.Ordinal).ToDictionary(k => k, k => item.modData[k]);
            if (metadata.Count != 0)
            {
                byte[] bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { item.QualifiedItemId, item.Quality, metadata });
                string code = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))[..16];
                log.Log($"手持物 {item.DisplayName}，遗传数据校验码 {code}", LogLevel.Info);
            }
            item.modData.TryGetValue(GenomeKey, out string value);
            if (item.ItemId == GameteId)
                log.Log(DescribeGamete(item, debug: true), LogLevel.Info);
            else
                Describe(item.ItemId == AbnormalId ? "异常种子（不可种植）" : $"手持物 {item.QualifiedItemId}", value);
        }
        else
            log.Log("当前没有手持物。", LogLevel.Info);

        var tile = Game1.player.Tile;
        if (Game1.currentLocation.terrainFeatures.TryGetValue(tile, out var feature) &&
            feature is HoeDirt { crop: Crop crop })
        {
            crop.modData.TryGetValue(GenomeKey, out string mother);
            crop.modData.TryGetValue(PendingKey, out string pending);
            Describe("脚下作物", mother);
            if (crop.GetData() is { } data && crop.phaseDays.Count == data.DaysInPhase.Count + 1)
            {
                int days = crop.phaseDays.Take(data.DaysInPhase.Count).Sum();
                string regrowth = crop.fullyGrown.Value && data.RegrowDays > 0
                    ? $"，再生剩余 {Math.Max(0, crop.dayOfCurrentPhase.Value)} 天" : "";
                log.Log($"首次生长周期：基础 {data.DaysInPhase.Sum()} 天，当前 {days} 天{regrowth}。", LogLevel.Info);
            }
            if (pending != null)
                Describe("本轮收获物", pending);
        }
        else
            log.Log("脚下没有耕地作物。", LogLevel.Info);
    }

    private static void Describe(string label, string? value)
    {
        if (!binding.TryDecode(value, out var genome, out string error))
        {
            log.Log($"{label}：{error}", LogLevel.Info);
            return;
        }
        string genes = string.Join("，", genome.Genes.Select(p =>
            $"{p.Key}=[{string.Join(",", p.Value.Alleles.Select(a => a.Id))}]"));
        log.Log($"{label}：来源 {genome.SourceId}，{genome.Ploidy} 倍体，组合异常 {genome.IsAbnormalSeed}，{genes}", LogLevel.Info);
        if (genetics.CanSeedGerminate(genome))
        {
            var traits = genetics.GetCropTraits(genome);
            log.Log($"该基因型的性状：首次生长缩短 {traits.Growth:P1}，再生缩短 {traits.Regrowth:P1}，期望额外产量 {traits.ExtraYield:0.##}，品质保底档 {traits.QualityRank}，售价 +{traits.Value:P0}，体力 +{traits.Nutrition:P0}，生命 +{traits.Healing:P0}。", LogLevel.Info);
        }
    }

    private static bool IsSeed(Item? item) =>
        item is SObject obj && !obj.bigCraftable.Value && item.ItemId is not ("770" or "MixedFlowerSeeds") &&
        Crop.TryGetData(item.ItemId, out _);

    private static void BindSeeds(IEnumerable<Item> items)
    {
        foreach (var item in items)
            BindSeed(item);
    }

    private static void BindSeed(Item? item)
    {
        if (item == null)
            return;
        if (item.ItemId == GameteId)
        {
            if (ReadGamete(item, out var gamete))
            {
                string encoded = gametes.Encode(gamete);
                if (encoded != item.modData[GameteKey]) item.modData[GameteKey] = encoded;
            }
            return;
        }
        if (item.modData.TryGetValue(GenomeKey, out string value))
        {
            if (!binding.TryDecode(value, out var genome)) return;
            string source = genome.SourceId;
            bool matchingItem = IsSeed(item) && item.ItemId == source ||
                Crop.TryGetData(source, out var crop) &&
                (item.ItemId == crop.HarvestItemId || item.QualifiedItemId == crop.HarvestItemId);
            bool? follows = item.modData.TryGetValue(OriginKey, out string origin) ? origin == "initial" : null;
            if (!matchingItem || item.modData.ContainsKey(LabelKey) || item.ItemId == AbnormalId)
                follows = false;
            string updated = binding.SyncTemplate(value, source, follows, out bool useTemplate);
            if (updated != value) item.modData[GenomeKey] = updated;
            string marker = useTemplate ? "initial" : "fixed";
            if (origin != marker) item.modData[OriginKey] = marker;
        }
        else if (IsSeed(item) && !item.modData.ContainsKey(LabelKey) && !item.modData.ContainsKey(HarvestKey))
        {
            item.modData[GenomeKey] = binding.Initial(item.ItemId);
            item.modData[OriginKey] = "initial";
        }
    }

    private static bool IsFixed(Item item) =>
        item.modData.TryGetValue(OriginKey, out string origin) && origin == "fixed";

    [HarmonyPatch(typeof(Item), nameof(Item.canStackWith))]
    private static class StackPatch
    {
        private static void Postfix(Item __instance, ISalable __0, ref bool __result)
        {
            if (!__result || __0 is not Item other)
                return;
            __instance.modData.TryGetValue(LabelKey, out string left);
            other.modData.TryGetValue(LabelKey, out string right);
            if (left != right || IsFixed(__instance) != IsFixed(other) || __instance.modData.ContainsKey(HarvestKey) != other.modData.ContainsKey(HarvestKey))
            {
                __result = false;
                return;
            }
            if (__instance.ItemId == GameteId)
            {
                __result = __instance.modData.TryGetValue(GameteKey, out var a)
                    && other.modData.TryGetValue(GameteKey, out var b) && a == b;
                return;
            }
            __instance.modData.TryGetValue(GenomeKey, out var first);
            other.modData.TryGetValue(GenomeKey, out var second);
            if (first == second)
                return;

            // 新购买的种子可能尚未进入背包，比较时不修改商店原型。
            if ((first == null || second == null) && IsSeed(__instance))
            {
                first ??= binding.Initial(__instance.ItemId);
                second ??= binding.Initial(other.ItemId);
            }
            __result = binding.CanStack(first, second);
        }
    }

    // HoeDirt.plant 只接收字符串 ID。保留调用处的实际物品，避免按背包或当前手持物猜测。
    [HarmonyPatch]
    private static class PlantPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(SObject), nameof(SObject.placementAction));
            yield return AccessTools.Method(typeof(IndoorPot), nameof(IndoorPot.performObjectDropInAction));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
            MethodBase original)
        {
            var plant = AccessTools.Method(typeof(HoeDirt), nameof(HoeDirt.plant),
                new[] { typeof(string), typeof(Farmer), typeof(bool) });
            bool matched = false;
            foreach (var code in instructions)
            {
                if (!code.Calls(plant))
                {
                    yield return code;
                    continue;
                }
                matched = true;
                var load = original.DeclaringType == typeof(IndoorPot) ? OpCodes.Ldarg_1 : OpCodes.Ldarg_0;
                yield return new CodeInstruction(load).MoveLabelsFrom(code).MoveBlocksFrom(code);
                yield return CodeInstruction.Call(typeof(PlantPatch), nameof(Plant));
            }
            if (!matched)
                throw new InvalidOperationException($"未找到种植调用点：{original.Name}");
        }

        private static bool Plant(HoeDirt dirt, string id, Farmer who, bool fertilizer, Item seed)
        {
            if (fertilizer)
                return dirt.plant(id, who, true);

            seed.modData.TryGetValue(GenomeKey, out var data);
            if (data == null && (seed.modData.ContainsKey(LabelKey) || seed.modData.ContainsKey(HarvestKey)))
            {
                Game1.showRedMessage("遗传数据缺失，无法种植。");
                return false;
            }
            if (data != null && (id != seed.ItemId || !binding.CanPlant(seed.ItemId, data)))
            {
                Game1.showRedMessage("种子异常、来源不符或遗传规则不兼容，无法种植。");
                return false;
            }

            bool planted = dirt.plant(id, who, false);
            if (planted && dirt.crop is Crop crop && TryGetSeedId(crop, out string resolved))
            {
                // 混合种子由游戏先解析为实际作物。
                crop.modData[GenomeKey] = data ?? binding.Initial(resolved);
                crop.modData[OriginKey] = IsFixed(seed) || seed.modData.ContainsKey(LabelKey) ? "fixed" : "initial";
                ApplyGrowth(dirt, who);
            }
            return planted;
        }
    }

    private static bool TryGetMother(Crop crop, out GenomeData mother)
    {
        mother = null!;
        return TryGetSeedId(crop, out string id) &&
            crop.modData.TryGetValue(GenomeKey, out string data) &&
            binding.TryDecode(data, out mother) && mother.SourceId == id && genetics.CanSeedGerminate(mother);
    }

    // 新栽作物在绑定后处理。补施肥料时原版可能重置阶段，按原始天数重新计算绝对目标。
    [HarmonyPatch(typeof(HoeDirt), nameof(HoeDirt.applySpeedIncreases))]
    private static class FertilizerPatch
    {
        private static void Postfix(HoeDirt __instance, Farmer __0) => ApplyGrowth(__instance, __0);
    }

    private static void ApplyGrowth(HoeDirt dirt, Farmer farmer)
    {
        if (dirt.crop is not Crop crop || crop.fullyGrown.Value || crop.currentPhase.Value != 0 ||
            !TryGetMother(crop, out var mother) || crop.GetData()?.DaysInPhase is not { } original ||
            original.Count == 0 || crop.phaseDays.Count != original.Count + 1)
            return;

        double growth = genetics.GetCropTraits(mother).Growth;
        if (growth <= 0)
            return;
        int baseDays = original.Sum();
        if (baseDays <= 0)
            return;
        double vanilla = Math.Round(dirt.GetFertilizerSpeedBoost(), 6);
        if (dirt.Location != null && dirt.paddyWaterCheck(false))
            vanilla += 0.25;
        if (farmer?.professions.Contains(Farmer.agriculturist) == true)
            vanilla += 0.1;

        int target = CropTraits.CalculateDays(baseDays, growth, vanilla);
        int[] phases = crop.phaseDays.Take(original.Count).ToArray();
        CropTraits.ShortenPhases(phases, target);
        for (int i = 0; i < phases.Length; i++)
            if (crop.phaseDays[i] != phases[i])
                crop.phaseDays[i] = phases[i];
    }

    private static bool TryGetSeedId(Crop crop, out string id)
    {
        id = crop.netSeedIndex.Value;
        return !crop.forageCrop.Value && !crop.isWildSeedCrop() &&
            !string.IsNullOrWhiteSpace(id) && Crop.TryGetData(id, out _);
    }

    private static bool IsRipe(Crop crop) =>
        !crop.dead.Value && crop.phaseDays.Count > 0 &&
        crop.currentPhase.Value >= crop.phaseDays.Count - 1 &&
        (!crop.fullyGrown.Value || crop.dayOfCurrentPhase.Value <= 0);

    private static string? Prepare(Crop crop)
    {
        if (!TryGetSeedId(crop, out string id))
            return null;
        if (!crop.modData.TryGetValue(GenomeKey, out string mother))
            crop.modData[GenomeKey] = mother = binding.Initial(id);
        else if (Context.IsMainPlayer)
        {
            string upgraded = binding.Upgrade(mother);
            if (upgraded != mother)
                crop.modData[GenomeKey] = mother = upgraded;
        }
        if (!IsRipe(crop))
            return null;

        crop.modData.TryGetValue(PendingKey, out string pending);
        if (Context.IsMainPlayer && pending != null)
        {
            string product = binding.Upgrade(pending);
            if (product != pending)
                crop.modData[PendingKey] = pending = product;
        }
        var result = binding.PrepareHarvest(id, mother, pending);
        if (result == null)
        {
            // 不拿默认模板覆盖旧规则数据。收获时原样转移以便后续迁移。
            log.LogOnce($"作物 {id} 的遗传数据损坏或不兼容，跳过突变并保留原始数据。", LogLevel.Warn);
            return pending ?? mother;
        }
        if (pending == null)
            crop.modData[PendingKey] = result;
        return result;
    }

    [HarmonyPatch]
    private static class GrowthPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Crop), nameof(Crop.newDay));
            yield return AccessTools.Method(typeof(Crop), nameof(Crop.growCompletely));
        }

        private static void Postfix(Crop __instance)
        {
            if (Context.IsMainPlayer)
                Prepare(__instance);
        }
    }

    [HarmonyPatch(typeof(Crop), nameof(Crop.harvest))]
    private static class HarvestPatch
    {
        // 产物复制后、入包或掉落前写入。避免背包事件发生时不同基因型已被合并。
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var copy = AccessTools.Method(typeof(Item), nameof(Item.getOne));
            var regrow = AccessTools.Field(typeof(CropData), nameof(CropData.RegrowDays));
            var first = generator.DeclareLocal(typeof(Item));
            bool matched = false;
            int completions = 0;
            foreach (var code in instructions)
            {
                yield return code;
                if (code.Calls(copy))
                {
                    matched = true;
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Ldloca, first);
                    yield return CodeInstruction.Call(typeof(HarvestPatch), nameof(BindProduct));
                }
                // 原版只在成功收获后读取再生天数。使用本次调用的局部变量，避免跨作物共享。
                if (code.LoadsField(regrow))
                {
                    completions++;
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Ldloc, first);
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Ldarg_2);
                    yield return new CodeInstruction(OpCodes.Ldarg_S, (byte)4);
                    yield return CodeInstruction.Call(typeof(HarvestPatch), nameof(FinishHarvest));
                }
            }
            if (!matched || completions != 1)
                throw new InvalidOperationException("未能唯一定位正常收获流程。");
        }

        private static string CropOrigin(Crop crop, string data) =>
            crop.modData.TryGetValue(OriginKey, out string origin) && origin == "initial"
                && crop.modData[GenomeKey] == data ? "initial" : "fixed";

        private static Item BindProduct(Item item, Crop crop, ref Item? first)
        {
            if ((item.ItemId == crop.indexOfHarvest.Value || item.QualifiedItemId == crop.indexOfHarvest.Value)
                && Prepare(crop) is string result)
            {
                if (TryGetMother(crop, out var mother))
                    item.Quality = genetics.GetCropTraits(mother).ApplyQuality(item.Quality);
                item.modData[GenomeKey] = result;
                item.modData[OriginKey] = CropOrigin(crop, result);
                if (IsSeed(item))
                    item.modData[HarvestKey] = "1";
                first ??= item;
            }
            return item;
        }

        private static int FinishHarvest(int regrowDays, Crop crop, Item? first, int x, int y, JunimoHarvester? junimo)
        {
            if (first == null || !TryGetMother(crop, out var mother))
                return regrowDays;

            int count = genetics.RollExtraYield(mother);
            for (int i = 0; i < count; i++)
            {
                var bonus = first.getOne();
                bonus.Quality = first.Quality;
                bonus.modData[GenomeKey] = crop.modData[GenomeKey];
                bonus.modData[OriginKey] = CropOrigin(crop, crop.modData[GenomeKey]);
                if (junimo != null)
                    junimo.tryToAddItemToHut(bonus);
                else
                    Game1.createItemDebris(bonus, new Microsoft.Xna.Framework.Vector2(x * 64 + 32, y * 64 + 32),
                        -1, crop.currentLocation);
            }

            return regrowDays > 0
                ? CropTraits.CalculateDays(regrowDays, genetics.GetCropTraits(mother).Regrowth)
                : regrowDays;
        }

        private static void Postfix(Crop __instance, bool __result)
        {
            // 再生作物收获成功时游戏返回 false，但生长阶段已重置。满背包失败仍为成熟状态。
            if (__result || !IsRipe(__instance))
                __instance.modData.Remove(PendingKey);
        }
    }
}
