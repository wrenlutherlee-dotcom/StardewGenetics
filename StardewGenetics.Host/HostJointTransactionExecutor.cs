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
    private bool executing;
    private bool blocked;
    internal HostJointTransactionExecutor(GeneticsCore core,HostSaveSession session,HostJointRecoveryJournal journal)
    {this.core=core;this.session=session;this.journal=journal;}

    internal JointCommitStatus Execute(Farmer player,PreparedTransaction prepared,
        GeneticInventorySnapshot baseline,GeneticInventoryPlan plan,PhysicalInventoryGuard guard,
        Func<InventorySlotChange,string?> outputItemId,Func<JointInventoryIntent,bool> validateEffects)
    {
        if(blocked||executing||!session.CanBeginTransaction)return JointCommitStatus.RecoveryRequired;
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))return JointCommitStatus.Rejected;
        executing=true;
        try
        {
            if(journal.Read()!=null){blocked=true;session.BlockTransactions();return JointCommitStatus.RecoveryRequired;}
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
                baseline,plan,guard,current.Lifecycle.Find,candidate.Lifecycle.Find,outputItemId);
            var coordinator=new JointInventoryTransaction(session.Store,adapter,journal,Restore,validateEffects);
            var result=coordinator.Begin(prepared,plan);
            if(result!=JointCommitStatus.Rejected)
            {
                blocked=true;
                session.BlockTransactions();
            }
            return result;
        }
        catch{blocked=true;session.BlockTransactions();throw;}
        finally{executing=false;}
    }
}
