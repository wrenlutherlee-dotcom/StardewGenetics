namespace StardewGenetics.Host;

/// <summary>收获实体批次：先提交 Crop 生命周期，再写入独立产物槽；失败时逆序补偿。</summary>
internal sealed record HostHarvestPhysicalMutation(
    Func<bool> ApplyCrop,
    Func<bool> RollbackCrop,
    Func<bool> ApplyOutput,
    Func<bool> RollbackOutput);

/// <summary>将 Crop 与产物作为同一可补偿批次执行；任何无法证明的回滚都要求恢复隔离。</summary>
internal static class HostHarvestPhysicalMutationBatch
{
    internal static PlayerSlotWriteStatus Apply(HostHarvestPhysicalMutation mutation)
    {
        if(mutation==null||mutation.ApplyCrop==null||mutation.RollbackCrop==null||
            mutation.ApplyOutput==null||mutation.RollbackOutput==null)
            return PlayerSlotWriteStatus.Rejected;

        return HostSlotMutationBatch.Apply(new[]
        {
            new HostSlotMutation(mutation.ApplyCrop,mutation.RollbackCrop),
            new HostSlotMutation(mutation.ApplyOutput,mutation.RollbackOutput)
        });
    }
}
