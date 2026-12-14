using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>可单测的空植株槽位证据；空材料地址本身不等于可种植的 HoeDirt。</summary>
internal sealed record HostPlantingSlotEvidence(
    InventoryAddress Address,
    string SpeciesId,
    string SeedObjectId,
    string SeedFingerprint,
    int SeedQuantity,
    string DirtFingerprint,
    bool TerrainFeatureExists,
    bool IsHoeDirt,
    bool HasCrop,
    bool CanPlant);

internal static class HostPlantingSlotGuard
{
    internal static bool IsValid(HostPlantingSlotEvidence? evidence)
        =>evidence!=null&&HostPlantSlotAddress.TryParse(evidence.Address,out _,out _,out _)&&
            !string.IsNullOrWhiteSpace(evidence.SpeciesId)&&
            !string.IsNullOrWhiteSpace(evidence.SeedObjectId)&&
            !string.IsNullOrWhiteSpace(evidence.SeedFingerprint)&&
            evidence.SeedQuantity>0&&
            !string.IsNullOrWhiteSpace(evidence.DirtFingerprint)&&
            evidence.TerrainFeatureExists&&evidence.IsHoeDirt&&
            !evidence.HasCrop&&evidence.CanPlant;

    /// <summary>提交前必须重新取得证据；任一身份、指纹或可种植条件变化均拒绝。</summary>
    internal static bool Matches(HostPlantingSlotEvidence? expected,
        HostPlantingSlotEvidence? actual)
        =>IsValid(expected)&&IsValid(actual)&&
            expected!.Address==actual!.Address&&
            expected.SpeciesId==actual.SpeciesId&&
            expected.SeedObjectId==actual.SeedObjectId&&
            expected.SeedFingerprint==actual.SeedFingerprint&&
            expected.SeedQuantity==actual.SeedQuantity&&
            expected.DirtFingerprint==actual.DirtFingerprint;
}