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
        if(!GeneticInventoryValidation.Valid(snapshot))return null;
        var first=snapshot.Slots.SingleOrDefault(x=>x.Address==source);
        return first==null?null:Merge(transactionId,snapshot,source,target,outputId,maximumStack,first.Quantity);
    }

    /// <summary>按实际转入数量生成合并计划；部分转入时保留来源槽的身份。</summary>
    public static GeneticInventoryPlan? Merge(string transactionId,GeneticInventorySnapshot snapshot,
        InventoryAddress source,InventoryAddress target,string outputId,int maximumStack,int quantity)
    {
        if(!GeneticInventoryValidation.Valid(snapshot)||source==target||maximumStack<=0||
            string.IsNullOrWhiteSpace(outputId)||snapshot.Slots.Any(x=>x.MaterialId==outputId))return null;
        var first=snapshot.Slots.SingleOrDefault(x=>x.Address==source);
        var second=snapshot.Slots.SingleOrDefault(x=>x.Address==target);
        if(first==null||second==null||quantity<=0||quantity>first.Quantity||
            (long)quantity+second.Quantity>maximumStack)return null;
        return Prepare(transactionId,snapshot,new[]{
            new InventorySlotChange(source,first,quantity==first.Quantity?null:first with {Quantity=first.Quantity-quantity}),
            new InventorySlotChange(target,second,new(target,outputId,quantity+second.Quantity))
        });
    }
    /// <summary>部分消耗保留来源身份；整批消耗移除物理槽位。</summary>
    public static GeneticInventoryPlan? Consume(string transactionId,GeneticInventorySnapshot snapshot,
        InventoryAddress address,int quantity)
    {
        if(!GeneticInventoryValidation.Valid(snapshot)||quantity<=0)return null;
        var source=snapshot.Slots.SingleOrDefault(slot=>slot.Address==address);
        if(source==null||quantity>source.Quantity)return null;
        return Prepare(transactionId,snapshot,new[]{new InventorySlotChange(address,source,
            quantity==source.Quantity?null:source with {Quantity=source.Quantity-quantity})});
    }

    /// <summary>仅识别与规范拆分计划完全一致的来源变更，不将普通消耗及产出视为拆分。</summary>
    public static InventorySlotChange? FindSplitSource(GeneticInventorySnapshot snapshot,GeneticInventoryPlan plan)
    {
        if(plan==null||plan.Changes.Count!=2)return null;
        var source=plan.Changes[0];
        var output=plan.Changes[1];
        if(source.Before==null||source.After==null||output.Before!=null||output.After==null)return null;
        var canonical=Split(plan.TransactionId,snapshot,source.Address,output.Address,
            output.After.MaterialId,output.After.Quantity);
        return canonical!=null&&canonical.AdapterId==plan.AdapterId&&
            canonical.ExpectedRevision==plan.ExpectedRevision&&canonical.Changes.SequenceEqual(plan.Changes)
            ?source:null;
    }

    private static GeneticInventoryPlan? Prepare(string id,GeneticInventorySnapshot snapshot,InventorySlotChange[] changes)
    {
        var plan=new GeneticInventoryPlan(id,snapshot.AdapterId,snapshot.Revision,Array.AsReadOnly(changes));
        return GeneticInventoryValidation.TryProject(snapshot,plan,out _)?plan:null;
    }
}
