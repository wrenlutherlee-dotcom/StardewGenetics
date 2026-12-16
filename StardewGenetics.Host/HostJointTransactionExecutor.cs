using StardewModdingAPI;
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
                // 正常容量限制不是事务执行中断；不启动新事务、不冻结正常存档。
                if(journal.IntentCount>=HostJointRecoveryJournal.MaxIntents)return JointCommitStatus.Rejected;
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
                        baseline,plan,guard,current.Lifecycle.Find,candidate.Lifecycle.Find,outputItemId,checkpoint)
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
