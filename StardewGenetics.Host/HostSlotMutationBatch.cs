using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

internal enum PlayerSlotWriteStatus { Applied, Rejected, RecoveryRequired }

/// <summary>单个真实库存槽位的应用与精确补偿动作。</summary>
internal sealed record HostSlotMutation(Func<bool> Apply,Func<bool> Rollback);

/// <summary>批量应用主机槽位变更；失败时按逆序补偿，无法证明完整恢复则要求隔离。</summary>
internal static class HostSlotMutationBatch
{
    internal static PlayerSlotWriteStatus Apply(IReadOnlyList<HostSlotMutation> mutations)
    {
        if(mutations==null||mutations.Count==0||mutations.Any(m=>m==null||m.Apply==null||m.Rollback==null))
            return PlayerSlotWriteStatus.Rejected;

        var attempted=new List<HostSlotMutation>();
        try
        {
            foreach(var mutation in mutations)
            {
                // 在调用前登记：即使动作中途抛异常，也必须尝试精确补偿。
                attempted.Add(mutation);
                if(!mutation.Apply())throw new InvalidOperationException("Host slot mutation rejected.");
            }
            return PlayerSlotWriteStatus.Applied;
        }
        catch
        {
            bool restored=true;
            foreach(var mutation in attempted.AsEnumerable().Reverse())
            {
                try{if(!mutation.Rollback())restored=false;}
                catch{restored=false;}
            }
            return restored?PlayerSlotWriteStatus.Rejected:PlayerSlotWriteStatus.RecoveryRequired;
        }
    }
}

/// <summary>联合事务执行门禁；将不确定结果与异常统一转为本会话写入隔离。</summary>
internal sealed class HostTransactionExecutionGate
{
    private bool executing;
    private bool blocked;
    private bool completedHere;

    internal bool IsBlocked=>blocked;
    internal bool IsExecuting=>executing;

    internal JointCommitStatus Execute(bool sessionCanBegin,Func<bool> hasPendingIntent,
        Func<bool> pendingCheckpointMatches,Func<JointCommitStatus> operation,
        Func<bool> committedCheckpointMatches,Action blockSession)
    {
        if(blocked||executing||!sessionCanBegin)return JointCommitStatus.RecoveryRequired;
        executing=true;
        try
        {
            if(hasPendingIntent()&&(!completedHere||!pendingCheckpointMatches()))
            {
                Block(blockSession);
                return JointCommitStatus.RecoveryRequired;
            }

            var result=operation();
            if(result==JointCommitStatus.Committed)
            {
                completedHere=true;
                if(!committedCheckpointMatches())
                {
                    Block(blockSession);
                    return JointCommitStatus.RecoveryRequired;
                }
            }
            if(result==JointCommitStatus.RecoveryRequired)Block(blockSession);
            return result;
        }
        catch
        {
            Block(blockSession);
            throw;
        }
        finally{executing=false;}
    }

    private void Block(Action blockSession)
    {
        blocked=true;
        blockSession();
    }
}


/// <summary>联合恢复执行器：固定动作集合，逐项复核授权和状态，不清理日志。</summary>
internal static class HostJointCompensationBatch
{
    internal sealed record Step(Func<bool> Revalidate,Func<bool> Restore);
    /// <summary>将库存逆向变更转换为精确槽位补偿；写入前后均验证实体状态。</summary>
    internal static Step CreateInventoryStep(InventorySlotChange change,
        Func<InventoryAddress,GeneticInventorySlot?> readSlot,
        Func<InventoryAddress,GeneticInventorySlot?,bool> writeSlot,
        Func<InventoryAddress,bool> addressExists)
    {
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(readSlot);
        ArgumentNullException.ThrowIfNull(writeSlot);
        ArgumentNullException.ThrowIfNull(addressExists);
        bool Matches(GeneticInventorySlot? expected)=>
            addressExists(change.Address)&&readSlot(change.Address)==expected;
        // 补偿可能在进程中断后重放：目标前态已经存在时视为完成，绝不再次写入。
        return new Step(
            ()=>Matches(change.Before)||Matches(change.After),
            ()=>Matches(change.After)||
                (Matches(change.Before)&&writeSlot(change.Address,change.After)&&Matches(change.After)));
    }

    internal static bool Apply(IReadOnlyList<Step> steps,Func<bool> authorize,
        Func<bool> verifyRestored,Action quarantine)
    {
        ArgumentNullException.ThrowIfNull(quarantine);
        if(steps==null||authorize==null||verifyRestored==null)return false;
        bool success=false;
        bool attempted=false;
        try
        {
            var batch=steps.ToArray();
            if(batch.Length==0||batch.Any(x=>x==null||x.Revalidate==null||x.Restore==null)||
                !authorize()||batch.Any(x=>!x.Revalidate()))
                return false;
            foreach(var step in batch)
            {
                if(!authorize()||!step.Revalidate()||!authorize())return false;
                attempted=true;
                if(!step.Restore())return false;
            }
            success=authorize()&&verifyRestored()&&authorize();
            return success;
        }
        catch
        {
            // 即使预检异常，也不再信任本次恢复会话。
            attempted=true;
            throw;
        }
        finally
        {
            if(attempted&&!success)quarantine();
        }
    }
}
