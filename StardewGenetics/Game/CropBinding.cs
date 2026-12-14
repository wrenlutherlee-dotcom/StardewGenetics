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
using StardewValley.Menus;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using SObject = StardewValley.Object;

namespace StardewGenetics.Game;

/// <summary>在游戏的种植、成熟、收获及堆叠边界传递遗传信息。</summary>
internal static partial class CropBinding
{
    private const string OriginKey = GeneBankSnapshot.OriginKey;
    private const string GenomeKey = GeneBankSnapshot.GenomeKey;
    private const string PendingKey = "StardewGenetics.Core/PendingHarvest";
    private static GenomeBinding binding = null!;
    private static CropItemTemplates? itemTemplates;
    private static CropItemTemplates ItemTemplates => itemTemplates ??= new CropItemTemplates(binding,
        Game1.cropData.Select(pair => (pair.Key, (string?)pair.Value.HarvestItemId))
            .Concat(guideConfig.AsexualProducts.Select(id => (id, (string?)id))));
    private static GeneticsService genetics = null!;
    private static IMonitor log = null!;

    private static void UseRules(ModEntry mod, GeneticsConfig config)
    {
        genetics = mod.Genetics;
        settings = mod.Settings;
        SetResearchKey(mod);
        LoadOrders(mod);
        display = new GeneticDisplay(genetics, settings);
        binding = new GenomeBinding(genetics);
        shopVariants = new ShopVariants(config, genetics, binding, settings.Rules.AllowStabilityMutation ?? settings.AllowStabilityMutation);
        itemTemplates = null;
        gametes = new GameteBinding(genetics);
        guideConfig = config;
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
        mod.Helper.Events.Content.AssetsInvalidated += (_, e) =>
        {
            if (e.NamesWithoutLocale.Any(name => name.IsEquivalentTo("Data/Crops")))
                itemTemplates = null;
        };
        mod.Helper.Events.World.ChestInventoryChanged += (_, e) =>
        {
            if (Context.IsWorldReady && Context.IsMainPlayer)
            {
                BindItems(e.Added, reward: true);
                BindItems(e.QuantityChanged.Where(c => c.NewSize > c.OldSize).Select(c => c.Item));
            }
        };
        // 钓鱼宝箱、礼物和奖励菜单可能先拆分再入包，打开时即确定每堆的基因。
        mod.Helper.Events.Display.MenuChanged += (_, e) =>
        {
            if (Context.IsWorldReady && e.NewMenu is ItemGrabMenu menu &&
                menu.ItemsToGrabMenu?.actualInventory is { } loot)
                foreach (var item in loot)
                    BindNewDrop(item);
        };
        mod.Helper.Events.GameLoop.SaveLoaded += (_, _) =>
        {
            try
            {
                UseRules(mod, mod.LoadRules());
            }
            catch (Exception error)
            {
                log.Log(L.T("ui.could-not-reload-settings-keeping-previous", error.Message), LogLevel.Error);
            }
            EnterSave();
            TrackItems(Game1.player.Items, true);
            SyncEngineeringRecipes(LoadResearch(Game1.player));
        };
        RegisterPollination(mod);
        RegisterPlantTooltip(mod);
        mod.Helper.Events.GameLoop.DayStarted += (_, _) =>
        {
            GiveStation();
            SyncEngineeringRecipes(LoadResearch(Game1.player));
        };
        mod.Helper.Events.Player.InventoryChanged += (_, e) =>
        {
            if (e.IsLocalPlayer && Context.IsWorldReady)
            {
                var increased = e.QuantityChanged.Where(c => c.NewSize > c.OldSize).Select(c => c.Item).ToArray();
                BindItems(e.Added, reward: true);
                BindItems(increased);
                TrackItems(e.Added.Concat(increased));
                if (e.Removed.Any() && Context.IsPlayerFree)
                    GiveStation();
            }
        };
        mod.Helper.ConsoleCommands.Add("sg_inspect", L.T("ui.inspect-held-item-and-crop-without"), Inspect);
        RegisterBreeding(mod);
        RegisterResearch(mod);
        RegisterBankDiagnostics(mod);
        RegisterBankNetwork(mod);
    }

    private static void Inspect(string command, string[] args)
    {
        if (!settings.DeveloperMode) { log.Log(L.T("ui.enable-developermode-first"), LogLevel.Info); return; }
        if (!Context.IsWorldReady)
        {
            log.Log(L.T("ui.load-a-save-first"), LogLevel.Info);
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
                log.Log(L.T("ui.held-genetic-checksum", item.DisplayName, code), LogLevel.Info);
            }
            item.modData.TryGetValue(GenomeKey, out string value);
            if (item.ItemId == GameteId)
                log.Log(DescribeGamete(item, debug: true), LogLevel.Info);
            else
                Describe(item.ItemId == AbnormalId ? L.T("ui.abnormal-seed-unplantable") : L.T("ui.held", item.QualifiedItemId), value);
        }
        else
            log.Log(L.T("ui.no-item-held"), LogLevel.Info);

        var tile = Game1.player.Tile;
        if (Game1.currentLocation.terrainFeatures.TryGetValue(tile, out var feature) &&
            feature is HoeDirt { crop: Crop crop })
        {
            crop.modData.TryGetValue(GenomeKey, out string mother);
            crop.modData.TryGetValue(PendingKey, out string pending);
            Describe(L.T("ui.crop-underfoot"), mother);
            if (crop.GetData() is { } data && crop.phaseDays.Count == data.DaysInPhase.Count + 1)
            {
                int days = crop.phaseDays.Take(data.DaysInPhase.Count).Sum();
                string regrowth = crop.fullyGrown.Value && data.RegrowDays > 0
                    ? L.T("ui.days-until-regrowth", Math.Max(0, crop.dayOfCurrentPhase.Value)) : "";
                log.Log(L.T("ui.first-growth-base-days-current-days", data.DaysInPhase.Sum(), days, regrowth), LogLevel.Info);
            }
            if (pending != null)
                Describe(L.T("ui.current-harvest"), pending);
        }
        else
            log.Log(L.T("ui.no-crop-underfoot"), LogLevel.Info);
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
        log.Log(L.T("ui.source-x-abnormal", label, genome.SourceId, genome.Ploidy, genome.IsAbnormalSeed, genes), LogLevel.Info);
        if (genetics.CanSeedGerminate(genome))
        {
            var traits = genetics.GetCropTraits(genome);
            log.Log(L.T("ui.growth-regrowth-extra-yield-quality-floor", traits.Growth, traits.Regrowth, traits.ExtraYield, traits.QualityRank, traits.Value, traits.Nutrition, traits.Healing), LogLevel.Info);
        }
    }

    private static bool IsSeed(Item? item) =>
        item is SObject obj && !obj.bigCraftable.Value && item.ItemId is not ("770" or "MixedFlowerSeeds") &&
        Crop.TryGetData(item.ItemId, out _);

    private static string? InitialFor(Item item) =>
        Context.IsWorldReady && item is SObject obj && !obj.bigCraftable.Value &&
        item.ItemId is not (GameteId or CarrierId or AbnormalId or "770" or "MixedFlowerSeeds")
            ? ItemTemplates.Initial(item.ItemId, IsSeed(item), HasIdentity(item) || item.modData.ContainsKey(GenomeKey))
            : null;

    // 怪物掉落和锄地掉落有时直到拾取才创建物品，先于原版合堆补齐数据。
    [HarmonyPatch]
    private static class PickupPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() =>
            AccessTools.GetDeclaredMethods(typeof(Farmer)).Where(m =>
                (m.Name is nameof(Farmer.addItemToInventoryBool) or nameof(Farmer.addItemToInventory))
                && m.GetParameters().FirstOrDefault()?.ParameterType == typeof(Item))
            .Append(AccessTools.Method(typeof(Chest), nameof(Chest.addItem), new[] { typeof(Item) }));

        private static void Prefix(Item? __0) => BindNewDrop(__0);
    }

    private static void BindNewDrop(Item? item)
    {
        if (item != null && item.ItemId != GameteId && !item.modData.ContainsKey(GenomeKey))
            BindItem(item, reward: true);
    }

    private static void BindItems(IEnumerable<Item> items, bool reward = false)
    {
        foreach (var item in items)
            BindItem(item, reward);
    }

    private static void BindItem(Item? item, bool reward = false, bool fromSave = false)
    {
        if (item == null)
            return;
        if (item.ItemId == GameteId)
        {
            if (ReadGamete(item, out var gamete))
            {
                string encoded = gametes.Encode(gamete);
                if (encoded != item.modData[GameteKey]) item.modData[GameteKey] = encoded;
                FamilyOf(item);
            }
            return;
        }
        if (item.modData.TryGetValue(GenomeKey, out string value))
        {
            if (!binding.TryDecode(value, out var genome)) return;
            string source = genome.SourceId;
            bool matchingItem = (IsSeed(item) || genetics.IsAsexualProduct(source)) && item.ItemId == source ||
                Crop.TryGetData(source, out var crop) &&
                (item.ItemId == crop.HarvestItemId || item.QualifiedItemId == crop.HarvestItemId);
            bool? follows = item.modData.TryGetValue(OriginKey, out string origin) ? origin == "initial" : null;
            if (Line(item) == FamilyStack.Mixed) follows = false;
            // 旧模板可按基因型升级，但相同基因型不能证明历史来源。
            if (origin == null && Line(item) == null)
                SetLine(item, FamilyStack.Unknown);
            if (!matchingItem || item.modData.ContainsKey(LabelKey) || item.ItemId == AbnormalId)
                follows = false;
            string updated = binding.SyncTemplate(value, source, follows, out bool useTemplate);
            if (updated != value)
            {
                item.modData[GenomeKey] = updated;
                if (useTemplate && Line(item) is string prior && !binding.CanStack(value, updated))
                    Link(item, "模板同步", prior);
            }
            string marker = useTemplate ? "initial" : "fixed";
            if (origin != marker) item.modData[OriginKey] = marker;
            FamilyOf(item);
        }
        else if (InitialFor(item) is string initial)
        {
            string? variant = shopVariants.RollReward(initial, reward && IsSeed(item),
                settings.RewardSeedVariantChance.GetValueOrDefault(), Random.Shared);
            item.modData[GenomeKey] = variant ?? initial;
            item.modData[OriginKey] = variant == null ? "initial" : "fixed";
            if (variant != null) SetLine(item, Archive("掉落与奖励变异", variant, false, ""));
            else SetLine(item, fromSave ? FamilyStack.Unknown : InitialFamily(initial));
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
            if (!HasIdentity(__instance) && !HasIdentity(other) && !__instance.modData.ContainsKey(GenomeKey) &&
                !other.modData.ContainsKey(GenomeKey) && __instance.ItemId != GameteId) return;
            bool manual = ManualPair(__instance,other);
            if (!FamilyStack.CanTransfer(StackLine(__instance),Protected(__instance),IsFixed(__instance),
                    StackLine(other),Protected(other),IsFixed(other),manual)
                || left != right
                || __instance.modData.ContainsKey(HarvestKey) != other.modData.ContainsKey(HarvestKey))
            {
                __result = false;
                return;
            }
            if (__instance.ItemId == GameteId)
            {
                __result = __instance.modData.TryGetValue(GameteKey, out var a)
                    && other.modData.TryGetValue(GameteKey, out var b) && gametes.CanStack(a, b);
                return;
            }
            __instance.modData.TryGetValue(GenomeKey, out var first);
            other.modData.TryGetValue(GenomeKey, out var second);
            if (first == null && HasIdentity(__instance) || second == null && HasIdentity(other))
            {
                __result = false;
                return;
            }
            if (first == null && second == null)
                return;

            // 商店和掉落物可能尚未入包，比较时不修改原型。
            first ??= InitialFor(__instance);
            second ??= InitialFor(other);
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
                throw new InvalidOperationException(L.T("ui.planting-call-not-found", original.Name));
        }

        internal static bool Plant(HoeDirt dirt, string id, Farmer who, bool fertilizer, Item seed)
        {
            if (fertilizer)
                return dirt.plant(id, who, true);

            seed.modData.TryGetValue(GenomeKey, out var data);
            if (data == null && HasIdentity(seed))
            {
                Game1.showRedMessage(L.T("ui.cannot-plant-without-genetic-data"));
                return false;
            }
            bool experimental = seed.ItemId == SeedlingId;
            if (experimental && data == null || data != null && ((!experimental && id != seed.ItemId) || !binding.CanPlant(id, data)))
            {
                Game1.showRedMessage(L.T("ui.abnormal-seed-mismatched-source-or-incompatible"));
                return false;
            }

            bool planted;
            var previous = plantingItem;
            plantingItem = seed;
            try { planted = dirt.plant(id, who, false); }
            finally { plantingItem = previous; }
            if (planted && dirt.crop is Crop crop && TryGetSeedId(crop, out string resolved))
            {
                // 混合种子由游戏先解析为实际作物。
                string initial = data ?? binding.Initial(resolved);
                string? variant = shopVariants.RollReward(initial,
                    data == null && (id is "770" or "MixedFlowerSeeds"),
                    settings.RewardSeedVariantChance.GetValueOrDefault(), Random.Shared);
                crop.modData[GenomeKey] = variant ?? initial;
                IdentifyForUproot(crop);
                if (data != null) crop.modData[FamilyKey] = FamilyOf(seed);
                else if (variant != null) crop.modData[FamilyKey] = Archive("混合种子变异", variant, false, "");
                else crop.modData[FamilyKey] = InitialFamily(initial);
                if (experimental) crop.modData[SeedlingKey] = LoadResearch(who)?.Path == "育种" ? "breeder" : "normal";
                if (Protected(seed)) crop.modData[ProtectionKey] = "1";
                crop.modData[OriginKey] = variant != null || IsFixed(seed) || seed.modData.ContainsKey(LabelKey)
                    ? "fixed" : "initial";
                if (TryGetMother(crop, out var plantedGenome)) Tint(crop, plantedGenome);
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
        bool experimental = crop.modData.TryGetValue(SeedlingKey, out var transplant);
        if (growth <= 0 && !experimental)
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
        if (experimental) target = settings.TransplantDays(target, transplant == "breeder");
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
            log.LogOnce(L.T("ui.damaged-or-incompatible-data-for-mutation", id), LogLevel.Warn);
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
            {
                if (TryGetSeedId(__instance, out _)) IdentifyForUproot(__instance);
                Prepare(__instance);
            }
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
                throw new InvalidOperationException(L.T("ui.could-not-locate-the-unique-harvest"));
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
                if (item is StardewValley.Objects.ColoredObject colored && binding.TryDecode(result, out var product)
                    && GeneticsService.BlueFraction(product) is double blue)
                    colored.color.Value = Pigment(blue);
                item.modData[GenomeKey] = result;
                item.modData[OriginKey] = CropOrigin(crop, result);
                HarvestFamily(item, crop, result);
                if (crop.modData.ContainsKey(ProtectionKey)) item.modData[ProtectionKey] = "1";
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

            DeliverSeed(crop, x, y, junimo);
            int count = genetics.RollExtraYield(mother);
            for (int i = 0; i < count; i++)
            {
                var bonus = first.getOne();
                bonus.Quality = first.Quality;
                bonus.modData[GenomeKey] = crop.modData[GenomeKey];
                SetLine(bonus, CropFamily(crop));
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
