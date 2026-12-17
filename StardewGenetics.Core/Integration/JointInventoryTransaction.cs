using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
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
        if(intent?.Core==null||intent.Inventory==null||
            intent.Core.Id!=intent.Inventory.TransactionId)return false;
        // A colored plan must never execute without an authoritative effect validator.
        if(intent.Core.Id.StartsWith("core.harvest.flower:",StringComparison.Ordinal))
            return FlowerHarvestEffectsValid(intent);
        if(validateEffects==null)return !intent.Inventory.Changes.Any(c=>c.OutputFlowerColor!=null);
        return validateEffects(intent);
    }
    private bool FlowerHarvestEffectsValid(JointInventoryIntent intent)
    {
        if(validateEffects==null||intent.Inventory.Changes==null||
            intent.Inventory.Changes.Count==0||intent.Inventory.Changes.Any(change=>change==null))return false;
        var events=intent.Core.Events?.Where(item=>item!=null&&item.Type=="core.harvest").ToArray();
        if(events==null||events.Length!=1||string.IsNullOrWhiteSpace(events[0].SubjectId)||
            string.IsNullOrWhiteSpace(events[0].Payload))return false;
        string plantId=events[0].SubjectId;
        long cycle;
        try
        {
            using var document=JsonDocument.Parse(events[0].Payload);
            var root=document.RootElement;
            if(root.ValueKind!=JsonValueKind.Object||
                !root.TryGetProperty("cycle",out var cycleValue)||cycleValue.ValueKind!=JsonValueKind.Number||
                !cycleValue.TryGetInt64(out cycle)||cycle<0||
                !root.TryGetProperty("requiresFlowerColor",out var requiresColor)||
                requiresColor.ValueKind!=JsonValueKind.True||
                !root.TryGetProperty("plan",out var planValue))return false;
            var payloadPlan=planValue.Deserialize<GeneticInventoryPlan>();
            if(payloadPlan==null||payloadPlan.TransactionId!=intent.Inventory.TransactionId||
                payloadPlan.AdapterId!=intent.Inventory.AdapterId||
                payloadPlan.ExpectedRevision!=intent.Inventory.ExpectedRevision||
                payloadPlan.Changes==null||
                payloadPlan.Changes.Any(change=>change==null||change.OutputFlowerColor!=null)||
                !payloadPlan.Changes.Select(change=>change with {OutputFlowerColor=null})
                    .SequenceEqual(intent.Inventory.Changes.Select(change=>change with {OutputFlowerColor=null})))
                return false;
        }
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        catch(InvalidOperationException){return false;}

        if(intent.Inventory.Changes.Any(change=>
            change.OutputFlowerColor!=null&&(change.Before!=null||change.After==null)))return false;
        var outputs=intent.Inventory.Changes.Where(change=>change.Before==null&&change.After!=null).ToArray();
        if(outputs.Length==0)return false;
        string seedId=PollinationOffspringRegistration.MaterialId(plantId,cycle);
        bool formed=PollinationOffspringReceipt.TryRead(core,plantId,cycle,out var outcome)&&
            outcome?.Status==ReproductionStatus.Formed&&outcome.Offspring!=null;
        if(formed)
        {
            if(!CoreSaveCodec.TryDecode(intent.Core.CandidateJson,out var next)||next==null)return false;
            var candidate=restore(next);
            if(candidate==null)return false;
            var seed=candidate.Lifecycle.Find(seedId);
            var mother=candidate.Lifecycle.Find(plantId);
            if(seed==null||seed.State!="core.active"||seed.Quantity!=1||
                seed.Record.Material.Kind!=GeneticMaterialKind.Individual||
                seed.Record.Material.Identity!=outcome!.Offspring!.Material.Identity||
                mother==null||mother.Record.Material.Identity!=seed.Record.Material.Identity||
                !SameGenotype(seed.Record.Material,outcome.Offspring.Material))return false;
            var offspring=outputs.Where(change=>change.After!.MaterialId==seedId).ToArray();
            if(offspring.Length!=1||offspring[0].After!.Quantity!=1||offspring[0].OutputQuality!=0||
                offspring[0].OutputFlowerColor!=null)return false;
        }
        else if(outputs.Any(change=>change.After!.MaterialId==seedId))return false;
        if(outputs.Any(change=>change.After!.MaterialId!=seedId&&change.OutputFlowerColor==null)||
            outputs.Count(change=>change.After!.MaterialId!=seedId)!=
                outputs.Count(change=>change.OutputFlowerColor!=null))return false;
        return validateEffects(intent);
    }
    private static bool SameGenotype(GeneticMaterial left,GeneticMaterial right)
    {
        if(left.Identity!=right.Identity||left.Kind!=right.Kind||left.Ploidy!=right.Ploidy||
            left.Genes.Count!=right.Genes.Count||left.CopyIndices.Count!=right.CopyIndices.Count)return false;
        foreach(var pair in left.Genes)
            if(!right.Genes.TryGetValue(pair.Key,out var alleles)||!pair.Value.SequenceEqual(alleles))return false;
        foreach(var pair in left.CopyIndices)
            if(!right.CopyIndices.TryGetValue(pair.Key,out var positions)||!pair.Value.SequenceEqual(positions))return false;
        return true;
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
