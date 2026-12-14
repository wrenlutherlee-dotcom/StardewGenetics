namespace StardewGenetics.Core.Integration;

/// <summary>将已映射的未绑定实体材料登记为遗传库存批次；不创建遗传记录。</summary>
public static class FounderInventoryPlan
{
    /// <summary>
    /// 为一个已观察到的未绑定物品创建登记计划。
    /// 必须提供明确物种映射、原始实体指纹和完整数量；不允许把空槽当作实体材料。
    /// </summary>
    public static GeneticInventoryPlan? Register(
        string transactionId,
        GeneticInventorySnapshot snapshot,
        ObservedInventorySlot observed,
        string materialId)
    {
        if(!GeneticInventoryValidation.Valid(snapshot)||observed==null||
            string.IsNullOrWhiteSpace(transactionId)||string.IsNullOrWhiteSpace(materialId)||
            observed.Address==null||observed.Address.AdapterId!=snapshot.AdapterId||
            observed.Binding!=null||!observed.RequireSpeciesMapping||
            observed.CarrierDefinitionId!=null||string.IsNullOrWhiteSpace(observed.SpeciesId)||
            observed.Quantity<=0||string.IsNullOrWhiteSpace(observed.PhysicalFingerprint)||
            snapshot.Slots.Any(slot=>slot.Address==observed.Address||slot.MaterialId==materialId))
            return null;

        var after=new GeneticInventorySlot(observed.Address,materialId,observed.Quantity);
        var plan=new GeneticInventoryPlan(transactionId,snapshot.AdapterId,snapshot.Revision,
            Array.AsReadOnly(new[]{new InventorySlotChange(observed.Address,null,after)}));
        return GeneticInventoryValidation.TryProject(snapshot,plan,out _)?plan:null;
    }
}
