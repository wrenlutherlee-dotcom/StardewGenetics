using System.Globalization;
using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>为生产联合事务执行器构造真实 SMAPI 种植库存适配器。</summary>
internal static class HostPlantingInventoryAdapterFactory
{
    internal static IRecoverableGeneticInventoryAdapter? Create(
        HostJointInventoryContext context,SmapiPlantingSlotProof proof,HostCropFingerprintCache? cropFingerprints=null)
    {
        if(context==null||proof==null||!Context.IsMainPlayer||
            !ReferenceEquals(context.Player,Game1.player)||
            !ReferenceEquals(context.Player,proof.Player)||
            !ReferenceEquals(context.Player.currentLocation,proof.Location)||
            !ReferenceEquals(Game1.currentLocation,proof.Location)||
            string.IsNullOrWhiteSpace(context.SaveId)||
            !GeneticInventoryValidation.Valid(context.Baseline)||
            !GeneticInventoryValidation.TryProject(context.Baseline,context.Plan,out _)||
            context.Guard==null||context.Journal==null)
            return null;

        var cropAddress=proof.IsPot
            ?HostPlantSlotAddress.CreatePot(proof.Location.NameOrUniqueName,
                (int)proof.Tile.X,(int)proof.Tile.Y)
            :HostPlantSlotAddress.Create(proof.Location.NameOrUniqueName,
                (int)proof.Tile.X,(int)proof.Tile.Y);
        if(context.Plan.AdapterId!=SmapiInventoryScanner.AdapterId||
            context.Plan.Changes.Count!=2||
            !context.Plan.Changes.Any(change=>change.Address==proof.SeedAddress)||
            !context.Plan.Changes.Any(change=>change.Address==cropAddress))
            return null;

        string playerContainer="player:"+context.Player.UniqueMultiplayerID.ToString(
            CultureInfo.InvariantCulture);
        string cropContainer=cropAddress.ContainerId;
        bool physicalApplied=false;

        GeneticInventorySnapshot ReadPhysical()
        {
            long revision=physicalApplied
                ?checked(context.Baseline.Revision+1)
                :context.Baseline.Revision;
            var find=physicalApplied?context.Candidate:context.Current;
            var scan=SmapiPlantingScopeScanner.Scan(context.Player,proof.Location,
                (int)proof.Tile.X,(int)proof.Tile.Y,proof.IsPot,
                context.SaveId,revision,context.Bindings,find,out var observations,
                physicalApplied?context.CandidateCarrier:context.CurrentCarrier,context.Inheritance,
                cropFingerprints);
            if(scan.Snapshot==null||scan.Issues.Count!=0)
                throw new InvalidOperationException("Planting inventory scan is incomplete.");

            if(!physicalApplied)
            {
                var covered=observations.Select(slot=>slot.Address.ContainerId)
                    .Append(playerContainer).Append(cropContainer)
                    .Distinct(StringComparer.Ordinal).ToArray();
                if(!context.Guard.Matches(context.Baseline.Revision,observations,
                    covered,context.Baseline.AdapterId))
                    throw new InvalidOperationException("Planting physical guard no longer matches.");
            }
            return scan.Snapshot;
        }

        PlayerSlotWriteStatus ApplyPhysical(GeneticInventoryPlan plan)
        {
            var cropChange=plan.Changes.Single(change=>change.Address==cropAddress);
            if(cropChange.After==null||proof.Dirt.crop!=null||
                !SmapiPlantingSlotPreparation.Revalidate(proof,context.SaveId,context.Bindings,context.Current)||
                !context.Journal.RecordPlantingMutationEvidence(new(
                    plan.TransactionId,cropAddress,cropChange.After.MaterialId,proof.Seed.ItemId,
                    proof.Dirt.state.Value,proof.Dirt.fertilizer.Value,
                    proof.Dirt.nearWaterForPaddy.Value,Game1.stats.SeedsSown)))
                return PlayerSlotWriteStatus.Rejected;
            var status=SmapiPlantingPhysicalMutationFactory.Apply(proof,plan,
                context.SaveId,context.Bindings,context.Current,context.Candidate);
            if(status==PlayerSlotWriteStatus.Applied)
            {
                var crop=proof.Dirt.crop;
                if(crop==null||crop.netSeedIndex.Value!=proof.Seed.ItemId||
                    !context.Journal.RecordPlantingAfterState(plan.TransactionId,new(
                        proof.Dirt.state.Value,proof.Dirt.fertilizer.Value,
                        proof.Dirt.nearWaterForPaddy.Value,Game1.stats.SeedsSown,
                        HarvestCropMutationMarkerCodec.Capture(crop.fullyGrown.Value,
                            crop.dayOfCurrentPhase.Value,crop.currentPhase.Value,crop.modData.Pairs))))
                    return PlayerSlotWriteStatus.RecoveryRequired;
                physicalApplied=true;
            }
            return status;
        }

        try
        {
            return new HostJointInventoryAdapter(context.Baseline,context.Plan,
                context.Checkpoint,context.Journal,ReadPhysical,ApplyPhysical);
        }
        catch(ArgumentException){return null;}
    }
}
