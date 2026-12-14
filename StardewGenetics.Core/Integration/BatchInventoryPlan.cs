namespace StardewGenetics.Core.Integration;

/// <summary>生成批次库存候选计划；核心生命周期事务须独立验证并联合提交。</summary>
public static class BatchInventoryPlan
{
    public static GeneticInventoryPlan? Split(string transactionId,GeneticInventorySnapshot snapshot,
        InventoryAddress source,InventoryAddress target,string outputId,int quantity)
    {
        if(!GeneticInventoryValidation.Valid(snapshot)||source==target||
            string.IsNullOrWhiteSpace(outputId)||snapshot.Slots.Any(x=>x.MaterialId==outputId||x.Address==target))return null;
        var original=snapshot.Slots.SingleOrDefault(x=>x.Address==source);
        if(original==null||quantity<=0||quantity>=original.Quantity)return null;
        return Prepare(transactionId,snapshot,new[]{
            new InventorySlotChange(source,original,original with {Quantity=original.Quantity-quantity}),
            new InventorySlotChange(target,null,new(target,outputId,quantity))
        });
    }
    public static GeneticInventoryPlan? Merge(string transactionId,GeneticInventorySnapshot snapshot,
        InventoryAddress source,InventoryAddress target,string outputId,int maximumStack)
    {
        if(!GeneticInventoryValidation.Valid(snapshot)||source==target||maximumStack<=0||
            string.IsNullOrWhiteSpace(outputId)||snapshot.Slots.Any(x=>x.MaterialId==outputId))return null;
        var first=snapshot.Slots.SingleOrDefault(x=>x.Address==source);
        var second=snapshot.Slots.SingleOrDefault(x=>x.Address==target);
        if(first==null||second==null||(long)first.Quantity+second.Quantity>maximumStack)return null;
        return Prepare(transactionId,snapshot,new[]{
            new InventorySlotChange(source,first,null),
            new InventorySlotChange(target,second,new(target,outputId,first.Quantity+second.Quantity))
        });
    }
    private static GeneticInventoryPlan? Prepare(string id,GeneticInventorySnapshot snapshot,InventorySlotChange[] changes)
    {
        var plan=new GeneticInventoryPlan(id,snapshot.AdapterId,snapshot.Revision,Array.AsReadOnly(changes));
        return GeneticInventoryValidation.TryProject(snapshot,plan,out _)?plan:null;
    }
}
