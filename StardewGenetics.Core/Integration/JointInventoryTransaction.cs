using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Core.Integration;

public sealed record JointInventoryIntent(PreparedTransaction Core,GeneticInventoryPlan Inventory);
public enum InventoryApplyState { NotApplied, Applied, Unknown }
public enum JointCommitStatus { Committed, Rejected, RecoveryRequired }
/// <summary>宿主必须持久化意图，并在恢复完成前阻止其他写入。</summary>
public interface IJointInventoryRecoveryStore
{
    JointInventoryIntent? Read();
    bool TryBegin(JointInventoryIntent intent);
    void Complete(string transactionId);
}
/// <summary>库存适配器必须提供持久、可信的应用状态，不能仅根据当前数量猜测。</summary>
public interface IRecoverableGeneticInventoryAdapter : IGeneticInventoryAdapter
{
    InventoryApplyState GetApplyState(string transactionId);
}
/// <summary>单宿主串行恢复协议；不是跨存储原子提交。</summary>
public sealed class JointInventoryTransaction
{
    private readonly ICoreTransactionStore core;
    private readonly CoreTransactions transactions;
    private readonly IRecoverableGeneticInventoryAdapter inventory;
    private readonly IJointInventoryRecoveryStore journal;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private readonly Func<JointInventoryIntent,bool>? validateEffects;
    private bool EffectsValid(JointInventoryIntent intent)
    {
        // A colored plan must never execute without an authoritative effect validator.
        if(intent.Core.Id.StartsWith("core.harvest.flower:",StringComparison.Ordinal))
        {
            var outputs=intent.Inventory.Changes.Where(c=>c.Before==null&&c.After!=null).ToArray();
            if(validateEffects==null||outputs.Length==0||
                outputs.Any(c=>c.OutputFlowerColor==null)||
                intent.Inventory.Changes.Any(c=>c.OutputFlowerColor!=null&&
                    (c.Before!=null||c.After==null)))return false;
        }
        if(validateEffects==null)return !intent.Inventory.Changes.Any(c=>c.OutputFlowerColor!=null);
        return validateEffects(intent);
    }
    public JointInventoryTransaction(ICoreTransactionStore core,IRecoverableGeneticInventoryAdapter inventory,
        IJointInventoryRecoveryStore journal,Func<CoreSaveSnapshot,CoreSaveState?> restore,
        Func<JointInventoryIntent,bool>? validateEffects=null)
    {
        this.core=core;this.inventory=inventory;this.journal=journal;this.restore=restore;
        transactions=new(core,restore);
        this.validateEffects=validateEffects;
    }
    public JointCommitStatus Begin(PreparedTransaction prepared,GeneticInventoryPlan plan)
    {
        if(journal.Read()!=null)return JointCommitStatus.RecoveryRequired;
        if(prepared==null||plan==null||plan.AdapterId!=inventory.Id||
            core.Find(prepared.Id)!=null||inventory.GetApplyState(prepared.Id)!=InventoryApplyState.NotApplied||
            !InventoryTransactionValidation.TryValidate(core.Read(),prepared,inventory.Read(),plan,restore,out _))
            return JointCommitStatus.Rejected;
        if(!EffectsValid(new(prepared,plan)))return JointCommitStatus.Rejected;
        if(!journal.TryBegin(new(prepared,plan)))return JointCommitStatus.RecoveryRequired;
        return Recover();
    }
    public JointCommitStatus Recover()
    {
        var intent=journal.Read();
        if(intent==null)return JointCommitStatus.Rejected;
        var prepared=intent.Core;var plan=intent.Inventory;
        if(prepared.Id!=plan.TransactionId||plan.AdapterId!=inventory.Id||!EffectsValid(intent))return JointCommitStatus.RecoveryRequired;
        var receipt=core.Find(prepared.Id);
        var applied=inventory.GetApplyState(prepared.Id);
        if(receipt!=null)
        {
            if(receipt.Fingerprint!=prepared.Fingerprint||applied!=InventoryApplyState.Applied)
                return JointCommitStatus.RecoveryRequired;
            journal.Complete(prepared.Id);return JointCommitStatus.Committed;
        }
        if(core.Read().Revision!=prepared.ExpectedRevision||applied==InventoryApplyState.Unknown)
            return JointCommitStatus.RecoveryRequired;
        if(applied==InventoryApplyState.NotApplied)
        {
            if(!InventoryTransactionValidation.TryValidate(core.Read(),prepared,inventory.Read(),plan,restore,out _)||
                !inventory.TryApply(plan))return JointCommitStatus.RecoveryRequired;
        }
        if(inventory.GetApplyState(prepared.Id)!=InventoryApplyState.Applied||
            !CoreSaveCodec.TryDecode(prepared.CandidateJson,out var next)||next==null)
            return JointCommitStatus.RecoveryRequired;
        var state=restore(next);
        if(state==null||!GeneticInventoryValidation.MatchesLifecycle(inventory.Read(),state.Lifecycle))
            return JointCommitStatus.RecoveryRequired;
        var result=transactions.Commit(prepared);
        if(result.Status!=TransactionStatus.Committed&&result.Status!=TransactionStatus.Reused)
            return JointCommitStatus.RecoveryRequired;
        journal.Complete(prepared.Id);return JointCommitStatus.Committed;
    }
}
