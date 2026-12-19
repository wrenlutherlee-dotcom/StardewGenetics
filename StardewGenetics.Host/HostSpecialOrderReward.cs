using System.Globalization;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>特殊订单对象奖励规划状态。</summary>
internal enum HostSpecialOrderRewardStatus { Rejected, Prepared }

/// <summary>特殊订单对象奖励的背包槽位只读事实；不携带游戏对象或写入能力。</summary>
internal sealed record HostSpecialOrderRewardInventorySlot
{
    internal InventoryAddress Address {get;init;}=new("","","");
    internal bool Empty {get;init;}
    internal string? MaterialId {get;init;}
    internal int Quantity {get;init;}
    internal bool RuntimeStackCompatible {get;init;}
    internal int MaximumStackSize {get;init;}=999;
}

/// <summary>特殊订单单项对象奖励规划输入；仅包含稳定计划数据，不读取对象引用、运行时哈希或时钟。</summary>
internal sealed record HostSpecialOrderRewardRequest
{
    internal string SaveId {get;init;}="";
    internal long AbsoluteDay {get;init;}
    internal GeneticTime Time {get;init;}=new("",0);
    internal string PlayerContainerId {get;init;}="";
    internal long PlayerUniqueId {get;init;}
    internal int InventorySlotCount {get;init;}
    internal bool HostReady {get;init;}
    internal bool HostMainPlayer {get;init;}=true;
    internal string OrderKey {get;init;}="";
    internal int GenerationSeed {get;init;}
    internal int RewardIndex {get;init;}
    internal string QualifiedItemId {get;init;}="";
    internal int Category {get;init;}
    internal int Quantity {get;init;}=1;
    internal HostStackView? ItemView {get;init;}
    internal IReadOnlyList<HostSpecialOrderRewardInventorySlot>? InventorySlots {get;init;}
}

/// <summary>多槽/堆叠合并分配恢复证据；与冻结库存计划逐槽对应。</summary>
internal sealed record HostSpecialOrderRewardAllocationEvidence
{
    public InventoryAddress Address {get;init;}=new("","","");
    public bool Merge {get;init;}
    public string? BaselineMaterialId {get;init;}
    public int BaselineQuantity {get;init;}
    public string OutputMaterialId {get;init;}="";
    public int OutputQuantity {get;init;}
    public int TransferredQuantity {get;init;}
}

/// <summary>特殊订单对象奖励恢复证据；随既有始祖登记事件载荷持久化，不新增存档或恢复日志字段。</summary>
internal sealed record HostSpecialOrderRewardEvidence
{
    public string TransactionId {get;init;}="";
    public string OrderKey {get;init;}="";
    public int GenerationSeed {get;init;}
    public int RewardIndex {get;init;}
    public string SpeciesId {get;init;}="";
    public string MaterialId {get;init;}="";
    public string QualifiedItemId {get;init;}="";
    public string ItemFingerprint {get;init;}="";
    public string PhysicalFingerprint {get;init;}="";
    public int Quantity {get;init;}
    public string BatchKey {get;init;}="";
    public string AlgorithmVersion {get;init;}="";
    public InventoryAddress Address {get;init;}=new("","","");
    public HostSpecialOrderRewardAllocationEvidence[]? Allocations {get;init;}
}

/// <summary>既有始祖登记事件的特殊订单奖励载荷包络；顶层保留既有关键字段。</summary>
internal sealed record HostSpecialOrderRewardFounderEventEnvelope(
    string SpeciesId,
    InventoryAddress Address,
    int Quantity,
    string PhysicalFingerprint,
    HostSpecialOrderRewardEvidence? QuestReward);

/// <summary>特殊订单奖励来源类型、确定性批次键与随机源；不包含对象引用、槽位或系统时钟。</summary>
internal static class HostSpecialOrderRewardIdentity
{
    internal const string AlgorithmVersion="stardew.quest-founder.v1";
    internal const string SourceType="stardew.quest";
    internal const string InventoryAdapterId="stardew.inventory";
    internal const string BindingKey="StardewGenetics.Host/material";
    internal const string CarrierBindingKey="StardewGenetics.Host/inheritanceCarrier";

    internal static string? NormalizeSourceId(string? orderKey)=>
        HostFounderSourceIdentifier.IsValid(orderKey)?orderKey:null;

    internal static HostFounderSourceRequest BuildSourceRequest(string speciesId,string orderKey)=>
        new(speciesId,SourceType,NormalizeSourceId(orderKey));

    internal static string ComputeBatchKey(string saveId,string orderKey,int generationSeed,int rewardIndex,
        string speciesId,string qualifiedItemId,int quantity,string itemFingerprint)
    {
        if(string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(orderKey)||rewardIndex<0||
            string.IsNullOrWhiteSpace(speciesId)||string.IsNullOrWhiteSpace(qualifiedItemId)||
            quantity<=0||!IsHex64(itemFingerprint))
            throw new ArgumentException("Invalid special order reward batch key input.");
        string? sourceId=NormalizeSourceId(orderKey);
        return HostStableIdentity.Fingerprint("stardew.quest-batch.v1",AlgorithmVersion,saveId,
            orderKey,generationSeed.ToString(CultureInfo.InvariantCulture),
            rewardIndex.ToString(CultureInfo.InvariantCulture),speciesId,qualifiedItemId,
            quantity.ToString(CultureInfo.InvariantCulture),itemFingerprint,SourceType,
            sourceId==null?"generic":"id:"+sourceId);
    }

    internal static string ComputePhysicalFingerprint(string batchKey,string speciesId,
        string qualifiedItemId,int quantity,string itemFingerprint)
    {
        if(!IsHex64(batchKey)||string.IsNullOrWhiteSpace(speciesId)||
            string.IsNullOrWhiteSpace(qualifiedItemId)||quantity<=0||!IsHex64(itemFingerprint))
            throw new ArgumentException("Invalid special order reward physical fingerprint input.");
        return HostStableIdentity.Fingerprint("stardew.quest-offer.v1",AlgorithmVersion,batchKey,
            speciesId,qualifiedItemId,quantity.ToString(CultureInfo.InvariantCulture),itemFingerprint);
    }

    internal static Random CreateRandom(byte[] secret,string saveId,string batchKey)
    {
        if(secret==null||secret.Length<32)throw new ArgumentException("Invalid host secret.",nameof(secret));
        if(string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(batchKey))
            throw new ArgumentException("Invalid special order reward random input.");
        return new CalculationRandom(secret).Create(saveId,"quest-founder",batchKey,AlgorithmVersion);
    }

    internal static bool IsHex64(string? value)=>value is {Length:64}&&
        value.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F');

    /// <summary>
    /// 最终确认时核对匹配订单实例的领取状态：订单已移除视为已领取；实例仍存在时必须是已完成且
    /// 已清除本玩家领取标记。不同实例（不同 generationSeed）不受历史事务约束。
    /// </summary>
    internal static bool MatchesCommittedClaim(bool matchingOrderFound,bool orderComplete,bool claimPending)=>
        !matchingOrderFound||(orderComplete&&!claimPending);

    /// <summary>
    /// 回滚/未持久化尾项证明：必须证明原订单实例仍存在、仍已完成且仍保留本玩家领取资格；
    /// 订单不存在、被其他实例替换、未完成或领取标记缺失均无法证明前态，保持阻断。
    /// </summary>
    internal static bool MatchesBeforeClaim(bool matchingOrderFound,bool orderComplete,bool claimPending)=>
        matchingOrderFound&&orderComplete&&claimPending;
}

/// <summary>特殊订单奖励恢复证据编解码及严格校验；复用既有始祖登记事件载荷，不新增持久化字段。</summary>
internal static class HostSpecialOrderRewardEvidenceCodec
{
    internal const string EventType="core.material.founder.registered";
    internal const string RewardProperty="QuestReward";
    internal const string ShopProperty="ShopPurchase";
    internal const string ForageProperty="ForagePickup";
    internal const string MailProperty="MailAttachment";

    internal static string SerializeEvent(HostSpecialOrderRewardEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        return JsonSerializer.Serialize(new HostSpecialOrderRewardFounderEventEnvelope(evidence.SpeciesId,
            evidence.Address,evidence.Quantity,evidence.PhysicalFingerprint,evidence));
    }

    /// <summary>检测事件是否声明了特殊订单奖励证据；无法解析的 JSON 按可疑载荷处理以保持 fail-closed。</summary>
    internal static bool MentionsQuestReward(string? eventType,string? payload)
    {
        if(eventType!=EventType||payload==null)return false;
        try
        {
            using var document=JsonDocument.Parse(payload);
            return document.RootElement.ValueKind==JsonValueKind.Object&&
                document.RootElement.TryGetProperty(RewardProperty,out _);
        }
        catch(JsonException){return true;}
    }

    internal static bool MentionsQuestReward(IReadOnlyList<GeneticEventDraft>? events)=>
        events!=null&&events.Any(evt=>evt!=null&&MentionsQuestReward(evt.Type,evt.Payload));

    internal static bool TryParsePayload(string? payload,out HostSpecialOrderRewardEvidence? evidence)
    {
        evidence=null;
        if(string.IsNullOrWhiteSpace(payload))return false;
        try
        {
            using var document=JsonDocument.Parse(payload);
            if(document.RootElement.ValueKind!=JsonValueKind.Object||
                document.RootElement.TryGetProperty(ShopProperty,out _)||
                document.RootElement.TryGetProperty(ForageProperty,out _)||
                document.RootElement.TryGetProperty(MailProperty,out _)||
                !document.RootElement.TryGetProperty(RewardProperty,out var reward)||
                reward.ValueKind!=JsonValueKind.Object)return false;
            var envelope=JsonSerializer.Deserialize<HostSpecialOrderRewardFounderEventEnvelope>(payload);
            var parsed=envelope?.QuestReward;
            if(envelope==null||parsed==null||envelope.SpeciesId!=parsed.SpeciesId||
                envelope.Address!=parsed.Address||envelope.Quantity!=parsed.Quantity||
                envelope.PhysicalFingerprint!=parsed.PhysicalFingerprint)return false;
            evidence=parsed;
            return true;
        }
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        catch(InvalidOperationException){return false;}
    }

    /// <summary>从已冻结联合意图中读取并完整校验特殊订单奖励证据；非该渠道返回 false。</summary>
    internal static bool TryReadFromIntent(JointInventoryIntent? intent,
        out HostSpecialOrderRewardEvidence? evidence)
    {
        evidence=null;
        if(intent?.Core?.Events is not {Count:1} events||events[0] is not { } evt||
            evt.Type!=EventType||!TryParsePayload(evt.Payload,out var parsed)||parsed==null)
            return false;
        if(!MatchesIntent(parsed,intent))return false;
        evidence=parsed;
        return true;
    }

    /// <summary>校验证据与冻结 Core 事件、库存计划逐槽分配、物品指纹及数量算术完全一致。</summary>
    internal static bool MatchesIntent(HostSpecialOrderRewardEvidence? evidence,JointInventoryIntent? intent)
    {
        if(evidence==null||intent?.Core==null||intent.Inventory==null||
            intent.Core.Id!=intent.Inventory.TransactionId)return false;
        if(evidence.TransactionId!=intent.Core.Id||
            intent.Core.Events is not {Count:1} events||events[0] is not { } evt||
            evt.Type!=EventType||string.IsNullOrWhiteSpace(evt.Payload)||evt.SubjectId!=evidence.MaterialId)
            return false;
        if(!TryParsePayload(evt.Payload,out var parsed)||parsed==null||
            !string.Equals(JsonSerializer.Serialize(parsed),JsonSerializer.Serialize(evidence),StringComparison.Ordinal))
            return false;
        if(string.IsNullOrWhiteSpace(evidence.OrderKey)||evidence.RewardIndex<0||
            string.IsNullOrWhiteSpace(evidence.SpeciesId)||string.IsNullOrWhiteSpace(evidence.MaterialId)||
            string.IsNullOrWhiteSpace(evidence.QualifiedItemId)||
            !HostSpecialOrderRewardIdentity.IsHex64(evidence.ItemFingerprint)||
            !HostSpecialOrderRewardIdentity.IsHex64(evidence.PhysicalFingerprint)||
            !HostSpecialOrderRewardIdentity.IsHex64(evidence.BatchKey)||
            evidence.AlgorithmVersion!=HostSpecialOrderRewardIdentity.AlgorithmVersion||
            !IsCanonicalPlayerSlot(evidence.Address)||evidence.Quantity<=0)
            return false;
        try
        {
            if(evidence.PhysicalFingerprint!=HostSpecialOrderRewardIdentity.ComputePhysicalFingerprint(
                    evidence.BatchKey,evidence.SpeciesId,evidence.QualifiedItemId,evidence.Quantity,
                    evidence.ItemFingerprint))return false;
        }
        catch(ArgumentException){return false;}
        var plan=intent.Inventory;
        if(plan.AdapterId!=HostSpecialOrderRewardIdentity.InventoryAdapterId||
            plan.TransactionId!=intent.Core.Id||plan.Changes is not {Count:>0} changes)return false;
        if(evidence.Allocations==null||evidence.Allocations.Length==0||
            evidence.Allocations.Length!=changes.Count||evidence.Address!=evidence.Allocations[0].Address)
            return false;
        var allocations=evidence.Allocations;
        var addresses=new HashSet<InventoryAddress>();
        var baselineMaterials=new HashSet<string>(StringComparer.Ordinal);
        var outputMaterials=new HashSet<string>(StringComparer.Ordinal);
        long transferredTotal=0;
        int newSlots=0;
        for(int i=0;i<allocations.Length;i++)
        {
            var allocation=allocations[i];
            var change=changes[i];
            if(allocation==null||change==null||allocation.Address==null||
                !IsCanonicalPlayerSlot(allocation.Address)||!addresses.Add(allocation.Address)||
                change.Address!=allocation.Address||allocation.TransferredQuantity<=0||
                allocation.OutputQuantity<=0||string.IsNullOrWhiteSpace(allocation.OutputMaterialId)||
                !outputMaterials.Add(allocation.OutputMaterialId)||
                change.OutputQuality!=null||change.OutputFlowerColor!=null)
                return false;
            transferredTotal+=allocation.TransferredQuantity;
            if(transferredTotal>int.MaxValue)return false;
            if(allocation.Merge)
            {
                if(newSlots!=0||string.IsNullOrWhiteSpace(allocation.BaselineMaterialId)||
                    allocation.BaselineQuantity<=0||!baselineMaterials.Add(allocation.BaselineMaterialId)||
                    allocation.BaselineMaterialId==allocation.OutputMaterialId||
                    allocation.BaselineMaterialId==evidence.MaterialId||allocation.OutputMaterialId==evidence.MaterialId||
                    allocation.TransferredQuantity>int.MaxValue-allocation.BaselineQuantity||
                    allocation.OutputQuantity!=allocation.BaselineQuantity+allocation.TransferredQuantity||
                    change.Before is not { } before||change.After is not { } after||
                    before.Address!=change.Address||before.MaterialId!=allocation.BaselineMaterialId||
                    before.Quantity!=allocation.BaselineQuantity||after.Address!=change.Address||
                    after.MaterialId!=allocation.OutputMaterialId||after.Quantity!=allocation.OutputQuantity)
                    return false;
            }
            else
            {
                newSlots++;
                if(newSlots>1||i!=allocations.Length-1||
                    allocation.BaselineMaterialId!=null||allocation.BaselineQuantity!=0||
                    allocation.OutputMaterialId!=evidence.MaterialId||
                    allocation.OutputQuantity!=allocation.TransferredQuantity||change.Before!=null||
                    change.After is not { } after||after.Address!=change.Address||
                    after.MaterialId!=evidence.MaterialId||after.Quantity!=allocation.OutputQuantity)
                    return false;
            }
        }
        if(baselineMaterials.Overlaps(outputMaterials))return false;
        return transferredTotal==evidence.Quantity;
    }

    private static bool IsCanonicalPlayerSlot(InventoryAddress? address)
    {
        if(address==null||address.AdapterId!=HostSpecialOrderRewardIdentity.InventoryAdapterId||
            string.IsNullOrEmpty(address.ContainerId)||
            !address.ContainerId.StartsWith("player:",StringComparison.Ordinal))return false;
        if(!long.TryParse(address.ContainerId["player:".Length..],NumberStyles.Integer,
            CultureInfo.InvariantCulture,out _))return false;
        return int.TryParse(address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out int slot)&&
            slot>=0&&slot.ToString(CultureInfo.InvariantCulture)==address.SlotId;
    }
}

/// <summary>特殊订单对象奖励规划结果；不包含任何已执行的物理写入。</summary>
internal sealed class HostSpecialOrderRewardPlan
{
    internal HostSpecialOrderRewardStatus Status {get;init;}
    internal string? ErrorCode {get;init;}
    internal string SaveId {get;init;}="";
    internal string OrderKey {get;init;}="";
    internal int GenerationSeed {get;init;}
    internal int RewardIndex {get;init;}
    internal string? SourceId {get;init;}
    internal string SpeciesId {get;init;}="";
    internal string QualifiedItemId {get;init;}="";
    internal string? Population {get;init;}
    internal string BatchKey {get;init;}="";
    internal string PhysicalFingerprint {get;init;}="";
    internal string? MaterialId {get;init;}
    internal string? TransactionId {get;init;}
    internal string? TransactionFingerprint {get;init;}
    internal int Quantity {get;init;}
    internal long AbsoluteDay {get;init;}
    internal GeneticTime Time {get;init;}=new("",0);
    internal InventoryAddress? FirstAddress {get;init;}
    internal HostFounderSourceRequest? SourceRequest {get;init;}
    internal HostSpecialOrderRewardEvidence? Evidence {get;init;}
    internal IReadOnlyList<HostSpecialOrderRewardAllocationEvidence> Allocations {get;init;}=
        Array.Empty<HostSpecialOrderRewardAllocationEvidence>();
    internal GeneticInventorySnapshot? Baseline {get;init;}
    internal GeneticInventoryPlan? InventoryPlan {get;init;}
    internal PhysicalInventoryGuard? Guard {get;init;}
    internal PreparedTransaction? Prepared {get;init;}

    internal static HostSpecialOrderRewardPlan Rejected(string errorCode)=>new(){
        Status=HostSpecialOrderRewardStatus.Rejected,ErrorCode=errorCode};
}

/// <summary>
/// 特殊订单单项对象奖励生产规划器；预览与执行共用同一零写入流程。
/// 复用 B8.0-R 身份代次探测、X03 来源解析、A2 堆叠与 Core 合并契约及联合库存校验；
/// 仅接受单一确定性对象奖励，不修改 Core、背包或订单领取状态。
/// </summary>
internal static class HostSpecialOrderRewardPlanner
{
    private sealed record AllocationSkeleton(InventoryAddress Address,bool Merge,string? BaselineMaterialId,
        int BaselineQuantity,int TransferredQuantity);

    private sealed record MergeOperation(InventoryAddress Address,string TargetMaterialId,int TargetQuantity,
        int TransferredQuantity,string OutputMaterialId,string MixedFamilyId,string SourceEvent,string TargetEvent,
        string OutputEvent);

    /// <summary>
    /// 在任何写入前校验请求、种子映射、来源解析、容量与兼容堆叠，
    /// 使用稳定订单实例批次键确定性选种并冻结 Core 候选与联合库存计划。
    /// </summary>
    internal static HostSpecialOrderRewardPlan Prepare(GeneticsCore core,ICoreTransactionStore store,
        GeneticInventorySnapshot baseline,IReadOnlyList<ObservedInventorySlot> observations,byte[] secret,
        HostSpecialOrderRewardRequest request,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolveSource=null)
    {
        if(core==null||store==null||baseline==null||observations==null||secret==null||secret.Length<32||
            request==null)return HostSpecialOrderRewardPlan.Rejected("quest-invalid-request");
        if(!core.RulesFrozen||string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint)||
            !request.HostReady||!request.HostMainPlayer)
            return HostSpecialOrderRewardPlan.Rejected("quest-host-unavailable");
        if(string.IsNullOrWhiteSpace(request.SaveId)||request.AbsoluteDay<0||
            string.IsNullOrWhiteSpace(request.PlayerContainerId)||
            request.PlayerContainerId!="player:"+request.PlayerUniqueId.ToString(CultureInfo.InvariantCulture)||
            request.Time==null||request.Time.ClockId!="stardew:"+request.SaveId||request.Time.Tick<0)
            return HostSpecialOrderRewardPlan.Rejected("quest-invalid-request");
        if(string.IsNullOrWhiteSpace(request.OrderKey)||request.RewardIndex<0||
            string.IsNullOrWhiteSpace(request.QualifiedItemId))
            return HostSpecialOrderRewardPlan.Rejected("quest-invalid-request");
        if(request.Quantity<=0)return HostSpecialOrderRewardPlan.Rejected("quest-quantity-invalid");
        var view=request.ItemView;
        if(view==null||!view.Supported||view.RuntimeType!="StardewValley.Object"||
            !string.Equals(view.QualifiedItemId,request.QualifiedItemId,StringComparison.Ordinal)||
            view.Quality!=0||view.Color.HasValue||view.MaximumStackSize<=1||
            !string.IsNullOrEmpty(view.OrderData)||view.ModData==null||view.ModData.Count!=0)
            return HostSpecialOrderRewardPlan.Rejected("quest-item-unsupported");
        if(request.Quantity>view.MaximumStackSize)
            return HostSpecialOrderRewardPlan.Rejected("quest-quantity-invalid");
        if(request.Category!=-74)return HostSpecialOrderRewardPlan.Rejected("quest-seed-mapping-invalid");
        var itemMap=core.Bindings.Find("stardew",request.QualifiedItemId,MaterialRoles.Item);
        var seedMap=core.Bindings.Find("stardew",request.QualifiedItemId,MaterialRoles.Seed);
        string speciesId=seedMap?.SpeciesId??string.Empty;
        if(!HostFounderCandidateSelection.IsEligibleSeed(true,itemMap,seedMap,speciesId))
            return HostSpecialOrderRewardPlan.Rejected("quest-seed-mapping-invalid");
        if(!core.Definitions.TryGetSpecies(speciesId,out var species)||species==null)
            return HostSpecialOrderRewardPlan.Rejected("quest-species-unknown");
        var snapshot=store.Read();
        if(snapshot==null||snapshot.SaveId!=request.SaveId)
            return HostSpecialOrderRewardPlan.Rejected("quest-save-unavailable");
        CoreSaveState? Restore(CoreSaveSnapshot value)=>
            core.TryRestoreSave(request.SaveId,value,out var restored)?restored:null;
        var current=Restore(snapshot);
        if(current==null)return HostSpecialOrderRewardPlan.Rejected("quest-save-unavailable");
        if(!GeneticInventoryValidation.Valid(baseline)||
            baseline.AdapterId!=HostSpecialOrderRewardIdentity.InventoryAdapterId)
            return HostSpecialOrderRewardPlan.Rejected("quest-inventory-plan-rejected");
        if(!TryOrderInventorySlots(request,baseline,out var orderedSlots)||orderedSlots==null)
            return HostSpecialOrderRewardPlan.Rejected("quest-inventory-plan-rejected");

        string itemFingerprint=HostStackContract.ComputeFingerprint(view,true);
        if(string.IsNullOrWhiteSpace(itemFingerprint))
            return HostSpecialOrderRewardPlan.Rejected("quest-item-unsupported");
        string batchKey=HostSpecialOrderRewardIdentity.ComputeBatchKey(request.SaveId,request.OrderKey,
            request.GenerationSeed,request.RewardIndex,speciesId,request.QualifiedItemId,request.Quantity,
            itemFingerprint);
        string physicalFingerprint=HostSpecialOrderRewardIdentity.ComputePhysicalFingerprint(batchKey,
            speciesId,request.QualifiedItemId,request.Quantity,itemFingerprint);
        var sourceRequest=HostSpecialOrderRewardIdentity.BuildSourceRequest(speciesId,request.OrderKey);
        HostFounderSourceResolution? cachedResolution=null;
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? cachedResolver=null;
        if(resolveSource!=null)
        {
            HostFounderSourceResolution Cached(HostFounderSourceRequest source)
            {
                cachedResolution??=resolveSource(source);
                return cachedResolution;
            }
            cachedResolver=Cached;
        }
        if(!HostFounderCandidateSelection.TryResolveInitializationPopulation(species,null,sourceRequest,
            cachedResolver,out string? population,out string? resolutionError))
            return HostSpecialOrderRewardPlan.Rejected(resolutionError!);

        var selectionRandom=HostSpecialOrderRewardIdentity.CreateRandom(secret,request.SaveId,batchKey);
        var selected=core.InitialMaterials.Select(speciesId,selectionRandom,null,population);
        if(selected==null)return HostSpecialOrderRewardPlan.Rejected("quest-core-prepare-failed");
        Func<GeneticRecord,bool> founderPredicate=candidate=>
            candidate.Material.Identity.SpeciesId==selected.Material.Identity.SpeciesId&&
            candidate.Material.Genes.Count==selected.Material.Genes.Count&&
            candidate.Material.Genes.All(pair=>
                selected.Material.Genes.TryGetValue(pair.Key,out var alleles)&&
                pair.Value.SequenceEqual(alleles));

        var skeletons=new List<AllocationSkeleton>();
        int remaining=request.Quantity;
        foreach(var slot in orderedSlots)
        {
            if(remaining<=0)break;
            if(slot.Empty||slot.MaterialId==null||!slot.RuntimeStackCompatible)continue;
            int capacity=slot.MaximumStackSize-slot.Quantity;
            if(capacity<=0)continue;
            var baselineSlot=baseline.Slots.SingleOrDefault(candidate=>candidate.Address==slot.Address);
            var tracked=current.Lifecycle.Find(slot.MaterialId);
            if(baselineSlot==null||tracked==null||tracked.State!="core.active"||
                tracked.Quantity!=slot.Quantity||tracked.BiologicalStatus!=BiologicalStatus.Unknown||
                tracked.UpdatedAt.ClockId!=request.Time.ClockId||tracked.UpdatedAt.Tick>request.Time.Tick||
                tracked.Record.MaterialId!=slot.MaterialId||
                tracked.Record.Material.Kind!=GeneticMaterialKind.Individual)continue;
            var mergeCheck=core.Merge.Prepare(selected,tracked.Record,MergePolicy.SameGenotype,"quest-merge-check");
            if(!mergeCheck.Allowed||mergeCheck.Material==null)continue;
            int take=Math.Min(remaining,capacity);
            if(take<=0)continue;
            skeletons.Add(new(slot.Address,true,slot.MaterialId,slot.Quantity,take));
            remaining-=take;
        }
        if(remaining>0)
        {
            foreach(var slot in orderedSlots)
            {
                if(!slot.Empty||slot.MaximumStackSize<remaining)continue;
                skeletons.Add(new(slot.Address,false,null,0,remaining));
                remaining=0;
                break;
            }
        }
        int actualQuantity=skeletons.Sum(item=>item.TransferredQuantity);
        if(actualQuantity<=0||skeletons.Count==0||remaining>0||actualQuantity!=request.Quantity)
            return HostSpecialOrderRewardPlan.Rejected("quest-inventory-full");

        var firstAddress=skeletons[0].Address;
        var initialization=HostFounderBootstrapPlanner.Plan(secret,request.SaveId,
            core.EffectiveRuleFingerprint!,firstAddress,speciesId,physicalFingerprint,actualQuantity,
            null,sourceRequest,species,cachedResolver,current.Lifecycle.Find,
            current.Lifecycle.FindCarrier,store.Find);
        if(initialization.Status!=HostFounderPlanStatus.Prepared)
            return HostSpecialOrderRewardPlan.Rejected(initialization.ErrorCode??"quest-founder-plan-rejected");
        if(!string.Equals(initialization.Population,population,StringComparison.Ordinal))
            return HostSpecialOrderRewardPlan.Rejected("quest-founder-plan-rejected");
        string materialId=initialization.MaterialId!;
        string transactionId=initialization.TransactionId!;
        string transactionFingerprint=initialization.Fingerprint!;
        if(current.Lifecycle.Find(materialId)!=null||current.Lifecycle.FindCarrier(materialId)!=null||
            store.Find(transactionId)!=null)
            return HostSpecialOrderRewardPlan.Rejected("quest-founder-identity-conflict");

        var allocations=new List<HostSpecialOrderRewardAllocationEvidence>(skeletons.Count);
        var mergeOperations=new List<MergeOperation>();
        int leftoverQuantity=0;
        for(int i=0;i<skeletons.Count;i++)
        {
            var skeleton=skeletons[i];
            if(skeleton.Merge)
            {
                string sequence=i.ToString(CultureInfo.InvariantCulture);
                string outputId=HostStableIdentity.Derive(secret,"quest-merge-material",transactionId,
                    skeleton.Address.ContainerId,skeleton.Address.SlotId,skeleton.BaselineMaterialId!,sequence);
                if(outputId==materialId||outputId==skeleton.BaselineMaterialId||
                    current.Lifecycle.Find(outputId)!=null||current.Lifecycle.FindCarrier(outputId)!=null||
                    allocations.Any(item=>item.OutputMaterialId==outputId))
                    return HostSpecialOrderRewardPlan.Rejected("quest-founder-identity-conflict");
                int outputQuantity=checked(skeleton.BaselineQuantity+skeleton.TransferredQuantity);
                string mixedFamilyId=HostStableIdentity.Derive(secret,"quest-merge-family",outputId);
                string sourceEvent=HostStableIdentity.Derive(secret,"quest-merge-event",outputId,"source");
                string targetEvent=HostStableIdentity.Derive(secret,"quest-merge-event",outputId,"target");
                string outputEvent=HostStableIdentity.Derive(secret,"quest-merge-event",outputId,"output");
                mergeOperations.Add(new(skeleton.Address,skeleton.BaselineMaterialId!,skeleton.BaselineQuantity,
                    skeleton.TransferredQuantity,outputId,mixedFamilyId,sourceEvent,targetEvent,outputEvent));
                allocations.Add(new HostSpecialOrderRewardAllocationEvidence
                {
                    Address=skeleton.Address,Merge=true,BaselineMaterialId=skeleton.BaselineMaterialId,
                    BaselineQuantity=skeleton.BaselineQuantity,OutputMaterialId=outputId,
                    OutputQuantity=outputQuantity,TransferredQuantity=skeleton.TransferredQuantity
                });
            }
            else
            {
                leftoverQuantity=checked(leftoverQuantity+skeleton.TransferredQuantity);
                allocations.Add(new HostSpecialOrderRewardAllocationEvidence
                {
                    Address=skeleton.Address,Merge=false,BaselineMaterialId=null,BaselineQuantity=0,
                    OutputMaterialId=materialId,OutputQuantity=skeleton.TransferredQuantity,
                    TransferredQuantity=skeleton.TransferredQuantity
                });
            }
        }
        if(allocations.Sum(item=>(long)item.TransferredQuantity)!=actualQuantity)
            return HostSpecialOrderRewardPlan.Rejected("quest-inventory-plan-rejected");

        var evidence=new HostSpecialOrderRewardEvidence
        {
            TransactionId=transactionId,OrderKey=request.OrderKey,GenerationSeed=request.GenerationSeed,
            RewardIndex=request.RewardIndex,SpeciesId=speciesId,MaterialId=materialId,
            QualifiedItemId=request.QualifiedItemId,ItemFingerprint=itemFingerprint,
            PhysicalFingerprint=physicalFingerprint,Quantity=actualQuantity,BatchKey=batchKey,
            AlgorithmVersion=HostSpecialOrderRewardIdentity.AlgorithmVersion,Address=allocations[0].Address,
            Allocations=allocations.ToArray()
        };
        var changes=new List<InventorySlotChange>(allocations.Count);
        foreach(var allocation in allocations)
        {
            if(allocation.Merge)
            {
                changes.Add(new InventorySlotChange(allocation.Address,
                    new GeneticInventorySlot(allocation.Address,allocation.BaselineMaterialId!,allocation.BaselineQuantity),
                    new GeneticInventorySlot(allocation.Address,allocation.OutputMaterialId,allocation.OutputQuantity)));
            }
            else
            {
                changes.Add(new InventorySlotChange(allocation.Address,null,
                    new GeneticInventorySlot(allocation.Address,allocation.OutputMaterialId,allocation.OutputQuantity)));
            }
        }
        var inventoryPlan=new GeneticInventoryPlan(transactionId,baseline.AdapterId,baseline.Revision,
            Array.AsReadOnly(changes.ToArray()));
        if(!GeneticInventoryValidation.TryProject(baseline,inventoryPlan,out _))
            return HostSpecialOrderRewardPlan.Rejected("quest-inventory-plan-rejected");
        var guard=PhysicalInventoryGuard.ForPlan(baseline,inventoryPlan,observations);
        if(guard==null)return HostSpecialOrderRewardPlan.Rejected("quest-inventory-plan-rejected");
        string nodeId=HostStableIdentity.Derive(secret,"founder-node",materialId);
        string familyId=HostStableIdentity.Derive(secret,"founder-family",materialId);
        string eventId=HostStableIdentity.Derive(secret,"founder-event",materialId);
        string payload=HostSpecialOrderRewardEvidenceCodec.SerializeEvent(evidence);
        var creationRandom=HostSpecialOrderRewardIdentity.CreateRandom(secret,request.SaveId,batchKey);
        var preparedResult=new CoreTransactions(store,Restore).Prepare(transactionId,transactionFingerprint,
            snapshot.Revision,state=>
            {
                try
                {
                    var founder=core.InitialMaterials.CreateTrackedFounder(state,speciesId,materialId,
                        actualQuantity,request.Time,eventId,nodeId,familyId,creationRandom,population,
                        HistoryLevel.Basic,founderPredicate);
                    if(founder.Material.Kind!=GeneticMaterialKind.Individual||
                        founder.Material.Identity.SpeciesId!=speciesId)return false;
                    foreach(var operation in mergeOperations)
                    {
                        var merged=state.Lifecycle.MergeBatches(materialId,operation.TargetMaterialId,
                            operation.OutputMaterialId,operation.TransferredQuantity,core.Merge,
                            MergePolicy.SameGenotype,request.Time,operation.SourceEvent,operation.TargetEvent,
                            operation.OutputEvent,operation.MixedFamilyId);
                        if(merged==null)return false;
                    }
                    var found=state.Lifecycle.Find(materialId);
                    if(leftoverQuantity>0)
                        return found!=null&&found.State=="core.active"&&found.Quantity==leftoverQuantity;
                    return found!=null&&found.State=="core.consumed";
                }
                catch(ArgumentException){return false;}
                catch(InvalidOperationException){return false;}
                catch(OverflowException){return false;}
            },out var prepared,new[]{new GeneticEventDraft(
                HostSpecialOrderRewardEvidenceCodec.EventType,materialId,payload)});
        if(preparedResult.Status!=TransactionStatus.Prepared||prepared==null)
            return HostSpecialOrderRewardPlan.Rejected(preparedResult.Status is TransactionStatus.Reused or TransactionStatus.Conflict
                ?"quest-transaction-conflict":"quest-core-prepare-failed");
        var intent=new JointInventoryIntent(prepared,inventoryPlan);
        if(!HostSpecialOrderRewardEvidenceCodec.MatchesIntent(evidence,intent))
            return HostSpecialOrderRewardPlan.Rejected("quest-evidence-invalid");
        if(!InventoryTransactionValidation.TryValidate(snapshot,prepared,baseline,inventoryPlan,Restore,out _))
            return HostSpecialOrderRewardPlan.Rejected("quest-joint-validation-rejected");
        return new HostSpecialOrderRewardPlan
        {
            Status=HostSpecialOrderRewardStatus.Prepared,SaveId=request.SaveId,OrderKey=request.OrderKey,
            GenerationSeed=request.GenerationSeed,RewardIndex=request.RewardIndex,
            SourceId=sourceRequest.SourceId,SpeciesId=speciesId,QualifiedItemId=request.QualifiedItemId,
            Population=population,BatchKey=batchKey,PhysicalFingerprint=physicalFingerprint,
            MaterialId=materialId,TransactionId=transactionId,TransactionFingerprint=transactionFingerprint,
            Quantity=actualQuantity,AbsoluteDay=request.AbsoluteDay,Time=request.Time,
            FirstAddress=firstAddress,SourceRequest=sourceRequest,Evidence=evidence,
            Allocations=Array.AsReadOnly(allocations.ToArray()),Baseline=baseline,
            InventoryPlan=inventoryPlan,Guard=guard,Prepared=prepared
        };
    }

    private static bool TryOrderInventorySlots(HostSpecialOrderRewardRequest request,
        GeneticInventorySnapshot baseline,out List<HostSpecialOrderRewardInventorySlot>? ordered)
    {
        ordered=null;
        if(request.InventorySlots==null||request.InventorySlotCount<=0||
            request.InventorySlots.Count!=request.InventorySlotCount)return false;
        var byIndex=new HostSpecialOrderRewardInventorySlot?[request.InventorySlotCount];
        foreach(var slot in request.InventorySlots)
        {
            if(slot==null||slot.Address==null||slot.Address.AdapterId!=HostSpecialOrderRewardIdentity.InventoryAdapterId||
                slot.Address.ContainerId!=request.PlayerContainerId||
                !int.TryParse(slot.Address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out int index)||
                index<0||index>=request.InventorySlotCount||
                slot.Address.SlotId!=index.ToString(CultureInfo.InvariantCulture)||byIndex[index]!=null||
                slot.MaximumStackSize<=0)return false;
            var baselineSlot=baseline.Slots.SingleOrDefault(candidate=>candidate.Address==slot.Address);
            if(slot.Empty)
            {
                if(slot.MaterialId!=null||slot.Quantity!=0||slot.RuntimeStackCompatible||baselineSlot!=null)
                    return false;
            }
            else if(slot.MaterialId!=null)
            {
                if(slot.Quantity<=0||slot.Quantity>slot.MaximumStackSize||baselineSlot==null||
                    baselineSlot.MaterialId!=slot.MaterialId||baselineSlot.Quantity!=slot.Quantity)return false;
            }
            else if(slot.Quantity!=0||slot.RuntimeStackCompatible||baselineSlot!=null)
                return false;
            byIndex[index]=slot;
        }
        ordered=new List<HostSpecialOrderRewardInventorySlot>(request.InventorySlotCount);
        for(int index=0;index<request.InventorySlotCount;index++)
        {
            if(byIndex[index]==null)return false;
            ordered.Add(byIndex[index]!);
        }
        return true;
    }
}
