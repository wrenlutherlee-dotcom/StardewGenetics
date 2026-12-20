using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

internal enum PlayerSlotWriteStatus { Applied, Rejected, RecoveryRequired }

/// <summary>单个真实库存槽位的应用与精确补偿动作。</summary>
internal sealed record HostSlotMutation(Func<bool> Apply,Func<bool> Rollback);

/// <summary>已预留空槽的一次物理写入；仅补偿实际尝试写入的同一实体，不覆盖其他物品。</summary>
internal interface IHostHarvestPreparedWrite
{
    bool IsReady();
    bool IsApplied();
    HostSlotMutation Mutation {get;}
}

internal sealed class HostExactEmptySlotWrite<T> : IHostHarvestPreparedWrite where T:class
{
    private readonly T item;
    private readonly Func<bool> available;
    private readonly Func<T?> read;
    private readonly Action<T?> write;
    private readonly Func<T,bool> matches;
    private readonly Func<bool> canApply;
    private bool attempted;
    private bool applied;
    private bool restored;

    internal HostExactEmptySlotWrite(T item,Func<bool> available,Func<T?> read,
        Action<T?> write,Func<T,bool> matches,Func<bool> canApply)
    {
        this.item=item??throw new ArgumentNullException(nameof(item));
        this.available=available??throw new ArgumentNullException(nameof(available));
        this.read=read??throw new ArgumentNullException(nameof(read));
        this.write=write??throw new ArgumentNullException(nameof(write));
        this.matches=matches??throw new ArgumentNullException(nameof(matches));
        this.canApply=canApply??throw new ArgumentNullException(nameof(canApply));
    }

    /// <summary>保留定长列表空槽或动态容器末尾；逆向写入精确恢复原列表长度。</summary>
    internal static HostExactEmptySlotWrite<T>? ReserveList(T item,IList<T> slots,int index,
        bool allowAppend,Func<bool> available,Func<T,bool> matches)
    {
        if(item==null||slots==null||index<0||index>slots.Count||
            (index==slots.Count&&!allowAppend))return null;
        int count=slots.Count;
        bool append=index==count,appendAttempted=false;
        bool Available()=>available()&&(slots.Count==count||appendAttempted&&slots.Count==count+1);
        T? Read()=>index<slots.Count?slots[index]:null;
        void Write(T? value)
        {
            if(append&&value!=null&&slots.Count==count)
            {
                appendAttempted=true;
                slots.Add(value);
            }
            else if(append&&value==null&&slots.Count==count+1)slots.RemoveAt(index);
            else slots[index]=value!;
        }
        var reservation=new HostExactEmptySlotWrite<T>(item,Available,Read,Write,matches,()=>true);
        return reservation.IsReady()?reservation:null;
    }

    internal bool IsReady()=>!attempted&&available()&&canApply()&&read()==null&&matches(item);

    /// <summary>复核已写入的实体；Crop 变更后仍可验证，不依赖原 Crop 存在。</summary>
    internal bool IsApplied()=>applied&&!restored&&available()&&
        ReferenceEquals(read(),item)&&matches(item);

    internal bool TryApply()
    {
        if(!IsReady())return false;
        // 必须在 setter 之前登记；setter 可能修改槽位后抛出异常。
        attempted=true;
        write(item);
        applied=available()&&ReferenceEquals(read(),item)&&matches(item);
        return applied;
    }

    internal bool TryRollback()
    {
        // 预检拒绝时未产生本次变更，不能清理其他操作占据的槽位。
        if(!attempted||restored)return true;
        try
        {
            if(!available())return false;
            var actual=read();
            if(actual==null)
            {
                // 已确认写入的物品随后消失，不能证明材料仍在原位。
                if(applied)return false;
                restored=true;
                return true;
            }
            if(!ReferenceEquals(actual,item)||!matches(actual))return false;
            write(null);
            restored=available()&&read()==null;
            return restored;
        }
        catch{return false;}
    }

    internal HostSlotMutation Mutation=>new(TryApply,TryRollback);
    bool IHostHarvestPreparedWrite.IsReady()=>IsReady();
    bool IHostHarvestPreparedWrite.IsApplied()=>IsApplied();
    HostSlotMutation IHostHarvestPreparedWrite.Mutation=>Mutation;
}

/// <summary>同一材料实体的全量物理转移，不新建、消费或改写 Core 材料。</summary>
internal static class HostExactSlotTransfer
{
    internal static PlayerSlotWriteStatus Move<T>(T item,Func<bool> available,
        Func<T?> read,Action<T?> write,Func<T,bool> matches,
        HostExactEmptySlotWrite<T> destination,Func<bool> verify,HostSlotMutation? sideEffect=null) where T:class
    {
        if(item==null||destination==null)return PlayerSlotWriteStatus.Rejected;
        bool SourceMatches()=>available()&&ReferenceEquals(read(),item)&&matches(item);
        try
        {
            if(!SourceMatches()||!destination.IsReady())return PlayerSlotWriteStatus.Rejected;
        }
        catch{return PlayerSlotWriteStatus.Rejected;}
        bool sourceAttempted=false;
        bool destinationRestored=true;
        var mutations=new List<HostSlotMutation>{
            new HostSlotMutation(
                ()=>{
                    if(!SourceMatches()||!destination.IsReady())return false;
                    sourceAttempted=true;
                    write(null);
                    return available()&&read()==null;
                },
                ()=>{
                    if(!sourceAttempted)return true;
                    // 目标未证明已撤销时绝不重新插入来源，避免复制同一材料。
                    if(!destinationRestored||!available()||!matches(item))return false;
                    if(ReferenceEquals(read(),item))return true;
                    if(read()!=null)return false;
                    write(item);
                    return SourceMatches();
                }),
            new HostSlotMutation(destination.TryApply,
                ()=>destinationRestored=destination.TryRollback())
        };
        if(sideEffect!=null)mutations.Add(sideEffect);
        mutations.Add(new HostSlotMutation(
            ()=>available()&&read()==null&&destination.IsApplied()&&verify()&&
                available()&&read()==null&&destination.IsApplied(),()=>true));
        return HostSlotMutationBatch.Apply(mutations);
    }
}

/// <summary>批量应用主机槽位变更；失败时按逆序补偿，无法证明完整恢复则要求隔离。</summary>
internal static class HostSlotMutationBatch
{
    /// <summary>移除已确认销毁的精确实体；验证失败时仅恢复本次尝试移除的实例。</summary>
    internal static PlayerSlotWriteStatus RemoveExact<T>(T item,Func<bool> available,
        Func<T?> read,Action<T?> write,Func<T,bool> matches,Func<bool> verify) where T:class
    {
        bool SourceMatches()=>available()&&ReferenceEquals(read(),item)&&matches(item);
        try{if(item==null||!SourceMatches())return PlayerSlotWriteStatus.Rejected;}
        catch{return PlayerSlotWriteStatus.Rejected;}
        bool attempted=false;
        return Apply(new[]{new HostSlotMutation(
            ()=>{
                if(!SourceMatches())return false;
                attempted=true;
                write(null);
                return available()&&read()==null&&verify()&&available()&&read()==null;
            },
            ()=>{
                if(!attempted)return true;
                if(!available()||!matches(item))return false;
                if(ReferenceEquals(read(),item))return true;
                if(read()!=null)return false;
                write(item);
                return SourceMatches();
            })});
    }

    /// <summary>原位变更的精确前后态；仅撤销本次尝试且仍可证明的状态。</summary>
    internal static HostSlotMutation CreateStateMutation<TState>(Func<bool> available,
        Func<TState> read,Action<TState> write,TState before,TState after)
    {
        var comparer=EqualityComparer<TState>.Default;
        bool Matches(TState expected)=>available()&&comparer.Equals(read(),expected);
        bool attempted=false;
        return new HostSlotMutation(
            ()=>{
                if(!Matches(before))return false;
                attempted=true;
                write(after);
                return Matches(after);
            },
            ()=>{
                if(!attempted)return true;
                if(Matches(before))return true;
                if(!Matches(after))return false;
                write(before);
                return Matches(before);
            });
    }

    /// <summary>精确替换已有或空槽；写入、补偿均要求实体引用及调用方提供的状态仍匹配。</summary>
    internal static HostSlotMutation CreateExactReplacement<T>(Func<bool> available,
        Func<T?> read,Action<T?> write,T? before,T? after,
        Func<T?,bool> matchesBefore,Func<T?,bool> matchesAfter) where T:class
    {
        // false = 精确前态，true = 精确后态，null = 无法证明（禁止覆盖）。
        bool? ReadState()
        {
            var actual=read();
            if(ReferenceEquals(actual,before)&&matchesBefore(actual))return false;
            if(ReferenceEquals(actual,after)&&matchesAfter(actual))return true;
            return null;
        }
        void WriteState(bool? toAfter)
        {
            if(!toAfter.HasValue)throw new InvalidOperationException("Unknown slot replacement state.");
            var item=toAfter.Value?after:before;
            var matches=toAfter.Value?matchesAfter:matchesBefore;
            if(!matches(item))throw new InvalidOperationException("Slot replacement item changed.");
            write(item);
        }
        return CreateStateMutation<bool?>(available,ReadState,WriteState,false,true);
    }

    /// <summary>将同一库存事务的附加实体效果组合为一个可逆动作；不单独提交。</summary>
    internal static HostSlotMutation Compose(params HostSlotMutation[] mutations)
    {
        var attempted=new List<HostSlotMutation>();
        return new HostSlotMutation(()=>
        {
            foreach(var mutation in mutations)
            {
                attempted.Add(mutation);
                if(!mutation.Apply())return false;
            }
            return true;
        },()=>
        {
            bool restored=true;
            foreach(var mutation in attempted.AsEnumerable().Reverse())
            {
                try{if(!mutation.Rollback())restored=false;}
                catch{restored=false;}
            }
            return restored;
        });
    }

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
