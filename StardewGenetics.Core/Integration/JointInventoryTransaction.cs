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
    /// <summary>
    /// 仅当本次应用在触碰或完整补偿实体后已证明保持原库存、且持久化未应用意图已安全撤销时返回 true；
    /// 供协调器把可拒绝失败与需要恢复隔离的不确定状态区分开。默认保持 fail-closed。
    /// </summary>
    bool WasRejectedCleanly(string transactionId)=>false;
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
        if(intent.Core.Events==null||intent.Core.Events.Count!=1)return false;
        var harvest=intent.Core.Events[0];
        if(harvest==null||harvest.Type!="core.harvest"||
            string.IsNullOrWhiteSpace(harvest.SubjectId)||string.IsNullOrWhiteSpace(harvest.Payload))
            return false;
        if(intent.Core.Fingerprint!=HarvestPreparation.ComputePayloadFingerprint(harvest.Payload))return false;
        string plantId=harvest.SubjectId;
        long cycle;
        bool regrows;
        try
        {
            using var document=JsonDocument.Parse(harvest.Payload);
            var root=document.RootElement;
            if(root.ValueKind!=JsonValueKind.Object||
                !root.TryGetProperty("cycle",out var cycleValue)||cycleValue.ValueKind!=JsonValueKind.Number||
                !cycleValue.TryGetInt64(out cycle)||cycle<0||
                !root.TryGetProperty("regrows",out var regrowsValue)||
                regrowsValue.ValueKind is not (JsonValueKind.True or JsonValueKind.False)||
                !root.TryGetProperty("requiresFlowerColor",out var requiresColor)||
                requiresColor.ValueKind!=JsonValueKind.True||
                // 外层标识用于物种映射，库存适配器由下方的 plan.AdapterId 单独核对。
                !root.TryGetProperty("adapterId",out var adapterValue)||
                adapterValue.ValueKind!=JsonValueKind.String||
                string.IsNullOrWhiteSpace(adapterValue.GetString())||
                !root.TryGetProperty("plantObjectId",out var plantObjectValue)||
                plantObjectValue.ValueKind!=JsonValueKind.String||
                string.IsNullOrWhiteSpace(plantObjectValue.GetString())||
                !root.TryGetProperty("harvestObjectId",out var harvestObjectValue)||
                harvestObjectValue.ValueKind!=JsonValueKind.String||
                string.IsNullOrWhiteSpace(harvestObjectValue.GetString())||
                !root.TryGetProperty("rulesRevision",out var rulesRevisionValue)||
                rulesRevisionValue.ValueKind!=JsonValueKind.String||
                string.IsNullOrWhiteSpace(rulesRevisionValue.GetString())||
                !root.TryGetProperty("time",out var timeValue)||
                timeValue.ValueKind!=JsonValueKind.Object||
                !timeValue.TryGetProperty("ClockId",out var clockValue)||
                clockValue.ValueKind!=JsonValueKind.String||string.IsNullOrWhiteSpace(clockValue.GetString())||
                !timeValue.TryGetProperty("Tick",out var tickValue)||
                tickValue.ValueKind!=JsonValueKind.Number||!tickValue.TryGetInt64(out var tick)||tick<0||
                !root.TryGetProperty("plan",out var planValue))return false;
            regrows=regrowsValue.GetBoolean();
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
        if(intent.Core.Id!=HarvestPreparation.CreateTransactionId(plantId,cycle,true))return false;

        var changes=intent.Inventory.Changes;
        bool OutputMetadataAllowed(InventorySlotChange change)=>
            (change.Before==null&&change.After!=null)||
            (change.Before!=null&&change.After!=null&&change.After.Address==change.Address&&
             change.After.Quantity>change.Before.Quantity);
        if(changes.Any(change=>
            change.OutputQuality!=null&&!OutputMetadataAllowed(change)||
            change.OutputFlowerColor!=null&&!OutputMetadataAllowed(change)))return false;
        var removals=changes.Where(change=>change.Before!=null&&change.After==null).ToArray();
        var outputs=changes.Where(change=>change.After!=null).ToArray();
        if(outputs.Length==0||changes.Count!=outputs.Length+removals.Length||
            removals.Length!=(regrows?0:1))return false;
        if(!regrows)
        {
            var removal=removals[0];
            if(removal.Before!.MaterialId!=plantId||removal.Before.Quantity!=1||
                removal.Before.Address!=removal.Address)return false;
        }

        if(!CoreSaveCodec.TryDecode(intent.Core.CandidateJson,out var next)||next==null)return false;
        var candidate=restore(next);
        if(candidate==null)return false;
        var mother=candidate.Lifecycle.Find(plantId);
        if(mother==null||mother.State!=(regrows?"core.active":"core.consumed")||mother.Quantity!=1||
            mother.Record.Material.Kind!=GeneticMaterialKind.Individual)return false;

        string seedId=PollinationOffspringRegistration.MaterialId(plantId,cycle);
        string transferId=PollinationCycleIdentity.Create(plantId,cycle);
        bool hasPollination=core.Find(transferId)!=null||core.Find(transferId+":fertilize")!=null;
        bool terminalWithoutTransfer=hasPollination&&
            PollinationOffspringReceipt.IsTerminalWithoutTransfer(core,plantId,cycle);
        ReproductionOutcome? outcome=null;
        bool hasReceipt=hasPollination&&PollinationOffspringReceipt.TryRead(core,plantId,cycle,out outcome);
        if(hasPollination&&!terminalWithoutTransfer&&!hasReceipt)return false;
        bool formed=hasReceipt&&outcome?.Status==ReproductionStatus.Formed&&outcome.Offspring!=null;
        if(formed)
        {
            var seed=candidate.Lifecycle.Find(seedId);
            if(seed==null||seed.State!="core.active"||seed.Quantity!=1||seed.Record.Lineage==null||
                seed.Record.Material.Kind!=GeneticMaterialKind.Individual||
                !HarvestPreparation.SameExactGeneticMaterial(seed.Record.Material,outcome!.Offspring!.Material)||
                mother.Record.Material.Identity.SpeciesId!=seed.Record.Material.Identity.SpeciesId||
                mother.Record.Material.Identity.Schema!=seed.Record.Material.Identity.Schema)return false;
            var offspring=outputs.Where(change=>change.After!.MaterialId==seedId).ToArray();
            if(offspring.Length!=1||offspring[0].After!.Quantity!=1||offspring[0].OutputQuality!=0||
                offspring[0].OutputFlowerColor!=null)return false;
        }
        else
        {
            if(outputs.Any(change=>change.After!.MaterialId==seedId)||
                candidate.Lifecycle.Find(seedId)!=null)return false;
        }

        foreach(var change in outputs.Where(change=>change.After!.MaterialId!=seedId))
        {
            var output=change.After!;
            if(output.MaterialId==plantId||change.OutputFlowerColor==null)return false;
            var material=candidate.Lifecycle.Find(output.MaterialId);
            if(material==null||material.State!="core.active"||material.Quantity!=output.Quantity||
                material.Record.Material.Kind!=GeneticMaterialKind.Individual)return false;
        }
        if(outputs.Count(change=>change.After!.MaterialId!=seedId)!=
            outputs.Count(change=>change.OutputFlowerColor!=null))return false;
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
            if(!InventoryTransactionValidation.TryValidate(core.Read(),prepared,inventory.Read(),plan,restore,out _))
                return JointCommitStatus.RecoveryRequired;
            if(!inventory.TryApply(plan))
                return inventory.WasRejectedCleanly(prepared.Id)
                    ?JointCommitStatus.Rejected:JointCommitStatus.RecoveryRequired;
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
