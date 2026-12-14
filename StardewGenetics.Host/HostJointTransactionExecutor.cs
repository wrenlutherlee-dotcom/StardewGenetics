using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>宿主内部联合事务入口；须在游戏主线程串行调用，尚未开放玩法事件。</summary>
internal sealed class HostJointTransactionExecutor
{
    private readonly GeneticsCore core;
    private readonly HostSaveSession session;
    private readonly HostJointRecoveryJournal journal;
    private readonly HostTransactionExecutionGate gate=new();
    internal HostJointTransactionExecutor(GeneticsCore core,HostSaveSession session,HostJointRecoveryJournal journal)
    {this.core=core;this.session=session;this.journal=journal;}

    internal JointCommitStatus Execute(Farmer player,PreparedTransaction prepared,
        GeneticInventorySnapshot baseline,GeneticInventoryPlan plan,PhysicalInventoryGuard guard,
        Func<InventorySlotChange,string?> outputItemId,Func<JointInventoryIntent,bool> validateEffects)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))return JointCommitStatus.Rejected;
        string checkpoint=string.Empty;
        return gate.Execute(session.CanBeginTransaction,
            ()=>journal.Read()!=null,
            ()=>{checkpoint=session.Capture();return journal.MatchesCheckpoint(checkpoint);},
            ()=>
            {
                if(string.IsNullOrEmpty(checkpoint))checkpoint=session.Capture();
                var snapshot=session.Store.Read();
                CoreSaveState? Restore(CoreSaveSnapshot value)=>
                    core.TryRestoreSave(snapshot.SaveId,value,out var state)?state:null;
                if(!InventoryTransactionValidation.TryValidate(snapshot,prepared,baseline,plan,Restore,out _)||
                    !CoreSaveCodec.TryDecode(prepared.CandidateJson,out var next)||next==null)
                    return JointCommitStatus.Rejected;
                var current=Restore(snapshot);
                var candidate=Restore(next);
                if(current==null||candidate==null)return JointCommitStatus.Rejected;
                var adapter=new SmapiJointPlayerInventory(player,snapshot.SaveId,core.Bindings,journal,
                    baseline,plan,guard,current.Lifecycle.Find,candidate.Lifecycle.Find,outputItemId,checkpoint);
                var coordinator=new JointInventoryTransaction(session.Store,adapter,
                    journal.ForNext(checkpoint),Restore,validateEffects);
                return coordinator.Begin(prepared,plan);
            },
            ()=>journal.MatchesCheckpoint(session.Capture()),
            session.BlockTransactions);
    }
}
