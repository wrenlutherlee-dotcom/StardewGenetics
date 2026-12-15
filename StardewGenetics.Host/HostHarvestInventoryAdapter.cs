using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>以真实 Crop 与玩家空槽兑现一笔收获库存计划，并在提交后清理 Crop 恢复标记。</summary>
internal sealed class HostHarvestInventoryAdapter : IRecoverableGeneticInventoryAdapter,IHostPostCommitAction
{
    private readonly HostJointInventoryContext context;
    private readonly SmapiHarvestSlotProof proof;
    private readonly SmapiHarvestCropMutationAttempt cropAttempt;
    private readonly GeneticInventorySnapshot baseline;
    private readonly GeneticInventoryPlan expected;
    private bool applied;
    private bool faulted;

    internal HostHarvestInventoryAdapter(HostJointInventoryContext context,
        SmapiHarvestSlotProof proof,SmapiHarvestCropMutationAttempt cropAttempt)
    {
        this.context=context??throw new ArgumentNullException(nameof(context));
        this.proof=proof??throw new ArgumentNullException(nameof(proof));
        this.cropAttempt=cropAttempt??throw new ArgumentNullException(nameof(cropAttempt));
        baseline=context.Baseline;
        expected=context.Plan;
        if(!GeneticInventoryValidation.Valid(baseline)||
            !GeneticInventoryValidation.TryProject(baseline,expected,out _)||
            expected.AdapterId!=baseline.AdapterId||
            expected.Changes.Count!=(proof.Regrows?1:2))
            throw new ArgumentException("Invalid harvest inventory plan.");
    }

    public string Id=>baseline.AdapterId;

    public InventoryApplyState GetApplyState(string transactionId)
    {
        if(faulted||transactionId!=expected.TransactionId)return InventoryApplyState.Unknown;
        var state=context.Journal.GetApplyStateForNext(transactionId,context.Checkpoint);
        return state==InventoryApplyState.Applied&&!applied
            ?InventoryApplyState.Unknown:state;
    }

    public GeneticInventorySnapshot Read()
    {
        if(faulted||!Context.IsMainPlayer||
            !ReferenceEquals(context.Player,Game1.player))
            throw new InvalidOperationException("Harvest inventory session unavailable.");
        var scan=SmapiJointInventoryScanner.Scan(context.Player,context.SaveId,
            applied?checked(baseline.Revision+1):baseline.Revision,
            context.Bindings,applied?context.Candidate:context.Current,out _);
        var actual=scan.Snapshot;
        if(actual==null||scan.Issues.Count!=0||
            !GeneticInventoryValidation.Valid(actual)||actual.AdapterId!=Id)
            throw new InvalidOperationException("Harvest inventory scan is incomplete.");
        return actual;
    }

    public bool TryApply(GeneticInventoryPlan plan)
    {
        if(faulted||applied||plan==null||
            plan.TransactionId!=expected.TransactionId||
            plan.AdapterId!=expected.AdapterId||
            plan.ExpectedRevision!=expected.ExpectedRevision||
            !plan.Changes.SequenceEqual(expected.Changes)||
            !context.Journal.MatchesIntent(expected)||
            GetApplyState(plan.TransactionId)!=InventoryApplyState.NotApplied)
            return false;

        try
        {
            var before=Read();
            if(!before.Slots.ToHashSet().SetEquals(baseline.Slots)||
                !GeneticInventoryValidation.TryProject(baseline,expected,out var projected)||
                projected==null)
                return false;

            var status=SmapiHarvestPhysicalMutationFactory.Apply(context,proof,cropAttempt);
            if(status!=PlayerSlotWriteStatus.Applied)
            {
                faulted=true;
                return false;
            }

            var after=SmapiJointInventoryScanner.Scan(context.Player,context.SaveId,
                checked(baseline.Revision+1),context.Bindings,context.Candidate,out _);
            if(after.Snapshot==null||after.Issues.Count!=0||
                !GeneticInventoryValidation.Valid(after.Snapshot)||
                !after.Snapshot.Slots.ToHashSet().SetEquals(projected.Slots))
            {
                faulted=true;
                return false;
            }

            applied=true;
            return true;
        }
        catch
        {
            faulted=true;
            throw;
        }
    }

    /// <summary>联合 Core 与库存事务完成后清除再生 Crop 上的持久化恢复标记。</summary>
    public bool TryComplete()
    {
        if(faulted||!applied)return false;
        try
        {
            if(!cropAttempt.TryComplete())
            {
                faulted=true;
                return false;
            }
            return true;
        }
        catch
        {
            faulted=true;
            return false;
        }
    }
}
