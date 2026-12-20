using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>构造绑定精确田间 Crop、成熟周期和预留背包槽的收获适配器。</summary>
internal static class HostHarvestInventoryAdapterFactory
{
    internal static IRecoverableGeneticInventoryAdapter? Create(
        HostJointInventoryContext context,SmapiHarvestSlotProof proof)
    {
        if(context==null||proof==null||!Context.IsMainPlayer||
            !ReferenceEquals(context.Player,Game1.player)||
            !ReferenceEquals(context.Player,proof.Player)||
            !HostPlantSite.IsLoaded(proof.Location)||
            !(proof.IsJunimoRoute||
                ReferenceEquals(context.Player.currentLocation,proof.Location)&&
                ReferenceEquals(Game1.currentLocation,proof.Location))||
            context.SaveId!=proof.Evidence.SaveId||
            string.IsNullOrWhiteSpace(context.SaveId)||
            context.Guard==null||context.Journal==null||
            !GeneticInventoryValidation.TryProject(context.Baseline,context.Plan,out _)||
            context.Plan.AdapterId!=SmapiInventoryScanner.AdapterId||
            !context.Plan.TransactionId.StartsWith("core.harvest",StringComparison.Ordinal)||
            !SmapiHarvestSlotPreparation.Revalidate(proof,context.SaveId,
                context.Bindings,context.Current))
            return null;

        var cropAddress=proof.IsPot
            ?HostPlantSlotAddress.CreatePot(proof.Location.NameOrUniqueName,
                (int)proof.Tile.X,(int)proof.Tile.Y)
            :HostPlantSlotAddress.Create(proof.Location.NameOrUniqueName,
                (int)proof.Tile.X,(int)proof.Tile.Y);
        if(proof.Evidence.PlantAddress!=cropAddress||
            proof.OutputSlots==null||proof.OutputSlots.Count!=proof.OutputQuantity||
            proof.OutputSlots.Count==0||
            context.Plan.Changes.Count!=proof.AllOutputSlots.Count()+(proof.Regrows?0:1))
            return null;

        var outputChanges=context.Plan.Changes.Where(change=>
            change.After!=null).ToArray();
        if(outputChanges.Length!=proof.AllOutputSlots.Count()||
            outputChanges.Any(change=>change.Address==proof.Evidence.PlantAddress||
                !proof.AllOutputSlots.Any(slot=>
                    slot.Address==change.Address&&(change.OutputQuality??proof.OutputQuality)==slot.Quality))||
            outputChanges.Any(change=>change.After==null||
                context.OutputItemId(change)!=(proof.OffspringSlot?.Address==change.Address
                    ?proof.OffspringObjectId??"(O)"+proof.Evidence.SeedObjectId
                    :proof.Evidence.HarvestObjectId)))
            return null;
        foreach(var outputChange in outputChanges)
        {
            var slot=proof.AllOutputSlots.Single(output=>output.Address==outputChange.Address);
            if(slot.Merge)
            {
                if(slot.IsGround||outputChange.Before==null||
                    outputChange.Before.Address!=outputChange.Address||
                    outputChange.Before.MaterialId!=slot.PreviousMaterialId||
                    outputChange.Before.Quantity!=slot.PreviousQuantity||
                    outputChange.After==null||outputChange.After.Address!=outputChange.Address||
                    outputChange.After.MaterialId!=slot.MergedMaterialId||
                    outputChange.After.Quantity!=outputChange.Before.Quantity+1)
                    return null;
                var beforeMaterial=context.Current(outputChange.Before.MaterialId);
                var afterMaterial=context.Candidate(outputChange.After.MaterialId);
                if(beforeMaterial==null||beforeMaterial.State!="core.active"||
                    beforeMaterial.Quantity!=outputChange.Before.Quantity||
                    beforeMaterial.Record.MaterialId!=outputChange.Before.MaterialId||
                    beforeMaterial.Record.Material.Kind!=GeneticMaterialKind.Individual||
                    beforeMaterial.Record.Material.Identity.SpeciesId!=proof.Evidence.SpeciesId||
                    afterMaterial==null||afterMaterial.State!="core.active"||
                    afterMaterial.Quantity!=outputChange.After.Quantity||
                    afterMaterial.Record.MaterialId!=outputChange.After.MaterialId||
                    afterMaterial.Record.Material.Kind!=GeneticMaterialKind.Individual||
                    afterMaterial.Record.Material.Identity.SpeciesId!=proof.Evidence.SpeciesId)
                    return null;
            }
            else if(outputChange.Before!=null)return null;
        }

        var harvestMapping=context.Bindings.Find("stardew",
            proof.Evidence.HarvestObjectId,MaterialRoles.Harvest);
        var itemMapping=context.Bindings.Find("stardew",
            proof.Evidence.HarvestObjectId,MaterialRoles.Item);
        if(harvestMapping==null||itemMapping==null||
            harvestMapping.CarrierDefinitionId!=null||itemMapping.CarrierDefinitionId!=null||
            harvestMapping.SpeciesId!=proof.Evidence.SpeciesId||
            itemMapping.SpeciesId!=proof.Evidence.SpeciesId)return null;
        foreach(var outputChange in outputChanges)
        {
            var outputSlot=outputChange.After!;
            if(proof.OffspringSlot?.Address==outputChange.Address&&
                (outputSlot.MaterialId!=PollinationOffspringRegistration.MaterialId(
                    proof.Evidence.MaterialId,proof.Evidence.MaturityCycle)||outputSlot.Quantity!=1||
                 outputChange.OutputFlowerColor!=null))return null;
            var outputMaterial=context.Candidate(outputSlot.MaterialId);
            if(outputMaterial==null||outputMaterial.State!="core.active"||
                outputMaterial.Quantity!=outputSlot.Quantity||
                outputMaterial.Record.Material.Kind!=GeneticMaterialKind.Individual||
                outputMaterial.Record.Material.Identity.SpeciesId!=proof.Evidence.SpeciesId)
                return null;
        }

        var plantChanges=context.Plan.Changes.Where(change=>
            change.Address==proof.Evidence.PlantAddress).ToArray();
        if(proof.Regrows)
        {
            if(plantChanges.Length!=0)return null;
        }
        else
        {
            var plantBefore=plantChanges.Length==1?plantChanges[0].Before:null;
            if(plantBefore==null||plantChanges[0].After!=null||
                plantBefore.MaterialId!=proof.Evidence.MaterialId||plantBefore.Quantity!=1)
                return null;
        }

        try
        {
            var cropAttempt=new SmapiHarvestCropMutationAttempt(proof,context.SaveId,
                context.Bindings,context.Current,context.Plan.TransactionId,context.Journal);
            return new HostHarvestInventoryAdapter(context,proof,cropAttempt);
        }
        catch(ArgumentException){return null;}
    }
}
