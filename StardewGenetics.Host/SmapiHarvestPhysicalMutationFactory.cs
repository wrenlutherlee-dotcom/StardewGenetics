using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>将 Crop 生命周期与真实遗传产物写入组合为单一有序物理批次。</summary>
internal static class SmapiHarvestPhysicalMutationFactory
{
    internal static PlayerSlotWriteStatus Apply(HostJointInventoryContext context,
        SmapiHarvestSlotProof proof,SmapiHarvestCropMutationAttempt cropAttempt)
    {
        if(context==null||proof==null||cropAttempt==null||
            !Context.IsMainPlayer||!ReferenceEquals(context.Player,Game1.player)||
            !ReferenceEquals(context.Player,proof.Player)||
            context.SaveId!=proof.Evidence.SaveId||
            context.Plan.AdapterId!=SmapiInventoryScanner.AdapterId||
            !SmapiHarvestSlotPreparation.Revalidate(proof,context.SaveId,
                context.Bindings,context.Current))
            return PlayerSlotWriteStatus.Rejected;

        if(proof.OrdinaryOutputs.Count!=(proof.OrdinarySideProductId==null?0:1)||
            proof.OrdinaryOutputs.Any(output=>output.Evidence.QualifiedItemId!=proof.OrdinarySideProductId||
                output.Evidence.Quantity!=1))return PlayerSlotWriteStatus.Rejected;

        var outputChanges=context.Plan.Changes.Where(change=>
            change.After!=null).ToArray();
        if(outputChanges.Length!=proof.AllOutputSlots.Count()||
            outputChanges.Length!=context.Plan.Changes.Count-(proof.Regrows?0:1)||
            outputChanges.Any(change=>change.Address==proof.Evidence.PlantAddress||
                !proof.AllOutputSlots.Any(slot=>slot.Address==change.Address)))
            return PlayerSlotWriteStatus.Rejected;

        var plantAddress=proof.Evidence.PlantAddress;
        var plantChanges=context.Plan.Changes.Where(change=>
            change.Address==plantAddress).ToArray();
        if(proof.Regrows)
        {
            if(plantChanges.Length!=0||context.Plan.Changes.Count!=outputChanges.Length)
                return PlayerSlotWriteStatus.Rejected;
        }
        else
        {
            var plantBefore=plantChanges.Length==1?plantChanges[0].Before:null;
            if(plantBefore==null||context.Plan.Changes.Count!=outputChanges.Length+1||
                plantChanges[0].After!=null||
                plantBefore.MaterialId!=proof.Evidence.MaterialId||
                plantBefore.Quantity!=1)
                return PlayerSlotWriteStatus.Rejected;
            var current=context.Current(proof.Evidence.MaterialId);
            var candidate=context.Candidate(proof.Evidence.MaterialId);
            if(current==null||current.State!="core.active"||current.Quantity!=1||
                current.Record.Material.Kind!=GeneticMaterialKind.Individual||
                current.Record.Material.Identity.SpeciesId!=proof.Evidence.SpeciesId||
                candidate==null||candidate.State!="core.consumed"||candidate.Quantity!=1||
                candidate.Record.MaterialId!=proof.Evidence.MaterialId||
                candidate.Record.Material.Identity.SpeciesId!=proof.Evidence.SpeciesId)
                return PlayerSlotWriteStatus.Rejected;
        }

        var outputMutations=new List<IHostHarvestPreparedWrite>(outputChanges.Length+proof.OrdinaryOutputs.Count);
        foreach(var change in outputChanges)
        {
            var slot=proof.AllOutputSlots.SingleOrDefault(output=>output.Address==change.Address);
            if(slot==null||change.After==null||change.OutputQuality!=slot.Quality)
                return PlayerSlotWriteStatus.Rejected;
            if(slot.Merge)
            {
                var merge=SmapiHarvestMergeOutputAttempt.TryCreate(proof,context.SaveId,
                    context.Bindings,context.Current,context.Candidate,slot,change);
                if(merge==null)return PlayerSlotWriteStatus.Rejected;
                outputMutations.Add(merge);
                continue;
            }
            if(change.Before!=null)return PlayerSlotWriteStatus.Rejected;
            var outputAttempt=new SmapiHarvestOutputAttempt(proof,context.SaveId,
                context.Bindings,context.Candidate,context.OutputItemId,context.Plan,change,slot);
            var prepared=outputAttempt.Prepare();
            if(prepared==null)return PlayerSlotWriteStatus.Rejected;
            outputMutations.Add(prepared);
        }
        foreach(var ordinary in proof.OrdinaryOutputs)
        {
            var prepared=SmapiGroundSlotMutation.ReserveOrdinaryOutput(proof.Player,proof.Location,
                proof.Tile*64f+new Microsoft.Xna.Framework.Vector2(32f,32f),
                ordinary.Item,context.SaveId,canApply:()=>
                    HostPlantSite.IsLoaded(proof.Location)&&
                    (proof.IsJunimoRoute||
                        ReferenceEquals(Game1.currentLocation,proof.Location)&&
                        ReferenceEquals(proof.Player.currentLocation,proof.Location))&&
                    ReferenceEquals(proof.Dirt.crop,proof.Crop)&&
                    HostPlantSite.Matches(proof.Location,proof.Tile,proof.Dirt,proof.IsPot),
                requireCurrentLocation:!proof.IsJunimoRoute);
            if(prepared==null)return PlayerSlotWriteStatus.Rejected;
            outputMutations.Add(prepared);
        }
        // 普通输出不属于 Core 计划，必须在触碰任何产物槽之前写入同一联合日志。
        if(proof.OrdinaryOutputs.Count>0)
        {
            var cropEvidence=cropAttempt.PrepareOrdinaryEvidence();
            if(cropEvidence==null||
                !context.Journal.RecordOrdinaryHarvestOutputs(context.Plan.TransactionId,
                    proof.OrdinaryOutputs.Select(output=>output.Evidence).ToArray(),cropEvidence))
                return PlayerSlotWriteStatus.Rejected;
        }
        return HostHarvestPhysicalMutationBatch.ApplyPreparedWrites(outputMutations,
            ()=>cropAttempt.TryApply()==PlayerSlotWriteStatus.Applied,
            cropAttempt.TryRollback);
    }
}
