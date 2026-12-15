namespace StardewGenetics.Host;

/// <summary>收获实体批次：先提交 Crop 生命周期，再逐槽写入独立产物；失败时逆序补偿。</summary>
internal sealed record HostHarvestPhysicalMutation(
    Func<bool> ApplyCrop,
    Func<bool> RollbackCrop,
    IReadOnlyList<HostSlotMutation> Outputs);

/// <summary>将 Crop 与全部产物作为同一可补偿批次执行；无法证明完整恢复则要求隔离。</summary>
internal static class HostHarvestPhysicalMutationBatch
{
    internal static PlayerSlotWriteStatus Apply(HostHarvestPhysicalMutation mutation)
    {
        if(mutation==null||mutation.ApplyCrop==null||mutation.RollbackCrop==null||
            mutation.Outputs==null||mutation.Outputs.Count==0||
            mutation.Outputs.Any(output=>output==null||output.Apply==null||output.Rollback==null))
            return PlayerSlotWriteStatus.Rejected;

        var mutations=new List<HostSlotMutation>(mutation.Outputs.Count+1)
        {
            new(mutation.ApplyCrop,mutation.RollbackCrop)
        };
        mutations.AddRange(mutation.Outputs);
        return HostSlotMutationBatch.Apply(mutations);
    }
}
