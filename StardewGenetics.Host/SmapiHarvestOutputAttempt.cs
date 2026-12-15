using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>一次精确收获产物写入；只写入预检时保留的空玩家槽，不合并现有堆叠。</summary>
internal sealed class SmapiHarvestOutputAttempt
{
    private readonly SmapiHarvestSlotProof proof;
    private readonly string saveId;
    private readonly SpeciesBindings bindings;
    private readonly Func<string,TrackedMaterial?> candidate;
    private readonly Func<InventorySlotChange,string?> outputItemId;
    private readonly GeneticInventoryPlan plan;
    private readonly InventorySlotChange outputChange;
    private readonly int outputSlot;
    private Item? created;
    private string? createdFingerprint;
    private bool applied;

    internal SmapiHarvestOutputAttempt(SmapiHarvestSlotProof proof,string saveId,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> candidate,
        Func<InventorySlotChange,string?> outputItemId,GeneticInventoryPlan plan,
        InventorySlotChange outputChange,int outputSlot)
    {
        this.proof=proof??throw new ArgumentNullException(nameof(proof));
        this.saveId=saveId??throw new ArgumentNullException(nameof(saveId));
        this.bindings=bindings??throw new ArgumentNullException(nameof(bindings));
        this.candidate=candidate??throw new ArgumentNullException(nameof(candidate));
        this.outputItemId=outputItemId??throw new ArgumentNullException(nameof(outputItemId));
        this.plan=plan??throw new ArgumentNullException(nameof(plan));
        this.outputChange=outputChange??throw new ArgumentNullException(nameof(outputChange));
        this.outputSlot=outputSlot;
    }

    /// <summary>创建、绑定并写入本次事务唯一的产物物品。</summary>
    internal PlayerSlotWriteStatus TryApply()
    {
        var change=outputChange;
        var itemId=outputItemId(change)??string.Empty;
        if(applied||!TryGetOutputChange(change,itemId)||
            !CanWriteReservedSlot(requireEmpty:true))return PlayerSlotWriteStatus.Rejected;

        try
        {
            var output=change.After!;
            bool offspring=IsOffspring(change);
            var mapping=bindings.Find("stardew",itemId,offspring?MaterialRoles.Seed:MaterialRoles.Harvest);
            var itemMapping=bindings.Find("stardew",itemId,MaterialRoles.Item);
            if(mapping==null||itemMapping==null||mapping.CarrierDefinitionId!=null||
                itemMapping.CarrierDefinitionId!=null||mapping.SpeciesId!=itemMapping.SpeciesId)
                return PlayerSlotWriteStatus.Rejected;

            created=SmapiGeneticItemFactory.Create(itemId,saveId,output,
                bindings,candidate,change.OutputFlowerColor,change.OutputQuality??(offspring?0:proof.OutputSlots.Single(slot=>slot.Slot==outputSlot).Quality));
            if(created==null||created.Stack!=output.Quantity||
                created.QualifiedItemId!=itemId||
                created.Stack>created.maximumStackSize())
                return PlayerSlotWriteStatus.Rejected;

            var resolved=SmapiMaterialBinding.Resolve(created,saveId,candidate,
                mapping.SpeciesId,GeneticMaterialKind.Individual);
            if(resolved.Status!=MaterialBindingStatus.Resolved||
                resolved.Material?.State!="core.active"||
                resolved.Material.Record.MaterialId!=output.MaterialId||
                resolved.Material.Quantity!=output.Quantity)
                return PlayerSlotWriteStatus.Rejected;

            createdFingerprint=SmapiItemFingerprint.Compute(created);
            proof.Player.Items[outputSlot]=created;
            if(!ReferenceEquals(proof.Player.Items[outputSlot],created)||
                SmapiItemFingerprint.Compute(created)!=createdFingerprint)
                throw new InvalidOperationException("Harvest output slot write verification failed.");

            applied=true;
            return PlayerSlotWriteStatus.Applied;
        }
        catch
        {
            return TryRollback()
                ?PlayerSlotWriteStatus.Rejected
                :PlayerSlotWriteStatus.RecoveryRequired;
        }
    }

    /// <summary>只移除本次写入且身份指纹仍未变化的同一物品。</summary>
    internal bool TryRollback()
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(Game1.player,proof.Player)||
            proof.Player.Items.Count<=outputSlot)return false;
        var actual=proof.Player.Items[outputSlot];
        if(created==null)return !applied&&actual==null;
        if(!ReferenceEquals(actual,created))return !applied&&actual==null;
        if(createdFingerprint==null||SmapiItemFingerprint.Compute(created)!=createdFingerprint)
            return false;

        try
        {
            proof.Player.Items[outputSlot]=null;
            bool restored=proof.Player.Items[outputSlot]==null;
            if(restored)applied=false;
            return restored;
        }
        catch{return false;}
    }

    private bool TryGetOutputChange(InventorySlotChange change,string itemId)
    {
        if(plan.AdapterId!=SmapiInventoryScanner.AdapterId||
            !plan.TransactionId.StartsWith("core.harvest",StringComparison.Ordinal))
            return false;

        if(IsOffspring(change))
            return proof.OffspringSlot is { } seed&&seed.Slot==outputSlot&&seed.Address==change.Address&&
                change.Before==null&&change.After?.Quantity==1&&
                (change.OutputQuality??0)==0&&change.OutputFlowerColor==null&&
                itemId=="(O)"+proof.Evidence.SeedObjectId;
        var reserved=proof.OutputSlots.SingleOrDefault(slot=>slot.Slot==outputSlot);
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
            !ReferenceEquals(Game1.currentLocation,proof.Location)||
            !ReferenceEquals(proof.Player.currentLocation,proof.Location)||
            proof.Player.Items.Count<=outputSlot)return false;

        if(!proof.Location.terrainFeatures.TryGetValue(proof.Tile,out var feature)||
            !ReferenceEquals(feature,proof.Dirt))return false;

        // Outputs are written before the Crop lifecycle mutation so an interrupted
        // partial output set leaves the original Crop available for recovery.
        if(!ReferenceEquals(proof.Dirt.crop,proof.Crop))return false;
        return !requireEmpty||proof.Player.Items[outputSlot]==null;
    }
}
