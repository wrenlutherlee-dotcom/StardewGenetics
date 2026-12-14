using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.History;

namespace StardewGenetics.Core.Integration;

/// <summary>单份遗传材料的槽位转移规划，不创建或复制遗传记录。</summary>
public static class CarrierTransferPlan
{
    public static bool TryPrepare(string transactionId,GeneticInventorySnapshot snapshot,
        InventoryAddress source,InventoryAddress target,SpeciesBinding targetMapping,
        CarrierService carriers,Func<string,TrackedMaterial?> find,out GeneticInventoryPlan? plan)
    {
        plan=null;
        if(!GeneticInventoryValidation.Valid(snapshot)||source==target||
            targetMapping==null||targetMapping.CarrierDefinitionId==null)return false;
        var sourceSlot=snapshot.Slots.SingleOrDefault(x=>x.Address==source);
        if(sourceSlot==null||sourceSlot.Quantity!=1||snapshot.Slots.Any(x=>x.Address==target))return false;
        var material=find(sourceSlot.MaterialId);
        if(material==null||material.Record.MaterialId!=sourceSlot.MaterialId||material.Quantity!=1||
            material.State!="core.active"&&material.State!="core.stored"||
            !CarrierBindingValidation.Accepts(targetMapping,carriers,material.Record))return false;
        var candidate=new GeneticInventoryPlan(transactionId,snapshot.AdapterId,snapshot.Revision,
            Array.AsReadOnly(new[]{
                new InventorySlotChange(source,sourceSlot,null),
                new InventorySlotChange(target,null,sourceSlot with {Address=target})
            }));
        if(!GeneticInventoryValidation.TryProject(snapshot,candidate,out _))return false;
        plan=candidate;return true;
    }
}
