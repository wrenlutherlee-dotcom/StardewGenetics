using System.Globalization;
using System.Text.Json;
using StardewModdingAPI;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Materials;
using StardewValley;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.Events;

namespace StardewGenetics.Host;

/// <summary>创建特定实体容器联合库存适配器所需的可信会话上下文。</summary>
internal sealed record HostJointInventoryContext(
    Farmer Player,string SaveId,SpeciesBindings Bindings,HostJointRecoveryJournal Journal,
    GeneticInventorySnapshot Baseline,GeneticInventoryPlan Plan,PhysicalInventoryGuard Guard,
    Func<string,TrackedMaterial?> Current,Func<string,TrackedMaterial?> Candidate,
    Func<InventorySlotChange,string?> OutputItemId,string Checkpoint,
    Func<string,TrackedCarrier?>? CurrentCarrier=null,Func<string,TrackedCarrier?>? CandidateCarrier=null,
    StardewGenetics.Core.Inheritance.InheritanceDefinitionRegistry? Inheritance=null);

/// <summary>宿主统一联合事务入口；种植、收获和植株移除均在游戏主线程串行调用。</summary>
internal sealed class HostJointTransactionExecutor
{
    private readonly GeneticsCore core;
    private readonly HostSaveSession session;
    private readonly HostJointRecoveryJournal journal;
    private readonly HostTransactionExecutionGate gate=new();
    private readonly Action<TransactionReceipt>? committedReceipt;
    private bool moving;
    internal bool TransactionGateBlocked=>gate.IsBlocked;
    internal HostJointTransactionExecutor(GeneticsCore core,HostSaveSession session,HostJointRecoveryJournal journal,
        Action<TransactionReceipt>? committedReceipt=null)
    {this.core=core;this.session=session;this.journal=journal;this.committedReceipt=committedReceipt;}


    /// <summary>通过生产联合事务执行器提交一次已预检的普通作物种植。</summary>
    internal JointCommitStatus ExecutePlanting(Farmer player,PreparedTransaction prepared,
        GeneticInventorySnapshot baseline,GeneticInventoryPlan plan,PhysicalInventoryGuard guard,
        SmapiPlantingSlotProof proof,Func<JointInventoryIntent,bool> validateEffects,
        HostCropFingerprintCache? cropFingerprints=null)
        =>Execute(player,prepared,baseline,plan,guard,_=>null,validateEffects,
            context=>HostPlantingInventoryAdapterFactory.Create(context,proof,cropFingerprints));

    /// <summary>通过生产联合事务执行器提交一次已预检的普通田间收获。</summary>
    internal JointCommitStatus ExecuteHarvest(Farmer player,PreparedTransaction prepared,
        GeneticInventorySnapshot baseline,GeneticInventoryPlan plan,PhysicalInventoryGuard guard,
        SmapiHarvestSlotProof proof,Func<JointInventoryIntent,bool> validateEffects)
    {
        if(proof==null)return JointCommitStatus.Rejected;
        string harvestObjectId=proof.Evidence.HarvestObjectId;
        var outputAddresses=proof.OutputSlots.Select(output=>output.Address).ToHashSet();
        string offspringObjectId=proof.OffspringObjectId??"(O)"+proof.Evidence.SeedObjectId;
        return Execute(player,prepared,baseline,plan,guard,
            change=>proof.OffspringSlot?.Address==change.Address?offspringObjectId:
                outputAddresses.Contains(change.Address)?harvestObjectId:null,
            validateEffects,
            context=>HostHarvestInventoryAdapterFactory.Create(context,proof));
    }

    /// <summary>
    /// 以统一联合库存状态机执行无性克隆生产：消耗玩家来源槽并把克隆产物写入空机器输出槽。
    /// </summary>
    internal JointCommitStatus ExecuteClonalProduction(Farmer player,PreparedTransaction prepared,
        GeneticInventorySnapshot baseline,GeneticInventoryPlan plan,PhysicalInventoryGuard guard,
        Func<InventoryAddress,SmapiPhysicalItemSlot?> resolveSlot,
        Func<InventorySlotChange,string?> outputItemId)
    {
        if(resolveSlot==null||outputItemId==null||prepared==null||plan==null||
            prepared.Events is not {Count:1} events||
            events[0] is not {Type:"core.propagation.clonal"}||
            !HostJointRecoveryJournal.IsBatchInventoryOnly(new JointInventoryIntent(prepared,plan))||
            guard==null)return JointCommitStatus.Rejected;
        return Execute(player,prepared,baseline,plan,guard,outputItemId,_=>true,
            context=>new SmapiJointPlayerInventory(context.Player,context.SaveId,context.Bindings,
                context.Journal,context.Baseline,context.Plan,context.Guard,context.Current,
                context.Candidate,context.OutputItemId,context.Checkpoint,false,resolveSlot,
                allowControlledClonalOutputIncrease:true));
    }

    /// <summary>主机背包及游标复用统一容器批次执行入口。</summary>
    internal JointCommitStatus ExecuteBatch(Farmer player,int sourceIndex,int targetIndex,int quantity,
        bool split,MergePolicy policy,byte[] secret)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !SmapiItemContainer.IsValidPlayerIndex(player,sourceIndex)||
            !SmapiItemContainer.IsValidPlayerIndex(player,targetIndex)||
            split!=(SmapiItemContainer.ReadPlayerSlot(player,targetIndex)==null))
        {
            HostStackDiagnostics.Trace($"execute-batch-reject:{sourceIndex}:{targetIndex}:{split}",
                $"ExecuteBatch precondition rejected source={sourceIndex} target={targetIndex} quantity={quantity} "+
                $"split={split} targetEmpty={SmapiItemContainer.ReadPlayerSlot(player,targetIndex)==null} "+
                $"main={Context.IsMainPlayer} samePlayer={ReferenceEquals(player,Game1.player)} "+
                $"sourceValid={SmapiItemContainer.IsValidPlayerIndex(player,sourceIndex)} "+
                $"targetValid={SmapiItemContainer.IsValidPlayerIndex(player,targetIndex)} "+
                $"cursor=[{HostStackDiagnostics.DescribeItem(player.CursorSlotItem)}] "+
                $"target=[{HostStackDiagnostics.DescribeItem(SmapiItemContainer.IsValidPlayerIndex(player,targetIndex)?SmapiItemContainer.ReadPlayerSlot(player,targetIndex):null)}].");
            return JointCommitStatus.Rejected;
        }
        return ExecuteTransfer(player,SmapiPhysicalItemSlot.Player(player,sourceIndex),
            SmapiPhysicalItemSlot.Player(player,targetIndex),quantity,policy,secret);
    }

    /// <summary>在两个已授权精确槽位间转移；整批移动保留身份，部分移动/合并复用 Core 批次规则。</summary>
    internal JointCommitStatus ExecuteTransfer(Farmer player,SmapiPhysicalItemSlot sourcePhysical,
        SmapiPhysicalItemSlot targetPhysical,int quantity,MergePolicy policy,byte[] secret,
        HostSlotMutation? sideEffect=null)
    {
        JointCommitStatus Reject(string reason,[System.Runtime.CompilerServices.CallerLineNumber] int line=0,
            Item? sourceItem=null,Item? targetItem=null,CoreSaveState? state=null,GeneticRecord? sourceRecord=null,
            GeneticRecord? targetRecord=null,string? mixedFamilyId=null,string? extra=null)
        {
            string details="";
            try
            {
                Func<string,TrackedMaterial?>? stateFind=state==null?null:id=>state.Lifecycle.Find(id);
                details=HostStackDiagnostics.DescribePair(sourceItem,targetItem,core.Bindings,
                    stateFind,sourceRecord,targetRecord,policy,mixedFamilyId,core.Merge);
            }
            catch(Exception ex){details="diagnostic-error="+ex.GetType().Name;}
            HostStackDiagnostics.Trace($"transfer:{reason}:{line}:{sourceItem?.QualifiedItemId}:{targetItem?.QualifiedItemId}",
                $"ExecuteTransfer first rejection line {line}: {reason} {(extra??"")} "+
                $"sourceSlot={sourcePhysical.Address.ContainerId}:{sourcePhysical.Address.SlotId} "+
                $"targetSlot={targetPhysical.Address.ContainerId}:{targetPhysical.Address.SlotId} "+
                $"quantity={quantity} policy={policy} {details}");
            return JointCommitStatus.Rejected;
        }
        if(!Context.IsMainPlayer)
            return Reject("not-main-player");
        if(!ReferenceEquals(player,Game1.player))
            return Reject("player-reference-mismatch");
        if(!session.CanBeginTransaction)
            return Reject("save-session-cannot-begin");
        if(!core.RulesFrozen)
            return Reject("core-rules-not-frozen");
        if(moving||gate.IsExecuting)
            return Reject("executor-busy-or-gate-executing");
        if(secret==null||secret.Length<32)
            return Reject("host-secret-invalid");
        if(quantity<=0)
            return Reject("quantity-not-positive");
        if(sourcePhysical.Address==targetPhysical.Address)
            return Reject("same-source-target-address");
        if(!sourcePhysical.Available()||!targetPhysical.Available())
            return Reject("physical-slot-unavailable");
        if(sourcePhysical.Read() is not Item sourceItem||!SmapiGeneticItemFactory.SupportsBatchItem(sourceItem)||
            quantity>sourceItem.Stack)
            return Reject("source-item-unsupported-or-quantity-exceeds-stack",
                sourceItem:sourcePhysical.Read() as Item);
        var source=sourcePhysical.Address;var target=targetPhysical.Address;
        var targetItem=targetPhysical.Read();
        int maximum=sourceItem.maximumStackSize();
        bool split=targetItem==null;
        CoreSaveState? current=null;
        if(!split)
        {
            if(!SmapiGeneticItemFactory.SupportsBatchItem(targetItem!)||
                sourceItem.GetType()!=targetItem!.GetType()||ReferenceEquals(sourceItem,targetItem))
                return Reject("target-item-unsupported-or-same-instance",sourceItem:sourceItem,targetItem:targetItem);
            bool vanillaCanStack=SmapiBatchHook.VanillaCompatible(targetItem,sourceItem);
            if(!HostStackContract.IsMergeCompatible(SmapiItemFingerprint.View(sourceItem),
                SmapiItemFingerprint.View(targetItem),vanillaCanStack))
            {
                CoreSaveState? diagState=null;
                GeneticRecord? diagSource=null,diagTarget=null;
                try
                {
                    var diagSnapshot=session.Store.Read();
                    if(core.TryRestoreSave(diagSnapshot.SaveId,diagSnapshot,out var diagRestored))
                        diagState=diagRestored;
                    if(diagState!=null)
                    {
                        string? sid=BindingId(sourceItem), tid=BindingId(targetItem);
                        diagSource=sid==null?null:diagState.Lifecycle.Find(sid)?.Record;
                        diagTarget=tid==null?null:diagState.Lifecycle.Find(tid)?.Record;
                    }
                }
                catch(Exception){}
                return Reject(vanillaCanStack?"merge-contract-incompatible":"vanilla-can-stack-with-false",
                    sourceItem:sourceItem,targetItem:targetItem,state:diagState,sourceRecord:diagSource,
                    targetRecord:diagTarget,extra:$"vanillaCanStackWith={vanillaCanStack} "+
                    $"sourceStable={SmapiItemFingerprint.Compute(sourceItem,true)} "+
                    $"targetStable={SmapiItemFingerprint.Compute(targetItem,true)}");
            }
            maximum=Math.Min(maximum,targetItem.maximumStackSize());
        }
        var snapshot=session.Store.Read();
        var restore=session.Restore;
        current=TransactionStateCache.ReadOnlyState(snapshot,restore);
        if(current==null)return Reject("core-restore-failed",sourceItem:sourceItem,targetItem:targetItem);
        var cropFingerprints=new HostCropFingerprintCache();
        var scan=SmapiJointInventoryScanner.Scan(player,snapshot.SaveId,0,core.Bindings,
            current.Lifecycle.Find,out var observations,null,current.Lifecycle.FindCarrier,
            core.InheritanceDefinitions,cropFingerprints);
        if(scan.Snapshot==null)
            return Reject("inventory-scan-failed",sourceItem:sourceItem,targetItem:targetItem,state:current,
                extra:"issues=["+string.Join(",",scan.Issues.Select(issue=>issue.Code+"@"+
                    issue.Address.ContainerId+":"+issue.Address.SlotId))+"]");
        var sourceSlot=scan.Snapshot.Slots.SingleOrDefault(slot=>slot.Address==source);
        var targetSlot=scan.Snapshot.Slots.SingleOrDefault(slot=>slot.Address==target);
        if(sourceSlot==null||sourceSlot.Quantity!=sourceItem.Stack||
            (split?targetSlot!=null:targetSlot==null||targetSlot.Quantity!=targetItem!.Stack))
            return Reject("slot-binding-or-quantity-mismatch-in-joint-snapshot",
                sourceItem:sourceItem,targetItem:targetItem,state:current,
                sourceRecord:sourceSlot==null?null:current.Lifecycle.Find(sourceSlot.MaterialId)?.Record,
                targetRecord:targetSlot==null?null:current.Lifecycle.Find(targetSlot.MaterialId)?.Record,
                extra:$"snapshotSource={(sourceSlot==null?"missing":sourceSlot.MaterialId+":"+sourceSlot.Quantity)} "+
                    $"snapshotTarget={(targetSlot==null?"missing":targetSlot.MaterialId+":"+targetSlot.Quantity)} "+
                    $"sourceStack={sourceItem.Stack} targetStack={targetItem?.Stack}");
        if(split&&quantity==sourceItem.Stack)
        {
            string fingerprint=SmapiItemFingerprint.Compute(sourceItem);
            bool Matches(Item item)=>ReferenceEquals(item,sourceItem)&&item.Stack==sourceSlot.Quantity&&
                SmapiItemFingerprint.Compute(item)==fingerprint;
            var destination=new HostExactEmptySlotWrite<Item>(sourceItem,targetPhysical.Available,
                targetPhysical.Read,targetPhysical.Write,Matches,()=>true);
            var expected=scan.Snapshot.Slots.Where(slot=>slot.Address!=source)
                .Append(sourceSlot with {Address=target}).ToHashSet();
            bool Verify()
            {
                var after=SmapiJointInventoryScanner.Scan(player,snapshot.SaveId,0,core.Bindings,
                    current.Lifecycle.Find,out _,null,current.Lifecycle.FindCarrier,
                    core.InheritanceDefinitions,cropFingerprints);
                return after.Snapshot!=null&&expected.SetEquals(after.Snapshot.Slots);
            }
            moving=true;
            try
            {
                var result=HostExactSlotTransfer.Move(sourceItem,sourcePhysical.Available,sourcePhysical.Read,
                    sourcePhysical.Write,Matches,destination,Verify,sideEffect);
                if(result==PlayerSlotWriteStatus.RecoveryRequired)session.BlockTransactions();
                if(result==PlayerSlotWriteStatus.Rejected)
                    HostStackDiagnostics.Trace("transfer:full-move-rejected",
                        $"ExecuteTransfer full-move rejected source={source.ContainerId}:{source.SlotId} "+
                        $"target={target.ContainerId}:{target.SlotId} item=[{HostStackDiagnostics.DescribeItem(sourceItem)}].");
                return result==PlayerSlotWriteStatus.Applied?JointCommitStatus.Committed:
                    result==PlayerSlotWriteStatus.RecoveryRequired?JointCommitStatus.RecoveryRequired:JointCommitStatus.Rejected;
            }
            finally{moving=false;}
        }
        // 保留既有背包批次稳定标识；跨容器才加入独立目标容器域。
        var id=source.ContainerId==target.ContainerId
            ?HostStableIdentity.Derive(secret,"batch-transaction",snapshot.SaveId,
                snapshot.Revision.ToString(CultureInfo.InvariantCulture),source.ContainerId,source.SlotId,target.SlotId,
                sourceSlot.MaterialId,targetSlot?.MaterialId??"empty",quantity.ToString(CultureInfo.InvariantCulture),
                split?"split":"merge",policy.ToString())
            :HostStableIdentity.Derive(secret,"batch-transaction",snapshot.SaveId,
                snapshot.Revision.ToString(CultureInfo.InvariantCulture),source.ContainerId,source.SlotId,
                target.ContainerId,target.SlotId,sourceSlot.MaterialId,targetSlot?.MaterialId??"empty",
                quantity.ToString(CultureInfo.InvariantCulture),split?"split":"merge",policy.ToString());
        var outputId=HostStableIdentity.Derive(secret,"batch-material",id);
        var familyId=HostStableIdentity.Derive(secret,"batch-family",id);
        var time=new GeneticTime("stardew:"+snapshot.SaveId,
            checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay));
        // 同始祖家系内合并时沿用原家系标识，避免仅因内部个体/批次标识不同把家系改写为全新家系。
        string? mergeFamilyId=familyId;
        if(!split)
        {
            var sourceRecord=current.Lifecycle.Find(sourceSlot.MaterialId)?.Record;
            var targetRecord=targetSlot?.MaterialId==null?null:current.Lifecycle.Find(targetSlot.MaterialId)?.Record;
            string? sourceFamily=sourceRecord?.Lineage?.FamilyId;
            if(!string.IsNullOrWhiteSpace(sourceFamily)&&
                string.Equals(sourceFamily,targetRecord?.Lineage?.FamilyId,StringComparison.Ordinal))
                mergeFamilyId=sourceFamily;
        }
        var sourceMaterialRecord=current.Lifecycle.Find(sourceSlot.MaterialId)?.Record;
        var targetMaterialRecord=targetSlot?.MaterialId==null?null:current.Lifecycle.Find(targetSlot.MaterialId)?.Record;
        var intent=new BatchJointPreparation(session.Store,restore,core.Merge).Prepare(id,
            core.EffectiveRuleFingerprint!,snapshot.Revision,scan.Snapshot,source,target,outputId,time,
            split?quantity:null,maximum,policy,split?null:mergeFamilyId,split?null:quantity);
        if(intent==null)
        {
            var sourceTracked=current.Lifecycle.Find(sourceSlot.MaterialId);
            var targetTracked=targetSlot==null?null:current.Lifecycle.Find(targetSlot.MaterialId);
            string targetState=targetTracked==null?"none":targetTracked.State+"@"+targetTracked.UpdatedAt.Tick;
            return Reject("batch-joint-preparation-failed",sourceItem:sourceItem,targetItem:targetItem,state:current,
                sourceRecord:sourceMaterialRecord,targetRecord:targetMaterialRecord,mixedFamilyId:mergeFamilyId,
                extra:$"split={split} maximum={maximum} time={time.ClockId}@{time.Tick} "+
                    $"sourceState={sourceTracked?.State}@{sourceTracked?.UpdatedAt.Tick} "+
                    $"sourceBiological={sourceTracked?.BiologicalStatus} "+
                    $"sourceQuantity={sourceTracked?.Quantity} targetState={targetState} "+
                    $"targetQuantity={targetTracked?.Quantity} "+
                    $"mergeFamilyId={mergeFamilyId} sourceLineage={sourceMaterialRecord?.Lineage?.Status} "+
                    $"targetLineage={targetMaterialRecord?.Lineage?.Status}");
        }
        var guard=PhysicalInventoryGuard.ForPlan(scan.Snapshot,intent.Inventory,observations);
        if(guard==null)
            return Reject("physical-inventory-guard-null",sourceItem:sourceItem,targetItem:targetItem,state:current,
                sourceRecord:sourceMaterialRecord,targetRecord:targetMaterialRecord);
        SmapiPhysicalItemSlot? Resolve(InventoryAddress address)=>address==source?sourcePhysical:
            address==target?targetPhysical:null;
        return Execute(player,intent.Core,scan.Snapshot,intent.Inventory,guard,_=>null,_=>true,
            context=>new SmapiJointPlayerInventory(player,context.SaveId,context.Bindings,context.Journal,
                context.Baseline,context.Plan,context.Guard,context.Current,context.Candidate,
                context.OutputItemId,context.Checkpoint,split,Resolve,sideEffect:sideEffect,
                carrierCurrent:context.CurrentCarrier,carrierCandidate:context.CandidateCarrier,
                inheritance:context.Inheritance,cropFingerprints:cropFingerprints));
    }

    private static string? BindingId(Item? item)
    {
        if(item==null||!item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
            string.IsNullOrWhiteSpace(raw))return null;
        return MaterialBindingCodec.TryDecode(raw,out var binding)&&binding!=null?binding.MaterialId:null;
    }

    /// <summary>
    /// 将通过原版公共入库入口传入的遗传材料合并到已有兼容堆叠；
    /// 只改写接收槽与来源临时物品数量，Core 生命周期、堆叠绑定与恢复日志由联合事务提交。
    /// </summary>
    internal JointCommitStatus ExecuteIncomingMerge(Farmer player,Item incoming,
        SmapiPhysicalItemSlot target,int quantity,byte[] secret)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||!session.CanBeginTransaction||
            !core.RulesFrozen||moving||gate.IsExecuting||secret==null||secret.Length<32||
            quantity<=0||incoming==null||target==null||!target.Available()||
            !SmapiGeneticItemFactory.SupportsBatchItem(incoming)||
            incoming.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key)||
            !incoming.modData.TryGetValue(SmapiMaterialBinding.Key,out var incomingRaw)||
            !MaterialBindingCodec.TryDecode(incomingRaw,out var incomingBinding)||incomingBinding==null)
            return JointCommitStatus.Rejected;
        if(target.Read() is not Item targetItem||!SmapiBatchHook.IsManaged(targetItem)||
            targetItem.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key)||
            !targetItem.modData.TryGetValue(SmapiMaterialBinding.Key,out var targetRaw)||
            !MaterialBindingCodec.TryDecode(targetRaw,out var targetBinding)||targetBinding==null||
            quantity>targetItem.maximumStackSize()-targetItem.Stack)
            return JointCommitStatus.Rejected;
        var snapshot=session.Store.Read();
        if(snapshot.SaveId!=incomingBinding.SaveId||snapshot.SaveId!=targetBinding.SaveId||
            !core.TryRestoreSave(snapshot.SaveId,snapshot,out var current)||current==null)
            return JointCommitStatus.Rejected;
        var incomingLookup=HostMaterialEntityLookupLogic.ResolveItem(incomingRaw,incoming.QualifiedItemId,
            incoming.Stack,snapshot.SaveId,core.Bindings,current.Lifecycle.Find);
        var targetLookup=HostMaterialEntityLookupLogic.ResolveItem(targetRaw,targetItem.QualifiedItemId,
            targetItem.Stack,snapshot.SaveId,core.Bindings,current.Lifecycle.Find);
        if(incomingLookup.Status!=HostMaterialLookupStatus.Available||incomingLookup.MaterialId!=incomingBinding.MaterialId||
            targetLookup.Status!=HostMaterialLookupStatus.Available||targetLookup.MaterialId!=targetBinding.MaterialId)
            return JointCommitStatus.Rejected;
        var incomingTracked=current.Lifecycle.Find(incomingBinding.MaterialId);
        var targetTracked=current.Lifecycle.Find(targetBinding.MaterialId);
        var incomingKind=incomingTracked?.Record.Material.Kind;
        if(incomingTracked==null||incomingTracked.State!="core.active"||
            incomingTracked.Quantity!=incoming.Stack||
            incomingTracked.Record.MaterialId!=incomingBinding.MaterialId||
            incomingKind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete)||
            quantity>incoming.Stack||targetTracked==null||targetTracked.State!="core.active"||
            targetTracked.Quantity!=targetItem.Stack||targetTracked.Record.MaterialId!=targetBinding.MaterialId||
            targetTracked.Record.Material.Kind!=incomingKind)
            return JointCommitStatus.Rejected;
        if(!HostStackContract.IsMergeCompatible(SmapiItemFingerprint.View(incoming),
            SmapiItemFingerprint.View(targetItem),SmapiBatchHook.VanillaCompatible(targetItem,incoming)))
            return JointCommitStatus.Rejected;
        var mergeCheck=core.Merge.Prepare(incomingTracked.Record,targetTracked.Record,
            MergePolicy.SameGenotype,"incoming-merge-check");
        if(!mergeCheck.Allowed||mergeCheck.Material==null)return JointCommitStatus.Rejected;
        var scan=SmapiJointInventoryScanner.Scan(player,snapshot.SaveId,0,core.Bindings,
            current.Lifecycle.Find,out var observations,null,current.Lifecycle.FindCarrier,
            core.InheritanceDefinitions);
        if(scan.Snapshot==null||scan.Issues.Count!=0||
            scan.Snapshot.Slots.Any(slot=>slot.MaterialId==incomingBinding.MaterialId))
            return JointCommitStatus.Rejected;
        var baseline=scan.Snapshot;
        var targetSlot=baseline.Slots.SingleOrDefault(slot=>slot.Address==target.Address);
        if(targetSlot==null||targetSlot.MaterialId!=targetBinding.MaterialId||
            targetSlot.Quantity!=targetItem.Stack)return JointCommitStatus.Rejected;
        var time=new GeneticTime("stardew:"+snapshot.SaveId,
            checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay));
        string transactionId=HostStableIdentity.Derive(secret,"incoming-merge-transaction",
            snapshot.SaveId,snapshot.Revision.ToString(CultureInfo.InvariantCulture),
            incomingBinding.MaterialId,target.Address.ContainerId,target.Address.SlotId,
            targetBinding.MaterialId,quantity.ToString(CultureInfo.InvariantCulture));
        string mergedId=HostStableIdentity.Derive(secret,"incoming-merge-material",transactionId);
        string mixedFamilyId=HostStableIdentity.Derive(secret,"incoming-merge-family",transactionId);
        string e0=HostStableIdentity.Derive(secret,"incoming-merge-event",transactionId,"source");
        string e1=HostStableIdentity.Derive(secret,"incoming-merge-event",transactionId,"target");
        string e2=HostStableIdentity.Derive(secret,"incoming-merge-event",transactionId,"output");
        if(current.Lifecycle.Find(mergedId)!=null||current.Lifecycle.FindCarrier(mergedId)!=null)
            return JointCommitStatus.Rejected;
        var change=new InventorySlotChange(target.Address,
            new GeneticInventorySlot(target.Address,targetBinding.MaterialId,targetItem.Stack),
            new GeneticInventorySlot(target.Address,mergedId,targetItem.Stack+quantity));
        var plan=new GeneticInventoryPlan(transactionId,baseline.AdapterId,baseline.Revision,
            Array.AsReadOnly(new[]{change}));
        if(!GeneticInventoryValidation.TryProject(baseline,plan,out _))return JointCommitStatus.Rejected;
        string payload=JsonSerializer.Serialize(new
        {
            plan,time,incomingMaterialId=incomingBinding.MaterialId,targetMaterialId=targetBinding.MaterialId,
            quantity,mixedFamilyId,maximumStack=targetItem.maximumStackSize()
        });
        var restore=session.Restore;
        var preparedResult=new CoreTransactions(session.Store,restore).Prepare(transactionId,payload,
            snapshot.Revision,state=>
            {
                if(!GeneticInventoryValidation.MatchesLifecycle(baseline,state.Lifecycle))return false;
                return state.Lifecycle.MergeBatches(incomingBinding.MaterialId,targetBinding.MaterialId,
                    mergedId,quantity,core.Merge,MergePolicy.SameGenotype,time,e0,e1,e2,mixedFamilyId)!=null;
            },out var prepared,new[]{new GeneticEventDraft("core.batch.merge_incoming",mergedId,payload)});
        if(preparedResult.Status!=TransactionStatus.Prepared||prepared==null||
            !InventoryTransactionValidation.TryValidate(snapshot,prepared,baseline,plan,restore,out _))
            return JointCommitStatus.Rejected;
        var guard=PhysicalInventoryGuard.ForPlan(baseline,plan,observations);
        if(guard==null)return JointCommitStatus.Rejected;
        int originalStack=incoming.Stack;
        var sideEffect=new HostSlotMutation(
            ()=>{
                if(incoming.Stack!=originalStack||originalStack-quantity<0)return false;
                incoming.Stack=originalStack-quantity;
                return incoming.Stack==originalStack-quantity;
            },
            ()=>{
                if(incoming.Stack==originalStack)return true;
                if(incoming.Stack!=originalStack-quantity)return false;
                incoming.Stack=originalStack;
                return incoming.Stack==originalStack;
            });
        Func<JointInventoryIntent,bool> validate=intent=>
            intent.Core.Id==transactionId&&intent.Inventory.Changes.SequenceEqual(plan.Changes);
        return Execute(player,prepared,baseline,plan,guard,_=>null,validate,
            context=>new SmapiJointPlayerInventory(player,context.SaveId,context.Bindings,context.Journal,
                context.Baseline,context.Plan,context.Guard,context.Current,context.Candidate,
                context.OutputItemId,context.Checkpoint,false,
                address=>address==target.Address?target:null,
                sideEffect:sideEffect,carrierCurrent:context.CurrentCarrier,
                carrierCandidate:context.CandidateCarrier,inheritance:context.Inheritance));
    }

    /// <summary>精确背包或游标消耗。</summary>
    internal JointCommitStatus ExecuteConsumption(Farmer player,int index,Item expected,int quantity,
        string reason,byte[] secret)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !SmapiItemContainer.IsValidPlayerIndex(player,index)||
            reason is not ("trash" or "sale" or "food" or "gift" or "processing" or "commission" or "quest"))return JointCommitStatus.Rejected;
        return ExecuteConsumptionAt(player,SmapiPhysicalItemSlot.Player(player,index),expected,quantity,reason,secret);
    }

    /// <summary>终止已明确结算的材料，允许原版结算使用等量未绑定效果物品。</summary>
    internal JointCommitStatus ExecuteConsumptionAt(Farmer player,SmapiPhysicalItemSlot physical,Item expected,
        int quantity,string reason,byte[] secret,Item? settlementPayload=null,HostSlotMutation? sideEffect=null)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||!session.CanBeginTransaction||
            !core.RulesFrozen||moving||gate.IsExecuting||secret==null||secret.Length<32||!physical.Available()||
            !ReferenceEquals(physical.Read(),expected)||
            !SmapiGeneticItemFactory.SupportsBatchItem(expected)||quantity<=0||quantity>expected.Stack||
            reason is not ("trash" or "sale" or "food" or "gift" or "shipping" or "buyback-expired" or "processing" or "commission" or "quest")||
            reason is ("shipping" or "buyback-expired")&&quantity!=expected.Stack||
            (reason=="shipping")!=(settlementPayload!=null))return JointCommitStatus.Rejected;
        var current=session.Store.Read();
        var restore=session.Restore;
        var state=restore(current);
        if(state==null)return JointCommitStatus.Rejected;
        var scan=SmapiJointInventoryScanner.Scan(player,current.SaveId,0,core.Bindings,
            state.Lifecycle.Find,out var observations,null,state.Lifecycle.FindCarrier,
            core.InheritanceDefinitions);
        if(scan.Snapshot==null)return JointCommitStatus.Rejected;
        var address=physical.Address;
        var source=scan.Snapshot.Slots.SingleOrDefault(slot=>slot.Address==address);
        if(source==null||source.Quantity!=expected.Stack)return JointCommitStatus.Rejected;
        var time=new GeneticTime("stardew:"+current.SaveId,checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay));
        var id=reason is ("shipping" or "buyback-expired")
            ?HostStableIdentity.Derive(secret,"consume",current.SaveId,
                current.Revision.ToString(CultureInfo.InvariantCulture),source.MaterialId,address.ContainerId,address.SlotId,
                quantity.ToString(CultureInfo.InvariantCulture),reason)
            :HostStableIdentity.Derive(secret,"consume",current.SaveId,
                current.Revision.ToString(CultureInfo.InvariantCulture),source.MaterialId,address.SlotId,
                quantity.ToString(CultureInfo.InvariantCulture),reason);
        JointInventoryIntent? intent=reason=="trash"
            ?quantity==source.Quantity?new MaterialDestructionPreparation(session.Store,restore,core.Bindings)
                .Prepare(core.EffectiveRuleFingerprint!,current.Revision,scan.Snapshot,address,
                    "stardew",expected.QualifiedItemId,"player-trash",time):null
            :new BatchJointPreparation(session.Store,restore,core.Merge).PrepareConsumption(
                id,core.EffectiveRuleFingerprint!,current.Revision,scan.Snapshot,address,quantity,reason,time);
        if(intent==null)return JointCommitStatus.Rejected;
        var guard=PhysicalInventoryGuard.ForPlan(scan.Snapshot,intent.Inventory,observations);
        if(guard==null)return JointCommitStatus.Rejected;
        return Execute(player,intent.Core,scan.Snapshot,intent.Inventory,guard,_=>null,_=>true,
            context=>new SmapiJointPlayerInventory(player,context.SaveId,context.Bindings,context.Journal,
                context.Baseline,context.Plan,context.Guard,context.Current,context.Candidate,
                context.OutputItemId,context.Checkpoint,false,address=>address==physical.Address?physical:null,
                settlementPayload==null?null:_=>settlementPayload,sideEffect));
    }

    /// <summary>提交不改变联合库存的权威 Core-only 事务（如共享保护状态），并维持日志后继指纹。</summary>
    internal JointCommitStatus ExecuteCoreOnly(PreparedTransaction joined)
    {
        if(!Context.IsMainPlayer||joined==null)return JointCommitStatus.Rejected;
        string checkpoint=string.Empty;
        using var journalScope=journal.BeginOperationScope();
        var outcome=gate.Execute(session.CanBeginTransaction,
            ()=>journal.IntentCount>0,
            ()=>{checkpoint=CaptureLiveCheckpoint();return journal.TryRecordCoreOnlyAdvance(checkpoint);},
            ()=>
            {
                if(string.IsNullOrEmpty(checkpoint))checkpoint=CaptureLiveCheckpoint();
                var snapshot=session.Store.Read();
                var restore=session.Restore;
                if(joined.ExpectedRevision!=snapshot.Revision||snapshot.Revision==long.MaxValue||
                    !TransactionStateCache.TryGetCandidate(joined,restore,out var next,out _)||next==null||
                    next.SaveId!=snapshot.SaveId||next.Revision!=snapshot.Revision+1)
                    return JointCommitStatus.Rejected;
                var transactions=new CoreTransactions(session.Store,restore);
                var result=transactions.Commit(joined);
                if(result.Status!=TransactionStatus.Committed&&result.Status!=TransactionStatus.Reused)
                    return JointCommitStatus.Rejected;
                if(result.Status==TransactionStatus.Committed&&committedReceipt!=null&&result.Receipt!=null)
                {
                    try{committedReceipt(result.Receipt);}catch{}
                }
                if(journal.IntentCount>0&&!journal.TryRecordCoreOnlyAdvance(CaptureLiveCheckpoint()))
                {
                    session.BlockTransactions();
                    return JointCommitStatus.RecoveryRequired;
                }
                return JointCommitStatus.Committed;
            },
            ()=>journal.IntentCount==0||journal.MatchesCheckpoint(CaptureLiveCheckpoint()),
            session.BlockTransactions);
        return CompleteExecution(outcome);
    }

    internal JointCommitStatus Execute(Farmer player,PreparedTransaction prepared,
        GeneticInventorySnapshot baseline,GeneticInventoryPlan plan,PhysicalInventoryGuard guard,
        Func<InventorySlotChange,string?> outputItemId,Func<JointInventoryIntent,bool> validateEffects,
        Func<HostJointInventoryContext,IRecoverableGeneticInventoryAdapter?>? inventoryAdapterFactory=null)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))return JointCommitStatus.Rejected;
        string checkpoint=string.Empty;
        using var journalScope=journal.BeginOperationScope();
        var outcome=gate.Execute(session.CanBeginTransaction,
            ()=>journal.IntentCount>0,
            ()=>{checkpoint=CaptureLiveCheckpoint();return journal.TryRecordCoreOnlyAdvance(checkpoint);},
            ()=>
            {
                if(string.IsNullOrEmpty(checkpoint))checkpoint=CaptureLiveCheckpoint();
                // 仅在日志格式已无法表示下一笔时正常拒绝；不设置固定事务笔数配额。
                if(!journal.CanAppendIntent())
                {
                    HostStackDiagnostics.Trace("execute-no-append-capacity",
                        $"Execute rejected tx={prepared.Id}: recovery journal cannot append another intent.");
                    return JointCommitStatus.Rejected;
                }
                var snapshot=session.Store.Read();
                var restore=session.Restore;
                if(!InventoryTransactionValidation.TryValidate(snapshot,prepared,baseline,plan,restore,out _)||
                    !TransactionStateCache.TryGetCandidate(prepared,restore,out var next,out var candidate)||
                    next==null||candidate==null)
                {
                    HostStackDiagnostics.Trace("execute-validation:"+prepared.Id,
                        $"Execute rejected tx={prepared.Id}: pre-commit inventory/lifecycle validation failed.");
                    return JointCommitStatus.Rejected;
                }
                var current=TransactionStateCache.ReadOnlyState(snapshot,restore);
                if(current==null||candidate==null)return JointCommitStatus.Rejected;
                var context=new HostJointInventoryContext(player,snapshot.SaveId,core.Bindings,journal,
                    baseline,plan,guard,current.Lifecycle.Find,candidate.Lifecycle.Find,outputItemId,checkpoint,
                    current.Lifecycle.FindCarrier,candidate.Lifecycle.FindCarrier,core.InheritanceDefinitions);
                var adapter=inventoryAdapterFactory==null
                    ?new SmapiJointPlayerInventory(player,snapshot.SaveId,core.Bindings,journal,
                        baseline,plan,guard,current.Lifecycle.Find,candidate.Lifecycle.Find,outputItemId,checkpoint,
                        prepared.Events?.Any(e=>e!=null&&e.Type=="core.batch.split")==true,
                        carrierCurrent:current.Lifecycle.FindCarrier,carrierCandidate:candidate.Lifecycle.FindCarrier,
                        inheritance:core.InheritanceDefinitions)
                    :inventoryAdapterFactory(context);
                if(adapter==null||adapter.Id!=plan.AdapterId)return JointCommitStatus.Rejected;
                var coordinator=new JointInventoryTransaction(session.Store,adapter,
                    journal.ForNext(checkpoint),restore,validateEffects);
                var status=coordinator.Begin(prepared,plan);
                if(status==JointCommitStatus.Committed&&adapter is IHostPostCommitAction completion&&
                    !completion.TryComplete())
                    return JointCommitStatus.RecoveryRequired;
                if(status==JointCommitStatus.Committed&&committedReceipt!=null)
                {
                    var receipt=session.Store.Find(prepared.Id);
                    if(receipt!=null)
                    {
                        try{committedReceipt(receipt);}catch{}
                    }
                }
                return status;
            },
            ()=>journal.MatchesCheckpoint(CaptureLiveCheckpoint()),
            session.BlockTransactions);
        return CompleteExecution(outcome);
    }

    /// <summary>联合库存与 Core-only 事务共用不确定状态证据落盘出口。</summary>
    private JointCommitStatus CompleteExecution(JointCommitStatus outcome)
    {
        if(outcome==JointCommitStatus.RecoveryRequired||gate.IsBlocked)
            journal.FlushSessionEvidence();
        return outcome;
    }

    /// <summary>捕获检查点文本并登记同一次构造的对象，供本次操作域的内容寻址比对使用。</summary>
    private string CaptureLiveCheckpoint()
    {
        var json=session.Capture(out var checkpoint);
        journal.RememberLiveCheckpoint(json,checkpoint);
        return json;
    }
}
