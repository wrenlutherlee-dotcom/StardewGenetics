using System.Reflection;
using System.Text;
using HarmonyLib;
using StardewGenetics.Persistence;
using StardewValley;
using StardewValley.Menus;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private static ModConfig settings = null!;
    private static GeneticDisplay display = null!;

    private static string CropName(string source)
    {
        if (!Crop.TryGetData(source,out var crop) || string.IsNullOrWhiteSpace(crop.HarvestItemId))
            return L.T("ui.crop-unknown");
        string id = crop.HarvestItemId;
        var name = ItemRegistry.GetData(id.StartsWith('(') ? id : "(O)" + id)?.DisplayName;
        if (string.IsNullOrWhiteSpace(name)) return L.T("ui.crop-unknown");
        // 无性繁殖作物可能直接使用种子物品作为收获物；仅修正植株显示名称。
        if (name.EndsWith("种子", StringComparison.Ordinal) && name.Length > 2)
            return name[..^2].TrimEnd();
        if (name.EndsWith(" Seeds", StringComparison.OrdinalIgnoreCase))
            return name[..^6].TrimEnd();
        if (name.EndsWith(" Seed", StringComparison.OrdinalIgnoreCase))
            return name[..^5].TrimEnd();
        return name;
    }

    private static void RegisterPlantTooltip(ModEntry mod)
    {
        string? lastJournal = null;
        BreedingJournal? journal = null;
        mod.Helper.Events.Display.RenderedHud += (_,e) =>
        {
            if (!StardewModdingAPI.Context.IsPlayerFree || !mod.Helper.Input.IsDown(StardewModdingAPI.SButton.LeftShift) ||
                Plant(Game1.currentLocation,mod.Helper.Input.GetCursorPosition().Tile) is not Crop plant ||
                plant.dead.Value || !TryGetSeedId(plant,out string source)) return;
            plant.modData.TryGetValue(GenomeKey,out string stored);
            if (!Crop.TryGetData(source,out var crop)) return;
            plant.modData.TryGetValue(FamilyKey,out string family);
            Game1.player.modData.TryGetValue(JournalKey,out string raw);
            if (lastJournal != raw)
            {
                journal = BreedingJournal.Read(raw);
                lastJournal = raw;
            }
            string text = display.DescribePlant(binding,stored,source,crop.RegrowDays > 0,ViewLevel,
                CropName(source),family,journal);
            if (text.Length > 0) IClickableMenu.drawHoverText(e.SpriteBatch,text,Game1.smallFont);
        };
    }

    private static string? cachedProgress;
    private static int cachedLevel;
    private static int ViewLevel
    {
        get
        {
            if (!StardewModdingAPI.Context.IsWorldReady || !Game1.player.modData.TryGetValue(ResearchKey, out var raw)) return 0;
            if (raw != cachedProgress)
            {
                cachedLevel = LoadResearch(Game1.player)?.Level ?? 0;
                cachedProgress = raw;
            }
            return cachedLevel;
        }
    }

    // 两个原版入口最终都调用 StringBuilder 重载。替换本次参数，避免污染原版缓存。
    [HarmonyPatch]
    private static class TooltipPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.GetDeclaredMethods(typeof(IClickableMenu)).Single(m =>
                m.Name == "drawHoverText" && m.GetParameters().ElementAtOrDefault(1)?.ParameterType == typeof(StringBuilder)
                && m.GetParameters().Any(p => p.Name == "hoveredItem"));

        private static string? lastData;
        private static int lastLevel;
        private static bool lastGamete;
        private static bool lastAbnormal;
        private static string lastInfo = "";

        private static string? lastFamily, lastRecord;
        private static string familyInfo = "";

        internal static void ClearCache() => lastData = lastFamily = lastRecord = null;

        private static void Prefix(ref StringBuilder text, Item? hoveredItem)
        {
            if (hoveredItem == null || (!settings.ShowGenotype && !settings.ShowPhenotype))
                return;
            // 只隐藏货架上的商品，保留玩家背包和成交后手持物的信息。
            if (Game1.activeClickableMenu is ShopMenu shop &&
                shop.forSale.Any(stock => ReferenceEquals(stock, hoveredItem)))
                return;

            bool isGamete = hoveredItem.ItemId == GameteId;
            string? data = hoveredItem.modData.TryGetValue(isGamete ? GameteKey : GenomeKey, out string stored)
                ? stored : InitialFor(hoveredItem);
            if (data == null) return;

            bool abnormal = hoveredItem.ItemId == AbnormalId;
            int level = ViewLevel;
            if (isGamete && level < settings.Required("Extract")) return;
            if (lastLevel != level || data != lastData || isGamete != lastGamete || abnormal != lastAbnormal)
            {
                lastInfo = "";
                if (isGamete)
                {
                    lastInfo = DescribeGamete(hoveredItem);
                }
                else if (binding.TryDecode(data, out var genome))
                {
                    lastInfo = display.Describe(genome, Crop.TryGetData(genome.SourceId, out var crop) && crop.RegrowDays > 0, level);
                    if (abnormal && genetics.CanSeedGerminate(genome))
                        lastInfo = (settings.Visible(GeneticInfo.Genotype,level) ? lastInfo.Split('\n')[0] + "\n" : "") +
                            L.T("ui.nonviable-seed-original-cause-unavailable-under");
                }
                lastLevel = level;
                lastData = data;
                lastGamete = isGamete;
                lastAbnormal = abnormal;
            }
            if (lastInfo.Length > 0)
                text = new StringBuilder().Append(text).Append('\n').Append(lastInfo);
            if (settings.Visible(GeneticInfo.Pedigree,level) && Line(hoveredItem) is string id && StardewModdingAPI.Context.IsWorldReady)
            {
                Game1.getFarm().modData.TryGetValue(NodePrefix + id, out var record);
                if (id != lastFamily || record != lastRecord)
                {
                    familyInfo = settings.Visible(GeneticInfo.MutationDetails,level)
                        ? FamilyNode.Describe(id, record) : L.T("ui.info-family",id[..Math.Min(6,id.Length)]);
                    lastFamily = id;
                    lastRecord = record;
                }
                text = new StringBuilder().Append(text).Append(L.T("ui.npedigree")).Append(familyInfo);
                if (Protected(hoveredItem)) text.Append(L.T("ui.protected"));
            }
        }
    }
}
