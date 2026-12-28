using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>收获专用物理观察与 Crop 标记收尾；库存应用状态机复用统一联合适配器。</summary>
internal sealed class HostHarvestInventoryAdapter : IRecoverableGeneticInventoryAdapter,IHostPostCommitAction
{
    private readonly HostJointInventoryAdapter inventory;
    private readonly SmapiHarvestCropMutationAttempt cropAttempt;
    private bool applied;
    private bool completionFaulted;

    internal HostHarvestInventoryAdapter(HostJointInventoryContext context,
        SmapiHarvestSlotProof proof,SmapiHarvestCropMutationAttempt cropAttempt)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(proof);
        this.cropAttempt=cropAttempt??throw new ArgumentNullException(nameof(cropAttempt));
        var baseline=context.Baseline;
        var expected=context.Plan;
        if(proof.OutputSlots==null||proof.OutputSlots.Count!=proof.OutputQuantity||
            expected.Changes.Count!=proof.AllOutputSlots.Count()+(proof.Regrows?0:1))
            throw new ArgumentException("Invalid harvest inventory plan.");

        bool physicalApplied=false;
        GeneticInventorySnapshot ReadPhysical()
        {
            if(!Context.IsMainPlayer||!ReferenceEquals(context.Player,Game1.player)||
                !HostPlantSite.IsLoaded(proof.Location)||
                !(proof.IsJunimoRoute||
                    ReferenceEquals(context.Player.currentLocation,proof.Location)&&
                    ReferenceEquals(Game1.currentLocation,proof.Location)))
                throw new InvalidOperationException("Harvest inventory session unavailable.");

            var scan=SmapiHarvestScopeScanner.Scan(context.Player,proof.Location,
                (int)proof.Tile.X,(int)proof.Tile.Y,proof.IsPot,proof.JunimoHutOwner,
                context.SaveId,physicalApplied?checked(baseline.Revision+1):baseline.Revision,
                context.Bindings,physicalApplied?context.Candidate:context.Current,out var observations,
                physicalApplied?context.CandidateCarrier:context.CurrentCarrier,context.Inheritance,
                proof.CropFingerprints);
            var actual=scan.Snapshot;
            if(actual==null||scan.Issues.Count!=0||
                !GeneticInventoryValidation.Valid(actual)||actual.AdapterId!=baseline.AdapterId)
                throw new InvalidOperationException("Harvest inventory scan is incomplete.");

            if(!physicalApplied)
            {
                string playerContainer="player:"+context.Player.UniqueMultiplayerID.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);
                var cropAddress=proof.IsPot
                    ?HostPlantSlotAddress.CreatePot(proof.Location.NameOrUniqueName,
                        (int)proof.Tile.X,(int)proof.Tile.Y)
                    :HostPlantSlotAddress.Create(proof.Location.NameOrUniqueName,
                        (int)proof.Tile.X,(int)proof.Tile.Y);
                var covered=observations.Select(slot=>slot.Address.ContainerId)
                    .Append(playerContainer).Append(cropAddress.ContainerId)
                    .Concat(proof.AllOutputSlots.Select(slot=>slot.Address.ContainerId))
                    .Distinct(StringComparer.Ordinal).ToArray();
                if(!context.Guard.Matches(baseline.Revision,observations,covered,baseline.AdapterId))
                    throw new InvalidOperationException("Harvest physical inventory guard no longer matches.");
            }
            return actual;
        }

        PlayerSlotWriteStatus ApplyPhysical(GeneticInventoryPlan plan)
        {
            var status=SmapiHarvestPhysicalMutationFactory.Apply(context,proof,cropAttempt);
            if(status==PlayerSlotWriteStatus.Applied)physicalApplied=true;
            return status;
        }

        inventory=new HostJointInventoryAdapter(baseline,expected,context.Checkpoint,
            context.Journal,ReadPhysical,ApplyPhysical);
    }

    public string Id=>inventory.Id;
    public InventoryApplyState GetApplyState(string transactionId)=>inventory.GetApplyState(transactionId);
    public GeneticInventorySnapshot Read()=>inventory.Read();
    public bool TryApply(GeneticInventoryPlan plan)
    {
        bool result=inventory.TryApply(plan);
        if(result)applied=true;
        return result;
    }
    public bool WasRejectedCleanly(string transactionId)=>inventory.WasRejectedCleanly(transactionId);

    /// <summary>联合 Core 与库存事务完成后清除再生 Crop 上的持久化恢复标记。</summary>
    public bool TryComplete()
    {
        if(completionFaulted||!applied)return false;
        try
        {
            if(cropAttempt.TryComplete())return true;
        }
        catch{}
        completionFaulted=true;
        return false;
    }
}