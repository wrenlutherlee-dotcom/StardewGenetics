using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>
/// 收获产物合并到已有兼容背包堆叠的精确物理写入尝试：
/// 仅在同一次收获物理批次内更新目标 Item 的原位数量与材料绑定，失败时按精确前后态补偿。
/// </summary>
internal sealed class SmapiHarvestMergeOutputAttempt : IHostHarvestPreparedWrite
{
    private readonly SmapiHarvestSlotProof proof;
    private readonly Item targetItem;
    private readonly string bindingKey;
    private readonly string stableFingerprint;
    private readonly int slot;
    private readonly (int Stack,string? Binding) beforeState;
    private readonly (int Stack,string? Binding) afterState;
    private bool attempted;
    private bool applied;
    private bool restored;

    private SmapiHarvestMergeOutputAttempt(SmapiHarvestSlotProof proof,Item targetItem,string bindingKey,
        string stableFingerprint,int slot,(int Stack,string? Binding) beforeState,
        (int Stack,string? Binding) afterState)
    {
        this.proof=proof;
        this.targetItem=targetItem;
        this.bindingKey=bindingKey;
        this.stableFingerprint=stableFingerprint;
        this.slot=slot;
        this.beforeState=beforeState;
        this.afterState=afterState;
    }

    internal static SmapiHarvestMergeOutputAttempt? TryCreate(SmapiHarvestSlotProof proof,string saveId,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> current,Func<string,TrackedMaterial?> candidate,
        SmapiHarvestOutputSlot outputSlot,InventorySlotChange change)
    {
        try
        {
            if(proof==null||outputSlot==null||!outputSlot.Merge||change==null||
                change.Before==null||change.After==null||
                change.Address!=outputSlot.Address||change.Before.Address!=change.Address||
                change.After.Address!=change.Address||
                string.IsNullOrWhiteSpace(outputSlot.PreviousMaterialId)||
                string.IsNullOrWhiteSpace(outputSlot.MergedMaterialId)||
                change.Before.MaterialId!=outputSlot.PreviousMaterialId||
                change.Before.Quantity!=outputSlot.PreviousQuantity||
                change.After.MaterialId!=outputSlot.MergedMaterialId||
                change.After.Quantity!=outputSlot.PreviousQuantity+1||
                change.OutputQuality!=outputSlot.Quality||
                !Context.IsMainPlayer||!ReferenceEquals(Game1.player,proof.Player)||
                string.IsNullOrWhiteSpace(saveId)||bindings==null||current==null||candidate==null)
                return null;
            int slot=outputSlot.Slot;
            if(slot<0||slot>=proof.Player.Items.Count||proof.Player.Items[slot] is not Item targetItem||
                !SmapiGeneticItemFactory.SupportsBatchItem(targetItem)||
                targetItem.Stack!=change.Before.Quantity||
                targetItem.Stack>=targetItem.maximumStackSize()||
                targetItem.Stack+1!=change.After.Quantity||
                (targetItem is StardewValley.Object qualityObject?qualityObject.Quality:0)!=
                    outputSlot.Quality||
                string.IsNullOrWhiteSpace(outputSlot.PreviousPhysicalFingerprint)||
                string.IsNullOrWhiteSpace(outputSlot.PreviousBindingRaw)||
                SmapiItemFingerprint.Compute(targetItem)!=outputSlot.PreviousPhysicalFingerprint||
                !targetItem.modData.TryGetValue(SmapiMaterialBinding.Key,out var bindingRaw)||
                bindingRaw!=outputSlot.PreviousBindingRaw||
                !MaterialBindingCodec.TryDecode(bindingRaw,out var binding)||binding==null||
                binding.SaveId!=saveId||binding.MaterialId!=change.Before.MaterialId)
                return null;
            string? species=HostMaterialEntityLookupLogic.ResolvePhysicalItemSpecies(bindings,
                targetItem.QualifiedItemId);
            if(string.IsNullOrWhiteSpace(species))return null;
            var before=current(change.Before.MaterialId);
            var after=candidate(change.After.MaterialId);
            if(before==null||before.State!="core.active"||before.Quantity!=change.Before.Quantity||
                before.Record.MaterialId!=change.Before.MaterialId||
                before.Record.Material.Kind!=GeneticMaterialKind.Individual||
                before.Record.Material.Identity.SpeciesId!=species||
                after==null||after.State!="core.active"||after.Quantity!=change.After.Quantity||
                after.Record.MaterialId!=change.After.MaterialId||
                after.Record.Material.Kind!=GeneticMaterialKind.Individual||
                after.Record.Material.Identity.SpeciesId!=species)
                return null;
            string stableFingerprint=SmapiItemFingerprint.Compute(targetItem,true);
            if(string.IsNullOrWhiteSpace(stableFingerprint))return null;
            string nextBinding=MaterialBindingCodec.Encode(new(1,saveId,change.After.MaterialId));
            if(MaterialBindingCodec.Resolve(nextBinding,saveId,change.After.Quantity,candidate,species,
                GeneticMaterialKind.Individual).Status!=MaterialBindingStatus.Resolved)return null;
            var beforeState=(Stack:change.Before.Quantity,Binding:(string?)bindingRaw);
            var afterState=(Stack:change.After.Quantity,Binding:(string?)nextBinding);
            return new SmapiHarvestMergeOutputAttempt(proof,targetItem,SmapiMaterialBinding.Key,
                stableFingerprint,slot,beforeState,afterState);
        }
        catch{return null;}
    }

    private bool SessionAvailable()
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(Game1.player,proof.Player)||
            !HostPlantSite.IsLoaded(proof.Location)||
            slot<0||slot>=proof.Player.Items.Count||
            !ReferenceEquals(proof.Player.Items[slot],targetItem))
            return false;
        if(!proof.IsJunimoRoute&&
            (!ReferenceEquals(Game1.currentLocation,proof.Location)||
             !ReferenceEquals(proof.Player.currentLocation,proof.Location)))
            return false;
        return string.Equals(SmapiItemFingerprint.Compute(targetItem,true),stableFingerprint,
            StringComparison.Ordinal);
    }

    private bool CanApplyReady()
        =>SessionAvailable()&&HostPlantSite.Matches(proof.Location,proof.Tile,proof.Dirt,proof.IsPot)&&
            ReferenceEquals(proof.Dirt.crop,proof.Crop)&&ReadState()==beforeState;

    private (int Stack,string? Binding) ReadState()=>
        (targetItem.Stack,targetItem.modData.TryGetValue(bindingKey,out var raw)?raw:null);

    private void WriteState((int Stack,string? Binding) state)
    {
        targetItem.Stack=state.Stack;
        if(state.Binding==null)targetItem.modData.Remove(bindingKey);
        else targetItem.modData[bindingKey]=state.Binding;
    }

    public bool IsReady()=>!attempted&&!applied&&CanApplyReady();

    public bool IsApplied()=>applied&&!restored&&SessionAvailable()&&ReadState()==afterState;

    private bool TryApply()
    {
        if(!IsReady())return false;
        // 在修改任何实体字段前登记尝试，确保中途异常仍进入精确补偿。
        attempted=true;
        WriteState(afterState);
        applied=SessionAvailable()&&ReadState()==afterState;
        return applied;
    }

    private bool TryRollback()
    {
        if(!attempted||restored)return true;
        try
        {
            if(!SessionAvailable())return false;
            var actual=ReadState();
            if(actual==beforeState)
            {
                restored=true;
                return true;
            }
            if(actual!=afterState)return false;
            WriteState(beforeState);
            restored=SessionAvailable()&&ReadState()==beforeState;
            return restored;
        }
        catch{return false;}
    }

    public HostSlotMutation Mutation=>new(TryApply,TryRollback);
}
