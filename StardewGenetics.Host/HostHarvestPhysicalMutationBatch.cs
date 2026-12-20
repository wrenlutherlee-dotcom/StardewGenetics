namespace StardewGenetics.Host;

/// <summary>收获实体批次：先逐槽写入产物，最后修改 Crop 生命周期；失败时逆序补偿。</summary>
internal sealed record HostHarvestPhysicalMutation(
    Func<bool> ApplyCrop,
    Func<bool> RollbackCrop,
    IReadOnlyList<HostSlotMutation> Outputs);

/// <summary>将 Crop 与全部产物作为同一可补偿批次执行；无法证明完整恢复则要求隔离。</summary>
internal static class HostHarvestPhysicalMutationBatch
{
    /// <summary>统一执行已准备的普通与遗传产物；在触碰任何槽位前预检全部输出，Crop 变更前后复核。</summary>
    internal static PlayerSlotWriteStatus ApplyPrepared<T>(
        IReadOnlyList<HostExactEmptySlotWrite<T>> outputs,
        Func<bool> applyCrop,Func<bool> rollbackCrop) where T:class
    {
        if(outputs==null||outputs.Count==0||applyCrop==null||rollbackCrop==null)
            return PlayerSlotWriteStatus.Rejected;
        var prepared=outputs.ToArray();
        try
        {
            if(prepared.Any(output=>output==null||!output.IsReady())||
                prepared.Distinct().Count()!=prepared.Length)
                return PlayerSlotWriteStatus.Rejected;
        }
        catch{return PlayerSlotWriteStatus.Rejected;}

        bool cropAttempted=false;
        bool ApplyCrop()
        {
            if(!prepared.All(output=>output.IsApplied()))return false;
            cropAttempted=true;
            return applyCrop()&&prepared.All(output=>output.IsApplied());
        }
        bool RollbackCrop()=>!cropAttempted||rollbackCrop();
        return Apply(new HostHarvestPhysicalMutation(ApplyCrop,RollbackCrop,
            prepared.Select(output=>output.Mutation).ToArray()));
    }

    /// <summary>统一执行空槽/地面/容器/兼容堆叠合并等异构已准备输出，然后原子写入 Crop 变更。</summary>
    internal static PlayerSlotWriteStatus ApplyPreparedWrites(
        IReadOnlyList<IHostHarvestPreparedWrite> outputs,
        Func<bool> applyCrop,Func<bool> rollbackCrop)
    {
        if(outputs==null||outputs.Count==0||applyCrop==null||rollbackCrop==null)
            return PlayerSlotWriteStatus.Rejected;
        var prepared=outputs.ToArray();
        try
        {
            if(prepared.Any(output=>output==null||!output.IsReady())||
                prepared.Distinct().Count()!=prepared.Length)
                return PlayerSlotWriteStatus.Rejected;
        }
        catch{return PlayerSlotWriteStatus.Rejected;}

        bool cropAttempted=false;
        bool ApplyCrop()
        {
            if(!prepared.All(output=>output.IsApplied()))return false;
            cropAttempted=true;
            return applyCrop()&&prepared.All(output=>output.IsApplied());
        }
        bool RollbackCrop()=>!cropAttempted||rollbackCrop();
        return Apply(new HostHarvestPhysicalMutation(ApplyCrop,RollbackCrop,
            prepared.Select(output=>output.Mutation).ToArray()));
    }

    internal static PlayerSlotWriteStatus Apply(HostHarvestPhysicalMutation mutation)
    {
        if(mutation==null||mutation.ApplyCrop==null||mutation.RollbackCrop==null||
            mutation.Outputs==null||mutation.Outputs.Count==0||
            mutation.Outputs.Any(output=>output==null||output.Apply==null||output.Rollback==null))
            return PlayerSlotWriteStatus.Rejected;

        var mutations=new List<HostSlotMutation>(mutation.Outputs.Count+1);
        mutations.AddRange(mutation.Outputs);
        mutations.Add(new(mutation.ApplyCrop,mutation.RollbackCrop));
        return HostSlotMutationBatch.Apply(mutations);
    }
}
