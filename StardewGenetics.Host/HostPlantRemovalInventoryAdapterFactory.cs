using System.Globalization;
using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>构造绑定到当前主机玩家与精确田间 Crop 的可恢复移除适配器。</summary>
internal static class HostPlantRemovalInventoryAdapterFactory
{
    internal static IRecoverableGeneticInventoryAdapter? Create(
        HostJointInventoryContext context,SmapiPlantRemovalProof proof)
    {
        if(context==null||proof==null||!Context.IsMainPlayer||
            !ReferenceEquals(context.Player,Game1.player)||
            !ReferenceEquals(context.Player,proof.Player)||
            !proof.IsCurrent()||context.SaveId!=proof.SaveId||
            !GeneticInventoryValidation.Valid(context.Baseline)||
            !GeneticInventoryValidation.TryProject(context.Baseline,context.Plan,out _)||
            context.Guard==null||context.Journal==null||
            context.Plan.AdapterId!=SmapiInventoryScanner.AdapterId||
            context.Plan.Changes.Count!=1)
            return null;

        var cropAddress=proof.IsPot
            ?HostPlantSlotAddress.CreatePot(proof.Location.NameOrUniqueName,
                (int)proof.Tile.X,(int)proof.Tile.Y)
            :HostPlantSlotAddress.Create(proof.Location.NameOrUniqueName,
                (int)proof.Tile.X,(int)proof.Tile.Y);
        var change=context.Plan.Changes[0];
        if(change.Address!=cropAddress||change.Before==null||change.After!=null||
            change.Before.MaterialId!=proof.MaterialId||change.Before.Quantity!=1)
            return null;

        string playerContainer="player:"+context.Player.UniqueMultiplayerID.ToString(
            CultureInfo.InvariantCulture);
        bool physicalApplied=false;

        GeneticInventorySnapshot ReadPhysical()
        {
            if(!physicalApplied&&!proof.IsCurrent())
                throw new InvalidOperationException("Plant-removal proof is stale.");
            long revision=physicalApplied
                ?checked(context.Baseline.Revision+1)
                :context.Baseline.Revision;
            var find=physicalApplied?context.Candidate:context.Current;
            var scan=SmapiJointInventoryScanner.Scan(context.Player,context.SaveId,
                revision,context.Bindings,find,out var observations,null,
                physicalApplied?context.CandidateCarrier:context.CurrentCarrier,context.Inheritance);
            if(scan.Snapshot==null||scan.Issues.Count!=0)
                throw new InvalidOperationException("Plant-removal inventory scan is incomplete.");

            if(!physicalApplied)
            {
                var covered=observations.Select(slot=>slot.Address.ContainerId)
                    .Append(playerContainer).Append(cropAddress.ContainerId)
                    .Distinct(StringComparer.Ordinal).ToArray();
                if(!context.Guard.Matches(context.Baseline.Revision,observations,
                    covered,context.Baseline.AdapterId))
                    throw new InvalidOperationException("Plant-removal physical guard no longer matches.");
            }
            return scan.Snapshot;
        }

        PlayerSlotWriteStatus ApplyPhysical(GeneticInventoryPlan plan)
        {
            var status=SmapiCropRemovalPhysicalMutation.Apply(proof,plan,
                context.Current,context.Candidate);
            if(status==PlayerSlotWriteStatus.Applied)physicalApplied=true;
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
