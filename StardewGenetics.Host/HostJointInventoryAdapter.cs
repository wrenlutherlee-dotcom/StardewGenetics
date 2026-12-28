using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Diagnostics;

namespace StardewGenetics.Host;

/// <summary>联合库存事务日志契约；由宿主恢复日志实现。</summary>
internal interface IHostPlantingJournal
{
    bool MatchesIntent(GeneticInventoryPlan plan);
    InventoryApplyState GetApplyStateForNext(string transactionId,string checkpoint);
    void MarkApplying(string transactionId);
    void MarkApplied(string transactionId);
    /// <summary>实体写入已证明补偿且原库存未变时，撤销本笔尚未完成的持久化意图；默认拒绝。</summary>
    bool TryCancelUnapplied(string transactionId,string checkpoint,GeneticInventorySnapshot baseline)=>false;
}

/// <summary>为不同田间实体生命周期事务提供统一的可恢复联合库存适配器。</summary>
internal sealed class HostJointInventoryAdapter : IRecoverableGeneticInventoryAdapter
{
    private readonly GeneticInventorySnapshot baseline;
    private readonly GeneticInventoryPlan expected;
    private readonly GeneticInventorySnapshot projected;
    private readonly string checkpoint;
    private readonly IHostPlantingJournal journal;
    private readonly Func<GeneticInventorySnapshot> readPhysical;
    private readonly Func<GeneticInventoryPlan,PlayerSlotWriteStatus> applyPhysical;
    private readonly Func<GeneticInventoryPlan,bool>? preparePhysical;
    private bool applied;
    private bool faulted;
    private bool rejectedCleanly;
    private GeneticInventorySnapshot? cachedSnapshot;
    private bool cachedApplied;

    internal HostJointInventoryAdapter(GeneticInventorySnapshot baseline,
        GeneticInventoryPlan expected,string checkpoint,IHostPlantingJournal journal,
        Func<GeneticInventorySnapshot> readPhysical,
        Func<GeneticInventoryPlan,PlayerSlotWriteStatus> applyPhysical,
        Func<GeneticInventoryPlan,bool>? preparePhysical=null)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(expected);
        if(baseline.Slots==null||expected.Changes==null)
            throw new ArgumentException("Invalid joint inventory plan.");
        this.baseline=baseline with {Slots=Array.AsReadOnly(baseline.Slots.ToArray())};
        this.expected=expected with {Changes=Array.AsReadOnly(expected.Changes.ToArray())};
        this.checkpoint=checkpoint??throw new ArgumentNullException(nameof(checkpoint));
        this.journal=journal??throw new ArgumentNullException(nameof(journal));
        this.readPhysical=readPhysical??throw new ArgumentNullException(nameof(readPhysical));
        this.applyPhysical=applyPhysical??throw new ArgumentNullException(nameof(applyPhysical));
        this.preparePhysical=preparePhysical;
        if(!GeneticInventoryValidation.TryProject(this.baseline,this.expected,out var next)||next==null)
            throw new ArgumentException("Invalid joint inventory plan.");
        projected=next;
    }

    public string Id=>baseline.AdapterId;

    public InventoryApplyState GetApplyState(string transactionId)
    {
        if(faulted||transactionId!=expected.TransactionId)
            return InventoryApplyState.Unknown;
        var state=journal.GetApplyStateForNext(transactionId,checkpoint);
        return state==InventoryApplyState.Applied&&!applied
            ?InventoryApplyState.Unknown:state;
    }

    public GeneticInventorySnapshot Read()
    {
        if(faulted)throw new InvalidOperationException("Joint inventory adapter is faulted.");
        if(cachedSnapshot!=null&&cachedApplied==applied)
        {
            PerformanceDiagnostics.Increment("host.adapter.read");
            PerformanceDiagnostics.Increment("host.adapter.read_cache_hit");
            return cachedSnapshot;
        }
        var actual=readPhysical();
        if(!GeneticInventoryValidation.Valid(actual)||actual.AdapterId!=Id)
            throw new InvalidOperationException("Invalid physical joint inventory.");
        var revision=applied?checked(baseline.Revision+1):baseline.Revision;
        if(actual.Revision!=revision)
            throw new InvalidOperationException("Unexpected joint inventory revision.");
        cachedSnapshot=actual;
        cachedApplied=applied;
        PerformanceDiagnostics.Increment("host.adapter.read");
        PerformanceDiagnostics.Increment("host.adapter.read_cache_miss");
        return actual;
    }

    public bool TryApply(GeneticInventoryPlan plan)
    {
        if(faulted||applied||plan==null||
            plan.TransactionId!=expected.TransactionId||
            plan.AdapterId!=expected.AdapterId||
            plan.ExpectedRevision!=expected.ExpectedRevision||
            !plan.Changes.SequenceEqual(expected.Changes)||
            !journal.MatchesIntent(expected)||
            GetApplyState(plan.TransactionId)!=InventoryApplyState.NotApplied)
            return false;

        try
        {
            // 物理写入前的最后一道库存验证必须重新读取真实状态，不能使用 Begin/Recover 阶段的缓存观察。
            cachedSnapshot=null;
            var before=Read();
            if(!GeneticInventoryValidation.Valid(before)||
                !SameSlots(before.Slots,baseline.Slots))
            {
                CancelUnapplied(plan.TransactionId);
                return false;
            }
            if(preparePhysical!=null)
            {
                if(!preparePhysical(expected))
                {
                    CancelUnapplied(plan.TransactionId);
                    return false;
                }
                // 物理写入计划构造完成后再取一次真实前态，确保 MarkApplying 前的最后验证不早于准备步骤。
                cachedSnapshot=null;
                before=Read();
                if(!GeneticInventoryValidation.Valid(before)||
                    !SameSlots(before.Slots,baseline.Slots))
                {
                    CancelUnapplied(plan.TransactionId);
                    return false;
                }
            }

            // 持久化 Applying 后才允许触碰游戏实体；不确定结果绝不盲目重放。
            // preparePhysical 只构造写入计划、不改实体；从 Applying 开始再次清空缓存，写后必须重新读取。
            cachedSnapshot=null;
            journal.MarkApplying(plan.TransactionId);
            var status=applyPhysical(expected);
            if(status!=PlayerSlotWriteStatus.Applied)
            {
                if(status==PlayerSlotWriteStatus.Rejected&&InventoryIsBaseline(before))
                    CancelUnapplied(plan.TransactionId);
                if(!rejectedCleanly)faulted=true;
                return false;
            }

            var after=readPhysical();
            if(!GeneticInventoryValidation.Valid(after)||after.AdapterId!=Id||
                after.Revision!=projected.Revision||
                !SameSlots(after.Slots,projected.Slots))
            {
                faulted=true;
                return false;
            }

            applied=true;
            cachedSnapshot=after;
            cachedApplied=true;
            journal.MarkApplied(plan.TransactionId);
            return true;
        }
        catch
        {
            faulted=true;
            throw;
        }
    }

    public bool WasRejectedCleanly(string transactionId)=>
        rejectedCleanly&&transactionId==expected.TransactionId;

    private bool InventoryIsBaseline(GeneticInventorySnapshot before)
    {
        if(!GeneticInventoryValidation.Valid(before)||
            before.AdapterId!=baseline.AdapterId||before.Revision!=baseline.Revision||
            !SameSlots(before.Slots,baseline.Slots))return false;
        try
        {
            var restored=Read();
            return GeneticInventoryValidation.Valid(restored)&&restored.Revision==baseline.Revision&&
                SameSlots(restored.Slots,baseline.Slots);
        }
        catch{return false;}
    }

    /// <summary>按规范顺序先做零分配逐槽比对，顺序不同时回退到集合比对以保持语义一致。</summary>
    private static bool SameSlots(IReadOnlyList<GeneticInventorySlot> left,
        IReadOnlyList<GeneticInventorySlot> right)
    {
        if(ReferenceEquals(left,right))return true;
        if(left==null||right==null||left.Count!=right.Count)return false;
        bool sameOrder=true;
        for(int i=0;i<left.Count;i++)
            if(!Equals(left[i],right[i])){sameOrder=false;break;}
        if(sameOrder)return true;
        return left.ToHashSet().SetEquals(right);
    }

    private void CancelUnapplied(string transactionId)
    {
        try
        {
            if(journal.TryCancelUnapplied(transactionId,checkpoint,baseline))
                rejectedCleanly=true;
        }
        catch
        {
            rejectedCleanly=false;
            throw;
        }
    }
}
