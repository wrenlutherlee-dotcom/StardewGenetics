using System.Runtime.CompilerServices;
using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>将已验证的遗传库存计划转换为主机背包写入；不执行或持久化事务。</summary>
internal static class SmapiPlayerInventoryPreparation
{
    internal static IReadOnlyList<PlayerSlotWrite>? Prepare(Farmer player,string saveId,
        GeneticInventorySnapshot snapshot,GeneticInventoryPlan plan,PhysicalInventoryGuard guard,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> current,
        Func<string,TrackedMaterial?> candidate,Func<InventorySlotChange,string?> outputItemId,bool cloneSplit=false,
        Func<InventoryAddress,SmapiPhysicalItemSlot?>? resolveSlot=null,
        Func<InventorySlotChange,Item?>? ordinaryReplacement=null,
        bool allowControlledClonalOutputIncrease=false,
        Func<string,TrackedCarrier?>? carrierCurrent=null,
        Func<string,TrackedCarrier?>? carrierCandidate=null,
        StardewGenetics.Core.Inheritance.InheritanceDefinitionRegistry? inheritance=null,
        Func<InventorySlotChange,Item?>? outputItemFactory=null,Action<string>? diagnostic=null,
        HostCropFingerprintCache? cropFingerprints=null)
    {
        IReadOnlyList<PlayerSlotWrite>? Fail(string reason,[CallerLineNumber] int line=0)
        {
            diagnostic?.Invoke($"line {line}: {reason}");
            return null;
        }
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !GeneticInventoryValidation.TryProject(snapshot,plan,out _))return Fail("rejected");
        var container=SmapiItemContainer.Player(player,bindings);
        SmapiPhysicalItemSlot? Resolve(InventoryAddress address)
            =>resolveSlot!=null?resolveSlot(address):
                address.ContainerId==container.Id&&SmapiItemContainer.TryPlayerIndex(player,address.SlotId,out int index)
                    ?SmapiPhysicalItemSlot.Player(player,index,()=>ReferenceEquals(player,Game1.player)):null;
        var scan=SmapiJointInventoryScanner.Scan(player,saveId,snapshot.Revision,
            bindings,current,out var observations,null,carrierCurrent,inheritance,cropFingerprints);
        if(scan.Snapshot==null||scan.Snapshot.Slots.Count!=snapshot.Slots.Count||
            !scan.Snapshot.Slots.ToHashSet().SetEquals(snapshot.Slots))return Fail("rejected");
        var expected=allowControlledClonalOutputIncrease
            ?PhysicalInventoryGuard.ForControlledClonalOutput(snapshot,plan,observations)
            :PhysicalInventoryGuard.ForPlan(snapshot,plan,observations);
        if(expected==null||guard.Revision!=expected.Revision||
            !guard.Requirements.ToHashSet().SetEquals(expected.Requirements)||
            !guard.Matches(snapshot.Revision,observations,
                observations.Select(slot=>slot.Address.ContainerId).Append(container.Id)
                    .Concat(plan.Changes.Where(change=>Resolve(change.Address)?.Available()==true).Select(change=>change.Address.ContainerId))
                    .Distinct(StringComparer.Ordinal).ToArray(),snapshot.AdapterId))return Fail("rejected");
        Item? splitSourceItem=null;
        if(cloneSplit)
        {
            var source=BatchInventoryPlan.FindSplitSource(snapshot,plan);
            if(source==null||Resolve(source.Address) is not { } sourceSlot||!sourceSlot.Available()||
                sourceSlot.Read() is not Item sourceItem)return Fail("rejected");
            splitSourceItem=sourceItem;
        }
        bool IsCarrierSlot(InventoryAddress address,out string? binding)
        {
            binding=null;
            var observed=observations.SingleOrDefault(s=>s.Address==address);
            if(observed==null)return false;
            if(observed.InheritanceCarrierBinding!=null&&observed.Binding!=null)return false;
            if(observed.InheritanceCarrierBinding!=null&&inheritance==null)return false;
            binding=observed.InheritanceCarrierBinding;
            return binding!=null;
        }
        bool IsCarrierOutput(GeneticInventorySlot slot,out TrackedCarrier? tracked)
        {
            tracked=carrierCandidate?.Invoke(slot.MaterialId);
            return tracked?.Carrier?.Payload!=null;
        }
        var writes=new List<PlayerSlotWrite>();
        foreach(var change in plan.Changes)
        {
            if(Resolve(change.Address) is not { } physical||!physical.Available())return Fail("rejected");
            var old=physical.Read();
            // 已存在的映射物品原位绑定（始祖或机器产物）只写入 ModData，保留原 Item 实例及全部游戏属性。
            if(change.Before==null&&change.After!=null&&old!=null)
            {
                if(IsCarrierOutput(change.After,out _))return Fail("rejected");
                var observed=observations.SingleOrDefault(s=>s.Address==change.Address);
                var material=candidate(change.After.MaterialId);
                var afterBinding=MaterialBindingCodec.Encode(new(1,saveId,change.After.MaterialId));
                var lookup=HostMaterialEntityLookupLogic.ResolveItem(afterBinding,old.QualifiedItemId,
                    change.After.Quantity,saveId,bindings,candidate);
                if(observed==null||observed.Binding!=null||
                    (allowControlledClonalOutputIncrease
                        ?observed.Quantity>change.After.Quantity
                        :observed.Quantity!=change.After.Quantity)||
                    change.After.Quantity>old.maximumStackSize()||
                    old.Stack!=observed.Quantity||
                    SmapiItemFingerprint.Compute(old)!=observed.PhysicalFingerprint||
                    string.IsNullOrWhiteSpace(observed.PhysicalFingerprint)||material==null||
                    lookup.Status!=HostMaterialLookupStatus.Available||lookup.Material==null||
                    lookup.Material.Record.MaterialId!=change.After.MaterialId||
                    lookup.SpeciesId!=material.Record.Material.Identity.SpeciesId||
                    material.State!="core.active"||material.Quantity!=change.After.Quantity||
                    material.Record.MaterialId!=change.After.MaterialId||
                    (resolveSlot!=null&&outputItemId(change) is { } expectedId&&
                        expectedId.Length>0&&old.QualifiedItemId!=expectedId)||
                    (change.OutputQuality is int expectedQuality&&
                        (old is StardewValley.Object qualityObject?qualityObject.Quality:0)!=expectedQuality)||
                    change.OutputFlowerColor!=null)
                    return Fail("rejected");
                int? bindQuantity=allowControlledClonalOutputIncrease&&change.After.Quantity>observed.Quantity
                    ?change.After.Quantity:null;
                writes.Add(new(change.Address,old,observed.PhysicalFingerprint,observed.Quantity,null,
                    saveId,change.After.MaterialId,lookup.SpeciesId!,
                    material.Record.Material.Kind,observed.Binding,candidate,
                    BindQuantity:bindQuantity));
                continue;
            }

            // 已占用遗传槽只允许经当前及候选权威记录同时验证的原位数量/身份更新。
            // 保留原 Item，不通过 ItemRegistry 重建现有物品。
            if(change.Before!=null&&change.After!=null)
            {
                if(old==null||change.After.Quantity>old.maximumStackSize())return Fail("rejected");
                var observed=observations.SingleOrDefault(s=>s.Address==change.Address);
                bool carrierSlot=IsCarrierSlot(change.Address,out _);
                var carrierBefore=carrierCurrent?.Invoke(change.Before.MaterialId);
                var carrierAfter=carrierCandidate?.Invoke(change.After.MaterialId);
                bool carrierTracked=carrierBefore?.Carrier?.Payload!=null||carrierAfter?.Carrier?.Payload!=null;
                if(carrierSlot||carrierTracked)
                {
                    if(!carrierSlot||observed==null||
                        string.IsNullOrWhiteSpace(observed.InheritanceCarrierBinding)||
                        observed.Binding!=null||inheritance==null||IsMissingCarrier(carrierBefore)||
                        carrierAfter?.Carrier?.Payload==null||
                        observed.Quantity!=change.Before.Quantity||
                        string.IsNullOrWhiteSpace(observed.PhysicalFingerprint)||
                        SmapiItemFingerprint.Compute(old)!=observed.PhysicalFingerprint||
                        old.Stack!=change.Before.Quantity||
                        change.OutputQuality!=null||change.OutputFlowerColor!=null)
                        return Fail("rejected");
                    if(!InheritanceCarrierBindingCodec.TryDecode(observed.InheritanceCarrierBinding,
                        out var oldCarrierBinding)||oldCarrierBinding==null||
                        oldCarrierBinding.SaveId!=saveId||
                        oldCarrierBinding.CarrierMaterialId!=change.Before.MaterialId)
                        return Fail("rejected");
                    var beforeResolved=InheritanceCarrierBindingCodec.Resolve(observed.InheritanceCarrierBinding,
                        saveId,change.Before.Quantity,carrierCurrent!,old.QualifiedItemId);
                    if(beforeResolved.Status!=InheritanceCarrierBindingStatus.Resolved||
                        beforeResolved.Carrier?.Carrier?.Payload==null||
                        beforeResolved.Carrier.State!="core.active")
                        return Fail("rejected");
                    string nextBinding=InheritanceCarrierBindingCodec.Encode(new(1,saveId,change.After.MaterialId));
                    var afterResolved=InheritanceCarrierBindingCodec.Resolve(nextBinding,saveId,
                        change.After.Quantity,carrierCandidate!,old.QualifiedItemId);
                    if(afterResolved.Status!=InheritanceCarrierBindingStatus.Resolved||
                        afterResolved.Carrier?.Carrier?.Payload==null||
                        afterResolved.Carrier.State!="core.active"||
                        InheritanceCarrierValidation.Validate(afterResolved.Carrier.Carrier,inheritance).Count!=0)
                        return Fail("rejected");
                    string carrierStable=SmapiItemFingerprint.Compute(old,true);
                    if(string.IsNullOrWhiteSpace(carrierStable))return Fail("rejected");
                    writes.Add(new(change.Address,old,observed.PhysicalFingerprint,observed.Quantity,null,
                        StateChange:new(change.After.Quantity,observed.InheritanceCarrierBinding,nextBinding,
                            carrierStable,IsCarrier:true)));
                    continue;
                }
                if(observed==null||observed.Binding==null||observed.InheritanceCarrierBinding!=null||
                    observed.PhysicalFingerprint==null||
                    observed.Quantity!=change.Before.Quantity)
                    return Fail("rejected");
                var beforeLookup=HostMaterialEntityLookupLogic.ResolveItem(observed.Binding,old.QualifiedItemId,
                    change.Before.Quantity,saveId,bindings,current);
                if(beforeLookup.Status!=HostMaterialLookupStatus.Available||beforeLookup.Material==null||
                    beforeLookup.MaterialId!=change.Before.MaterialId)
                    return Fail("rejected");
                var kind=beforeLookup.Material.Record.Material.Kind;
                if(kind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete))
                    return Fail("rejected");
                var nextMaterialBinding=MaterialBindingCodec.Encode(new(1,saveId,change.After.MaterialId));
                var afterLookup=HostMaterialEntityLookupLogic.ResolveItem(nextMaterialBinding,old.QualifiedItemId,
                    change.After.Quantity,saveId,bindings,candidate);
                if(afterLookup.Status!=HostMaterialLookupStatus.Available||afterLookup.Material==null||
                    afterLookup.MaterialId!=change.After.MaterialId||
                    afterLookup.Material.Record.Material.Kind!=kind)
                    return Fail("rejected");
                writes.Add(new(change.Address,old,observed.PhysicalFingerprint,observed.Quantity,null,
                    StateChange:new(change.After.Quantity,observed.Binding,nextMaterialBinding,
                        SmapiItemFingerprint.Compute(old,true))));
                continue;
            }

            // 其余情况只允许整批消耗或真正空槽产出。
            Item? replacement=null;
            if(change.After!=null)
            {
                if(old!=null)return Fail("rejected");
                bool carrierOutput=IsCarrierOutput(change.After,out _);
                if(carrierOutput&&(change.OutputQuality!=null||change.OutputFlowerColor!=null))
                    return Fail("rejected");
                if(carrierOutput)
                {
                    if(splitSourceItem==null||splitSourceItem==old||old!=null||
                        !splitSourceItem.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key))
                        return Fail("rejected");
                    replacement=SmapiGeneticItemFactory.CreateCarrierSplit(splitSourceItem,saveId,
                        change.After,carrierCandidate,inheritance);
                }
                else
                {
                    if(splitSourceItem!=null)
                        replacement=SmapiGeneticItemFactory.CreateSplit(splitSourceItem,saveId,change.After,bindings,
                            current,candidate);
                    else
                    {
                        var id=outputItemId(change);
                        if(string.IsNullOrWhiteSpace(id))return Fail("rejected");
                        replacement=outputItemFactory!=null
                            ?outputItemFactory(change)
                            :SmapiGeneticItemFactory.Create(id,saveId,change.After,bindings,candidate,
                                change.OutputFlowerColor,change.OutputQuality??0);
                    }
                }
                if(replacement==null)return Fail("rejected");
            }
            else if(ordinaryReplacement!=null)
            {
                replacement=ordinaryReplacement(change);
                if(old==null||replacement==null||ReferenceEquals(old,replacement)||
                    replacement.Stack!=old.Stack||SmapiBatchHook.IsManaged(replacement)||
                    SmapiItemFingerprint.Compute(replacement,true)!=SmapiItemFingerprint.Compute(old,true))
                    return Fail("rejected");
            }
            var observedSlot=observations.SingleOrDefault(s=>s.Address==change.Address);
            writes.Add(new(change.Address,old,observedSlot?.PhysicalFingerprint,observedSlot?.Quantity??0,replacement));
        }
        return writes.AsReadOnly();
    }

    private static bool IsMissingCarrier(TrackedCarrier? carrier)=>
        carrier?.Carrier?.Payload==null;
}
