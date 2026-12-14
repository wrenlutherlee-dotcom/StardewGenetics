using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>为种植实体变更提供可恢复联合库存适配器；真实世界写入由已验证的主线程回调完成。</summary>
internal interface IHostPlantingJournal
{
    bool MatchesIntent(GeneticInventoryPlan plan);
    InventoryApplyState GetApplyStateForNext(string transactionId,string checkpoint);
    void MarkApplying(string transactionId);
    void MarkApplied(string transactionId);
}

/// <summary>
/// 将种子槽与田间作物槽作为同一库存计划兑现。
/// ApplyPhysical 必须完成原版种植、作物绑定和精确种子消耗，且失败时执行精确补偿。
/// </summary>
internal sealed class HostPlantingInventoryAdapter : IRecoverableGeneticInventoryAdapter
{
    private readonly GeneticInventorySnapshot baseline;
    private readonly GeneticInventoryPlan expected;
    private readonly string checkpoint;
    private readonly IHostPlantingJournal journal;
    private readonly Func<GeneticInventorySnapshot> readPhysical;
    private readonly Func<GeneticInventoryPlan,PlayerSlotWriteStatus> applyPhysical;
    private bool applied;
    private bool faulted;

    internal HostPlantingInventoryAdapter(GeneticInventorySnapshot baseline,
        GeneticInventoryPlan expected,string checkpoint,IHostPlantingJournal journal,
        Func<GeneticInventorySnapshot> readPhysical,
        Func<GeneticInventoryPlan,PlayerSlotWriteStatus> applyPhysical)
    {
        this.baseline=baseline??throw new ArgumentNullException(nameof(baseline));
        this.expected=expected??throw new ArgumentNullException(nameof(expected));
        this.checkpoint=checkpoint??throw new ArgumentNullException(nameof(checkpoint));
        this.journal=journal??throw new ArgumentNullException(nameof(journal));
        this.readPhysical=readPhysical??throw new ArgumentNullException(nameof(readPhysical));
        this.applyPhysical=applyPhysical??throw new ArgumentNullException(nameof(applyPhysical));
        if(!GeneticInventoryValidation.Valid(baseline)||
            !GeneticInventoryValidation.TryProject(baseline,expected,out _)||
            expected.AdapterId!=baseline.AdapterId)
            throw new ArgumentException("Invalid planting inventory plan.");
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
        if(faulted)throw new InvalidOperationException("Planting inventory adapter is faulted.");
        var actual=readPhysical();
        if(!GeneticInventoryValidation.Valid(actual)||actual.AdapterId!=Id)
            throw new InvalidOperationException("Invalid physical planting inventory.");
        var revision=applied?checked(baseline.Revision+1):baseline.Revision;
        if(actual.Revision!=revision)
            throw new InvalidOperationException("Unexpected planting inventory revision.");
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
                !GeneticInventoryValidation.TryProject(baseline,expected,out var projected)||
                projected==null)
                return false;

            // 从这里开始，任何不确定结果都必须隔离；不得盲目重试实体种植。
            journal.MarkApplying(plan.TransactionId);
            var status=applyPhysical(plan);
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