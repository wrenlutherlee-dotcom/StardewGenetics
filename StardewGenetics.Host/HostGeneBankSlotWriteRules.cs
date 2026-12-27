using System.Globalization;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>种质库联合事务产生的玩家背包物理槽写入类别。</summary>
internal enum HostGeneBankSlotWriteKind
{
    Remove,
    ReduceQuantity,
    MergeIntoStack,
    CreateOutput
}

/// <summary>生产槽写入准备使用的实际槽位只读状态；仅描述指定物理槽。</summary>
internal sealed record HostGeneBankPhysicalSlotState(
    int SlotIndex,
    bool Available,
    bool HasItem,
    string? QualifiedItemId,
    int Stack,
    int MaximumStack,
    HostGeneBankTemplate? Template,
    string? BindingRaw,
    string? PhysicalFingerprint,
    bool SupportedItemType,
    string? CarrierBindingRaw = null);

/// <summary>通过严格前态校验后的玩家物理槽写入描述；不包含可写游戏对象。</summary>
internal sealed record HostGeneBankSlotWriteSpec(
    InventoryAddress Address,
    int SlotIndex,
    HostGeneBankSlotWriteKind Kind,
    string? ExpectedItemId,
    int ExpectedQuantity,
    string? ExpectedFingerprint,
    string? BeforeBinding,
    string? AfterBinding,
    string? AfterMaterialId,
    int AfterQuantity,
    HostGeneBankTemplate? OutputTemplate)
{
    /// <summary>B6.3 该物理槽写入针对已装载单等位基因载体而非普通遗传材料</summary>
    public bool IsCarrier {get;init;}
    /// <summary>载体写入前绑定原文（Remove/ReduceQuantity/MergeIntoStack）</summary>
    public string? BeforeCarrierBinding {get;init;}
    /// <summary>载体写入后绑定原文（ReduceQuantity/MergeIntoStack）</summary>
    public string? AfterCarrierBinding {get;init;}
    /// <summary>该物理槽写入的普通遗传材料是完整配子（新建输出时绑定与解析使用 Gamete 类型）</summary>
    public bool IsGamete {get;init;}
}

/// <summary>
/// 种质库生产物理槽写入准备规则：严格区分空槽新建输出与已有遗传槽修改，
/// 验证快照、观察、绑定（材料或已装载载体）、模板与候选材料/载体，不执行写入或补偿。
/// </summary>
internal static class HostGeneBankSlotWriteRules
{
    internal static IReadOnlyList<HostGeneBankSlotWriteSpec>? Prepare(
        GeneticInventorySnapshot? baseline,GeneticInventoryPlan? plan,
        IReadOnlyList<ObservedInventorySlot>? observations,string? playerContainer,
        int slotCount,Func<int,HostGeneBankPhysicalSlotState?>? readSlot,
        SpeciesBindings? bindings,Func<string,TrackedMaterial?>? candidate,string? saveId,
        HostGeneBankTemplate? outputTemplate,
        Func<string,TrackedCarrier?>? findCarrier=null,InheritanceDefinitionRegistry? inheritance=null)
    {
        if(baseline==null||plan==null||observations==null||readSlot==null||bindings==null||
            candidate==null||string.IsNullOrWhiteSpace(playerContainer)||
            string.IsNullOrWhiteSpace(saveId)||slotCount<0||
            baseline.AdapterId!=HostGeneBank.AdapterId||plan.AdapterId!=HostGeneBank.AdapterId||
            plan.Changes==null||plan.Changes.Count==0||!GeneticInventoryValidation.Valid(baseline)||
            !GeneticInventoryValidation.TryProject(baseline,plan,out _))
            return null;

        var baselineByAddress=new Dictionary<InventoryAddress,GeneticInventorySlot>();
        foreach(var slot in baseline.Slots)
        {
            if(slot==null||slot.Address==null||!baselineByAddress.TryAdd(slot.Address,slot))return null;
        }

        var observationsByAddress=new Dictionary<InventoryAddress,ObservedInventorySlot>();
        foreach(var observation in observations)
        {
            if(observation==null||observation.Address==null||
                !observationsByAddress.TryAdd(observation.Address,observation))return null;
        }

        var specs=new List<HostGeneBankSlotWriteSpec>();
        foreach(var change in plan.Changes)
        {
            if(change==null||change.Address==null||change.OutputQuality!=null||
                change.OutputFlowerColor!=null||change.Address.AdapterId!=HostGeneBank.AdapterId)
                return null;
            if(HostGeneBankAddress.IsCanonical(change.Address))continue;
            if(change.Address.ContainerId!=playerContainer||change.Address.SlotId=="cursor"||
                string.IsNullOrWhiteSpace(change.Address.SlotId)||
                !int.TryParse(change.Address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,
                    out int index)||index<0||index>=slotCount||
                index.ToString(CultureInfo.InvariantCulture)!=change.Address.SlotId)
                return null;
            var state=readSlot(index);
            if(state==null||state.SlotIndex!=index||!state.Available)return null;
            observationsByAddress.TryGetValue(change.Address,out var observed);

            if(change.Before==null)
            {
                if(change.After==null||baselineByAddress.ContainsKey(change.Address)||
                    state.HasItem||state.Stack!=0||state.BindingRaw!=null||state.CarrierBindingRaw!=null||
                    state.Template!=null||observed!=null)
                    return null;
                var carrier=findCarrier?.Invoke(change.After.MaterialId);
                bool isCarrier=carrier?.Carrier?.Payload!=null;
                if(isCarrier)
                {
                    if(!ValidateCarrierMaterial(outputTemplate,findCarrier,change.After.MaterialId,
                        change.After.Quantity,allowStored:false,inheritance))return null;
                    specs.Add(new HostGeneBankSlotWriteSpec(change.Address,index,
                        HostGeneBankSlotWriteKind.CreateOutput,null,0,null,null,null,
                        change.After.MaterialId,change.After.Quantity,outputTemplate)
                    {
                        IsCarrier=true
                    });
                }
                else
                {
                    if(!ValidateOutputTemplate(outputTemplate,change.After,bindings,candidate))return null;
                    bool gamete=candidate(change.After.MaterialId)?.Record.Material.Kind==
                        GeneticMaterialKind.Gamete;
                    specs.Add(new HostGeneBankSlotWriteSpec(change.Address,index,
                        HostGeneBankSlotWriteKind.CreateOutput,null,0,null,null,null,
                        change.After.MaterialId,change.After.Quantity,outputTemplate){IsGamete=gamete});
                }
                continue;
            }

            if(!baselineByAddress.TryGetValue(change.Address,out var beforeSlot)||
                beforeSlot!=change.Before||!state.HasItem||!state.SupportedItemType||
                string.IsNullOrWhiteSpace(state.QualifiedItemId)||state.Stack!=change.Before.Quantity||
                state.MaximumStack<=0||state.Template==null||!state.Template.Valid()||
                !string.Equals(state.Template.QualifiedItemId,state.QualifiedItemId,StringComparison.Ordinal)||
                observed==null||string.IsNullOrWhiteSpace(observed.PhysicalFingerprint)||
                observed.Quantity!=change.Before.Quantity||
                !string.Equals(state.PhysicalFingerprint,observed.PhysicalFingerprint,StringComparison.Ordinal)||
                outputTemplate==null||!outputTemplate.Valid()||!state.Template.Equals(outputTemplate))
                return null;

            var beforeCarrier=findCarrier?.Invoke(change.Before.MaterialId);
            bool carrierSlot=beforeCarrier?.Carrier?.Payload!=null;
            if(carrierSlot)
            {
                if(string.IsNullOrWhiteSpace(observed.InheritanceCarrierBinding)||
                    observed.Binding!=null||string.IsNullOrWhiteSpace(state.CarrierBindingRaw)||
                    !string.Equals(state.CarrierBindingRaw,observed.InheritanceCarrierBinding,
                        StringComparison.Ordinal)||
                    !InheritanceCarrierBindingCodec.TryDecode(observed.InheritanceCarrierBinding,
                        out var beforeBinding)||beforeBinding==null||
                    !string.Equals(beforeBinding.SaveId,saveId,StringComparison.Ordinal)||
                    !string.Equals(beforeBinding.CarrierMaterialId,change.Before.MaterialId,
                        StringComparison.Ordinal)||
                    !ValidateCarrierDescriptor(outputTemplate,findCarrier,change.Before.MaterialId,inheritance))
                    return null;

                if(change.After==null)
                {
                    specs.Add(new HostGeneBankSlotWriteSpec(change.Address,index,
                        HostGeneBankSlotWriteKind.Remove,state.QualifiedItemId,change.Before.Quantity,
                        observed.PhysicalFingerprint,null,null,null,0,outputTemplate)
                    {
                        IsCarrier=true,
                        BeforeCarrierBinding=observed.InheritanceCarrierBinding
                    });
                    continue;
                }

                if(change.After.Quantity<=0||change.After.Quantity>state.MaximumStack)return null;
                if(string.Equals(change.After.MaterialId,change.Before.MaterialId,StringComparison.Ordinal))
                {
                    if(change.After.Quantity>=change.Before.Quantity||
                        !ValidateCarrierMaterial(outputTemplate,findCarrier,change.After.MaterialId,
                            change.After.Quantity,allowStored:false,inheritance))
                        return null;
                    specs.Add(new HostGeneBankSlotWriteSpec(change.Address,index,
                        HostGeneBankSlotWriteKind.ReduceQuantity,state.QualifiedItemId,
                        change.Before.Quantity,observed.PhysicalFingerprint,null,null,
                        change.After.MaterialId,change.After.Quantity,outputTemplate)
                    {
                        IsCarrier=true,
                        BeforeCarrierBinding=observed.InheritanceCarrierBinding,
                        AfterCarrierBinding=observed.InheritanceCarrierBinding
                    });
                    continue;
                }

                if(change.After.Quantity<=change.Before.Quantity)return null;
                var nextCarrierBinding=InheritanceCarrierBindingCodec.Encode(new(1,saveId,change.After.MaterialId));
                if(!ValidateCarrierMaterial(outputTemplate,findCarrier,change.After.MaterialId,
                    change.After.Quantity,allowStored:false,inheritance)||
                    InheritanceCarrierBindingCodec.Resolve(nextCarrierBinding,saveId,change.After.Quantity,
                        findCarrier!,state.QualifiedItemId).Status!=InheritanceCarrierBindingStatus.Resolved)
                    return null;
                specs.Add(new HostGeneBankSlotWriteSpec(change.Address,index,
                    HostGeneBankSlotWriteKind.MergeIntoStack,state.QualifiedItemId,
                    change.Before.Quantity,observed.PhysicalFingerprint,null,null,
                    change.After.MaterialId,change.After.Quantity,outputTemplate)
                {
                    IsCarrier=true,
                    BeforeCarrierBinding=observed.InheritanceCarrierBinding,
                    AfterCarrierBinding=nextCarrierBinding
                });
                continue;
            }

            if(!string.IsNullOrWhiteSpace(observed.InheritanceCarrierBinding)||
                observed.Binding==null||string.IsNullOrWhiteSpace(observed.Binding)||
                string.IsNullOrWhiteSpace(state.BindingRaw)||
                !string.Equals(state.BindingRaw,observed.Binding,StringComparison.Ordinal)||
                !MaterialBindingCodec.TryDecode(observed.Binding,out var beforeMaterial)||
                beforeMaterial==null||!string.Equals(beforeMaterial.SaveId,saveId,StringComparison.Ordinal)||
                !string.Equals(beforeMaterial.MaterialId,change.Before.MaterialId,StringComparison.Ordinal))
                return null;

            if(change.After==null)
            {
                if(!ValidateTemplateMaterial(outputTemplate,bindings,candidate,change.Before.MaterialId,
                    null,allowStored:true))return null;
                specs.Add(new HostGeneBankSlotWriteSpec(change.Address,index,
                    HostGeneBankSlotWriteKind.Remove,state.QualifiedItemId,change.Before.Quantity,
                    observed.PhysicalFingerprint,observed.Binding,null,null,0,outputTemplate));
                continue;
            }

            if(change.After.Quantity<=0||change.After.Quantity>state.MaximumStack)return null;
            if(string.Equals(change.After.MaterialId,change.Before.MaterialId,StringComparison.Ordinal))
            {
                if(change.After.Quantity>=change.Before.Quantity||
                    !ValidateTemplateMaterial(outputTemplate,bindings,candidate,change.After.MaterialId,
                        change.After.Quantity,allowStored:false))
                    return null;
                specs.Add(new HostGeneBankSlotWriteSpec(change.Address,index,
                    HostGeneBankSlotWriteKind.ReduceQuantity,state.QualifiedItemId,change.Before.Quantity,
                    observed.PhysicalFingerprint,observed.Binding,observed.Binding,change.After.MaterialId,
                    change.After.Quantity,outputTemplate));
                continue;
            }

            if(change.After.Quantity<=change.Before.Quantity)return null;
            var afterMaterial=candidate(change.After.MaterialId);
            var afterKind=afterMaterial?.Record.Material.Kind;
            var mapping=HostGeneBank.FindItemMapping(bindings,state.QualifiedItemId,afterKind);
            if(afterMaterial==null||afterKind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete)||
                mapping==null||
                !string.Equals(mapping.SpeciesId,afterMaterial.Record.Material.Identity.SpeciesId,StringComparison.Ordinal)||
                !ValidateTemplateMaterial(outputTemplate,bindings,candidate,change.After.MaterialId,
                    change.After.Quantity,allowStored:false))
                return null;
            var nextBinding=MaterialBindingCodec.Encode(new MaterialBinding(1,saveId,change.After.MaterialId));
            if(MaterialBindingCodec.Resolve(nextBinding,saveId,change.After.Quantity,candidate,
                mapping.SpeciesId,afterKind.Value).Status!=MaterialBindingStatus.Resolved)
                return null;
            specs.Add(new HostGeneBankSlotWriteSpec(change.Address,index,
                HostGeneBankSlotWriteKind.MergeIntoStack,state.QualifiedItemId,change.Before.Quantity,
                observed.PhysicalFingerprint,observed.Binding,nextBinding,change.After.MaterialId,
                change.After.Quantity,outputTemplate){IsGamete=afterKind==GeneticMaterialKind.Gamete});
        }
        return specs.AsReadOnly();
    }

    private static bool ValidateOutputTemplate(HostGeneBankTemplate? template,GeneticInventorySlot output,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find)
    {
        if(template==null||output==null||output.Quantity<=0||
            !HostGeneBank.ValidIdentifier(output.MaterialId))return false;
        return ValidateTemplateMaterial(template,bindings,find,output.MaterialId,output.Quantity,
            allowStored:false);
    }

    private static bool ValidateTemplateMaterial(HostGeneBankTemplate? template,SpeciesBindings bindings,
        Func<string,TrackedMaterial?> find,string? materialId,int? exactQuantity,bool allowStored)
    {
        if(template==null||!template.Valid()||!HostGeneBank.ValidIdentifier(materialId))return false;
        var material=find(materialId!);
        if(material==null||!string.Equals(material.Record.MaterialId,materialId,StringComparison.Ordinal)||
            material.Record.Material.Kind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete))
            return false;
        var kind=material.Record.Material.Kind;
        var mapping=HostGeneBank.FindItemMapping(bindings,template.QualifiedItemId,kind);
        if(mapping==null||
            !string.Equals(material.Record.Material.Identity.SpeciesId,mapping.SpeciesId,StringComparison.Ordinal)||
            material.State is not ("core.active" or "core.stored")||
            material.State=="core.stored"&&!allowStored||
            exactQuantity.HasValue&&material.Quantity!=exactQuantity.Value)return false;
        return true;
    }

    private static bool ValidateCarrierDescriptor(HostGeneBankTemplate? template,
        Func<string,TrackedCarrier?>? findCarrier,string? carrierId,InheritanceDefinitionRegistry? inheritance)
    {
        if(template==null||!template.Valid()||!HostGeneBank.ValidIdentifier(carrierId)||
            findCarrier==null||inheritance==null)return false;
        var carrier=findCarrier(carrierId!);
        return carrier?.Carrier?.Payload!=null&&
            string.Equals(carrier.Carrier.MaterialId,carrierId,StringComparison.Ordinal)&&
            string.Equals(carrier.Carrier.Payload.ResourceId,template.QualifiedItemId,StringComparison.Ordinal)&&
            InheritanceCarrierValidation.Validate(carrier.Carrier,inheritance).Count==0;
    }

    private static bool ValidateCarrierMaterial(HostGeneBankTemplate? template,
        Func<string,TrackedCarrier?>? findCarrier,string? carrierId,int? exactQuantity,bool allowStored,
        InheritanceDefinitionRegistry? inheritance)
    {
        if(template==null||!template.Valid()||!HostGeneBank.ValidIdentifier(carrierId)||
            findCarrier==null||inheritance==null)return false;
        var carrier=findCarrier(carrierId!);
        if(carrier?.Carrier?.Payload==null||
            !string.Equals(carrier.Carrier.MaterialId,carrierId,StringComparison.Ordinal)||
            !string.Equals(carrier.Carrier.Payload.ResourceId,template.QualifiedItemId,StringComparison.Ordinal)||
            carrier.State is not ("core.active" or "core.stored")||
            carrier.State=="core.stored"&&!allowStored||
            exactQuantity.HasValue&&carrier.Quantity!=exactQuantity.Value)return false;
        return InheritanceCarrierValidation.Validate(carrier.Carrier,inheritance).Count==0;
    }
}
