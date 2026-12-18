namespace StardewGenetics.Core.Integration;

public sealed record PhysicalSlotRequirement(InventoryAddress Address,ObservedInventorySlot? Expected,int Consume=0);
public sealed record PhysicalInventoryGuard(long Revision,IReadOnlyList<PhysicalSlotRequirement> Requirements)
{
    /// <summary>为遗传库存计划生成实体前置条件；未登记物品不能当作空槽。</summary>
    public static PhysicalInventoryGuard? ForPlan(GeneticInventorySnapshot snapshot,
        GeneticInventoryPlan plan,IEnumerable<ObservedInventorySlot> observations)=>
        Create(snapshot,plan,observations,allowControlledClonalOutputIncrease:false);

    /// <summary>
    /// 仅用于受控无性克隆产出的专门守卫：计划必须恰为“消耗一个来源槽 + 在同一未绑定实体输出槽
    /// 创建唯一新克隆材料”，并且只允许该已映射未绑定输出槽按计划数量增加；普通计划、已绑定物品、
    /// 数量下降、其他形状计划或宿主异常恢复路径不得使用该放宽。
    /// </summary>
    public static PhysicalInventoryGuard? ForControlledClonalOutput(GeneticInventorySnapshot snapshot,
        GeneticInventoryPlan plan,IEnumerable<ObservedInventorySlot> observations)=>
        ControlledClonalOutputPlan(plan)?Create(snapshot,plan,observations,
            allowControlledClonalOutputIncrease:true):null;

    private static bool ControlledClonalOutputPlan(GeneticInventoryPlan? plan)
    {
        if(plan?.Changes==null||plan.Changes.Count!=2)return false;
        var source=plan.Changes[0];
        var output=plan.Changes[1];
        if(source==null||output==null||source.Address==null||output.Address==null||
            source.Address==output.Address||source.Before==null||
            source.Before.Address!=source.Address||string.IsNullOrWhiteSpace(source.Before.MaterialId)||
            source.Before.Quantity<=0||source.OutputQuality!=null||source.OutputFlowerColor!=null)
            return false;
        if(source.After!=null&&(source.After.Address!=source.Address||
            source.After.MaterialId!=source.Before.MaterialId||source.After.Quantity<=0||
            source.After.Quantity>=source.Before.Quantity))return false;
        if(output.Before!=null||output.After==null||output.After.Address!=output.Address||
            string.IsNullOrWhiteSpace(output.After.MaterialId)||output.After.Quantity<=0||
            output.After.MaterialId==source.Before.MaterialId||output.OutputFlowerColor!=null)
            return false;
        return true;
    }

    private static PhysicalInventoryGuard? Create(GeneticInventorySnapshot snapshot,
        GeneticInventoryPlan plan,IEnumerable<ObservedInventorySlot> observations,
        bool allowControlledClonalOutputIncrease)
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
                // 普通计划要求数量精确相等，仅受控克隆产出的专用守卫允许按计划增加数量。
                if(actual!=null)
                {
                    bool mappedUnbound=actual.Binding==null&&actual.RequireSpeciesMapping&&
                        actual.CarrierDefinitionId==null&&!string.IsNullOrWhiteSpace(actual.SpeciesId)&&
                        change.After!=null&&actual.Quantity>0&&
                        (allowControlledClonalOutputIncrease
                            ?actual.Quantity<=change.After.Quantity
                            :actual.Quantity==change.After.Quantity)&&
                        !string.IsNullOrWhiteSpace(actual.PhysicalFingerprint);
                    if(!mappedUnbound)return null;
                }
                requirements.Add(new(change.Address,actual));
                continue;
            }
            else if(actual==null||actual.Quantity!=change.Before.Quantity||
                string.IsNullOrWhiteSpace(actual.PhysicalFingerprint)||
                (actual.Binding==null&&actual.InheritanceCarrierBinding==null)||
                (actual.Binding!=null&&actual.InheritanceCarrierBinding!=null))return null;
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
                actual.InheritanceCarrierBinding!=null||actual.Quantity<requirement.Consume))return false;
        }
        return true;
    }
}
