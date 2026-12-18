namespace StardewGenetics.Core.Integration;

public sealed record PhysicalSlotRequirement(InventoryAddress Address,ObservedInventorySlot? Expected,int Consume=0);
public sealed record PhysicalInventoryGuard(long Revision,IReadOnlyList<PhysicalSlotRequirement> Requirements)
{
    /// <summary>为遗传库存计划生成实体前置条件；未登记物品不能当作空槽。</summary>
    public static PhysicalInventoryGuard? ForPlan(GeneticInventorySnapshot snapshot,
        GeneticInventoryPlan plan,IEnumerable<ObservedInventorySlot> observations)
    {
        if(!GeneticInventoryValidation.TryProject(snapshot,plan,out _))return null;
        var slots=new Dictionary<InventoryAddress,ObservedInventorySlot>();
        foreach(var slot in observations)
            if(slot==null||slot.Address==null||slot.Address.AdapterId!=snapshot.AdapterId||
                !slots.TryAdd(slot.Address,slot))return null;
        var requirements=new List<PhysicalSlotRequirement>();
        foreach(var change in plan.Changes)
        {
            var actual=slots.GetValueOrDefault(change.Address);
            if(change.Before==null)
            {
                // 新遗传库存身份既可以对应真正空槽，也可以登记为已映射的未绑定实体物品；
                // 产出数量策略仅允许在同一实体上保持不变或增加，最终仍由业务适配器精确核验。
                if(actual!=null)
                {
                    bool mappedUnbound=actual.Binding==null&&actual.RequireSpeciesMapping&&
                        actual.CarrierDefinitionId==null&&!string.IsNullOrWhiteSpace(actual.SpeciesId)&&
                        change.After!=null&&actual.Quantity<=change.After.Quantity&&
                        !string.IsNullOrWhiteSpace(actual.PhysicalFingerprint);
                    if(!mappedUnbound)return null;
                }
                requirements.Add(new(change.Address,actual));
                continue;
            }
            else if(actual==null||actual.Binding==null||actual.Quantity!=change.Before.Quantity||
                string.IsNullOrWhiteSpace(actual.PhysicalFingerprint))return null;
            requirements.Add(new(change.Address,actual));
        }
        return new(snapshot.Revision,requirements.AsReadOnly());
    }

    /// <summary>校验完整观察范围中的槽位前置条件；不执行消耗或写入。</summary>
    public bool Matches(long revision,IEnumerable<ObservedInventorySlot> observations,
        IReadOnlyCollection<string> coveredContainers,string adapterId)
    {
        if(Revision<0||revision!=Revision||Requirements==null||Requirements.Count==0||
            string.IsNullOrWhiteSpace(adapterId))return false;
        var slots=new Dictionary<InventoryAddress,ObservedInventorySlot>();
        foreach(var slot in observations)
        {
            if(slot==null||slot.Address==null||slot.Address.AdapterId!=adapterId||
                !coveredContainers.Contains(slot.Address.ContainerId)||slot.Quantity<=0||
                !slots.TryAdd(slot.Address,slot))return false;
        }
        var seen=new HashSet<InventoryAddress>();
        foreach(var requirement in Requirements)
        {
            if(requirement==null||requirement.Address==null||
                requirement.Address.AdapterId!=adapterId||
                string.IsNullOrWhiteSpace(requirement.Address.SlotId)||
                !coveredContainers.Contains(requirement.Address.ContainerId)||
                !seen.Add(requirement.Address)||requirement.Consume<0)return false;
            var actual=slots.GetValueOrDefault(requirement.Address);
            if(actual!=requirement.Expected)return false;
            if(actual!=null&&string.IsNullOrWhiteSpace(actual.PhysicalFingerprint))return false;
            if(requirement.Consume>0&&(actual==null||actual.Binding!=null||
                actual.Quantity<requirement.Consume))return false;
        }
        return true;
    }
}
