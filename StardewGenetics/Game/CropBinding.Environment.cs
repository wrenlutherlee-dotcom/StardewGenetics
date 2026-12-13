using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Microsoft.Xna.Framework;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewValley;
using StardewValley.TerrainFeatures;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    [ThreadStatic] private static Item? plantingItem;

    private static Color Pigment(double blue) =>
        Color.Lerp(new Color(248, 85, 105), new Color(88, 119, 255), (float)blue);

    private static void Tint(Crop crop, GenomeData genome)
    {
        if (GeneticsService.BlueFraction(genome) is double blue && crop.programColored.Value)
            crop.tintColor.Value = Pigment(blue);
    }

    [HarmonyPatch(typeof(Crop), nameof(Crop.IsInSeason), new[] { typeof(GameLocation) })]
    private static class SeasonalSurvival
    {
        private static void Postfix(Crop __instance, GameLocation __0, ref bool __result)
        {
            if (!__result && __0.GetSeason() is Season.Summer or Season.Winter && TryGetMother(__instance, out var genome))
                __result = genetics.ResistsSeason(genome, __0.GetSeason() == Season.Winter, false);
        }
    }

    [HarmonyPatch]
    private static class SeasonalPlanting
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(HoeDirt), nameof(HoeDirt.plant));
            yield return AccessTools.Method(typeof(HoeDirt), nameof(HoeDirt.canPlantThisSeedHere));
        }

        // 只扩展季节列表的判断，保留地图、土壤和占用限制。
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var contains = AccessTools.Method(typeof(List<Season>), nameof(List<Season>.Contains));
            foreach (var instruction in instructions)
            {
                if (!instruction.Calls(contains))
                {
                    yield return instruction;
                    continue;
                }
                yield return new CodeInstruction(OpCodes.Ldarg_1).MoveLabelsFrom(instruction);
                yield return new CodeInstruction(__originalMethod.Name == nameof(HoeDirt.plant) ? OpCodes.Ldc_I4_0 : OpCodes.Ldc_I4_1);
                yield return CodeInstruction.Call(typeof(SeasonalPlanting), nameof(Allowed));
            }
        }

        private static bool Allowed(List<Season> seasons, Season season, string id, bool preview)
        {
            if (seasons.Contains(season)) return true;
            var seed = plantingItem ?? (preview ? Game1.player?.CurrentItem : null);
            return season is Season.Summer or Season.Winter && seed != null &&
                (seed.ItemId == id || seed.ItemId == SeedlingId) &&
                seed.modData.TryGetValue(GenomeKey, out var data) && binding.CanPlant(id, data) &&
                binding.TryDecodeViable(data, out var genome) && genetics.ResistsSeason(genome, season == Season.Winter, true);
        }
    }

    [HarmonyPatch(typeof(Crop), nameof(Crop.newDay))]
    private static class WaterReserve
    {
        private const string DryKey = "StardewGenetics.Core/DrySince";

        private static void Prefix(Crop __instance, ref int __0)
        {
            if (__instance.dead.Value || !TryGetMother(__instance, out var genome)) return;
            Tint(__instance, genome);
            int limit = GeneticsService.DryDays(genome);
            if (limit == 0) return;
            var data = __instance.modData;
            if (__0 == 1)
            {
                data.Remove(DryKey);
                return;
            }
            // 保存断水首日，同一天多次检查或读档不会多扣额度。
            int today = Game1.Date.TotalDays;
            if (!data.TryGetValue(DryKey, out var raw) || !int.TryParse(raw, out var start) || start > today)
            {
                start = today;
                data[DryKey] = today.ToString();
            }
            if (today - start < limit) __0 = 1;
        }
    }
}
