using System.Globalization;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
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
    bool SupportedItemType);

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
    HostGeneBankTemplate? OutputTemplate);

/// <summary>
/// 种质库生产物理槽写入准备规则：严格区分空槽新建输出与已有遗传槽修改，
/// 验证快照、观察、绑定、模板与候选材料，不执行写入或补偿。
/// </summary>
internal static class HostGeneBankSlotWriteRules
{
    internal static IReadOnlyList<HostGeneBankSlotWriteSpec>? Prepare(
        GeneticInventorySnapshot? baseline,GeneticInventoryPlan? plan,
        IReadOnlyList<ObservedInventorySlot>? observations,string? playerContainer,
        int slotCount,Func<int,HostGeneBankPhysicalSlotState?>? readSlot,
        SpeciesBindings? bindings,Func<string,TrackedMaterial?>? candidate,string? saveId,
        HostGeneBankTemplate? outputTemplate)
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
                    state.HasItem||state.Stack!=0||state.BindingRaw!=null||state.Template!=null||
                    observed!=null||!ValidateOutputTemplate(outputTemplate,change.After,bindings,candidate))
                    return null;
                specs.Add(new HostGeneBankSlotWriteSpec(change.Address,index,
                    HostGeneBankSlotWriteKind.CreateOutput,null,0,null,null,null,
                    change.After.MaterialId,change.After.Quantity,outputTemplate));
                continue;
            }

            if(!baselineByAddress.TryGetValue(change.Address,out var beforeSlot)||
                beforeSlot!=change.Before||!state.HasItem||!state.SupportedItemType||
                string.IsNullOrWhiteSpace(state.QualifiedItemId)||state.Stack!=change.Before.Quantity||
                state.MaximumStack<=0||state.Template==null||!state.Template.Valid()||
                !string.Equals(state.Template.QualifiedItemId,state.QualifiedItemId,StringComparison.Ordinal)||
                observed==null||string.IsNullOrWhiteSpace(observed.Binding)||
                string.IsNullOrWhiteSpace(observed.PhysicalFingerprint)||
                observed.Quantity!=change.Before.Quantity||
                !string.Equals(state.BindingRaw,observed.Binding,StringComparison.Ordinal)||
                !string.Equals(state.PhysicalFingerprint,observed.PhysicalFingerprint,StringComparison.Ordinal)||
                !MaterialBindingCodec.TryDecode(observed.Binding,out var beforeBinding)||
                beforeBinding==null||!string.Equals(beforeBinding.SaveId,saveId,StringComparison.Ordinal)||
                !string.Equals(beforeBinding.MaterialId,change.Before.MaterialId,StringComparison.Ordinal)||
                outputTemplate==null||!outputTemplate.Valid()||!state.Template.Equals(outputTemplate))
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
            var mapping=bindings.Find("stardew",state.QualifiedItemId,HostGeneBank.ItemRole);
            if(mapping==null||mapping.CarrierDefinitionId!=null||
                !string.Equals(mapping.SpeciesId,
                    candidate(change.After.MaterialId)?.Record.Material.Identity.SpeciesId,StringComparison.Ordinal)||
                !ValidateTemplateMaterial(outputTemplate,bindings,candidate,change.After.MaterialId,
                    change.After.Quantity,allowStored:false))
                return null;
            var nextBinding=MaterialBindingCodec.Encode(new MaterialBinding(1,saveId,change.After.MaterialId));
            if(MaterialBindingCodec.Resolve(nextBinding,saveId,change.After.Quantity,candidate,
                mapping.SpeciesId,GeneticMaterialKind.Individual).Status!=MaterialBindingStatus.Resolved)
                return null;
            specs.Add(new HostGeneBankSlotWriteSpec(change.Address,index,
                HostGeneBankSlotWriteKind.MergeIntoStack,state.QualifiedItemId,change.Before.Quantity,
                observed.PhysicalFingerprint,observed.Binding,nextBinding,change.After.MaterialId,
                change.After.Quantity,outputTemplate));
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
        var mapping=bindings.Find("stardew",template.QualifiedItemId,HostGeneBank.ItemRole);
        if(mapping==null||mapping.CarrierDefinitionId!=null)return false;
        var material=find(materialId!);
        if(material==null||!string.Equals(material.Record.MaterialId,materialId,StringComparison.Ordinal)||
            material.Record.Material.Kind!=GeneticMaterialKind.Individual||
            !string.Equals(material.Record.Material.Identity.SpeciesId,mapping.SpeciesId,StringComparison.Ordinal)||
            material.State is not ("core.active" or "core.stored")||
            material.State=="core.stored"&&!allowStored||
            exactQuantity.HasValue&&material.Quantity!=exactQuantity.Value)return false;
        return true;
    }
}
