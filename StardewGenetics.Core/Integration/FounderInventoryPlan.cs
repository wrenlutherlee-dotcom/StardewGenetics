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
        return RegisterMany(transactionId,snapshot,new[]{(observed,materialId)});
    }

    /// <summary>在同一个只读库存边界批量登记已存在的明确映射实体；不创建或覆盖物理物品。</summary>
    public static GeneticInventoryPlan? RegisterMany(
        string transactionId,GeneticInventorySnapshot snapshot,
        IReadOnlyList<(ObservedInventorySlot Observed,string MaterialId)> candidates)
    {
        if(!GeneticInventoryValidation.Valid(snapshot)||string.IsNullOrWhiteSpace(transactionId)||
            candidates==null||candidates.Count==0)return null;
        var addresses=snapshot.Slots.Select(slot=>slot.Address).ToHashSet();
        var ids=snapshot.Slots.Select(slot=>slot.MaterialId).ToHashSet(StringComparer.Ordinal);
        var changes=new List<InventorySlotChange>(candidates.Count);
        foreach(var (observed,materialId) in candidates)
        {
            if(observed==null||string.IsNullOrWhiteSpace(materialId)||observed.Address==null||
                observed.Address.AdapterId!=snapshot.AdapterId||observed.Binding!=null||
                observed.InheritanceCarrierBinding!=null||!observed.RequireSpeciesMapping||
                observed.CarrierDefinitionId!=null||string.IsNullOrWhiteSpace(observed.SpeciesId)||
                observed.Quantity<=0||string.IsNullOrWhiteSpace(observed.PhysicalFingerprint)||
                !addresses.Add(observed.Address)||!ids.Add(materialId))
                return null;
            changes.Add(new InventorySlotChange(observed.Address,null,
                new GeneticInventorySlot(observed.Address,materialId,observed.Quantity)));
        }
        var plan=new GeneticInventoryPlan(transactionId,snapshot.AdapterId,snapshot.Revision,changes.AsReadOnly());
        return GeneticInventoryValidation.TryProject(snapshot,plan,out _)?plan:null;
    }
}
