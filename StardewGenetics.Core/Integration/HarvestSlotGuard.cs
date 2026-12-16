namespace StardewGenetics.Core.Integration;

/// <summary>宿主收获预检的无游戏依赖证据。</summary>
public sealed record HarvestSlotEvidence(
    InventoryAddress PlantAddress,
    InventoryAddress OutputAddress,
    string SaveId,
    string MaterialId,
    string SpeciesId,
    string SeedObjectId,
    string HarvestObjectId,
    string CropBinding,
    string CropFingerprint,
    long MaturityCycle,
    int OutputSlot,
    bool IsMainPlayer,
    bool IsLoadedLocation,
    bool IsCurrentLocation,
    bool IsHoeDirt,
    bool IsExactCrop,
    bool IsMature,
    bool IsLiving,
    bool IsGrabRoute,
    bool HasNoJunimoHarvester,
    bool IsNotForcedScytheHarvest,
    bool HasValidPlantMapping,
    bool HasValidHarvestMapping,
    bool OutputSlotIsEmpty)
{
    /// <summary>原版镰刀收获路径，不包含强制镰刀收获。</summary>
    public bool IsScytheRoute {get;init;}

    /// <summary>同一次收获中除首件外的其他预留空槽。</summary>
    public IReadOnlyList<InventoryAddress> AdditionalOutputAddresses { get; init; }
        = Array.Empty<InventoryAddress>();
}

/// <summary>验证并比较一次收获预检的全部身份与实体证据。</summary>
public static class HarvestSlotGuard
{
    /// <summary>拒绝任何身份、位置、成熟状态或输出槽证据不完整的收获请求。</summary>
    public static bool IsValid(HarvestSlotEvidence? evidence)
        =>evidence!=null&&evidence.PlantAddress!=null&&evidence.OutputAddress!=null&&
            evidence.PlantAddress!=evidence.OutputAddress&&
            evidence.PlantAddress.AdapterId==evidence.OutputAddress.AdapterId&&
            evidence.AdditionalOutputAddresses!=null&&
            evidence.AdditionalOutputAddresses.All(address=>address!=null&&
                address.AdapterId==evidence.OutputAddress.AdapterId&&address!=evidence.PlantAddress)&&
            evidence.AdditionalOutputAddresses.Append(evidence.OutputAddress)
                .Distinct().Count()==evidence.AdditionalOutputAddresses.Count+1&&
            !string.IsNullOrWhiteSpace(evidence.SaveId)&&
            !string.IsNullOrWhiteSpace(evidence.MaterialId)&&
            !string.IsNullOrWhiteSpace(evidence.SpeciesId)&&
            !string.IsNullOrWhiteSpace(evidence.SeedObjectId)&&
            !string.IsNullOrWhiteSpace(evidence.HarvestObjectId)&&
            !string.IsNullOrWhiteSpace(evidence.CropBinding)&&
            !string.IsNullOrWhiteSpace(evidence.CropFingerprint)&&
            evidence.MaturityCycle>=0&&evidence.OutputSlot>=0&&
            evidence.IsMainPlayer&&evidence.IsLoadedLocation&&
            evidence.IsCurrentLocation&&evidence.IsHoeDirt&&
            evidence.IsExactCrop&&evidence.IsMature&&evidence.IsLiving&&
            (evidence.IsGrabRoute!=evidence.IsScytheRoute)&&evidence.HasNoJunimoHarvester&&
            evidence.IsNotForcedScytheHarvest&&
            evidence.HasValidPlantMapping&&evidence.HasValidHarvestMapping&&
            evidence.OutputSlotIsEmpty;

    /// <summary>实体写入前重新取得证据；任何变化均使原预检失效。</summary>
    public static bool Matches(HarvestSlotEvidence? expected,HarvestSlotEvidence? actual)
        =>IsValid(expected)&&IsValid(actual)&&
            expected!.PlantAddress==actual!.PlantAddress&&
            expected.OutputAddress==actual.OutputAddress&&
            expected.AdditionalOutputAddresses.SequenceEqual(actual.AdditionalOutputAddresses)&&
            expected.SaveId==actual.SaveId&&
            expected.MaterialId==actual.MaterialId&&
            expected.SpeciesId==actual.SpeciesId&&
            expected.SeedObjectId==actual.SeedObjectId&&
            expected.HarvestObjectId==actual.HarvestObjectId&&
            expected.CropBinding==actual.CropBinding&&
            expected.CropFingerprint==actual.CropFingerprint&&
            expected.MaturityCycle==actual.MaturityCycle&&
            expected.OutputSlot==actual.OutputSlot&&
            expected.IsGrabRoute==actual.IsGrabRoute&&expected.IsScytheRoute==actual.IsScytheRoute;
}
