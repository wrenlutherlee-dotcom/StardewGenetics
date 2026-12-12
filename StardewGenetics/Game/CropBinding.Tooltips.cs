using System.Reflection;
using System.Text;
using HarmonyLib;
using StardewValley;
using StardewValley.Menus;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private static ModConfig settings = null!;
    private static GeneticDisplay display = null!;

    // 两个原版入口最终都调用 StringBuilder 重载。替换本次参数，避免污染原版缓存。
    [HarmonyPatch]
    private static class TooltipPatch
    {
        private static MethodBase TargetMethod() =>
            AccessTools.GetDeclaredMethods(typeof(IClickableMenu)).Single(m =>
                m.Name == "drawHoverText" && m.GetParameters().ElementAtOrDefault(1)?.ParameterType == typeof(StringBuilder)
                && m.GetParameters().Any(p => p.Name == "hoveredItem"));

        private static string? lastData;
        private static bool lastGamete;
        private static string lastInfo = "";

        internal static void ClearCache() => lastData = null;

        private static void Prefix(ref StringBuilder text, Item? hoveredItem)
        {
            if (hoveredItem == null || (!settings.ShowGenotype && !settings.ShowPhenotype))
                return;

            bool isGamete = hoveredItem.ItemId == GameteId;
            if (!hoveredItem.modData.TryGetValue(isGamete ? GameteKey : GenomeKey, out string data))
                return;

            if (data != lastData || isGamete != lastGamete)
            {
                lastInfo = "";
                if (isGamete)
                {
                    lastInfo = DescribeGamete(hoveredItem);
                }
                else if (binding.TryDecode(data, out var genome))
                    lastInfo = display.Describe(genome, Crop.TryGetData(genome.SourceId, out var crop) && crop.RegrowDays > 0);
                lastData = data;
                lastGamete = isGamete;
            }
            if (lastInfo.Length > 0)
                text = new StringBuilder().Append(text).Append('\n').Append(lastInfo);
        }
    }
}
