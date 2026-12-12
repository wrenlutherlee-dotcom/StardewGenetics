using HarmonyLib;
using StardewGenetics.Core;
using SObject = StardewValley.Object;

namespace StardewGenetics.Game;

internal static partial class CropBinding
{
    private static int ProductEffect(SObject item, int original, string locus)
    {
        if (original <= 0 || !item.modData.ContainsKey(GenomeKey) || !ReadHarvest(item, out var product)
            || !product.Genes.ContainsKey(locus))
            return original;
        var traits = genetics.GetCropTraits(product);
        return CropTraits.Boost(original, locus switch
        {
            "Value" => traits.Value,
            "Nutrition" => traits.Nutrition,
            "Healing" => traits.Healing,
            _ => 0
        });
    }

    [HarmonyPatch(typeof(SObject), nameof(SObject.sellToStorePrice))]
    private static class ProductPricePatch
    {
        private static void Postfix(SObject __instance, ref int __result) =>
            __result = ProductEffect(__instance, __result, "Value");
    }

    [HarmonyPatch(typeof(SObject), nameof(SObject.staminaRecoveredOnConsumption))]
    private static class NutritionPatch
    {
        private static void Postfix(SObject __instance, ref int __result) =>
            __result = ProductEffect(__instance, __result, "Nutrition");
    }

    [HarmonyPatch(typeof(SObject), nameof(SObject.healthRecoveredOnConsumption))]
    private static class HealingPatch
    {
        private static void Postfix(SObject __instance, ref int __result) =>
            __result = ProductEffect(__instance, __result, "Healing");
    }
}
