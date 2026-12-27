using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.Integration;
using System.Globalization;

namespace StardewGenetics.Host;

/// <summary>精确地面实体写入及全量拾取；掉落生成仍需调用方提供持久化与生命周期授权。</summary>
internal static class SmapiGroundSlotMutation
{
    private static IEnumerable<GameLocation> Loaded(Farmer player)
    {
        var seen=new HashSet<GameLocation>(ReferenceEqualityComparer.Instance);
        return Game1.locations.Append(player.currentLocation)
            .Where(location=>location!=null&&seen.Add(location));
    }

    private static bool IsCurrent(Farmer player,GameLocation location,bool requireCurrentLocation=true)
        =>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player)&&
            (requireCurrentLocation
                ?ReferenceEquals(location,player.currentLocation)&&ReferenceEquals(location,Game1.currentLocation)
                :HostPlantSite.IsLoaded(location))&&
            Loaded(player).Count(candidate=>ReferenceEquals(candidate,location))==1&&
            Loaded(player).Count(candidate=>candidate.NameOrUniqueName==location.NameOrUniqueName)==1;

    /// <summary>创建 Item 型 Debris 的空槽写入，复用收获批次；补偿只删除本次创建的精确 Debris。</summary>
    internal static HostExactEmptySlotWrite<Item>? ReserveCreatedOutput(Farmer player,
        GameLocation location,Vector2 origin,InventoryAddress address,Item item,
        string saveId,Func<string,TrackedMaterial?> find,Func<bool> canApply,
        bool requireCurrentLocation=true)
    {
        if(player==null||location==null||item==null||find==null||canApply==null||
            !HostGroundSlotAddress.TryParse(address,out var name,out var materialId)||
            name!=location.NameOrUniqueName||
            !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
            !MaterialBindingCodec.TryDecode(raw,out var binding)||binding==null||
            binding.SaveId!=saveId||binding.MaterialId!=materialId||
            item.Stack<=0||item.Stack>item.maximumStackSize()||!item.canBeTrashed()||
            item.QualifiedItemId=="(O)73")return null;
        var resolved=SmapiMaterialBinding.Resolve(item,saveId,find);
        if(resolved.Status!=MaterialBindingStatus.Resolved||resolved.Material?.State!="core.active")return null;

        bool SameIdentity(Item other)
            =>ReferenceEquals(item,other)||
                (other.modData.TryGetValue(SmapiMaterialBinding.Key,out var value)&&
                 MaterialBindingCodec.TryDecode(value,out var identity)&&identity!=null&&
                 identity.SaveId==saveId&&identity.MaterialId==materialId);
        return ReserveOutput(player,location,origin,item,saveId,SameIdentity,canApply,requireCurrentLocation);
    }

    /// <summary>普通副产物保持未绑定；只在本次物理批次内按 Item/Debris 引用精确补偿。</summary>
    internal static HostExactEmptySlotWrite<Item>? ReserveOrdinaryOutput(Farmer player,
        GameLocation location,Vector2 origin,Item item,string saveId,Func<bool> canApply,
        bool requireCurrentLocation=true)
    {
        if(player==null||location==null||item==null||canApply==null||
            item.Stack<=0||item.Stack>item.maximumStackSize()||!item.canBeTrashed()||
            item.QualifiedItemId=="(O)73"||item.modData.ContainsKey(SmapiMaterialBinding.Key))return null;
        return ReserveOutput(player,location,origin,item,saveId,
            other=>ReferenceEquals(item,other),canApply,requireCurrentLocation);
    }

    private static HostExactEmptySlotWrite<Item>? ReserveOutput(Farmer player,
        GameLocation location,Vector2 origin,Item item,string saveId,Func<Item,bool> sameIdentity,
        Func<bool> canApply,bool requireCurrentLocation)
    {
        Debris? created=null;
        int quantity=item.Stack;
        string fingerprint=SmapiItemFingerprint.Compute(item);
        bool Available()
        {
            if(!IsCurrent(player,location,requireCurrentLocation)||Constants.SaveFolderName!=saveId||
                player.Items.Any(other=>other!=null&&sameIdentity(other)))return false;
            int ownCount=0;
            foreach(var map in Loaded(player))
                foreach(var debris in map.debris)
                {
                    if(ReferenceEquals(debris,created))
                    {
                        if(!ReferenceEquals(map,location)||++ownCount>1||
                            !ReferenceEquals(debris.item,item))return false;
                    }
                    else if(debris.item is Item existing&&sameIdentity(existing))return false;
                }
            return true;
        }
        Item? Read()=>created!=null&&location.debris.Any(value=>ReferenceEquals(value,created))
            ?created.item:null;
        bool Matches(Item actual)=>ReferenceEquals(actual,item)&&actual.Stack==quantity&&
            SmapiItemFingerprint.Compute(actual)==fingerprint;
        void Write(Item? value)
        {
            if(value!=null)
            {
                if(!ReferenceEquals(value,item)||created!=null)
                    throw new InvalidOperationException("Invalid ground output write.");
                created=new Debris(item,origin);
                if(created.isEssentialItem())throw new InvalidOperationException("Essential ground output is unsupported.");
                location.debris.Add(created);
                return;
            }
            if(created==null)return;
            for(int i=0;i<location.debris.Count;i++)
                if(ReferenceEquals(location.debris[i],created))
                {
                    location.debris.RemoveAt(i);
                    return;
                }
        }
        var reservation=new HostExactEmptySlotWrite<Item>(item,Available,Read,Write,Matches,canApply);
        return reservation.IsReady()?reservation:null;
    }

    /// <summary>只在原版 updateChunks 明确请求移除且仍持有遗传 Item 时提交销毁。
    /// 不根据扫描缺失、地图卸载或存档回调推断材料已消失。</summary>
    internal static JointCommitStatus TryRetire(Debris debris,GameLocation location,Farmer player,
        GeneticsCore core,HostSaveSession session,HostJointTransactionExecutor executor)
    {
        if(debris?.item is not Item item||location==null||player==null||core==null||
            session==null||executor==null||!session.CanBeginTransaction||
            string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint)||
            !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
            !HostGroundSlotAddress.TryCreate(location.NameOrUniqueName,raw,out var address)||address==null)
            return JointCommitStatus.Rejected;
        var current=session.Store.Read();
        string saveId=current.SaveId;
        bool Available()=>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player)&&
            Constants.SaveFolderName==saveId&&
            Loaded(player).Count(map=>map.NameOrUniqueName==location.NameOrUniqueName&&
                ReferenceEquals(map,location))==1&&
            Loaded(player).Count(map=>map.NameOrUniqueName==location.NameOrUniqueName)==1&&
            location.debris.Count(value=>ReferenceEquals(value,debris))==1;
        if(!Available()||!core.TryRestoreSave(saveId,current,out var state)||state==null)
            return JointCommitStatus.Rejected;
        var scan=SmapiJointInventoryScanner.Scan(player,saveId,0,core.Bindings,state.Lifecycle.Find,
            out var observed,null,state.Lifecycle.FindCarrier,core.InheritanceDefinitions);
        if(scan.Snapshot==null||scan.Issues.Count!=0)return JointCommitStatus.Rejected;
        var baseline=scan.Snapshot;
        var source=baseline.Slots.SingleOrDefault(slot=>slot.Address==address);
        if(source==null||source.Quantity!=item.Stack)return JointCommitStatus.Rejected;
        string fingerprint=SmapiItemFingerprint.Compute(item);
        string objectId=item.QualifiedItemId;
        bool Matches(Item actual)=>actual.QualifiedItemId==objectId&&actual.Stack==source.Quantity&&
            SmapiItemFingerprint.Compute(actual)==fingerprint&&
            SmapiMaterialBinding.Resolve(actual,saveId,state.Lifecycle.Find).Material?.Record.MaterialId==source.MaterialId;
        if(!Matches(item))return JointCommitStatus.Rejected;
        CoreSaveState? Restore(CoreSaveSnapshot value)=>core.TryRestoreSave(saveId,value,out var restored)?restored:null;
        var time=new GeneticTime("stardew:"+saveId,checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay));
        var intent=new MaterialDestructionPreparation(session.Store,Restore,core.Bindings).Prepare(
            core.EffectiveRuleFingerprint!,current.Revision,baseline,address,"stardew",
            objectId,"ground-expired",time);
        if(intent==null)return JointCommitStatus.Rejected;
        var guard=PhysicalInventoryGuard.ForPlan(baseline,intent.Inventory,observed);
        if(guard==null)return JointCommitStatus.Rejected;

        IRecoverableGeneticInventoryAdapter? Adapter(HostJointInventoryContext context)
        {
            if(!Available()||!ReferenceEquals(debris.item,item)||!Matches(item))return null;
            bool applied=false;
            GeneticInventorySnapshot Read()
            {
                if(!Available())throw new InvalidOperationException("Ground removal location unavailable.");
                var actual=SmapiJointInventoryScanner.Scan(player,saveId,
                    applied?checked(baseline.Revision+1):baseline.Revision,core.Bindings,
                    applied?context.Candidate:context.Current,out var observations,null,
                    applied?context.CandidateCarrier:context.CurrentCarrier,core.InheritanceDefinitions);
                if(actual.Snapshot==null||actual.Issues.Count!=0)
                    throw new InvalidOperationException("Ground removal inventory unavailable.");
                if(!applied)
                {
                    var covered=observations.Select(slot=>slot.Address.ContainerId)
                        .Append(address.ContainerId).Distinct(StringComparer.Ordinal).ToArray();
                    if(!guard.Matches(baseline.Revision,observations,covered,baseline.AdapterId))
                        throw new InvalidOperationException("Ground removal guard changed.");
                }
                return actual.Snapshot;
            }
            PlayerSlotWriteStatus Apply(GeneticInventoryPlan plan)
            {
                if(!GeneticInventoryValidation.TryProject(baseline,plan,out var expected)||expected==null)
                    return PlayerSlotWriteStatus.Rejected;
                bool Verify()
                {
                    var after=SmapiJointInventoryScanner.Scan(player,saveId,expected.Revision,
                        core.Bindings,context.Candidate,out _,null,context.CandidateCarrier,
                        core.InheritanceDefinitions);
                    return after.Snapshot!=null&&after.Issues.Count==0&&
                        expected.Slots.ToHashSet().SetEquals(after.Snapshot.Slots);
                }
                var status=HostSlotMutationBatch.RemoveExact(item,Available,()=>debris.item,
                    value=>debris.item=value!,Matches,Verify);
                applied=status==PlayerSlotWriteStatus.Applied;
                return status;
            }
            return new HostJointInventoryAdapter(baseline,intent.Inventory,context.Checkpoint,
                context.Journal,Read,Apply);
        }
        // 外层原版循环在 true 后负责移除 Debris；这里仅在联合提交成功后允许该移除。
        return executor.Execute(player,intent.Core,baseline,intent.Inventory,guard,_=>null,
            _=>true,Adapter);
    }

    /// <summary>将游标上的完整遗传材料转移为普通临时地面物品，不结束 Core 生命周期。</summary>
    internal static PlayerSlotWriteStatus TryDropCursor(Farmer player,string saveId,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find)
    {
        if(player?.CursorSlotItem is not Item item||player.currentLocation is not GameLocation location||
            !IsCurrent(player,location)||Constants.SaveFolderName!=saveId||
            !item.canBeTrashed()||!SmapiGeneticItemFactory.SupportsBatchItem(item)||
            !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
            !HostGroundSlotAddress.TryCreate(location.NameOrUniqueName,raw,out var address)||address==null)
            return PlayerSlotWriteStatus.Rejected;
        var scan=SmapiJointInventoryScanner.Scan(player,saveId,0,bindings,find,out _);
        var sourceAddress=SmapiItemContainer.CursorAddress(player);
        var source=scan.Snapshot?.Slots.SingleOrDefault(slot=>slot.Address==sourceAddress);
        if(scan.Snapshot==null||scan.Issues.Count!=0||source==null||source.Quantity!=item.Stack||
            scan.Snapshot.Slots.Any(slot=>slot.Address==address))return PlayerSlotWriteStatus.Rejected;
        string fingerprint=SmapiItemFingerprint.Compute(item);
        bool Available()=>IsCurrent(player,location)&&Constants.SaveFolderName==saveId;
        bool Matches(Item actual)=>ReferenceEquals(item,actual)&&actual.Stack==source.Quantity&&
            SmapiItemFingerprint.Compute(actual)==fingerprint&&
            SmapiMaterialBinding.Resolve(actual,saveId,find).Material?.Record.MaterialId==source.MaterialId;
        var destination=ReserveCreatedOutput(player,location,player.getStandingPosition(),address,item,
            saveId,find,Available);
        if(destination==null)return PlayerSlotWriteStatus.Rejected;
        var expected=scan.Snapshot.Slots.Where(slot=>slot.Address!=sourceAddress)
            .Append(new GeneticInventorySlot(address,source.MaterialId,source.Quantity)).ToHashSet();
        bool Verify()
        {
            var after=SmapiJointInventoryScanner.Scan(player,saveId,0,bindings,find,out _);
            return after.Snapshot!=null&&after.Issues.Count==0&&expected.SetEquals(after.Snapshot.Slots);
        }
        return HostExactSlotTransfer.Move(item,Available,()=>player.CursorSlotItem,
            value=>player.CursorSlotItem=value!,Matches,destination,Verify);
    }

    /// <summary>
    /// 将现有遗传掉落移入主机背包：优先合并兼容堆叠（复用既有联合转移事务），
    /// 剩余数量再进入空槽；容量不足时拒绝且不改写实体或生命周期。
    /// </summary>
    internal static bool CouldAcceptManagedItem(Item? item,Farmer player,string saveId,
        GeneticsCore core,Func<string,TrackedMaterial?> find)
    {
        if(item==null||player==null||core==null||find==null||string.IsNullOrWhiteSpace(saveId)||
            !Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !item.modData.ContainsKey(SmapiMaterialBinding.Key)||
            item.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key)||
            !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
            !MaterialBindingCodec.TryDecode(raw,out var binding)||binding==null||
            binding.SaveId!=saveId||item.Stack<=0||!SmapiGeneticItemFactory.SupportsBatchItem(item))
            return false;
        var lookup=HostMaterialEntityLookupLogic.ResolveItem(raw,item.QualifiedItemId,item.Stack,saveId,
            core.Bindings,find);
        if(lookup.Status!=HostMaterialLookupStatus.Available||lookup.MaterialId!=binding.MaterialId)return false;
        var sourceTracked=find(binding.MaterialId);
        var sourceKind=sourceTracked?.Record.Material.Kind;
        if(sourceTracked==null||sourceTracked.State!="core.active"||
            sourceTracked.Quantity!=item.Stack||
            sourceTracked.Record.MaterialId!=binding.MaterialId||
            sourceKind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete))return false;
        // 含空槽时原有容量判定必然通过，无需对全部堆叠重复做遗传合并预检；
        // 实际拾取仍经精确转移和完整联合库存验证。
        if(player.Items.Any(existing=>existing==null))return true;
        int remaining=item.Stack;
        for(int index=0;index<player.Items.Count&&remaining>0;index++)
        {
            if(player.Items[index] is not Item targetItem)continue;
            if(ReferenceEquals(targetItem,item)||!SmapiBatchHook.IsManaged(targetItem)||
                SmapiBatchHook.IsCarrier(targetItem)||targetItem.Stack<=0||
                targetItem.Stack>=targetItem.maximumStackSize()||
                !targetItem.modData.TryGetValue(SmapiMaterialBinding.Key,out var targetRaw)||
                !MaterialBindingCodec.TryDecode(targetRaw,out var targetBinding)||targetBinding==null||
                targetBinding.SaveId!=saveId)continue;
            var targetTracked=find(targetBinding.MaterialId);
            var targetLookup=HostMaterialEntityLookupLogic.ResolveItem(targetRaw,targetItem.QualifiedItemId,
                targetItem.Stack,saveId,core.Bindings,find);
            if(targetTracked==null||targetTracked.State!="core.active"||
                targetTracked.Quantity!=targetItem.Stack||
                targetTracked.Record.MaterialId!=targetBinding.MaterialId||
                targetTracked.Record.Material.Kind!=sourceKind||
                targetLookup.Status!=HostMaterialLookupStatus.Available||
                targetLookup.MaterialId!=targetBinding.MaterialId)continue;
            if(!HostStackContract.IsMergeCompatible(SmapiItemFingerprint.View(item),
                SmapiItemFingerprint.View(targetItem),
                SmapiBatchHook.VanillaCompatible(targetItem,item)))continue;
            if(!core.Merge.Prepare(sourceTracked.Record,targetTracked.Record,
                StardewGenetics.Core.Materials.MergePolicy.SameGenotype,"ground-accept-check").Allowed)continue;
            int capacity=targetItem.maximumStackSize()-targetItem.Stack;
            if(capacity<=0)continue;
            remaining-=Math.Min(remaining,capacity);
        }
        return remaining<=0;
    }

    internal static PlayerSlotWriteStatus TryPickup(Debris debris,Farmer player,string saveId,
        GeneticsCore? core,SpeciesBindings bindings,Func<string,TrackedMaterial?> find,
        HostJointTransactionExecutor? executor,byte[]? secret)
    {
        if(debris?.item is not Item item||player?.currentLocation is not GameLocation location||
            core==null||bindings==null||find==null||executor==null||secret==null||secret.Length<32||
            !IsCurrent(player,location)||Constants.SaveFolderName!=saveId||debris.Chunks.Count!=1||
            !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
            !HostGroundSlotAddress.TryCreate(location.NameOrUniqueName,raw,out var address)||address==null)
            return PlayerSlotWriteStatus.Rejected;

        bool Available()=>IsCurrent(player,location)&&Constants.SaveFolderName==saveId&&
            location.debris.Count(value=>ReferenceEquals(value,debris))==1&&debris.Chunks.Count==1;
        if(!Available())return PlayerSlotWriteStatus.Rejected;
        // 此处只做容量规划；精确源地址、数量、全库存一致性和补偿均由每次 ExecuteTransfer 验证。
        // 不再先扫描整世界后马上让执行器重复扫描相同物理状态。
        var resolved=SmapiMaterialBinding.Resolve(item,saveId,find);
        var sourceLookup=HostMaterialEntityLookupLogic.ResolveItem(raw,item.QualifiedItemId,item.Stack,saveId,
            bindings,find);
        var sourceTracked=resolved.Material;
        var sourceKind=sourceTracked?.Record.Material.Kind;
        if(resolved.Status!=MaterialBindingStatus.Resolved||sourceLookup.Status!=HostMaterialLookupStatus.Available||
            sourceLookup.MaterialId!=resolved.Material?.Record.MaterialId||sourceTracked?.State!="core.active"||
            sourceTracked.Quantity!=item.Stack||
            sourceKind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete))
            return PlayerSlotWriteStatus.Rejected;

        var merges=new List<(int Slot,int Quantity)>();
        int remaining=item.Stack;
        for(int index=0;index<player.Items.Count&&remaining>0;index++)
        {
            if(player.Items[index] is not Item targetItem||!SmapiBatchHook.IsManaged(targetItem)||
                targetItem.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key)||
                targetItem.Stack>=targetItem.maximumStackSize())continue;
            if(!targetItem.modData.TryGetValue(SmapiMaterialBinding.Key,out var targetRaw)||
                !MaterialBindingCodec.TryDecode(targetRaw,out var targetBinding)||targetBinding==null||
                targetBinding.SaveId!=saveId)continue;
            var targetTracked=find(targetBinding.MaterialId);
            var targetLookup=HostMaterialEntityLookupLogic.ResolveItem(targetRaw,targetItem.QualifiedItemId,
                targetItem.Stack,saveId,bindings,find);
            if(targetTracked?.State!="core.active"||targetTracked.Quantity!=targetItem.Stack||
                targetTracked.Record.Material.Kind!=sourceKind||
                targetTracked.Record.MaterialId!=targetBinding.MaterialId||
                targetLookup.Status!=HostMaterialLookupStatus.Available||
                targetLookup.MaterialId!=targetBinding.MaterialId)continue;
            if(!HostStackContract.IsMergeCompatible(SmapiItemFingerprint.View(item),
                SmapiItemFingerprint.View(targetItem),
                SmapiBatchHook.VanillaCompatible(targetItem,item)))continue;
            if(!core.Merge.Prepare(sourceTracked.Record,targetTracked.Record,
                StardewGenetics.Core.Materials.MergePolicy.SameGenotype,"ground-merge-check").Allowed)continue;
            int capacity=targetItem.maximumStackSize()-targetItem.Stack;
            int take=Math.Min(remaining,capacity);
            if(take<=0)continue;
            merges.Add((index,take));
            remaining-=take;
        }
        int emptySlot=-1;
        SmapiPhysicalItemSlot? emptyTarget=null;
        if(remaining>0)
        {
            for(int index=0;index<player.Items.Count;index++)
                if(player.Items[index]==null){emptySlot=index;break;}
            if(emptySlot<0)return PlayerSlotWriteStatus.Rejected;
            emptyTarget=SmapiPhysicalItemSlot.Player(player,emptySlot,Available);
            if(emptyTarget==null||!emptyTarget.Available()||emptyTarget.Read()!=null)
                return PlayerSlotWriteStatus.Rejected;
        }
        if(merges.Count==0&&emptySlot<0)return PlayerSlotWriteStatus.Rejected;

        var groundSlot=new SmapiPhysicalItemSlot(address,Available,()=>debris.item,
            value=>debris.item=value!);
        foreach(var (slot,quantity) in merges)
        {
            if(!Available()||debris.item==null)return PlayerSlotWriteStatus.Rejected;
            var target=SmapiPhysicalItemSlot.Player(player,slot,Available);
            var status=executor.ExecuteTransfer(player,groundSlot,target,quantity,
                StardewGenetics.Core.Materials.MergePolicy.SameGenotype,secret);
            if(status!=JointCommitStatus.Committed)
                return status==JointCommitStatus.RecoveryRequired
                    ?PlayerSlotWriteStatus.RecoveryRequired:PlayerSlotWriteStatus.Rejected;
        }
        if(remaining>0&&emptyTarget!=null)
        {
            if(!Available()||debris.item is not Item remainder||remainder.Stack!=remaining)
                return PlayerSlotWriteStatus.RecoveryRequired;
            var status=executor.ExecuteTransfer(player,groundSlot,emptyTarget,remaining,
                StardewGenetics.Core.Materials.MergePolicy.SameGenotype,secret);
            if(status!=JointCommitStatus.Committed)
                return status==JointCommitStatus.RecoveryRequired
                    ?PlayerSlotWriteStatus.RecoveryRequired:PlayerSlotWriteStatus.Rejected;
        }
        return Available()&&debris.item==null?PlayerSlotWriteStatus.Applied:PlayerSlotWriteStatus.RecoveryRequired;
    }
}
