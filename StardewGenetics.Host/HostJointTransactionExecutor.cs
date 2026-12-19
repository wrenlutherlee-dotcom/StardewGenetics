using System.Globalization;
using StardewModdingAPI;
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
        SmapiPlantingSlotProof proof,Func<JointInventoryIntent,bool> validateEffects)
        =>Execute(player,prepared,baseline,plan,guard,_=>null,validateEffects,
            context=>HostPlantingInventoryAdapterFactory.Create(context,proof));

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
            split!=(SmapiItemContainer.ReadPlayerSlot(player,targetIndex)==null))return JointCommitStatus.Rejected;
        return ExecuteTransfer(player,SmapiPhysicalItemSlot.Player(player,sourceIndex),
            SmapiPhysicalItemSlot.Player(player,targetIndex),quantity,policy,secret);
    }

    /// <summary>在两个已授权精确槽位间转移；整批移动保留身份，部分移动/合并复用 Core 批次规则。</summary>
    internal JointCommitStatus ExecuteTransfer(Farmer player,SmapiPhysicalItemSlot sourcePhysical,
        SmapiPhysicalItemSlot targetPhysical,int quantity,MergePolicy policy,byte[] secret,
        HostSlotMutation? sideEffect=null)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||!session.CanBeginTransaction||
            !core.RulesFrozen||moving||gate.IsExecuting||secret==null||secret.Length<32||quantity<=0||
            sourcePhysical.Address==targetPhysical.Address||!sourcePhysical.Available()||!targetPhysical.Available()||
            sourcePhysical.Read() is not Item sourceItem||!SmapiGeneticItemFactory.SupportsBatchItem(sourceItem)||
            quantity>sourceItem.Stack)return JointCommitStatus.Rejected;
        var source=sourcePhysical.Address;var target=targetPhysical.Address;
        var targetItem=targetPhysical.Read();
        int maximum=sourceItem.maximumStackSize();
        bool split=targetItem==null;
        if(!split)
        {
            if(!SmapiGeneticItemFactory.SupportsBatchItem(targetItem!)||
                sourceItem.GetType()!=targetItem!.GetType()||ReferenceEquals(sourceItem,targetItem)||
                !HostStackContract.IsMergeCompatible(SmapiItemFingerprint.View(sourceItem),
                    SmapiItemFingerprint.View(targetItem),
                    SmapiBatchHook.VanillaCompatible(targetItem,sourceItem)))
                return JointCommitStatus.Rejected;
            maximum=Math.Min(maximum,targetItem.maximumStackSize());
        }
        var snapshot=session.Store.Read();
        CoreSaveState? Restore(CoreSaveSnapshot value)=>
            core.TryRestoreSave(snapshot.SaveId,value,out var state)?state:null;
        var current=Restore(snapshot);
        if(current==null)return JointCommitStatus.Rejected;
        var scan=SmapiJointInventoryScanner.Scan(player,snapshot.SaveId,0,core.Bindings,
            current.Lifecycle.Find,out var observations,null,current.Lifecycle.FindCarrier,
            core.InheritanceDefinitions);
        if(scan.Snapshot==null)return JointCommitStatus.Rejected;
        var sourceSlot=scan.Snapshot.Slots.SingleOrDefault(slot=>slot.Address==source);
        var targetSlot=scan.Snapshot.Slots.SingleOrDefault(slot=>slot.Address==target);
        if(sourceSlot==null||sourceSlot.Quantity!=sourceItem.Stack||
            (split?targetSlot!=null:targetSlot==null||targetSlot.Quantity!=targetItem!.Stack))
            return JointCommitStatus.Rejected;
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
                    core.InheritanceDefinitions);
                return after.Snapshot!=null&&expected.SetEquals(after.Snapshot.Slots);
            }
            moving=true;
            try
            {
                var result=HostExactSlotTransfer.Move(sourceItem,sourcePhysical.Available,sourcePhysical.Read,
                    sourcePhysical.Write,Matches,destination,Verify,sideEffect);
                if(result==PlayerSlotWriteStatus.RecoveryRequired)session.BlockTransactions();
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
        var intent=new BatchJointPreparation(session.Store,Restore,core.Merge).Prepare(id,
            core.EffectiveRuleFingerprint!,snapshot.Revision,scan.Snapshot,source,target,outputId,time,
            split?quantity:null,maximum,policy,split?null:mergeFamilyId,split?null:quantity);
        if(intent==null)return JointCommitStatus.Rejected;
        var guard=PhysicalInventoryGuard.ForPlan(scan.Snapshot,intent.Inventory,observations);
        if(guard==null)return JointCommitStatus.Rejected;
        SmapiPhysicalItemSlot? Resolve(InventoryAddress address)=>address==source?sourcePhysical:
            address==target?targetPhysical:null;
        return Execute(player,intent.Core,scan.Snapshot,intent.Inventory,guard,_=>null,_=>true,
            context=>new SmapiJointPlayerInventory(player,context.SaveId,context.Bindings,context.Journal,
                context.Baseline,context.Plan,context.Guard,context.Current,context.Candidate,
                context.OutputItemId,context.Checkpoint,split,Resolve,sideEffect:sideEffect,
                carrierCurrent:context.CurrentCarrier,carrierCandidate:context.CandidateCarrier,
                inheritance:context.Inheritance));
    }

    /// <summary>精确背包或游标消耗。</summary>
    internal JointCommitStatus ExecuteConsumption(Farmer player,int index,Item expected,int quantity,
        string reason,byte[] secret)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !SmapiItemContainer.IsValidPlayerIndex(player,index)||
            reason is not ("trash" or "sale" or "food" or "gift" or "processing"))return JointCommitStatus.Rejected;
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
            reason is not ("trash" or "sale" or "food" or "gift" or "shipping" or "buyback-expired" or "processing")||
            reason is ("shipping" or "buyback-expired")&&quantity!=expected.Stack||
            (reason=="shipping")!=(settlementPayload!=null))return JointCommitStatus.Rejected;
        var current=session.Store.Read();
        CoreSaveState? Restore(CoreSaveSnapshot value)=>
            core.TryRestoreSave(current.SaveId,value,out var restored)?restored:null;
        var state=Restore(current);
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
            ?quantity==source.Quantity?new MaterialDestructionPreparation(session.Store,Restore,core.Bindings)
                .Prepare(core.EffectiveRuleFingerprint!,current.Revision,scan.Snapshot,address,
                    "stardew",expected.QualifiedItemId,"player-trash",time):null
            :new BatchJointPreparation(session.Store,Restore,core.Merge).PrepareConsumption(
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
        return gate.Execute(session.CanBeginTransaction,
            ()=>journal.IntentCount>0,
            ()=>{checkpoint=session.Capture();return journal.TryRecordCoreOnlyAdvance(checkpoint);},
            ()=>
            {
                if(string.IsNullOrEmpty(checkpoint))checkpoint=session.Capture();
                var snapshot=session.Store.Read();
                CoreSaveState? Restore(CoreSaveSnapshot value)=>
                    core.TryRestoreSave(snapshot.SaveId,value,out var state)?state:null;
                if(joined.ExpectedRevision!=snapshot.Revision||snapshot.Revision==long.MaxValue||
                    !CoreSaveCodec.TryDecode(joined.CandidateJson,out var next)||next==null||
                    next.SaveId!=snapshot.SaveId||next.Revision!=snapshot.Revision+1||Restore(next)==null)
                    return JointCommitStatus.Rejected;
                var transactions=new CoreTransactions(session.Store,Restore);
                var result=transactions.Commit(joined);
                if(result.Status!=TransactionStatus.Committed&&result.Status!=TransactionStatus.Reused)
                    return JointCommitStatus.Rejected;
                if(result.Status==TransactionStatus.Committed&&committedReceipt!=null&&result.Receipt!=null)
                {
                    try{committedReceipt(result.Receipt);}catch{}
                }
                if(journal.IntentCount>0&&!journal.TryRecordCoreOnlyAdvance(session.Capture()))
                {
                    session.BlockTransactions();
                    return JointCommitStatus.RecoveryRequired;
                }
                return JointCommitStatus.Committed;
            },
            ()=>journal.IntentCount==0||journal.MatchesCheckpoint(session.Capture()),
            session.BlockTransactions);
    }

    internal JointCommitStatus Execute(Farmer player,PreparedTransaction prepared,
        GeneticInventorySnapshot baseline,GeneticInventoryPlan plan,PhysicalInventoryGuard guard,
        Func<InventorySlotChange,string?> outputItemId,Func<JointInventoryIntent,bool> validateEffects,
        Func<HostJointInventoryContext,IRecoverableGeneticInventoryAdapter?>? inventoryAdapterFactory=null)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))return JointCommitStatus.Rejected;
        string checkpoint=string.Empty;
        return gate.Execute(session.CanBeginTransaction,
            ()=>journal.IntentCount>0,
            ()=>{checkpoint=session.Capture();return journal.TryRecordCoreOnlyAdvance(checkpoint);},
            ()=>
            {
                if(string.IsNullOrEmpty(checkpoint))checkpoint=session.Capture();
                // 仅在日志格式已无法表示下一笔时正常拒绝；不设置固定事务笔数配额。
                if(!journal.CanAppendIntent())return JointCommitStatus.Rejected;
                var snapshot=session.Store.Read();
                CoreSaveState? Restore(CoreSaveSnapshot value)=>
                    core.TryRestoreSave(snapshot.SaveId,value,out var state)?state:null;
                if(!InventoryTransactionValidation.TryValidate(snapshot,prepared,baseline,plan,Restore,out _)||
                    !CoreSaveCodec.TryDecode(prepared.CandidateJson,out var next)||next==null)
                    return JointCommitStatus.Rejected;
                var current=Restore(snapshot);
                var candidate=Restore(next);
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
                    journal.ForNext(checkpoint),Restore,validateEffects);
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
            ()=>journal.MatchesCheckpoint(session.Capture()),
            session.BlockTransactions);
    }
}
