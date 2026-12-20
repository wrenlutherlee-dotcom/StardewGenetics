using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>育种事务的新材料、事件与批次身份；由宿主确定性派生或测试注入。</summary>
internal sealed record HostBreedingIds(
    string TransactionId,
    string OperationId,
    string BatchId,
    string[] ParentMaterialIds,
    string[] OutputMaterialIds,
    string[] OutputNodeIds,
    string[] OutputFamilyIds);

/// <summary>已观察的合法来源物品槽。</summary>
internal sealed record HostBreedingSourceItem(
    InventoryAddress Address,
    int SlotIndex,
    string MaterialId,
    int Quantity,
    HostGeneBankTemplate Template,
    int MaximumStack,
    string PhysicalFingerprint,
    string BindingRaw,
    bool HarvestEligible = false);

/// <summary>可写入产出物品的背包槽；Merge 标记表示优先合并到的已有兼容堆叠。</summary>
internal sealed record HostBreedingEmptySlot(InventoryAddress Address,int SlotIndex)
{
    internal bool Merge {get;init;}
    internal string? MaterialId {get;init;}
    internal int Quantity {get;init;}
    internal HostGeneBankTemplate? Template {get;init;}
    internal string? PhysicalFingerprint {get;init;}
    internal string? BindingRaw {get;init;}
    internal HostStackView? View {get;init;}
}

/// <summary>一次已由正式 Core 繁殖规则计算得到的尝试结果，等待宿主规划登记。</summary>
internal sealed record HostBreedingComputedAttempt(
    ReproductionStatus Status,
    FusionStatus? Fusion,
    GeneticRecord? Offspring,
    DevelopmentAssessment? Assessment);

/// <summary>育种事务事件载荷；同时用于恢复日志规范计划校验。</summary>
internal sealed record HostBreedingEventPayload(
    string Kind,
    string RulesRevision,
    GeneticInventoryPlan Plan,
    GeneticTime Time,
    string BatchId,
    string SpeciesId,
    string RuleId,
    int Attempts,
    string? SourceMaterialId,
    int SourceQuantity,
    int Quantity,
    string? OutputQualifiedItemId,
    int? FeePerItem,
    int? MoneyBefore,
    int? MoneyAfter,
    int? TransplantReductionDays,
    string? PlantObjectId,
    string? LocationName,
    int? TileX,
    int? TileY,
    bool? Pot,
    string? CropAddress,
    int? GoldCost = null,
    int? BaseGoldCost = null,
    int? MaterialConsumption = null,
    int? BaseMaterialConsumption = null,
    int? OutputQuantity = null,
    int? BaseOutputQuantity = null);

internal enum HostBreedingPlanStatus { Prepared, Rejected }

internal sealed class HostBreedingPlanOutcome
{
    internal HostBreedingPlanStatus Status {get;init;}
    internal HostOperationStatus OperationStatus {get;init;}=HostOperationStatus.Completed;
    internal string? ErrorCode {get;init;}
    internal PreparedTransaction? Core {get;init;}
    internal GeneticInventoryPlan? Inventory {get;init;}
    internal GeneticInventorySnapshot? Projected {get;init;}
    internal HostBreedingState? AfterState {get;init;}
    internal int AfterStateRevision {get;init;}
    internal long AfterCoreRevision {get;init;}
    internal IReadOnlyDictionary<InventoryAddress,HostGeneBankTemplate>? OutputTemplates {get;init;}
    internal string? BatchId {get;init;}
    internal int CreatedCount {get;init;}
    internal int OutputCount {get;init;}
    internal int FailedCount {get;init;}
    internal int MoneySpent {get;init;}
    internal int MoneyBefore {get;init;}
    internal int MoneyAfter {get;init;}
    internal int TargetSlot {get;init;}=-1;
    internal IReadOnlyList<string> OutputMaterialIds {get;init;}=Array.Empty<string>();
    internal HostGameplayRemainderState? AfterRemainders {get;init;}
    internal int AfterRemainderRevision {get;init;}

    internal static HostBreedingPlanOutcome Reject(string code,
        HostOperationStatus status=HostOperationStatus.Rejected)=>
        new() {Status=HostBreedingPlanStatus.Rejected,OperationStatus=status,ErrorCode=code};
}

/// <summary>
/// 权威育种纯逻辑规划器：在 Core 事务候选内完成材料拆分/消耗、实验植株创建、家系与子代登记、
/// 父本占用及批次状态更新，并生成联合库存计划；不执行游戏实体写入。
/// </summary>
internal sealed class HostBreedingPlanner
{
    private readonly ICoreTransactionStore store;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private readonly SpeciesBindings bindings;
    private readonly HostBreedingBindingIndex mappings;
    private readonly string rulesFingerprint;
    private readonly string saveId;
    private readonly string playerContainerId;
    private readonly HostGameplayPolicyEngine? gameplayPolicies;
    private readonly MaterialMergeService? merge;
    private readonly Func<HostGeneBankTemplate,int> outputStackLimitProvider;

    internal HostBreedingPlanner(ICoreTransactionStore store,Func<CoreSaveSnapshot,CoreSaveState?> restore,
        SpeciesBindings bindings,HostBreedingBindingIndex mappings,string rulesFingerprint,
        string saveId,string playerContainerId,HostGameplayPolicyEngine? gameplayPolicies=null,
        MaterialMergeService? merge=null,Func<HostGeneBankTemplate,int>? outputStackLimitProvider=null)
    {
        this.store=store??throw new ArgumentNullException(nameof(store));
        this.restore=restore??throw new ArgumentNullException(nameof(restore));
        this.bindings=bindings??throw new ArgumentNullException(nameof(bindings));
        this.mappings=mappings??throw new ArgumentNullException(nameof(mappings));
        if(string.IsNullOrWhiteSpace(rulesFingerprint))throw new ArgumentException("Rules fingerprint required.");
        if(string.IsNullOrWhiteSpace(saveId))throw new ArgumentException("Save ID required.");
        if(string.IsNullOrWhiteSpace(playerContainerId))throw new ArgumentException("Player container required.");
        this.rulesFingerprint=rulesFingerprint;
        this.saveId=saveId;
        this.playerContainerId=playerContainerId;
        this.gameplayPolicies=gameplayPolicies;
        this.merge=merge;
        this.outputStackLimitProvider=outputStackLimitProvider??(_=>HostBreeding.DefaultOutputStackLimit);
    }

    private bool LoadCurrent(out CoreSaveSnapshot raw,out CoreSaveState state,out HostBreedingState current,
        out int stateRevision,out HostGameplayRemainderState remainders,out int remainderRevision,
        out HostBreedingPlanOutcome? failure)
    {
        raw=store.Read();
        failure=null;
        remainders=HostGameplayRemainderState.Empty;
        remainderRevision=0;
        var restored=restore(raw);
        if(restored==null)
        {
            state=null!;current=HostBreedingState.Empty;stateRevision=0;
            failure=HostBreedingPlanOutcome.Reject("host.breeding.unavailable",HostOperationStatus.Unavailable);
            return false;
        }
        state=restored;
        if(!HostBreedingStateCodec.TryReadExtension(state,out var decoded,out int revision,out var error)||decoded==null)
        {
            current=HostBreedingState.Empty;stateRevision=0;
            failure=HostBreedingPlanOutcome.Reject(error??"host.breeding.corrupt",HostOperationStatus.Unavailable);
            return false;
        }
        if(!HostBreedingInvariant.Validate(decoded,state,mappings,out error))
        {
            current=HostBreedingState.Empty;stateRevision=0;
            failure=HostBreedingPlanOutcome.Reject(error??"host.breeding.corrupt",HostOperationStatus.Unavailable);
            return false;
        }
        if(!HostGameplayRemainderCodec.TryReadExtension(state,out var decodedRemainders,out int decodedRemainderRevision,
            out error)||decodedRemainders==null)
        {
            current=HostBreedingState.Empty;stateRevision=0;
            failure=HostBreedingPlanOutcome.Reject(error??HostGameplayPolicyErrors.Corrupt,
                HostOperationStatus.Unavailable);
            return false;
        }
        current=decoded;stateRevision=revision;
        remainders=decodedRemainders;remainderRevision=decodedRemainderRevision;
        return true;
    }

    private bool CheckRevisions(HostBreedingRequest request,CoreSaveSnapshot raw,int stateRevision,
        out HostBreedingPlanOutcome? failure)
    {
        failure=null;
        if(request.ExpectedCoreRevision!=raw.Revision||request.ExpectedBreedingRevision!=stateRevision)
        {
            failure=HostBreedingPlanOutcome.Reject("host.breeding.stale");
            return false;
        }
        return true;
    }

    private static bool ValidTime(GeneticTime? time)=>
        time!=null&&!string.IsNullOrWhiteSpace(time.ClockId)&&time.Tick>=0;

    private InventoryAddress PlayerAddress(int slot)=>
        new(HostBreeding.AdapterId,playerContainerId,slot.ToString(CultureInfo.InvariantCulture));

    private bool PlayerAddressMatches(InventoryAddress? address,int slot)=>
        address!=null&&address.AdapterId==HostBreeding.AdapterId&&address.ContainerId==playerContainerId&&
        address.SlotId==slot.ToString(CultureInfo.InvariantCulture);

    private bool IsFreshMaterialId(string? id,CoreSaveState state,HostBreedingState breeding,
        GeneticInventorySnapshot inventory,string? forbidden=null)
    {
        if(!HostBreeding.ValidIdentifier(id)||id==forbidden||state.Lifecycle.Find(id!)!=null||
            inventory.Slots.Any(slot=>slot.MaterialId==id))return false;
        return breeding.Active.SelectMany(batch=>batch.Parents.Select(p=>p.MaterialId)
            .Concat(batch.Outputs.Select(o=>o.MaterialId))).All(existing=>existing!=id);
    }

    private static bool BreedingMatchesInventory(GeneticInventorySnapshot? inventory,HostBreedingState state)
    {
        if(inventory==null||!GeneticInventoryValidation.Valid(inventory)||
            inventory.AdapterId!=HostBreeding.AdapterId)return false;
        var expected=new Dictionary<InventoryAddress,string>();
        foreach(var batch in state.Active)
        {
            if(!batch.ParentsConsumed)
                foreach(var parent in batch.Parents)
                    expected[HostBreedingAddress.Create(parent.MaterialId)]=parent.MaterialId;
            foreach(var output in batch.Outputs.Where(output=>!output.Claimed))
                expected[HostBreedingAddress.Create(output.MaterialId)]=output.MaterialId;
        }
        var actual=inventory.Slots.Where(slot=>HostBreedingAddress.IsCanonical(slot.Address)).ToArray();
        if(actual.Length!=expected.Count)return false;
        foreach(var slot in actual)
        {
            if(!expected.TryGetValue(slot.Address,out var materialId)||slot.MaterialId!=materialId||slot.Quantity!=1)
                return false;
        }
        return true;
    }

    private static HostBreedingState PruneHistory(HostBreedingState state,string? keepBatchId=null)
    {
        var kept=new List<HostBreedingBatchState>();
        var finished=new List<HostBreedingBatchState>();
        foreach(var batch in state.Batches)
        {
            if(batch.Status==HostBreedingPersistedStatus.InProgress||batch.BatchId==keepBatchId)
                kept.Add(batch);
            else
                finished.Add(batch);
        }
        var ordered=finished.OrderBy(batch=>batch.SubmittedDay).ThenBy(batch=>batch.BatchId,StringComparer.Ordinal)
            .ToArray();
        int overflow=Math.Max(0,ordered.Length-HostBreeding.MaximumHistoryBatches);
        kept.AddRange(ordered.Skip(overflow));
        return state.With(kept);
    }

    private static string PayloadFingerprint(HostBreedingEventPayload payload,string transactionId)
    {
        string json=JsonSerializer.Serialize(payload);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(transactionId+"|"+json)));
    }

    private HostBreedingPlanOutcome PrepareJoint(string transactionId,CoreSaveSnapshot raw,CoreSaveState current,
        HostBreedingState currentState,HostBreedingState? nextState,int stateRevision,
        HostGameplayRemainderState remainderBefore,int remainderRevision,HostGameplayRemainderState remainderAfter,
        bool remainderChanged,GeneticInventorySnapshot inventory,GeneticInventoryPlan plan,HostBreedingEventPayload payload,
        string eventType,string subjectId,Func<CoreSaveState,bool> applyLifecycle,
        IReadOnlyDictionary<InventoryAddress,HostGeneBankTemplate>? outputTemplates,
        string? batchId,int createdCount,int outputCount,int failedCount,int moneyBefore,int moneyAfter,
        int targetSlot,IReadOnlyList<string> outputMaterialIds)
    {
        string fingerprint=PayloadFingerprint(payload,transactionId);
        var events=new[]{new GeneticEventDraft(eventType,subjectId,JsonSerializer.Serialize(payload))};
        var result=new CoreTransactions(store,restore).Prepare(transactionId,fingerprint,raw.Revision,state=>
        {
            if(!applyLifecycle(state))return false;
            if(nextState!=null&&!HostBreedingStateCodec.TryWriteExtension(state,nextState,stateRevision))
                return false;
            if(remainderChanged&&!HostGameplayRemainderCodec.TryWriteExtension(state,remainderAfter,remainderRevision))
                return false;
            return true;
        },out var prepared,events);
        if(result.Status!=TransactionStatus.Prepared||prepared==null)
            return HostBreedingPlanOutcome.Reject("host.breeding.transaction_rejected");
        if(!InventoryTransactionValidation.TryValidate(raw,prepared,inventory,plan,restore,out var projected)||
            projected==null)
            return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        if(!CoreSaveCodec.TryDecode(prepared.CandidateJson,out var candidateSnapshot)||candidateSnapshot==null)
            return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        var candidateState=restore(candidateSnapshot);
        if(candidateState==null||!HostBreedingStateCodec.TryReadExtension(candidateState,out var written,
            out int writtenRevision,out _)||written==null)
            return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        if(nextState!=null)
        {
            if(writtenRevision!=stateRevision+1||HostBreedingStateCodec.Encode(written)!=HostBreedingStateCodec.Encode(nextState))
                return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        }
        else if(writtenRevision!=stateRevision||
            HostBreedingStateCodec.Encode(written)!=HostBreedingStateCodec.Encode(currentState))
            return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        if(!HostBreedingInvariant.Validate(written,candidateState,mappings,out _))
            return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        if(!HostGameplayRemainderCodec.TryReadExtension(candidateState,out var writtenRemainders,
            out int writtenRemainderRevision,out _)||writtenRemainders==null)
            return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        if(remainderChanged)
        {
            if(writtenRemainderRevision!=remainderRevision+1||
                HostGameplayRemainderCodec.Encode(writtenRemainders)!=HostGameplayRemainderCodec.Encode(remainderAfter))
                return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        }
        else if(writtenRemainderRevision!=remainderRevision||
            HostGameplayRemainderCodec.Encode(writtenRemainders)!=HostGameplayRemainderCodec.Encode(remainderBefore))
            return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        return new HostBreedingPlanOutcome
        {
            Status=HostBreedingPlanStatus.Prepared,
            OperationStatus=HostOperationStatus.Completed,
            Core=prepared,
            Inventory=plan,
            Projected=projected,
            AfterState=nextState??currentState,
            AfterStateRevision=writtenRevision,
            AfterRemainders=writtenRemainders,
            AfterRemainderRevision=writtenRemainderRevision,
            AfterCoreRevision=raw.Revision+1,
            OutputTemplates=outputTemplates,
            BatchId=batchId,
            CreatedCount=createdCount,
            OutputCount=outputCount,
            FailedCount=failedCount,
            MoneySpent=moneyBefore-moneyAfter,
            MoneyBefore=moneyBefore,
            MoneyAfter=moneyAfter,
            TargetSlot=targetSlot,
            OutputMaterialIds=outputMaterialIds
        };
    }

    private bool TryParsePlayerId(out long playerId)
    {
        playerId=0;
        const string prefix="player:";
        if(!playerContainerId.StartsWith(prefix,StringComparison.Ordinal))return false;
        string text=playerContainerId[prefix.Length..];
        return long.TryParse(text,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out playerId)&&
            playerId.ToString(CultureInfo.InvariantCulture)==text;
    }

    private HostGameplayPolicyContext BuildPolicyContext(HostGameplayOperationKind operation,int quantity,
        string? species,string? materialId,string? itemId,string? equipmentId,string? variant,
        string? outputItemId,HostGameplayPolicyEnvironment? environment,GeneticTime time,long playerId)=>
        new(playerId,saveId,operation,quantity,species,materialId,itemId,equipmentId,
            environment?.GameDay??time.Tick/10000L,environment?.TimeOfDay??(int)(time.Tick%10000),
            environment?.Season,variant,quantity,quantity,outputItemId);

    private sealed class MergeTargetWork
    {
        internal MergeTargetWork(HostBreedingEmptySlot slot,string materialId,int quantity,GeneticRecord record)
        {
            Slot=slot;MaterialId=materialId;Quantity=quantity;Record=record;
        }
        internal HostBreedingEmptySlot Slot {get;}
        internal string MaterialId {get;set;}
        internal int Quantity {get;set;}
        internal GeneticRecord Record {get;set;}
    }

    private sealed record OutputAllocation(int OutputIndex,InventoryAddress Address,int SlotIndex,bool Merge,
        string OutputId,string? PreviousTargetId,string? MergedId,string? MixedFamilyId);

    private static string DerivedMaterialId(string transactionId,string purpose,string sequence)=>
        "host.breeding."+purpose+"."+HostStableIdentity.Fingerprint(transactionId,purpose,sequence);

    private static string DeriveMixedFamilyId(string transactionId,string purpose,string sequence)=>
        "host.breeding."+purpose+".family."+HostStableIdentity.Fingerprint(transactionId,purpose,sequence);

    private bool TryPrepareMergeTargetCore(HostBreedingEmptySlot candidate,CoreSaveState current,
        GeneticInventorySnapshot inventory,out MergeTargetWork? target)
    {
        target=null;
        if(!candidate.Merge||candidate.MaterialId==null||candidate.Quantity<=0||candidate.View==null||
            candidate.PhysicalFingerprint==null||candidate.BindingRaw==null)return false;
        var baseline=inventory.Slots.SingleOrDefault(slot=>slot.Address==candidate.Address);
        if(baseline==null||baseline.MaterialId!=candidate.MaterialId||baseline.Quantity!=candidate.Quantity)
            return false;
        var tracked=current.Lifecycle.Find(candidate.MaterialId);
        if(tracked==null||tracked.State!="core.active"||tracked.Quantity!=candidate.Quantity||
            tracked.Record.MaterialId!=candidate.MaterialId||
            tracked.Record.Material.Kind!=GeneticMaterialKind.Individual)return false;
        target=new MergeTargetWork(candidate,candidate.MaterialId,candidate.Quantity,tracked.Record);
        return true;
    }

    private bool TryPrepareMergeTarget(HostBreedingEmptySlot candidate,HostGeneBankTemplate template,
        CoreSaveState current,GeneticInventorySnapshot inventory,out MergeTargetWork? target)
    {
        target=null;
        if(!template.Valid()||!TryPrepareMergeTargetCore(candidate,current,inventory,out target)||target==null)
            return false;
        if(!HostStackContract.TemplateStackCompatible(template,target.Slot.View!,true))
        {
            target=null;
            return false;
        }
        return true;
    }

    private bool TryAllocateMerge(MergeTargetWork target,GeneticRecord outputRecord,
        string transactionId,string purpose,string sequence,CoreSaveState current,HostBreedingState state,
        GeneticInventorySnapshot inventory,HashSet<string> reserved,out string mergedId,out string mixedFamilyId,
        out GeneticRecord mergedRecord)
    {
        mergedId=mixedFamilyId=string.Empty;
        mergedRecord=null!;
        if(merge==null||target.Slot.View==null||target.Quantity>=target.Slot.View.MaximumStackSize)return false;
        var mergeCheck=merge.Prepare(outputRecord,target.Record,MergePolicy.SameGenotype,"breeding-auto-merge-check");
        if(!mergeCheck.Allowed||mergeCheck.Material==null)return false;
        mergedId=DerivedMaterialId(transactionId,purpose+"-merged",sequence);
        if(reserved.Contains(mergedId)||!IsFreshMaterialId(mergedId,current,state,inventory))return false;
        mixedFamilyId=DeriveMixedFamilyId(transactionId,purpose+"-merged",sequence);
        if(string.IsNullOrWhiteSpace(mixedFamilyId))return false;
        reserved.Add(mergedId);
        mergedRecord=mergeCheck.Material with {MaterialId=mergedId};
        return true;
    }

    private sealed class NurserySlotWork
    {
        internal NurserySlotWork(HostBreedingEmptySlot slot,bool existing,int capacity)
        {
            Slot=slot;Existing=existing;Capacity=capacity;
        }
        internal HostBreedingEmptySlot Slot {get;}
        internal bool Existing {get;}
        internal bool FreedSource {get;init;}
        internal int Capacity {get;}
        internal string? MaterialId {get;set;}
        internal int Quantity {get;set;}
        internal GeneticRecord? Record {get;set;}
        internal bool Allocated {get;set;}
    }

    private sealed class NurseryAllocationPlan
    {
        internal List<NurserySlotWork> Works {get;}=new();
        internal List<OutputAllocation> Allocations {get;}=new();
    }

    /// <summary>
    /// 育苗产物容量规划：仅使用已解锁背包槽；每株产物先尝试合并已有兼容堆叠及本次已新建堆叠的剩余容量，
    /// 仅在当前不存在可容纳的兼容堆叠时才占用新空槽（材料完全消耗释放的来源槽可作为额外空槽复用），
    /// 不要求每株独占一格。预览与执行共用本方法，按相同顺序与规则分配。
    /// </summary>
    private bool TryAllocateNurseryUnits(HostBreedingSourceItem source,GeneticRecord sourceRecord,
        HostGeneBankTemplate template,IReadOnlyList<HostBreedingEmptySlot> targets,
        CoreSaveState current,HostBreedingState state,GeneticInventorySnapshot inventory,
        string transactionId,string purpose,int consumption,int outputCount,
        IReadOnlyList<string>? outputIds,bool preview,int stackLimit,out NurseryAllocationPlan? plan)
    {
        plan=null;
        if(source==null||sourceRecord==null||template==null||!template.Valid()||targets==null||
            current==null||state==null||inventory==null||source.Quantity<=0||consumption<0||
            consumption>source.Quantity||outputCount<1||stackLimit<1||
            (!preview&&(outputIds==null||outputIds.Count<outputCount)))return false;
        var ordered=targets.Where(slot=>slot!=null).OrderBy(slot=>slot.SlotIndex).ToArray();
        if(ordered.Select(slot=>slot.SlotIndex).Distinct().Count()!=ordered.Length||
            ordered.Any(slot=>!PlayerAddressMatches(slot.Address,slot.SlotIndex)))return false;

        var existingWorks=new List<NurserySlotWork>();
        if(merge!=null)
        {
            foreach(var candidate in ordered)
            {
                if(!candidate.Merge||candidate.SlotIndex==source.SlotIndex)continue;
                if(!TryPrepareMergeTarget(candidate,template,current,inventory,out var work)||work==null)
                    continue;
                if(work.Slot.View==null||work.Quantity>=work.Slot.View.MaximumStackSize)continue;
                var probe=merge.Prepare(sourceRecord with {MaterialId=null},work.Record,
                    MergePolicy.SameGenotype,"breeding-auto-merge-check");
                if(!probe.Allowed||probe.Material==null)continue;
                existingWorks.Add(new NurserySlotWork(candidate,true,work.Slot.View.MaximumStackSize)
                {
                    MaterialId=work.MaterialId,Quantity=work.Quantity,Record=work.Record
                });
            }
        }

        var freeWorks=new List<NurserySlotWork>();
        foreach(var candidate in ordered)
        {
            if(candidate.Merge||candidate.SlotIndex==source.SlotIndex)continue;
            if(inventory.Slots.Any(slot=>slot.Address==candidate.Address))return false;
            freeWorks.Add(new NurserySlotWork(candidate,false,stackLimit));
        }
        NurserySlotWork? freedSource=null;
        if(consumption>0&&consumption>=source.Quantity)
        {
            var sourceBaseline=inventory.Slots.SingleOrDefault(slot=>slot.Address==source.Address);
            if(sourceBaseline==null||sourceBaseline.MaterialId!=source.MaterialId||
                sourceBaseline.Quantity!=source.Quantity)return false;
            freedSource=new NurserySlotWork(new HostBreedingEmptySlot(source.Address,source.SlotIndex),false,
                stackLimit)
            {
                FreedSource=true
            };
            freeWorks.Add(freedSource);
        }

        var works=existingWorks.Concat(freeWorks).ToList();
        var reserved=new HashSet<string>(StringComparer.Ordinal);
        var usedOutputIds=new HashSet<string>(StringComparer.Ordinal);
        var result=new List<OutputAllocation>(outputCount);
        for(int i=0;i<outputCount;i++)
        {
            string outputId;
            GeneticRecord outputRecord;
            if(preview)
            {
                outputId=string.Empty;
                outputRecord=sourceRecord with {MaterialId=null};
            }
            else
            {
                outputId=outputIds![i];
                if(!usedOutputIds.Add(outputId)||reserved.Contains(outputId)||
                    !IsFreshMaterialId(outputId,current,state,inventory))return false;
                outputRecord=sourceRecord with {MaterialId=outputId};
            }
            OutputAllocation? allocation=null;
            // 先合并已有兼容堆叠，再合并本次新建的输出堆叠；只有所有兼容堆叠均无法容纳时才占用新空槽。
            foreach(var work in works)
            {
                if(work.Quantity<=0||work.Quantity>=work.Capacity)continue;
                if(TryAllocateNurseryUnit(work,outputRecord,outputId,i,transactionId,purpose,current,state,
                    inventory,reserved,preview,out var merged))
                {
                    allocation=merged;
                    break;
                }
            }
            if(allocation==null)
            {
                foreach(var work in freeWorks)
                {
                    if(work.Allocated)continue;
                    if(!TryAllocateNurseryUnit(work,outputRecord,outputId,i,transactionId,purpose,current,
                        state,inventory,reserved,preview,out var created))continue;
                    allocation=created;
                    break;
                }
            }
            if(allocation==null)return false;
            result.Add(allocation);
        }
        plan=new NurseryAllocationPlan();
        plan.Works.AddRange(works);
        plan.Allocations.AddRange(result);
        return true;
    }

    private bool TryAllocateNurseryUnit(NurserySlotWork work,GeneticRecord outputRecord,string outputId,
        int outputIndex,string transactionId,string purpose,CoreSaveState current,HostBreedingState state,
        GeneticInventorySnapshot inventory,HashSet<string> reserved,bool preview,
        out OutputAllocation? allocation)
    {
        allocation=null;
        if(work==null||outputRecord==null||work.Quantity<0||work.Quantity>=work.Capacity)return false;
        if(work.Quantity==0)
        {
            if(work.Existing)return false;
            work.MaterialId=preview?null:outputId;
            work.Record=outputRecord;
            work.Quantity=1;
            work.Allocated=true;
            allocation=new OutputAllocation(outputIndex,work.Slot.Address,work.Slot.SlotIndex,false,
                preview?string.Empty:outputId,null,null,null);
            return true;
        }
        if(merge==null||work.Record==null)return false;
        var mergeCheck=merge.Prepare(outputRecord,work.Record,MergePolicy.SameGenotype,
            "breeding-auto-merge-check");
        if(!mergeCheck.Allowed||mergeCheck.Material==null)return false;
        if(preview)
        {
            string? previous=work.MaterialId;
            work.Record=mergeCheck.Material;
            work.Quantity++;
            work.Allocated=true;
            allocation=new OutputAllocation(outputIndex,work.Slot.Address,work.Slot.SlotIndex,true,
                string.Empty,previous,previous,null);
            return true;
        }
        string sequence=outputIndex.ToString(CultureInfo.InvariantCulture)+":"+
            work.Slot.SlotIndex.ToString(CultureInfo.InvariantCulture);
        string mergedId=DerivedMaterialId(transactionId,purpose+"-merged",sequence);
        if(reserved.Contains(mergedId)||!IsFreshMaterialId(mergedId,current,state,inventory))return false;
        string mixedFamilyId=DeriveMixedFamilyId(transactionId,purpose+"-merged",sequence);
        if(string.IsNullOrWhiteSpace(mixedFamilyId))return false;
        string previousTarget=work.MaterialId??string.Empty;
        if(string.IsNullOrWhiteSpace(previousTarget))return false;
        reserved.Add(mergedId);
        work.MaterialId=mergedId;
        work.Quantity++;
        work.Record=mergeCheck.Material with {MaterialId=mergedId};
        work.Allocated=true;
        allocation=new OutputAllocation(outputIndex,work.Slot.Address,work.Slot.SlotIndex,true,outputId,
            previousTarget,mergedId,mixedFamilyId);
        return true;
    }

    /// <summary>无副作用预览育苗容量：与执行共用同一容量分配器，仅判断当前输入能否完成本次分配。</summary>
    internal bool CanFitNurseryOutputs(HostBreedingSourceItem source,HostGeneBankTemplate template,
        IReadOnlyList<HostBreedingEmptySlot> targets,CoreSaveState current,HostBreedingState state,
        GeneticInventorySnapshot inventory,int consumption,int outputCount,out string? error)
    {
        error=null;
        if(source==null||template==null||!template.Valid())
        {
            error="host.breeding.unsupported_item";
            return false;
        }
        var material=current?.Lifecycle.Find(source.MaterialId);
        if(material==null||material.Record.MaterialId!=source.MaterialId||material.State!="core.active"||
            material.Quantity!=source.Quantity||material.Record.Material.Kind!=GeneticMaterialKind.Individual)
        {
            error="host.breeding.source_changed";
            return false;
        }
        int stackLimit=outputStackLimitProvider(template);
        if(stackLimit<1)
        {
            error="host.breeding.template_mapping";
            return false;
        }
        if(!TryAllocateNurseryUnits(source,material.Record,template,targets,current!,state,inventory,
            string.Empty,"preview",consumption,outputCount,null,true,stackLimit,out _))
        {
            error="host.breeding.no_space";
            return false;
        }
        return true;
    }

    /// <summary>规划批量育苗：消耗合法成熟收获物、结算金币并创建保留基因型/家系/世代的实验植株。</summary>
    internal HostBreedingPlanOutcome PlanNursery(HostBreedingRequest request,HostBreedingSourceItem source,
        IReadOnlyList<HostBreedingEmptySlot> emptySlots,GeneticInventorySnapshot inventory,
        HostBreedingIds ids,GeneticTime time,int moneyBefore,HostGameplayPolicyEnvironment? environment=null)
    {
        if(request==null||request.Action!=HostBreedingAction.Nursery||
            string.IsNullOrWhiteSpace(request.RequestId)||source==null||emptySlots==null||
            request.SecondSlot!=-1||request.Quantity<1||request.Quantity>HostBreeding.MaximumAttemptsPerBatch||
            request.FeePerItem<0||request.FeePerItem>HostBreeding.MaximumFee||
            source.Address==null||!PlayerAddressMatches(source.Address,source.SlotIndex)||
            source.SlotIndex!=request.SourceSlot||source.MaximumStack<=0||source.Quantity<=0||
            source.Quantity>source.MaximumStack||source.Template==null||!source.Template.Valid()||
            ids==null||string.IsNullOrWhiteSpace(ids.TransactionId)||
            ids.OutputMaterialIds==null||!ValidTime(time)||moneyBefore<0||
            request.ExpectedGoldCost<0||request.ExpectedMaterialConsumption<0||request.ExpectedOutputQuantity<0)
            return HostBreedingPlanOutcome.Reject("host.breeding.invalid_request",HostOperationStatus.InvalidRequest);
        if(moneyBefore!=request.ExpectedMoney&&request.ExpectedMoney.HasValue)
            return HostBreedingPlanOutcome.Reject("host.breeding.money_changed");
        if(!LoadCurrent(out var raw,out var current,out var state,out int stateRevision,
            out var remainders,out int remainderRevision,out var failure))
            return failure??HostBreedingPlanOutcome.Reject("host.breeding.unavailable",HostOperationStatus.Unavailable);
        if(!CheckRevisions(request,raw,stateRevision,out failure))
            return failure??HostBreedingPlanOutcome.Reject("host.breeding.stale");
        if(!string.Equals(request.ExpectedMaterialId,source.MaterialId,StringComparison.Ordinal)||
            request.ExpectedSourceQuantity!=source.Quantity)
            return HostBreedingPlanOutcome.Reject("host.breeding.source_changed");
        var material=current.Lifecycle.Find(source.MaterialId);
        if(material==null||material.Record.MaterialId!=source.MaterialId||material.State!="core.active"||
            material.Quantity!=source.Quantity||material.Record.Material.Kind!=GeneticMaterialKind.Individual)
            return HostBreedingPlanOutcome.Reject("host.breeding.source_changed");
        string species=material.Record.Material.Identity.SpeciesId;
        if(!mappings.SupportsExperimentalPlant(species)||!source.HarvestEligible||
            !mappings.HasHarvestRole(source.Template.QualifiedItemId,species)||
            mappings.UniqueSpeciesForItem(source.Template.QualifiedItemId)!=species)
            return HostBreedingPlanOutcome.Reject("host.breeding.unsupported_item");
        string? seedlingItem=mappings.SeedlingItemId(species);
        if(seedlingItem==null)
            return HostBreedingPlanOutcome.Reject("host.breeding.unsupported_item");
        int fee,baseGoldCost,consumption,baseConsumption,outputCount,baseOutput;
        var nextRemainders=remainders;
        bool remainderChanged=false;
        if(gameplayPolicies!=null)
        {
            if(!TryParsePlayerId(out long playerId))
                return HostBreedingPlanOutcome.Reject(HostGameplayPolicyErrors.InvalidContext);
            var context=new HostGameplayPolicyContext(playerId,saveId,HostGameplayOperationKind.Nursery,
                request.Quantity,species,source.MaterialId,source.Template.QualifiedItemId,null,
                environment?.GameDay??time.Tick/10000L,environment?.TimeOfDay??(int)(time.Tick%10000),
                environment?.Season,null,request.Quantity,request.Quantity,seedlingItem);
            var evaluation=gameplayPolicies.Evaluate(context,request.FeePerItem,allowLegacyFallback:true,remainders);
            if(!evaluation.Success||evaluation.Quote==null||evaluation.MaterialConsumption==null||
                evaluation.OutputQuantity==null)
                return HostBreedingPlanOutcome.Reject(evaluation.ErrorCode??HostGameplayPolicyErrors.InvalidContext);
            var quote=evaluation.Quote;
            if(evaluation.HasGoldBaseRule&&request.FeePerItem!=evaluation.GoldBaseRuleValue)
                return HostBreedingPlanOutcome.Reject(HostGameplayPolicyErrors.FeeMismatch);
            if(request.ExpectedGoldCost.HasValue&&request.ExpectedGoldCost.Value!=quote.GoldCost)
                return HostBreedingPlanOutcome.Reject("host.breeding.preview_changed");
            if(request.ExpectedMaterialConsumption.HasValue&&
                request.ExpectedMaterialConsumption.Value!=evaluation.MaterialConsumption.Value)
                return HostBreedingPlanOutcome.Reject("host.breeding.preview_changed");
            if(request.ExpectedOutputQuantity.HasValue&&
                request.ExpectedOutputQuantity.Value!=evaluation.OutputQuantity.Value)
                return HostBreedingPlanOutcome.Reject("host.breeding.preview_changed");
            fee=quote.GoldCost;
            baseGoldCost=quote.GoldBaseCost;
            consumption=evaluation.MaterialConsumption.Value;
            baseConsumption=quote.MaterialConsumptionBase??consumption;
            outputCount=evaluation.OutputQuantity.Value;
            baseOutput=quote.OutputQuantityBase??outputCount;
            if(outputCount<1||outputCount>HostBreeding.MaximumAttemptsPerBatch)
                return HostBreedingPlanOutcome.Reject(HostGameplayPolicyErrors.Overflow);
            if(consumption<0||consumption>source.Quantity)
                return HostBreedingPlanOutcome.Reject("host.breeding.insufficient_resources");
            nextRemainders=evaluation.NextRemainders??remainders;
            remainderChanged=evaluation.RemainderChanged;
        }
        else
        {
            long legacyFee=(long)request.FeePerItem*request.Quantity;
            if(legacyFee>int.MaxValue)
                return HostBreedingPlanOutcome.Reject(HostGameplayPolicyErrors.Overflow);
            fee=(int)legacyFee;
            baseGoldCost=fee;
            consumption=request.Quantity;
            baseConsumption=consumption;
            outputCount=request.Quantity;
            baseOutput=outputCount;
            if(request.Quantity>source.Quantity)
                return HostBreedingPlanOutcome.Reject("host.breeding.invalid_quantity",HostOperationStatus.InvalidRequest);
            if(request.ExpectedGoldCost.HasValue&&request.ExpectedGoldCost.Value!=fee)
                return HostBreedingPlanOutcome.Reject("host.breeding.preview_changed");
            if(request.ExpectedMaterialConsumption.HasValue&&request.ExpectedMaterialConsumption.Value!=consumption)
                return HostBreedingPlanOutcome.Reject("host.breeding.preview_changed");
            if(request.ExpectedOutputQuantity.HasValue&&request.ExpectedOutputQuantity.Value!=outputCount)
                return HostBreedingPlanOutcome.Reject("host.breeding.preview_changed");
        }
        if(moneyBefore<fee)
            return HostBreedingPlanOutcome.Reject("host.breeding.insufficient_money");
        int moneyAfter=moneyBefore-fee;
        if(!BreedingMatchesInventory(inventory,state))
            return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        var sourceSlot=inventory.Slots.SingleOrDefault(slot=>slot.Address==source.Address);
        if(sourceSlot==null||sourceSlot.MaterialId!=source.MaterialId||sourceSlot.Quantity!=source.Quantity)
            return HostBreedingPlanOutcome.Reject("host.breeding.source_changed");
        if(ids.OutputMaterialIds.Length<outputCount)
            return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        int reductionDays=Math.Clamp(request.TransplantReductionDays,0,HostBreeding.MaximumTransplantReductionDays);
        var seedlingTemplate=new HostGeneBankTemplate(seedlingItem,0,null,new[]
        {
            new KeyValuePair<string,string>(HostBreeding.TransplantDaysKey,
                reductionDays.ToString(CultureInfo.InvariantCulture))
        });
        if(!seedlingTemplate.Valid()||mappings.UniqueSpeciesForItem(seedlingItem)!=species)
            return HostBreedingPlanOutcome.Reject("host.breeding.template_mapping");
        int stackLimit=outputStackLimitProvider(seedlingTemplate);
        if(stackLimit<1)return HostBreedingPlanOutcome.Reject("host.breeding.template_mapping");
        var outputIds=new HashSet<string>(StringComparer.Ordinal);
        for(int i=0;i<outputCount;i++)
        {
            string id=ids.OutputMaterialIds[i];
            if(!IsFreshMaterialId(id,current,state,inventory)||!outputIds.Add(id))
                return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        }
        if(!TryAllocateNurseryUnits(source,material.Record,seedlingTemplate,emptySlots,current,state,
            inventory,ids.TransactionId,"nursery",consumption,outputCount,ids.OutputMaterialIds,false,
            stackLimit,out var allocationPlan)||allocationPlan==null)
            return HostBreedingPlanOutcome.Reject("host.breeding.no_space");
        var changesBySlot=new Dictionary<int,InventorySlotChange>();
        var templates=new Dictionary<InventoryAddress,HostGeneBankTemplate>();
        if(consumption>0)
        {
            if(consumption==source.Quantity)
            {
                var freed=allocationPlan.Works.FirstOrDefault(work=>work.FreedSource&&work.Allocated);
                if(freed!=null)
                {
                    if(string.IsNullOrWhiteSpace(freed.MaterialId))
                        return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
                    changesBySlot[source.SlotIndex]=new InventorySlotChange(source.Address,sourceSlot,
                        new GeneticInventorySlot(source.Address,freed.MaterialId!,freed.Quantity));
                    templates[source.Address]=seedlingTemplate;
                }
                else
                {
                    changesBySlot[source.SlotIndex]=new InventorySlotChange(source.Address,sourceSlot,null);
                }
            }
            else
            {
                changesBySlot[source.SlotIndex]=new InventorySlotChange(source.Address,sourceSlot,
                    new GeneticInventorySlot(source.Address,source.MaterialId,source.Quantity-consumption));
            }
        }
        foreach(var work in allocationPlan.Works)
        {
            if(!work.Allocated||work.FreedSource)continue;
            if(string.IsNullOrWhiteSpace(work.MaterialId))
                return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
            if(work.Existing)
            {
                var before=inventory.Slots.SingleOrDefault(slot=>slot.Address==work.Slot.Address);
                if(before==null||before.MaterialId!=work.Slot.MaterialId||
                    before.Quantity!=work.Slot.Quantity||changesBySlot.ContainsKey(work.Slot.SlotIndex))
                    return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
                changesBySlot[work.Slot.SlotIndex]=new InventorySlotChange(work.Slot.Address,before,
                    new GeneticInventorySlot(work.Slot.Address,work.MaterialId!,work.Quantity));
            }
            else
            {
                if(changesBySlot.ContainsKey(work.Slot.SlotIndex))
                    return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
                changesBySlot[work.Slot.SlotIndex]=new InventorySlotChange(work.Slot.Address,null,
                    new GeneticInventorySlot(work.Slot.Address,work.MaterialId!,work.Quantity));
            }
            templates[work.Slot.Address]=seedlingTemplate;
        }
        if(changesBySlot.Count==0)return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        var changes=changesBySlot.OrderBy(pair=>pair.Key).Select(pair=>pair.Value).ToList();
        var allocations=allocationPlan.Allocations;
        var outputIdList=new List<string>(outputCount);
        foreach(var allocation in allocations)outputIdList.Add(allocation.OutputId);
        var plan=new GeneticInventoryPlan(ids.TransactionId,HostBreeding.AdapterId,inventory.Revision,
            changes.AsReadOnly());
        var payload=new HostBreedingEventPayload("nursery",rulesFingerprint,plan,time,"",species,"",0,
            source.MaterialId,source.Quantity,outputCount,seedlingItem,request.FeePerItem,
            moneyBefore,moneyAfter,reductionDays,null,null,null,null,null,null,
            fee,baseGoldCost,consumption,baseConsumption,outputCount,baseOutput);
        return PrepareJoint(ids.TransactionId,raw,current,state,null,stateRevision,remainders,remainderRevision,
            nextRemainders,remainderChanged,inventory,plan,payload,
            "core.breeding.nursery",source.MaterialId,state=>
            {
                if(consumption>0)
                {
                    string consumeEvent=ids.TransactionId+":consume";
                    if(!state.Lifecycle.ConsumeBatch(source.MaterialId,consumption,time,consumeEvent))
                        return false;
                }
                foreach(var allocation in allocations)
                {
                    int i=allocation.OutputIndex;
                    string outputId=allocation.OutputId;
                    if(state.Lifecycle.Find(outputId)!=null)return false;
                    try
                    {
                        state.Lifecycle.Track(material.Record with {MaterialId=null},outputId,1,time,
                            ids.TransactionId+":out:"+i.ToString(CultureInfo.InvariantCulture),material.Level);
                    }
                    catch(ArgumentException){return false;}
                    catch(InvalidOperationException){return false;}
                    if(allocation.Merge)
                    {
                        if(merge==null||string.IsNullOrWhiteSpace(allocation.PreviousTargetId)||
                            string.IsNullOrWhiteSpace(allocation.MergedId)||
                            state.Lifecycle.MergeBatches(outputId,allocation.PreviousTargetId,
                                allocation.MergedId,1,merge,MergePolicy.SameGenotype,time,
                                ids.TransactionId+":auto-merge:"+i.ToString(CultureInfo.InvariantCulture)+":source",
                                ids.TransactionId+":auto-merge:"+i.ToString(CultureInfo.InvariantCulture)+":target",
                                ids.TransactionId+":auto-merge:"+i.ToString(CultureInfo.InvariantCulture)+":output",
                                allocation.MixedFamilyId)==null)
                            return false;
                    }
                }
                return true;
            },templates,null,outputCount,0,outputCount,moneyBefore,moneyAfter,allocations[0].SlotIndex,
            outputIdList.ToArray());
    }

    private sealed class ParentPlan
    {
        internal List<InventorySlotChange> Changes {get;}=new();
        internal List<string> SplitNewIds {get;}=new();
        internal List<string> ParentMaterialIds {get;}=new();
        internal List<HostGeneBankTemplate> Templates {get;}=new();
        internal List<Action<CoreSaveState>> CoreActions {get;}=new();
    }

    private bool TryPlanParents(HostBreedingRequest request,HostBreedingBatchKind kind,
        IReadOnlyList<HostBreedingSourceItem> sources,CoreSaveState current,HostBreedingState state,
        GeneticInventorySnapshot inventory,HostBreedingIds ids,GeneticTime time,string transactionId,
        out ParentPlan? plan,out string? error)
    {
        plan=null;
        error=null;
        if(sources==null||ids.ParentMaterialIds==null)return false;
        var result=new ParentPlan();
        if(kind==HostBreedingBatchKind.Self)
        {
            if(sources.Count!=1||request.SecondSlot!=-1)return false;
            var source=sources[0];
            if(source.Quantity<1)return false;
            if(source.Quantity==1)
            {
                result.ParentMaterialIds.Add(source.MaterialId);
                result.Changes.Add(new InventorySlotChange(source.Address,
                    new GeneticInventorySlot(source.Address,source.MaterialId,1),null));
            }
            else
            {
                string newId=ids.ParentMaterialIds[0];
                if(!IsFreshMaterialId(newId,current,state,inventory,source.MaterialId)){error="host.breeding.plan_invalid";return false;}
                result.ParentMaterialIds.Add(newId);
                result.SplitNewIds.Add(newId);
                var slot=inventory.Slots.Single(slot=>slot.Address==source.Address);
                result.Changes.Add(new InventorySlotChange(source.Address,slot,
                    new GeneticInventorySlot(source.Address,source.MaterialId,source.Quantity-1)));
                result.CoreActions.Add(core=>
                {
                    core.Lifecycle.SplitBatch(source.MaterialId,newId,1,time,
                        transactionId+":split:0",transactionId+":created:0");
                });
            }
            result.Templates.Add(source.Template);
        }
        else
        {
            if(request.SecondSlot<0)return false;
            if(sources.Count==1)
            {
                var source=sources[0];
                if(source.SlotIndex!=request.SecondSlot||request.SourceSlot!=request.SecondSlot||source.Quantity<2)
                    return false;
                var slot=inventory.Slots.Single(slot=>slot.Address==source.Address);
                if(source.Quantity==2)
                {
                    string newId=ids.ParentMaterialIds[0];
                    if(!IsFreshMaterialId(newId,current,state,inventory,source.MaterialId)){error="host.breeding.plan_invalid";return false;}
                    result.ParentMaterialIds.Add(source.MaterialId);
                    result.ParentMaterialIds.Add(newId);
                    result.SplitNewIds.Add(newId);
                    result.Changes.Add(new InventorySlotChange(source.Address,slot,null));
                    result.CoreActions.Add(core=>
                    {
                        core.Lifecycle.SplitBatch(source.MaterialId,newId,1,time,
                            transactionId+":split:0",transactionId+":created:0");
                    });
                }
                else
                {
                    string first=ids.ParentMaterialIds[0],second=ids.ParentMaterialIds[1];
                    if(first==second||!IsFreshMaterialId(first,current,state,inventory,source.MaterialId)||
                        !IsFreshMaterialId(second,current,state,inventory,source.MaterialId))
                    {
                        error="host.breeding.plan_invalid";
                        return false;
                    }
                    result.ParentMaterialIds.Add(first);
                    result.ParentMaterialIds.Add(second);
                    result.SplitNewIds.Add(first);
                    result.SplitNewIds.Add(second);
                    result.Changes.Add(new InventorySlotChange(source.Address,slot,
                        new GeneticInventorySlot(source.Address,source.MaterialId,source.Quantity-2)));
                    result.CoreActions.Add(core=>
                    {
                        core.Lifecycle.SplitBatch(source.MaterialId,first,1,time,
                            transactionId+":split:0",transactionId+":created:0");
                        core.Lifecycle.SplitBatch(source.MaterialId,second,1,time,
                            transactionId+":split:1",transactionId+":created:1");
                    });
                }
                result.Templates.Add(source.Template);
                result.Templates.Add(source.Template);
            }
            else if(sources.Count==2)
            {
                if(request.SourceSlot==request.SecondSlot)return false;
                if(sources[0].SlotIndex!=request.SourceSlot||sources[1].SlotIndex!=request.SecondSlot)
                    return false;
                for(int i=0;i<2;i++)
                {
                    var source=sources[i];
                    var slot=inventory.Slots.SingleOrDefault(slot=>slot.Address==source.Address);
                    if(slot==null||slot.MaterialId!=source.MaterialId||slot.Quantity!=source.Quantity)
                    {
                        error="host.breeding.source_changed";
                        return false;
                    }
                    if(source.Quantity==1)
                    {
                        result.ParentMaterialIds.Add(source.MaterialId);
                        result.Changes.Add(new InventorySlotChange(source.Address,slot,null));
                    }
                    else
                    {
                        string newId=ids.ParentMaterialIds[i];
                        if(!IsFreshMaterialId(newId,current,state,inventory,source.MaterialId))
                        {
                            error="host.breeding.plan_invalid";
                            return false;
                        }
                        int index=i;
                        result.ParentMaterialIds.Add(newId);
                        result.SplitNewIds.Add(newId);
                        result.Changes.Add(new InventorySlotChange(source.Address,slot,
                            new GeneticInventorySlot(source.Address,source.MaterialId,source.Quantity-1)));
                        result.CoreActions.Add(core=>
                        {
                            core.Lifecycle.SplitBatch(source.MaterialId,newId,1,time,
                                transactionId+":split:"+index.ToString(CultureInfo.InvariantCulture),
                                transactionId+":created:"+index.ToString(CultureInfo.InvariantCulture));
                        });
                    }
                    result.Templates.Add(source.Template);
                }
                if(result.ParentMaterialIds[0]==result.ParentMaterialIds[1])
                {
                    error="host.breeding.plan_invalid";
                    return false;
                }
            }
            else return false;
        }
        if(result.ParentMaterialIds.Count!=(kind==HostBreedingBatchKind.Self?1:2))return false;
        if(result.ParentMaterialIds.Distinct(StringComparer.Ordinal).Count()!=result.ParentMaterialIds.Count)
        {
            error="host.breeding.plan_invalid";
            return false;
        }
        plan=result;
        return true;
    }

    /// <summary>规划开始人工自交/杂交批次：占用亲本、按 Core 实际结果登记合法子代并持久化批次。</summary>
    internal HostBreedingPlanOutcome PlanStart(HostBreedingRequest request,HostBreedingBatchKind kind,
        IReadOnlyList<HostBreedingSourceItem> sources,IReadOnlyList<HostBreedingComputedAttempt> attempts,
        GeneticInventorySnapshot inventory,HostBreedingIds ids,GeneticTime time,long currentDay,
        int moneyBefore=0,HostGameplayPolicyEnvironment? environment=null)
    {
        if(request==null||string.IsNullOrWhiteSpace(request.RequestId)||sources==null||attempts==null||
            !HostBreeding.ValidAttemptCount(request.Quantity)||request.Quantity!=attempts.Count||
            !HostBreeding.ValidDay(currentDay)||request.DurationDays<1||
            request.DurationDays>HostBreeding.MaximumDurationDays||ids==null||
            string.IsNullOrWhiteSpace(ids.TransactionId)||!HostBreeding.ValidIdentifier(ids.BatchId)||
            ids.OutputMaterialIds==null||ids.OutputNodeIds==null||ids.OutputFamilyIds==null||!ValidTime(time)||
            request.FeePerItem<0||request.FeePerItem>HostBreeding.MaximumFee||moneyBefore<0||
            request.ExpectedGoldCost<0||request.ExpectedMaterialConsumption<0||request.ExpectedOutputQuantity<0||
            (request.Action!=HostBreedingAction.StartSelfBatch&&request.Action!=HostBreedingAction.StartCrossBatch)||
            (kind==HostBreedingBatchKind.Self)!=(request.Action==HostBreedingAction.StartSelfBatch))
            return HostBreedingPlanOutcome.Reject("host.breeding.invalid_request",HostOperationStatus.InvalidRequest);
        if(moneyBefore!=request.ExpectedMoney&&request.ExpectedMoney.HasValue)
            return HostBreedingPlanOutcome.Reject("host.breeding.money_changed");
        if(ids.OutputMaterialIds.Length!=request.Quantity||
            ids.OutputNodeIds.Length!=request.Quantity||ids.OutputFamilyIds.Length!=request.Quantity)
            return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        if(currentDay>HostBreeding.MaximumAgeDays||currentDay>long.MaxValue-request.DurationDays)
            return HostBreedingPlanOutcome.Reject("host.breeding.invalid_request",HostOperationStatus.InvalidRequest);
        if(!LoadCurrent(out var raw,out var current,out var state,out int stateRevision,
            out var remainders,out int remainderRevision,out var failure))
            return failure??HostBreedingPlanOutcome.Reject("host.breeding.unavailable",HostOperationStatus.Unavailable);
        if(!CheckRevisions(request,raw,stateRevision,out failure))
            return failure??HostBreedingPlanOutcome.Reject("host.breeding.stale");
        if(state.Find(ids.BatchId)!=null)
            return HostBreedingPlanOutcome.Reject("host.breeding.duplicate_batch");
        if(!BreedingMatchesInventory(inventory,state))
            return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        if(sources.Any(source=>source==null||!PlayerAddressMatches(source.Address,source.SlotIndex)||
            source.Template==null||!source.Template.Valid()||source.Quantity<=0))
            return HostBreedingPlanOutcome.Reject("host.breeding.source_changed");
        foreach(var source in sources)
        {
            var sourceSlot=inventory.Slots.SingleOrDefault(slot=>slot.Address==source.Address);
            if(sourceSlot==null||sourceSlot.MaterialId!=source.MaterialId||sourceSlot.Quantity!=source.Quantity)
                return HostBreedingPlanOutcome.Reject("host.breeding.source_changed");
        }
        var first=sources[0];
        if(!string.Equals(first.MaterialId,request.ExpectedMaterialId,StringComparison.Ordinal)||
            first.Quantity!=request.ExpectedSourceQuantity||first.SlotIndex!=request.SourceSlot)
            return HostBreedingPlanOutcome.Reject("host.breeding.source_changed");
        if(sources.Count==2)
        {
            if(!string.Equals(sources[1].MaterialId,request.ExpectedSecondMaterialId,StringComparison.Ordinal)||
                sources[1].Quantity!=request.ExpectedSecondQuantity||sources[1].SlotIndex!=request.SecondSlot)
                return HostBreedingPlanOutcome.Reject("host.breeding.source_changed");
        }
        else if(kind==HostBreedingBatchKind.Cross&&request.SecondSlot==request.SourceSlot)
        {
            if(request.ExpectedSecondMaterialId!=null&&
                !string.Equals(request.ExpectedSecondMaterialId,first.MaterialId,StringComparison.Ordinal))
                return HostBreedingPlanOutcome.Reject("host.breeding.source_changed");
            if(request.ExpectedSecondQuantity!=0&&request.ExpectedSecondQuantity!=first.Quantity)
                return HostBreedingPlanOutcome.Reject("host.breeding.source_changed");
        }
        var firstMaterial=current.Lifecycle.Find(first.MaterialId);
        if(firstMaterial==null||firstMaterial.Record.MaterialId!=first.MaterialId||
            firstMaterial.State!="core.active"||firstMaterial.Quantity!=first.Quantity||
            firstMaterial.Record.Material.Kind!=GeneticMaterialKind.Individual)
            return HostBreedingPlanOutcome.Reject("host.breeding.source_changed");
        string species=firstMaterial.Record.Material.Identity.SpeciesId;
        if(!mappings.SupportsExperimentalPlant(species)||
            !mappings.IsSeedlingItem(first.Template.QualifiedItemId)||
            mappings.UniqueSpeciesForItem(first.Template.QualifiedItemId)!=species)
            return HostBreedingPlanOutcome.Reject("host.breeding.unsupported_item");
        foreach(var source in sources.Skip(1))
        {
            var other=current.Lifecycle.Find(source.MaterialId);
            if(other==null||other.Record.MaterialId!=source.MaterialId||other.State!="core.active"||
                other.Quantity!=source.Quantity||other.Record.Material.Kind!=GeneticMaterialKind.Individual||
                other.Record.Material.Identity.SpeciesId!=species||
                !mappings.IsSeedlingItem(source.Template.QualifiedItemId))
                return HostBreedingPlanOutcome.Reject("host.breeding.source_changed");
        }
        int fee=0,baseGoldCost=0;
        var nextRemainders=remainders;
        bool remainderChanged=false;
        int parentCount=kind==HostBreedingBatchKind.Self?1:2;
        if(gameplayPolicies!=null)
        {
            if(!TryParsePlayerId(out long playerId))
                return HostBreedingPlanOutcome.Reject(HostGameplayPolicyErrors.InvalidContext);
            string variant=kind==HostBreedingBatchKind.Self?"self":"cross";
            var context=new HostGameplayPolicyContext(playerId,saveId,
                HostGameplayOperationKind.ArtificialHybridization,request.Quantity,species,first.MaterialId,
                first.Template.QualifiedItemId,null,
                environment?.GameDay??time.Tick/10000L,environment?.TimeOfDay??(int)(time.Tick%10000),
                environment?.Season,variant,parentCount,request.Quantity,null);
            var evaluation=gameplayPolicies.Evaluate(context,request.FeePerItem,allowLegacyFallback:true,
                remainders);
            if(!evaluation.Success||evaluation.Quote==null)
                return HostBreedingPlanOutcome.Reject(evaluation.ErrorCode??HostGameplayPolicyErrors.InvalidContext);
            var quote=evaluation.Quote;
            if(evaluation.HasGoldBaseRule&&request.FeePerItem!=evaluation.GoldBaseRuleValue)
                return HostBreedingPlanOutcome.Reject(HostGameplayPolicyErrors.FeeMismatch);
            if(request.ExpectedGoldCost.HasValue&&request.ExpectedGoldCost.Value!=quote.GoldCost)
                return HostBreedingPlanOutcome.Reject("host.breeding.preview_changed");
            if(request.ExpectedMaterialConsumption.HasValue&&
                request.ExpectedMaterialConsumption.Value!=parentCount)
                return HostBreedingPlanOutcome.Reject("host.breeding.preview_changed");
            if(request.ExpectedOutputQuantity.HasValue&&
                request.ExpectedOutputQuantity.Value!=request.Quantity)
                return HostBreedingPlanOutcome.Reject("host.breeding.preview_changed");
            fee=quote.GoldCost;
            baseGoldCost=quote.GoldBaseCost;
            nextRemainders=evaluation.NextRemainders??remainders;
            remainderChanged=evaluation.RemainderChanged;
        }
        else
        {
            if(request.ExpectedGoldCost.HasValue&&request.ExpectedGoldCost.Value!=0)
                return HostBreedingPlanOutcome.Reject("host.breeding.preview_changed");
        }
        if(moneyBefore<fee)
            return HostBreedingPlanOutcome.Reject("host.breeding.insufficient_money");
        int moneyAfter=moneyBefore-fee;
        if(!TryPlanParents(request,kind,sources,current,state,inventory,ids,time,ids.TransactionId,
            out var parentPlan,out var parentError)||parentPlan==null)
            return HostBreedingPlanOutcome.Reject(parentError??"host.breeding.plan_invalid");
        if(parentPlan.ParentMaterialIds.Count!=(kind==HostBreedingBatchKind.Self?1:2))
            return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        string? canonicalSeed=mappings.CanonicalSeedItemId(species);
        if(canonicalSeed==null)
            return HostBreedingPlanOutcome.Reject("host.breeding.unsupported_item");
        var outputTemplate=new HostGeneBankTemplate(canonicalSeed,0,null,Array.Empty<KeyValuePair<string,string>>());
        if(!outputTemplate.Valid()||mappings.UniqueSpeciesForItem(canonicalSeed)!=species)
            return HostBreedingPlanOutcome.Reject("host.breeding.template_mapping");
        var attemptsList=new List<HostBreedingAttemptState>(attempts.Count);
        var outputs=new List<HostBreedingOutputState>();
        var outputsToRegister=new List<(int Index,int AttemptIndex,string MaterialId,string NodeId,string FamilyId,GeneticRecord Child)>();
        var outputIdsUsed=new HashSet<string>(StringComparer.Ordinal);
        for(int i=0;i<attempts.Count;i++)
        {
            var computed=attempts[i];
            if(computed==null)return HostBreedingPlanOutcome.Reject("host.breeding.invalid_request",HostOperationStatus.InvalidRequest);
            bool formed=computed.Status==ReproductionStatus.Formed;
            bool? viable=computed.Assessment?.Viable;
            bool? fertile=computed.Assessment?.Fertile;
            int? ploidy=computed.Offspring?.Material.Ploidy;
            if(formed&&computed.Offspring==null)
                return HostBreedingPlanOutcome.Reject("host.breeding.invalid_attempt");
            if(formed&&computed.Assessment==null)
                return HostBreedingPlanOutcome.Reject("host.breeding.invalid_attempt");
            if(formed&&computed.Offspring!=null&&
                (computed.Offspring.Material.Kind!=GeneticMaterialKind.Individual||
                 computed.Offspring.Material.Identity.SpeciesId!=species))
                return HostBreedingPlanOutcome.Reject("host.breeding.invalid_attempt");
            string? outputMaterialId=null;
            if(formed&&viable==true&&computed.Offspring!=null)
            {
                outputMaterialId=ids.OutputMaterialIds[i];
                if(!IsFreshMaterialId(outputMaterialId,current,state,inventory)||
                    !outputIdsUsed.Add(outputMaterialId))
                    return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
                if(!HostBreeding.ValidIdentifier(ids.OutputNodeIds[i])||
                    !HostBreeding.ValidIdentifier(ids.OutputFamilyIds[i])||
                    current.Lineage.TryGet(ids.OutputNodeIds[i],out _))
                    return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
                outputsToRegister.Add((outputs.Count,i,outputMaterialId,ids.OutputNodeIds[i],
                    ids.OutputFamilyIds[i],computed.Offspring));
                outputs.Add(new HostBreedingOutputState(outputs.Count,i,outputMaterialId,outputTemplate));
            }
            attemptsList.Add(new HostBreedingAttemptState(i,computed.Status.ToString(),computed.Fusion?.ToString(),
                viable,fertile,ploidy,outputMaterialId));
        }
        var parents=new List<HostBreedingParentState>();
        for(int i=0;i<parentPlan.ParentMaterialIds.Count;i++)
            parents.Add(new HostBreedingParentState(i,parentPlan.ParentMaterialIds[i],parentPlan.Templates[i]));
        var batch=new HostBreedingBatchState(ids.BatchId,kind,species,request.RuleId??"", 
            HostBreedingPersistedStatus.InProgress,currentDay,currentDay+request.DurationDays,attempts.Count,
            parents.AsReadOnly(),attemptsList.AsReadOnly(),outputs.AsReadOnly(),ParentsConsumed:true);
        var nextState=PruneHistory(state.With(state.Batches.Append(batch).ToArray()),ids.BatchId);
        if(BreedingMatchesInventory(inventory,state)==false)
            return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        var changes=new List<InventorySlotChange>(parentPlan.Changes);
        foreach(var output in outputs)
        {
            var address=HostBreedingAddress.Create(output.MaterialId);
            if(changes.Any(change=>change.Address==address))
                return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
            changes.Add(new InventorySlotChange(address,null,
                new GeneticInventorySlot(address,output.MaterialId,1)));
        }
        var plan=new GeneticInventoryPlan(ids.TransactionId,HostBreeding.AdapterId,inventory.Revision,
            changes.AsReadOnly());
        var payload=new HostBreedingEventPayload("start",rulesFingerprint,plan,time,ids.BatchId,species,
            request.RuleId??"",attempts.Count,first.MaterialId,first.Quantity,attempts.Count,canonicalSeed,
            request.FeePerItem,moneyBefore,moneyAfter,request.TransplantReductionDays,null,null,null,null,null,null,
            fee,baseGoldCost,null,null,null,null);
        return PrepareJoint(ids.TransactionId,raw,current,state,nextState,stateRevision,remainders,remainderRevision,
            nextRemainders,remainderChanged,inventory,plan,payload,
            "core.breeding.start",ids.BatchId,core=>
            {
                foreach(var action in parentPlan.CoreActions)action(core);
                var parentRecords=new List<GeneticRecord>();
                foreach(var parentId in parentPlan.ParentMaterialIds)
                {
                    var tracked=core.Lifecycle.Find(parentId);
                    if(tracked==null||tracked.State!="core.active"||tracked.Quantity!=1)return false;
                    parentRecords.Add(tracked.Record);
                }
                // 人工自交/杂交成功的投入亲本立即消耗：保留遗传历史与家系记录，但不作为物品返还。
                for(int i=0;i<parentPlan.ParentMaterialIds.Count;i++)
                {
                    if(!core.Lifecycle.ConsumeBatch(parentPlan.ParentMaterialIds[i],1,time,
                        ids.TransactionId+":parent-consume:"+i.ToString(CultureInfo.InvariantCulture)))
                        return false;
                }
                foreach(var (outputIndex,attemptIndex,materialId,nodeId,familyId,child) in outputsToRegister)
                {
                    if(core.Lifecycle.Find(materialId)!=null)return false;
                    GeneticRecord registered;
                    try
                    {
                        var parentsForLineage=kind==HostBreedingBatchKind.Self
                            ?new[]{parentRecords[0],parentRecords[0]}
                            :new[]{parentRecords[0],parentRecords[1]};
                        registered=core.Lineage.Descend(child with {MaterialId=null,Lineage=null},nodeId,
                            request.RuleId??"",StardewGenetics.Core.Lineage.LineageOperation.Sexual,
                            parentsForLineage,familyId);
                    }
                    catch(ArgumentException){return false;}
                    catch(InvalidOperationException){return false;}
                    try
                    {
                        core.Lifecycle.Track(registered,materialId,1,time,
                            ids.TransactionId+":output:"+attemptIndex.ToString(CultureInfo.InvariantCulture));
                    }
                    catch(ArgumentException){return false;}
                    catch(InvalidOperationException){return false;}
                }
                return true;
            },null,ids.BatchId,0,outputs.Count,attempts.Count-outputs.Count,moneyBefore,moneyAfter,-1,
            outputs.Select(output=>output.MaterialId).ToArray());
    }

    /// <summary>
    /// 规划领取已完成批次：最终育种产物仅为尚待领取的子代种子；按空槽容量可分批领取，
    /// 全部子代领取完毕后同事务解除亲本占用并返还合法亲本，亲本不计入领取产物。
    /// </summary>
    internal HostBreedingPlanOutcome PlanClaim(HostBreedingRequest request,
        IReadOnlyList<HostBreedingEmptySlot> emptySlots,GeneticInventorySnapshot inventory,
        HostBreedingIds ids,GeneticTime time,long currentDay)
    {
        if(request==null||request.Action!=HostBreedingAction.ClaimBatch||
            string.IsNullOrWhiteSpace(request.RequestId)||!HostBreeding.ValidIdentifier(request.BatchId)||
            emptySlots==null||ids==null||string.IsNullOrWhiteSpace(ids.TransactionId)||!ValidTime(time)||
            !HostBreeding.ValidDay(currentDay))
            return HostBreedingPlanOutcome.Reject("host.breeding.invalid_request",HostOperationStatus.InvalidRequest);
        if(!LoadCurrent(out var raw,out var current,out var state,out int stateRevision,
            out var remainders,out int remainderRevision,out var failure))
            return failure??HostBreedingPlanOutcome.Reject("host.breeding.unavailable",HostOperationStatus.Unavailable);
        if(!CheckRevisions(request,raw,stateRevision,out failure))
            return failure??HostBreedingPlanOutcome.Reject("host.breeding.stale");
        var batch=state.Find(request.BatchId);
        if(batch==null)return HostBreedingPlanOutcome.Reject("host.breeding.batch_missing");
        if(batch.Status==HostBreedingPersistedStatus.Claimed)
            return HostBreedingPlanOutcome.Reject("host.breeding.already_claimed");
        if(batch.Status==HostBreedingPersistedStatus.Failed)
            return HostBreedingPlanOutcome.Reject("host.breeding.batch_failed");
        if(currentDay<batch.ReadyDay)
            return HostBreedingPlanOutcome.Reject("host.breeding.not_ready");
        if(!BreedingMatchesInventory(inventory,state))
            return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        var remaining=batch.Outputs.Where(output=>!output.Claimed).OrderBy(output=>output.Index).ToArray();
        var targets=emptySlots.Where(slot=>slot!=null).OrderBy(slot=>slot.SlotIndex).ToArray();
        if(targets.Select(slot=>slot.SlotIndex).Distinct().Count()!=targets.Length||
            targets.Any(slot=>!PlayerAddressMatches(slot.Address,slot.SlotIndex)))
            return HostBreedingPlanOutcome.Reject("host.breeding.no_space");
        var mergeTargets=new List<MergeTargetWork>();
        var emptyTargets=new List<HostBreedingEmptySlot>();
        foreach(var candidate in targets)
        {
            if(candidate.Merge)
            {
                if(TryPrepareMergeTargetCore(candidate,current,inventory,out var work)&&work!=null)
                    mergeTargets.Add(work);
                continue;
            }
            emptyTargets.Add(candidate);
        }
        var reserved=new HashSet<string>(StringComparer.Ordinal);
        var placements=new List<(HostBreedingOutputState Output,OutputAllocation Allocation)>();
        int emptyIndex=0;
        for(int outputIndex=0;outputIndex<remaining.Length;outputIndex++)
        {
            var output=remaining[outputIndex];
            var virtualAddress=HostBreedingAddress.Create(output.MaterialId);
            var virtualSlot=inventory.Slots.SingleOrDefault(slot=>slot.Address==virtualAddress);
            if(virtualSlot==null||virtualSlot.MaterialId!=output.MaterialId||virtualSlot.Quantity!=1)
                return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
            var tracked=current.Lifecycle.Find(output.MaterialId);
            if(tracked==null||tracked.State!="core.active"||tracked.Quantity!=1||
                tracked.Record.MaterialId!=output.MaterialId||
                mappings.UniqueSpeciesForItem(output.Template.QualifiedItemId)!=batch.SpeciesId)
                return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
            OutputAllocation? allocation=null;
            for(int targetIndex=0;targetIndex<mergeTargets.Count;targetIndex++)
            {
                var mergeTarget=mergeTargets[targetIndex];
                if(mergeTarget.Slot.View==null||mergeTarget.Quantity>=mergeTarget.Slot.View.MaximumStackSize||
                    !HostStackContract.TemplateStackCompatible(output.Template,mergeTarget.Slot.View,true))continue;
                string sequence=outputIndex.ToString(CultureInfo.InvariantCulture)+":"+
                    mergeTarget.Slot.SlotIndex.ToString(CultureInfo.InvariantCulture);
                if(!TryAllocateMerge(mergeTarget,tracked.Record,ids.TransactionId,"claim",sequence,
                    current,state,inventory,reserved,out string mergedId,out string mixedFamilyId,
                    out var mergedRecord))continue;
                string previous=mergeTarget.MaterialId;
                mergeTarget.MaterialId=mergedId;mergeTarget.Quantity++;mergeTarget.Record=mergedRecord;
                allocation=new OutputAllocation(outputIndex,mergeTarget.Slot.Address,mergeTarget.Slot.SlotIndex,
                    true,output.MaterialId,previous,mergedId,mixedFamilyId);
                break;
            }
            if(allocation==null)
            {
                if(emptyIndex>=emptyTargets.Count)break;
                var empty=emptyTargets[emptyIndex++];
                if(inventory.Slots.Any(slot=>slot.Address==empty.Address))
                    return HostBreedingPlanOutcome.Reject("host.breeding.no_space");
                allocation=new OutputAllocation(outputIndex,empty.Address,empty.SlotIndex,false,output.MaterialId,
                    null,null,null);
            }
            placements.Add((output,allocation));
        }
        int claimedCount;
        bool complete;
        if(remaining.Length==0)
        {
            claimedCount=0;
            complete=true;
        }
        else if(placements.Count>=remaining.Length)
        {
            claimedCount=remaining.Length;
            complete=true;
        }
        else
        {
            // 容量不足时仅部分领取子代种子；至少保留一个待领取产物以维持批次未终结状态。
            claimedCount=Math.Min(remaining.Length-1,placements.Count);
            if(claimedCount<=0)return HostBreedingPlanOutcome.Reject("host.breeding.no_space");
            complete=false;
        }
        var claimed=placements.Take(claimedCount).ToArray();
        var claimedOutputs=claimed.Select(item=>item.Output).ToArray();
        var changes=new List<InventorySlotChange>();
        var templates=new Dictionary<InventoryAddress,HostGeneBankTemplate>();
        var mergeFinal=new Dictionary<InventoryAddress,(int Count,string MaterialId,HostGeneBankTemplate Template)>();
        foreach(var (output,allocation) in claimed)
        {
            var virtualAddress=HostBreedingAddress.Create(output.MaterialId);
            var virtualSlot=inventory.Slots.SingleOrDefault(slot=>slot.Address==virtualAddress);
            if(virtualSlot==null||virtualSlot.MaterialId!=output.MaterialId||virtualSlot.Quantity!=1)
                return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
            // 领取产物仅为子代种子；亲本永不写入玩家背包槽。
            changes.Add(new InventorySlotChange(virtualAddress,virtualSlot,null));
            if(allocation.Merge)
            {
                int count=1;
                var template=output.Template;
                if(mergeFinal.TryGetValue(allocation.Address,out var existing))
                {
                    count=existing.Count+1;
                    template=existing.Template;
                }
                mergeFinal[allocation.Address]=(count,allocation.MergedId!,template);
                continue;
            }
            if(inventory.Slots.Any(slot=>slot.Address==allocation.Address))
                return HostBreedingPlanOutcome.Reject("host.breeding.no_space");
            changes.Add(new InventorySlotChange(allocation.Address,null,
                new GeneticInventorySlot(allocation.Address,output.MaterialId,1)));
            templates[allocation.Address]=output.Template;
        }
        foreach(var pair in mergeFinal.OrderBy(item=>item.Key.SlotId,StringComparer.Ordinal))
        {
            var baseline=inventory.Slots.SingleOrDefault(slot=>slot.Address==pair.Key);
            if(baseline==null)return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
            changes.Add(new InventorySlotChange(pair.Key,baseline,
                new GeneticInventorySlot(pair.Key,pair.Value.MaterialId,baseline.Quantity+pair.Value.Count)));
            templates[pair.Key]=pair.Value.Template;
        }
        // 旧存档/上一版本未领取或部分领取批次：亲本仍作为核心 active 材料占用虚拟槽。
        // 首次领取事务中一次性消耗这些亲本并移除虚拟槽（不生成任何玩家物品返还），随后批次标记 ParentsConsumed。
        bool consumeLegacyParents=!batch.ParentsConsumed;
        if(consumeLegacyParents)
        {
            foreach(var parent in batch.Parents)
            {
                var virtualAddress=HostBreedingAddress.Create(parent.MaterialId);
                var virtualSlot=inventory.Slots.SingleOrDefault(slot=>slot.Address==virtualAddress);
                if(virtualSlot==null||virtualSlot.MaterialId!=parent.MaterialId||virtualSlot.Quantity!=1)
                    return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
                var tracked=current.Lifecycle.Find(parent.MaterialId);
                if(tracked==null||tracked.State!="core.active"||tracked.Quantity!=1||
                    tracked.Record.MaterialId!=parent.MaterialId||
                    mappings.UniqueSpeciesForItem(parent.Template.QualifiedItemId)!=batch.SpeciesId)
                    return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
                changes.Add(new InventorySlotChange(virtualAddress,virtualSlot,null));
            }
        }
        if(changes.Count==0)
            return HostBreedingPlanOutcome.Reject("host.breeding.nothing_to_claim");
        var plan=new GeneticInventoryPlan(ids.TransactionId,HostBreeding.AdapterId,inventory.Revision,
            changes.AsReadOnly());
        var claimedIds=claimedOutputs.Select(output=>output.MaterialId).ToHashSet(StringComparer.Ordinal);
        var nextOutputs=batch.Outputs.Select(output=>output.Claimed||claimedIds.Contains(output.MaterialId)
            ?output with {Claimed=true}:output).ToArray();
        var nextBatch=batch with
        {
            Status=complete?HostBreedingPersistedStatus.Claimed:HostBreedingPersistedStatus.InProgress,
            Outputs=Array.AsReadOnly(nextOutputs),
            ParentsConsumed=true
        };
        var nextState=PruneHistory(state.With(state.Batches.Select(item=>item.BatchId==batch.BatchId?nextBatch:item)
            .ToArray()),batch.BatchId);
        var payload=new HostBreedingEventPayload("claim",rulesFingerprint,plan,time,batch.BatchId,batch.SpeciesId,
            batch.RuleId,batch.Attempts,null,0,claimedOutputs.Length,null,
            null,null,null,null,null,null,null,null,null,null);
        return PrepareJoint(ids.TransactionId,raw,current,state,nextState,stateRevision,remainders,remainderRevision,
            remainders,false,inventory,plan,payload,
            "core.breeding.claim",batch.BatchId,core=>
            {
                if(consumeLegacyParents)
                {
                    for(int i=0;i<batch.Parents.Count;i++)
                    {
                        if(!core.Lifecycle.ConsumeBatch(batch.Parents[i].MaterialId,1,time,
                            ids.TransactionId+":parent-consume:"+i.ToString(CultureInfo.InvariantCulture)))
                            return false;
                    }
                }
                for(int i=0;i<claimed.Length;i++)
                {
                    var allocation=claimed[i].Allocation;
                    if(!allocation.Merge)continue;
                    if(merge==null||string.IsNullOrWhiteSpace(allocation.PreviousTargetId)||
                        string.IsNullOrWhiteSpace(allocation.MergedId)||
                        core.Lifecycle.MergeBatches(allocation.OutputId,allocation.PreviousTargetId,
                            allocation.MergedId,1,merge,MergePolicy.SameGenotype,time,
                            ids.TransactionId+":claim-merge:"+i.ToString(CultureInfo.InvariantCulture)+":source",
                            ids.TransactionId+":claim-merge:"+i.ToString(CultureInfo.InvariantCulture)+":target",
                            ids.TransactionId+":claim-merge:"+i.ToString(CultureInfo.InvariantCulture)+":output",
                            allocation.MixedFamilyId)==null)
                        return false;
                }
                return true;
            },templates,batch.BatchId,claimedOutputs.Length,
            claimedOutputs.Length,batch.Attempts-batch.Outputs.Count,0,0,
            claimedCount>0?claimed[0].Allocation.SlotIndex:-1,
            claimedOutputs.Select(output=>output.MaterialId).ToArray());
    }

    /// <summary>规划田间取苗：移除原作物槽并在空背包槽创建保留身份的对应实验植株物品。</summary>
    internal HostBreedingPlanOutcome PlanUproot(HostBreedingRequest request,InventoryAddress cropAddress,
        string materialId,string speciesId,string plantObjectId,HostBreedingEmptySlot target,
        HostGeneBankTemplate outputTemplate,GeneticInventorySnapshot inventory,HostBreedingIds ids,GeneticTime time)
    {
        if(request==null||request.Action!=HostBreedingAction.UprootPlant||
            string.IsNullOrWhiteSpace(request.RequestId)||cropAddress==null||
            !HostPlantSlotAddress.TryParse(cropAddress,out _,out _,out _)||
            !HostBreeding.ValidIdentifier(materialId)||!HostBreeding.ValidIdentifier(speciesId)||
            string.IsNullOrWhiteSpace(plantObjectId)||target==null||
            !PlayerAddressMatches(target.Address,target.SlotIndex)||outputTemplate==null||
            !outputTemplate.Valid()||ids==null||string.IsNullOrWhiteSpace(ids.TransactionId)||
            !ValidTime(time)||request.TileX<0||request.TileY<0)
            return HostBreedingPlanOutcome.Reject("host.breeding.invalid_request",HostOperationStatus.InvalidRequest);
        if(request.ExpectedMaterialId!=null&&!string.Equals(request.ExpectedMaterialId,materialId,StringComparison.Ordinal))
            return HostBreedingPlanOutcome.Reject("host.breeding.source_changed");
        if(!LoadCurrent(out var raw,out var current,out var state,out int stateRevision,
            out var remainders,out int remainderRevision,out var failure))
            return failure??HostBreedingPlanOutcome.Reject("host.breeding.unavailable",HostOperationStatus.Unavailable);
        if(!CheckRevisions(request,raw,stateRevision,out failure))
            return failure??HostBreedingPlanOutcome.Reject("host.breeding.stale");
        if(!mappings.SupportsExperimentalPlant(speciesId)||
            !mappings.IsSeedlingItem(outputTemplate.QualifiedItemId)||
            mappings.UniqueSpeciesForItem(outputTemplate.QualifiedItemId)!=speciesId)
            return HostBreedingPlanOutcome.Reject("host.breeding.unsupported_item");
        var material=current.Lifecycle.Find(materialId);
        if(material==null||material.Record.MaterialId!=materialId||material.State!="core.active"||
            material.Quantity!=1||material.Record.Material.Kind!=GeneticMaterialKind.Individual||
            material.Record.Material.Identity.SpeciesId!=speciesId)
            return HostBreedingPlanOutcome.Reject("host.breeding.source_changed");
        if(!BreedingMatchesInventory(inventory,state))
            return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
        var cropSlot=inventory.Slots.SingleOrDefault(slot=>slot.Address==cropAddress);
        if(cropSlot==null||cropSlot.MaterialId!=materialId||cropSlot.Quantity!=1)
            return HostBreedingPlanOutcome.Reject("host.breeding.source_changed");
        var existingTarget=inventory.Slots.SingleOrDefault(slot=>slot.Address==target.Address);
        string? mergeOutputId=null,mixedFamilyId=null;
        InventorySlotChange[] changes;
        if(existingTarget!=null||target.Merge)
        {
            if(!target.Merge||existingTarget==null||merge==null||target.MaterialId==null||
                target.Quantity<=0||target.View==null||target.PhysicalFingerprint==null||target.BindingRaw==null||
                target.Quantity>=target.View.MaximumStackSize||
                existingTarget.MaterialId!=target.MaterialId||existingTarget.Quantity!=target.Quantity||
                !HostStackContract.TemplateStackCompatible(outputTemplate,target.View,true))
                return HostBreedingPlanOutcome.Reject("host.breeding.no_space");
            var targetTracked=current.Lifecycle.Find(target.MaterialId);
            if(targetTracked==null||targetTracked.State!="core.active"||
                targetTracked.Quantity!=target.Quantity||targetTracked.Record.MaterialId!=target.MaterialId||
                targetTracked.Record.Material.Kind!=GeneticMaterialKind.Individual)
                return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
            if(!merge.Prepare(material.Record,targetTracked.Record,MergePolicy.SameGenotype,
                "uproot-auto-merge-check").Allowed)
                return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
            string sequence="0:"+target.SlotIndex.ToString(CultureInfo.InvariantCulture);
            mergeOutputId=DerivedMaterialId(ids.TransactionId,"uproot-merged",sequence);
            mixedFamilyId=DeriveMixedFamilyId(ids.TransactionId,"uproot-merged",sequence);
            if(string.IsNullOrWhiteSpace(mixedFamilyId)||
                !IsFreshMaterialId(mergeOutputId,current,state,inventory))
                return HostBreedingPlanOutcome.Reject("host.breeding.plan_invalid");
            changes=new[]
            {
                new InventorySlotChange(cropAddress,cropSlot,null),
                new InventorySlotChange(target.Address,existingTarget,
                    new GeneticInventorySlot(target.Address,mergeOutputId,target.Quantity+1))
            };
        }
        else
        {
            changes=new[]
            {
                new InventorySlotChange(cropAddress,cropSlot,null),
                new InventorySlotChange(target.Address,null,
                    new GeneticInventorySlot(target.Address,materialId,1))
            };
        }
        var plan=new GeneticInventoryPlan(ids.TransactionId,HostBreeding.AdapterId,inventory.Revision,
            Array.AsReadOnly(changes));
        var templates=new Dictionary<InventoryAddress,HostGeneBankTemplate>{{target.Address,outputTemplate}};
        int reductionDays=Math.Clamp(request.TransplantReductionDays,0,HostBreeding.MaximumTransplantReductionDays);
        var payload=new HostBreedingEventPayload("uproot",rulesFingerprint,plan,time,"",speciesId,"",0,
            materialId,1,1,outputTemplate.QualifiedItemId,null,null,null,reductionDays,plantObjectId,
            request.LocationName,request.TileX,request.TileY,request.Pot,cropAddress.ContainerId+":"+cropAddress.SlotId);
        return PrepareJoint(ids.TransactionId,raw,current,state,null,stateRevision,remainders,remainderRevision,
            remainders,false,inventory,plan,payload,
            "core.breeding.uproot",materialId,core=>
            {
                if(existingTarget==null||mergeOutputId==null)return true;
                if(merge==null||target.MaterialId==null)
                    return false;
                return core.Lifecycle.MergeBatches(materialId,target.MaterialId,mergeOutputId,1,merge,
                    MergePolicy.SameGenotype,time,ids.TransactionId+":uproot-merge:source",
                    ids.TransactionId+":uproot-merge:target",ids.TransactionId+":uproot-merge:output",
                    mixedFamilyId)!=null;
            },templates,null,1,0,0,0,0,target.SlotIndex,
            Array.Empty<string>());
    }
}

