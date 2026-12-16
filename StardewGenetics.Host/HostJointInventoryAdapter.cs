using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>联合库存事务日志契约；由宿主恢复日志实现。</summary>
internal interface IHostPlantingJournal
{
    bool MatchesIntent(GeneticInventoryPlan plan);
    InventoryApplyState GetApplyStateForNext(string transactionId,string checkpoint);
    void MarkApplying(string transactionId);
    void MarkApplied(string transactionId);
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
        var actual=readPhysical();
        if(!GeneticInventoryValidation.Valid(actual)||actual.AdapterId!=Id)
            throw new InvalidOperationException("Invalid physical joint inventory.");
        var revision=applied?checked(baseline.Revision+1):baseline.Revision;
        if(actual.Revision!=revision)
            throw new InvalidOperationException("Unexpected joint inventory revision.");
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
            var before=Read();
            if(!before.Slots.ToHashSet().SetEquals(baseline.Slots)||
                (preparePhysical!=null&&!preparePhysical(expected)))
                return false;

            // 持久化 Applying 后才允许触碰游戏实体；不确定结果绝不盲目重放。
            journal.MarkApplying(plan.TransactionId);
            var status=applyPhysical(expected);
            if(status!=PlayerSlotWriteStatus.Applied)
            {
                faulted=true;
                return false;
            }

            var after=readPhysical();
            if(!GeneticInventoryValidation.Valid(after)||after.AdapterId!=Id||
                after.Revision!=projected.Revision||
                !after.Slots.ToHashSet().SetEquals(projected.Slots))
            {
                faulted=true;
                return false;
            }

            applied=true;
            journal.MarkApplied(plan.TransactionId);
            return true;
        }
        catch
        {
            faulted=true;
            throw;
        }
    }
}