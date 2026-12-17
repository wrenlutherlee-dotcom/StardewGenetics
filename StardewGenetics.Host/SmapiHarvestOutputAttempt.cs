using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>一次精确收获产物写入；按预检地址写入背包或临时地面，不合并现有堆叠。</summary>
internal sealed class SmapiHarvestOutputAttempt
{
    private readonly SmapiHarvestSlotProof proof;
    private readonly string saveId;
    private readonly SpeciesBindings bindings;
    private readonly Func<string,TrackedMaterial?> candidate;
    private readonly Func<InventorySlotChange,string?> outputItemId;
    private readonly GeneticInventoryPlan plan;
    private readonly InventorySlotChange outputChange;
    private readonly SmapiHarvestOutputSlot outputSlot;

    internal SmapiHarvestOutputAttempt(SmapiHarvestSlotProof proof,string saveId,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> candidate,
        Func<InventorySlotChange,string?> outputItemId,GeneticInventoryPlan plan,
        InventorySlotChange outputChange,SmapiHarvestOutputSlot outputSlot)
    {
        this.proof=proof??throw new ArgumentNullException(nameof(proof));
        this.saveId=saveId??throw new ArgumentNullException(nameof(saveId));
        this.bindings=bindings??throw new ArgumentNullException(nameof(bindings));
        this.candidate=candidate??throw new ArgumentNullException(nameof(candidate));
        this.outputItemId=outputItemId??throw new ArgumentNullException(nameof(outputItemId));
        this.plan=plan??throw new ArgumentNullException(nameof(plan));
        this.outputChange=outputChange??throw new ArgumentNullException(nameof(outputChange));
        this.outputSlot=outputSlot??throw new ArgumentNullException(nameof(outputSlot));
    }

    /// <summary>创建并绑定尚未进入库存的产物；预留精确槽位，不修改真实背包。</summary>
    internal HostExactEmptySlotWrite<Item>? Prepare()
    {
        var change=outputChange;
        var itemId=outputItemId(change)??string.Empty;
        if(!TryGetOutputChange(change,itemId)||
            !CanWriteReservedSlot(requireEmpty:true))return null;

        try
        {
            var output=change.After!;
            bool offspring=IsOffspring(change);
            var mapping=bindings.Find("stardew",itemId,offspring?MaterialRoles.Seed:MaterialRoles.Harvest);
            var itemMapping=bindings.Find("stardew",itemId,MaterialRoles.Item);
            if(mapping==null||itemMapping==null||mapping.CarrierDefinitionId!=null||
                itemMapping.CarrierDefinitionId!=null||mapping.SpeciesId!=itemMapping.SpeciesId)
                return null;

            var created=SmapiGeneticItemFactory.Create(itemId,saveId,output,
                bindings,candidate,change.OutputFlowerColor,change.OutputQuality??outputSlot.Quality);
            if(created==null||created.Stack!=output.Quantity||
                created.QualifiedItemId!=itemId||
                created.Stack>created.maximumStackSize())
                return null;

            var resolved=SmapiMaterialBinding.Resolve(created,saveId,candidate,
                mapping.SpeciesId,GeneticMaterialKind.Individual);
            if(resolved.Status!=MaterialBindingStatus.Resolved||
                resolved.Material?.State!="core.active"||
                resolved.Material.Record.MaterialId!=output.MaterialId||
                resolved.Material.Quantity!=output.Quantity)
                return null;

            if(outputSlot.IsGround)
            {
                var origin=proof.Tile*64f+new Microsoft.Xna.Framework.Vector2(32f,32f);
                return SmapiGroundSlotMutation.ReserveCreatedOutput(proof.Player,proof.Location,
                    origin,outputSlot.Address,created,saveId,candidate,
                    ()=>CanWriteReservedSlot(requireEmpty:true),requireCurrentLocation:!proof.IsJunimoRoute);
            }
            if(HostInventoryAddressEvidence.TryStockSlot(outputSlot.Address,out var kind,out var owner,out int hutSlot)&&
                kind=="junimo-hut")
                return SmapiContainerDiscovery.ReserveJunimoHutOutput(owner,hutSlot,created,
                    ()=>CanWriteReservedSlot(requireEmpty:true));
            return SmapiWritablePlayerSlots.ReserveEmptyOutput(proof.Player,outputSlot.Slot,
                created,requireUnbound:false,canApply:()=>CanWriteReservedSlot(requireEmpty:true));
        }
        catch{return null;}
    }

    private bool TryGetOutputChange(InventorySlotChange change,string itemId)
    {
        if(plan.AdapterId!=SmapiInventoryScanner.AdapterId||
            !plan.TransactionId.StartsWith("core.harvest",StringComparison.Ordinal))
            return false;

        if(outputSlot.Address!=change.Address||
            (outputSlot.IsGround&&
                (!HostGroundSlotAddress.TryParse(outputSlot.Address,out var name,out var materialId)||
                    name!=proof.Location.NameOrUniqueName||materialId!=change.After?.MaterialId)))
            return false;
        if(IsOffspring(change))
            return proof.OffspringSlot is { } seed&&seed==outputSlot&&seed.Address==change.Address&&
                change.Before==null&&change.After?.Quantity==1&&
                (change.OutputQuality??0)==0&&change.OutputFlowerColor==null&&
                itemId==(proof.OffspringObjectId??"(O)"+proof.Evidence.SeedObjectId);
        var reserved=proof.OutputSlots.SingleOrDefault(slot=>slot==outputSlot);
        return reserved!=null&&reserved.Address==change.Address&&
            change.Before==null&&change.After!=null&&
            reserved.Quality==(change.OutputQuality??proof.OutputQuality)&&
            !string.IsNullOrWhiteSpace(itemId)&&
            change.After!.Quantity>0&&
            (proof.IsFlower?change.OutputFlowerColor!=null:change.OutputFlowerColor==null);
    }

    private bool IsOffspring(InventorySlotChange change)
        =>change.After?.MaterialId==PollinationOffspringRegistration.MaterialId(
            proof.Evidence.MaterialId,proof.Evidence.MaturityCycle);

    private bool CanWriteReservedSlot(bool requireEmpty)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(Game1.player,proof.Player)||
            !HostPlantSite.IsLoaded(proof.Location)||
            !(proof.IsJunimoRoute||
                ReferenceEquals(Game1.currentLocation,proof.Location)&&
                ReferenceEquals(proof.Player.currentLocation,proof.Location))||
            (!outputSlot.IsGround&&!proof.IsJunimoRoute&&
                (outputSlot.Slot<0||proof.Player.Items.Count<=outputSlot.Slot)))return false;

        if(!HostPlantSite.Matches(proof.Location,proof.Tile,proof.Dirt,proof.IsPot))return false;

        // Outputs are written before the Crop lifecycle mutation so an interrupted
        // partial output set leaves the original Crop available for recovery.
        if(!ReferenceEquals(proof.Dirt.crop,proof.Crop))return false;
        if(!requireEmpty)return true;
        if(outputSlot.IsGround)
            return SmapiGroundInventoryScanner.MatchesAddress(outputSlot.Address,false,proof.Player);
        if(proof.IsJunimoRoute)
            return HostInventoryAddressEvidence.TryStockSlot(outputSlot.Address,out var kind,out var owner,out int index)&&
                kind=="junimo-hut"&&owner==proof.JunimoHutOwner&&
                SmapiContainerDiscovery.JunimoHutSlotEmpty(owner,index);
        return proof.Player.Items[outputSlot.Slot]==null;
    }
}
