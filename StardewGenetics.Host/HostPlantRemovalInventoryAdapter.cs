using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>为植株移除实体变更提供可恢复联合库存适配器。</summary>
internal sealed class HostPlantRemovalInventoryAdapter : IRecoverableGeneticInventoryAdapter
{
    private readonly GeneticInventorySnapshot baseline;
    private readonly GeneticInventoryPlan expected;
    private readonly string checkpoint;
    private readonly IHostPlantingJournal journal;
    private readonly Func<GeneticInventorySnapshot> readPhysical;
    private readonly Func<GeneticInventoryPlan,PlayerSlotWriteStatus> applyPhysical;
    private bool applied;
    private bool faulted;

    internal HostPlantRemovalInventoryAdapter(GeneticInventorySnapshot baseline,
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
            expected.AdapterId!=baseline.AdapterId||expected.Changes.Count!=1||
            expected.Changes[0].Before==null||expected.Changes[0].After!=null)
            throw new ArgumentException("Invalid plant-removal inventory plan.");
    }

    public string Id=>baseline.AdapterId;

    public InventoryApplyState GetApplyState(string transactionId)
    {
        if(faulted||transactionId!=expected.TransactionId)return InventoryApplyState.Unknown;
        var state=journal.GetApplyStateForNext(transactionId,checkpoint);
        return state==InventoryApplyState.Applied&&!applied
            ?InventoryApplyState.Unknown:state;
    }

    public GeneticInventorySnapshot Read()
    {
        if(faulted)throw new InvalidOperationException("Plant-removal inventory adapter is faulted.");
        var actual=readPhysical();
        if(!GeneticInventoryValidation.Valid(actual)||actual.AdapterId!=Id)
            throw new InvalidOperationException("Invalid physical plant-removal inventory.");
        var revision=applied?checked(baseline.Revision+1):baseline.Revision;
        if(actual.Revision!=revision)
            throw new InvalidOperationException("Unexpected plant-removal inventory revision.");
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
                projected==null)return false;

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
