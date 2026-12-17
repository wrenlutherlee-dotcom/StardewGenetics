using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>将 Core 种植库存计划转换为原版种植、Crop 绑定和种子扣减的有序实体批次。</summary>
internal static class SmapiPlantingPhysicalMutationFactory
{
    internal static PlayerSlotWriteStatus Apply(SmapiPlantingSlotProof proof,
        GeneticInventoryPlan plan,string saveId,SpeciesBindings bindings,
        Func<string,TrackedMaterial?> current,Func<string,TrackedMaterial?> candidate)
    {
        if(proof==null||plan==null||bindings==null||current==null||candidate==null||
            plan.AdapterId!=SmapiInventoryScanner.AdapterId||
            string.IsNullOrWhiteSpace(plan.TransactionId)||plan.Changes==null||
            plan.Changes.Count!=2||plan.Changes.Select(change=>change.Address).Distinct().Count()!=2||
            proof.Seed.Category!=-74)return PlayerSlotWriteStatus.Rejected;

        var seedBinding=SmapiMaterialBinding.Resolve(proof.Seed,saveId,current,
            proof.Evidence.SpeciesId,GeneticMaterialKind.Individual);
        if(seedBinding.Status!=MaterialBindingStatus.Resolved||
            seedBinding.Material?.State!="core.active")return PlayerSlotWriteStatus.Rejected;
        string sourceMaterialId=seedBinding.Material.Record.MaterialId!;
        var seedBefore=new GeneticInventorySlot(proof.SeedAddress,sourceMaterialId,
            proof.Evidence.SeedQuantity);
        var seedChange=plan.Changes.SingleOrDefault(change=>change.Address==proof.SeedAddress);
        var cropAddress=proof.IsPot
            ?HostPlantSlotAddress.CreatePot(proof.Location.NameOrUniqueName,
                (int)proof.Tile.X,(int)proof.Tile.Y)
            :HostPlantSlotAddress.Create(proof.Location.NameOrUniqueName,
                (int)proof.Tile.X,(int)proof.Tile.Y);
        var cropChange=plan.Changes.SingleOrDefault(change=>change.Address==cropAddress);
        if(seedChange==null||cropChange==null||seedChange.Before!=seedBefore||
            seedChange.After!=(proof.Evidence.SeedQuantity==1?null:
                seedBefore with {Quantity=proof.Evidence.SeedQuantity-1})||
            cropChange.Before!=null||cropChange.After==null||
            cropChange.After.Quantity!=1||cropChange.After.Address!=cropAddress)
            return PlayerSlotWriteStatus.Rejected;

        string cropMaterialId=cropChange.After.MaterialId;
        var cropMaterial=candidate(cropMaterialId);
        if(cropMaterial==null||cropMaterial.Record.MaterialId!=cropMaterialId||
            cropMaterial.State!="core.active"||cropMaterial.Quantity!=1||
            cropMaterial.Record.Material.Kind!=GeneticMaterialKind.Individual||
            cropMaterial.Record.Material.Identity.SpeciesId!=proof.Evidence.SpeciesId)
            return PlayerSlotWriteStatus.Rejected;

        SmapiVanillaPlantingAttempt? vanillaAttempt=null;
        SmapiCropBindingAttempt? bindingAttempt=null;
        HostPlantingMutationStatus vanillaStatus=HostPlantingMutationStatus.Rejected;
        SmapiCropBindingStatus bindingStatus=SmapiCropBindingStatus.Rejected;

        var mutation=new HostPlantingPhysicalMutation(
            PlantCrop:()=>
            {
                vanillaStatus=SmapiVanillaPlantingAdapter.TryPlant(
                    proof,saveId,bindings,current,out vanillaAttempt);
                return vanillaStatus==HostPlantingMutationStatus.Applied&&vanillaAttempt!=null;
            },
            RemoveCrop:()=>
            {
                if(vanillaAttempt!=null)return vanillaAttempt.TryRollback();
                return vanillaStatus==HostPlantingMutationStatus.Rejected;
            },
            BindCrop:()=>
            {
                if(vanillaAttempt==null)return false;
                Crop crop=vanillaAttempt.Crop;
                // 不允许将随机解析成其他种子的混合种子误绑定到预检物种。
                if(crop.netSeedIndex.Value!=proof.Seed.ItemId)return false;
                var original=vanillaAttempt.OriginalCropModData;
                bindingStatus=SmapiCropMaterialBinding.TryBind(
                    proof.Location,proof.Tile,crop,crop.netSeedIndex.Value,saveId,
                    cropMaterialId,proof.Evidence.SpeciesId,original,bindings,candidate,
                    out bindingAttempt);
                return bindingStatus==SmapiCropBindingStatus.Applied&&bindingAttempt!=null;
            },
            RemoveBinding:()=>
            {
                if(bindingAttempt!=null)return bindingAttempt.TryRollback();
                return bindingStatus==SmapiCropBindingStatus.Rejected;
            },
            ConsumeSeed:()=>
            {
                if(vanillaAttempt==null)return false;
                return SmapiPlantingSeedMutation.TryConsume(
                    proof,saveId,current,vanillaAttempt.Crop);
            },
            RestoreSeed:()=>
            {
                if(vanillaAttempt==null)return false;
                return SmapiPlantingSeedMutation.TryRestore(proof,vanillaAttempt.Crop);
            });

        return HostPlantingMutationBatch.Apply(mutation) switch
        {
            HostPlantingMutationStatus.Applied=>PlayerSlotWriteStatus.Applied,
            HostPlantingMutationStatus.Rejected=>PlayerSlotWriteStatus.Rejected,
            _=>PlayerSlotWriteStatus.RecoveryRequired
        };
    }
}
