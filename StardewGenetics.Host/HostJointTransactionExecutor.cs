using System.Globalization;
using StardewModdingAPI;
using StardewGenetics.Core.Materials;
using StardewValley;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>创建特定实体容器联合库存适配器所需的可信会话上下文。</summary>
internal sealed record HostJointInventoryContext(
    Farmer Player,string SaveId,SpeciesBindings Bindings,HostJointRecoveryJournal Journal,
    GeneticInventorySnapshot Baseline,GeneticInventoryPlan Plan,PhysicalInventoryGuard Guard,
    Func<string,TrackedMaterial?> Current,Func<string,TrackedMaterial?> Candidate,
    Func<InventorySlotChange,string?> OutputItemId,string Checkpoint);

/// <summary>宿主统一联合事务入口；种植、收获和植株移除均在游戏主线程串行调用。</summary>
internal sealed class HostJointTransactionExecutor
{
    private readonly GeneticsCore core;
    private readonly HostSaveSession session;
    private readonly HostJointRecoveryJournal journal;
    private readonly HostTransactionExecutionGate gate=new();
    internal HostJointTransactionExecutor(GeneticsCore core,HostSaveSession session,HostJointRecoveryJournal journal)
    {this.core=core;this.session=session;this.journal=journal;}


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
        return Execute(player,prepared,baseline,plan,guard,
            change=>proof.OffspringSlot?.Address==change.Address?"(O)"+proof.Evidence.SeedObjectId:
                outputAddresses.Contains(change.Address)?harvestObjectId:null,
            validateEffects,
            context=>HostHarvestInventoryAdapterFactory.Create(context,proof));
    }

    /// <summary>主机背包与游标间的批次操作入口；不处理外部容器。</summary>
    internal JointCommitStatus ExecuteBatch(Farmer player,int sourceIndex,int targetIndex,int quantity,
        bool split,MergePolicy policy,byte[] secret)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||!session.CanBeginTransaction||
            !core.RulesFrozen||secret==null||secret.Length<32||quantity<=0||
            !SmapiItemContainer.IsValidPlayerIndex(player,sourceIndex)||
            !SmapiItemContainer.IsValidPlayerIndex(player,targetIndex)||
            sourceIndex==targetIndex||SmapiItemContainer.ReadPlayerSlot(player,sourceIndex) is not Item sourceItem||
            !SmapiGeneticItemFactory.SupportsBatchItem(sourceItem))return JointCommitStatus.Rejected;
        var targetItem=SmapiItemContainer.ReadPlayerSlot(player,targetIndex);
        int maximum=sourceItem.maximumStackSize();
        if(split)
        {
            if(targetItem!=null||quantity>=sourceItem.Stack)return JointCommitStatus.Rejected;
        }
        else
        {
            if(targetItem==null||!SmapiGeneticItemFactory.SupportsBatchItem(targetItem)||
                sourceItem.GetType()!=targetItem.GetType()||ReferenceEquals(sourceItem,targetItem)||
                !SmapiBatchHook.VanillaCompatible(targetItem,sourceItem)||
                SmapiItemFingerprint.Compute(sourceItem,true)!=SmapiItemFingerprint.Compute(targetItem,true))
                return JointCommitStatus.Rejected;
            maximum=Math.Min(maximum,targetItem.maximumStackSize());
        }
        var snapshot=session.Store.Read();
        CoreSaveState? Restore(CoreSaveSnapshot value)=>
            core.TryRestoreSave(snapshot.SaveId,value,out var state)?state:null;
        var current=Restore(snapshot);
        if(current==null)return JointCommitStatus.Rejected;
        var scan=SmapiJointInventoryScanner.Scan(player,snapshot.SaveId,0,core.Bindings,
            current.Lifecycle.Find,out var observations);
        if(scan.Snapshot==null)return JointCommitStatus.Rejected;
        var container=SmapiItemContainer.Player(player,core.Bindings);
        var source=new InventoryAddress(SmapiInventoryScanner.AdapterId,container.Id,
            SmapiItemContainer.PlayerSlotId(sourceIndex));
        var target=new InventoryAddress(SmapiInventoryScanner.AdapterId,container.Id,
            SmapiItemContainer.PlayerSlotId(targetIndex));
        var sourceSlot=scan.Snapshot.Slots.SingleOrDefault(slot=>slot.Address==source);
        var targetSlot=scan.Snapshot.Slots.SingleOrDefault(slot=>slot.Address==target);
        if(sourceSlot==null||sourceSlot.Quantity!=sourceItem.Stack||
            (split?targetSlot!=null:targetSlot==null||targetSlot.Quantity!=targetItem!.Stack))
            return JointCommitStatus.Rejected;
        var id=HostStableIdentity.Derive(secret,"batch-transaction",snapshot.SaveId,
            snapshot.Revision.ToString(CultureInfo.InvariantCulture),container.Id,source.SlotId,target.SlotId,
            sourceSlot.MaterialId,targetSlot?.MaterialId??"empty",quantity.ToString(CultureInfo.InvariantCulture),
            split?"split":"merge",policy.ToString());
        var outputId=HostStableIdentity.Derive(secret,"batch-material",id);
        var familyId=HostStableIdentity.Derive(secret,"batch-family",id);
        var time=new GeneticTime("stardew:"+snapshot.SaveId,
            checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay));
        var intent=new BatchJointPreparation(session.Store,Restore,core.Merge).Prepare(id,
            core.EffectiveRuleFingerprint!,snapshot.Revision,scan.Snapshot,source,target,outputId,time,
            split?quantity:null,maximum,policy,familyId,split?null:quantity);
        if(intent==null)return JointCommitStatus.Rejected;
        var guard=PhysicalInventoryGuard.ForPlan(scan.Snapshot,intent.Inventory,observations);
        if(guard==null)return JointCommitStatus.Rejected;
        return Execute(player,intent.Core,scan.Snapshot,intent.Inventory,guard,_=>null,_=>true);
    }

    /// <summary>兑现精确背包/游标消耗；销毁与普通消耗使用不同 Core 生命周期。</summary>
    internal JointCommitStatus ExecuteConsumption(Farmer player,int index,Item expected,int quantity,
        string reason,byte[] secret)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||!session.CanBeginTransaction||
            !core.RulesFrozen||secret==null||secret.Length<32||
            !SmapiItemContainer.IsValidPlayerIndex(player,index)||
            !ReferenceEquals(SmapiItemContainer.ReadPlayerSlot(player,index),expected)||
            !SmapiGeneticItemFactory.SupportsBatchItem(expected)||quantity<=0||quantity>expected.Stack||
            reason is not ("trash" or "sale" or "food" or "gift"))return JointCommitStatus.Rejected;
        var current=session.Store.Read();
        CoreSaveState? Restore(CoreSaveSnapshot value)=>
            core.TryRestoreSave(current.SaveId,value,out var restored)?restored:null;
        var state=Restore(current);
        if(state==null)return JointCommitStatus.Rejected;
        var scan=SmapiJointInventoryScanner.Scan(player,current.SaveId,0,core.Bindings,
            state.Lifecycle.Find,out var observations);
        if(scan.Snapshot==null)return JointCommitStatus.Rejected;
        var address=new InventoryAddress(SmapiInventoryScanner.AdapterId,SmapiItemContainer.Player(player).Id,
            SmapiItemContainer.PlayerSlotId(index));
        var source=scan.Snapshot.Slots.SingleOrDefault(slot=>slot.Address==address);
        if(source==null||source.Quantity!=expected.Stack)return JointCommitStatus.Rejected;
        var time=new GeneticTime("stardew:"+current.SaveId,checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay));
        var id=HostStableIdentity.Derive(secret,"consume",current.SaveId,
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
        return Execute(player,intent.Core,scan.Snapshot,intent.Inventory,guard,_=>null,_=>true);
    }

    internal JointCommitStatus Execute(Farmer player,PreparedTransaction prepared,
        GeneticInventorySnapshot baseline,GeneticInventoryPlan plan,PhysicalInventoryGuard guard,
        Func<InventorySlotChange,string?> outputItemId,Func<JointInventoryIntent,bool> validateEffects,
        Func<HostJointInventoryContext,IRecoverableGeneticInventoryAdapter>? inventoryAdapterFactory=null)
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
                    baseline,plan,guard,current.Lifecycle.Find,candidate.Lifecycle.Find,outputItemId,checkpoint);
                var adapter=inventoryAdapterFactory==null
                    ?new SmapiJointPlayerInventory(player,snapshot.SaveId,core.Bindings,journal,
                        baseline,plan,guard,current.Lifecycle.Find,candidate.Lifecycle.Find,outputItemId,checkpoint,
                        prepared.Events?.Any(e=>e!=null&&e.Type=="core.batch.split")==true)
                    :inventoryAdapterFactory(context);
                if(adapter==null||adapter.Id!=plan.AdapterId)return JointCommitStatus.Rejected;
                var coordinator=new JointInventoryTransaction(session.Store,adapter,
                    journal.ForNext(checkpoint),Restore,validateEffects);
                var status=coordinator.Begin(prepared,plan);
                if(status==JointCommitStatus.Committed&&adapter is IHostPostCommitAction completion&&
                    !completion.TryComplete())
                    return JointCommitStatus.RecoveryRequired;
                return status;
            },
            ()=>journal.MatchesCheckpoint(session.Capture()),
            session.BlockTransactions);
    }
}
