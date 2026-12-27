using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>Host/核心无关的稳定物品 ModData 键；与旧材料绑定及新遗传承载物绑定保持一致</summary>
internal static class HostEngineeringKeys
{
    internal const string MaterialBinding=HostStackContract.MaterialBindingKey;
    internal const string CarrierBinding=HostStackContract.CarrierBindingKey;
}

/// <summary>B6.2 即时工程稳定错误代码；所有预览/执行失败均不产生部分资源或身份变化</summary>
public static class HostEngineeringErrors
{
    public const string InvalidRequest="host.engineering.invalid_request";
    public const string InvalidState="host.engineering.invalid_state";
    public const string InventoryInvalid="host.engineering.inventory_invalid";
    public const string SourceChanged="host.engineering.source_changed";
    public const string TargetChanged="host.engineering.target_changed";
    public const string RoleInvalid="host.engineering.role_invalid";
    public const string CarrierChanged="host.engineering.carrier_changed";
    public const string CarrierInsufficient="host.engineering.carrier_insufficient";
    public const string BlankCarrierInsufficient="host.engineering.blank_carrier_insufficient";
    public const string InvalidStackBinding="host.engineering.invalid_stack_binding";
    public const string ContainerUnsupported="host.engineering.container_unsupported";
    public const string ContainerForbidden="host.engineering.container_forbidden";
    public const string ContainerUnavailable="host.engineering.container_unavailable";
    public const string TargetInvalid="host.engineering.target_invalid";
    public const string NoOutputSpace="host.engineering.no_output_space";
    public const string GoldInsufficient="host.engineering.gold_insufficient";
    public const string Locked="host.engineering.locked";
    public const string FeePolicyUnavailable="host.engineering.policy_unavailable";
    public const string PlanChanged="host.engineering.plan_changed";
    public const string RequestConflict="host.request.conflict";
    public const string StaleRevision="host.engineering.stale_revision";
    public const string TransactionRejected="host.engineering.transaction_rejected";
    public const string PreviewStale="host.engineering.preview_stale";
    public const string Internal="host.engineering.internal";
}

/// <summary>工程容器与槽位的规范地址解析；不接受其他玩家、共享、冰箱、特殊或自动化容器</summary>
internal static class HostEngineeringAddress
{
    internal const string AdapterId="stardew.inventory";
    internal const string PlayerPublic="player";
    internal const string GeneBankPublic="gene-bank";
    internal const string GeneBankInternal="gene-bank";

    internal static bool TryNormalizeRequestContainer(string? value,string playerContainerId,out string publicId)
    {
        publicId=string.Empty;
        if(string.IsNullOrWhiteSpace(value))return false;
        if(value==PlayerPublic||value==playerContainerId)
        {
            publicId=PlayerPublic;
            return true;
        }
        if(value==GeneBankPublic)
        {
            publicId=GeneBankPublic;
            return true;
        }
        if(value.StartsWith("chest:",StringComparison.Ordinal)&&
            TryParseChestContainer(value,out string location,out int x,out int y))
        {
            publicId=HostInventoryAddressEvidence.ChestSlot(location,x,y,0).ContainerId;
            return true;
        }
        return false;
    }

    internal static bool TryParseChestContainer(string? value,out string location,out int x,out int y)
    {
        location=string.Empty;x=y=0;
        if(string.IsNullOrWhiteSpace(value)||!value.StartsWith("chest:",StringComparison.Ordinal))return false;
        var parts=value.Split(':');
        if(parts.Length!=3)return false;
        var tile=parts[2].Split(',');
        if(tile.Length!=2||
            !int.TryParse(tile[0],NumberStyles.None,CultureInfo.InvariantCulture,out x)||
            !int.TryParse(tile[1],NumberStyles.None,CultureInfo.InvariantCulture,out y))return false;
        try
        {
            location=Uri.UnescapeDataString(parts[1]);
            if(string.IsNullOrWhiteSpace(location))return false;
            string canonical=HostInventoryAddressEvidence.ChestSlot(location,x,y,0).ContainerId;
            return canonical==value;
        }
        catch{return false;}
    }

    internal static string SlotText(int index)=>index.ToString(CultureInfo.InvariantCulture);

    internal static bool TryParseSlotIndex(string? slot,out int index)
    {
        index=-1;
        return !string.IsNullOrWhiteSpace(slot)&&
            int.TryParse(slot,NumberStyles.None,CultureInfo.InvariantCulture,out index)&&
            index>=0&&SlotText(index)==slot;
    }

    internal static InventoryAddress Physical(string internalContainerId,int index)=>
        new(AdapterId,internalContainerId,SlotText(index));

    internal static InventoryAddress GeneBank(string recordId)=>HostGeneBankAddress.Create(recordId);
}

internal enum HostEngineeringContainerKind { Player, GeneBank, Chest }

internal sealed record HostEngineeringContainerMeta(
    string PublicId,
    string InternalContainerId,
    HostEngineeringContainerKind Kind,
    int Capacity,
    string? Location=null,
    int X=-1,
    int Y=-1);

internal enum HostEngineeringTrackedKind { Material, Carrier }

internal sealed record HostEngineeringSlotData(
    InventoryAddress Address,
    bool Exists,
    bool Empty,
    string? ItemId=null,
    int Quantity=0,
    int MaximumStack=0,
    int Quality=0,
    HostGeneBankColor? Color=null,
    IReadOnlyList<KeyValuePair<string,string>>? ModData=null,
    string? Fingerprint=null,
    string? BindingRaw=null,
    string? CarrierBindingRaw=null,
    string? TrackedId=null,
    HostEngineeringTrackedKind? TrackedKind=null,
    string? SpeciesId=null,
    GeneticMaterialKind? MaterialKind=null,
    string? CarrierDefinitionId=null,
    bool IsBlankCarrier=false,
    bool Invalid=false)
{
    internal IReadOnlyList<KeyValuePair<string,string>> Data=>ModData??Array.Empty<KeyValuePair<string,string>>();

    internal ObservedInventorySlot? Observation()
    {
        if(Empty||Invalid||TrackedKind==null||string.IsNullOrWhiteSpace(TrackedId))return null;
        if(TrackedKind==HostEngineeringTrackedKind.Material)
            return new ObservedInventorySlot(Address,BindingRaw,Quantity,SpeciesId,MaterialKind,Fingerprint,
                RequireSpeciesMapping:true);
        return new ObservedInventorySlot(Address,null,Quantity,PhysicalFingerprint:Fingerprint,
            RequireSpeciesMapping:false)
        {
            InheritanceCarrierBinding=CarrierBindingRaw,
            CarrierResourceId=ItemId
        };
    }

    internal HostGeneBankTemplate? Template()
    {
        if(Empty||Invalid||string.IsNullOrWhiteSpace(ItemId))return null;
        return new HostGeneBankTemplate(ItemId!,Quality,Color,
            Data.Where(p=>p.Key!=HostEngineeringKeys.MaterialBinding&&p.Key!=HostEngineeringKeys.CarrierBinding));
    }
}

internal sealed record HostEngineeringInventoryView(
    long Revision,
    IReadOnlyList<HostEngineeringContainerMeta> Containers,
    IReadOnlyList<HostEngineeringSlotData> Slots)
{
    internal HostEngineeringContainerMeta? FindContainer(string? publicId)=>
        Containers.FirstOrDefault(c=>c.PublicId==publicId);

    internal HostEngineeringSlotData? FindSlot(InventoryAddress address)=>
        Slots.FirstOrDefault(s=>s.Address==address);

    internal HostEngineeringSlotData? FindSlot(string publicId,string slot)
    {
        var container=FindContainer(publicId);
        if(container==null)return null;
        if(container.Kind==HostEngineeringContainerKind.GeneBank)
            return FindSlot(HostEngineeringAddress.GeneBank(slot));
        if(!HostEngineeringAddress.TryParseSlotIndex(slot,out int index)||index>=container.Capacity)
            return null;
        return FindSlot(HostEngineeringAddress.Physical(container.InternalContainerId,index));
    }

    internal IReadOnlyList<HostEngineeringSlotData> ContainerSlots(string publicId)
    {
        var container=FindContainer(publicId);
        if(container==null)return Array.Empty<HostEngineeringSlotData>();
        return Slots.Where(s=>s.Address.ContainerId==container.InternalContainerId)
            .OrderBy(s=>s.Address.SlotId,StringComparer.Ordinal).ToArray();
    }

    internal GeneticInventorySnapshot Snapshot()
    {
        var slots=new List<GeneticInventorySlot>();
        foreach(var slot in Slots)
        {
            if(slot==null||slot.Empty||slot.Invalid||slot.TrackedKind==null||
                string.IsNullOrWhiteSpace(slot.TrackedId))continue;
            slots.Add(new GeneticInventorySlot(slot.Address,slot.TrackedId!,slot.Quantity));
        }
        var ordered=slots.OrderBy(s=>s.Address.ContainerId,StringComparer.Ordinal)
            .ThenBy(s=>s.Address.SlotId,StringComparer.Ordinal).ToArray();
        return new GeneticInventorySnapshot(HostEngineeringAddress.AdapterId,Revision,ordered);
    }

    internal IReadOnlyList<ObservedInventorySlot> Observations()
    {
        var list=new List<ObservedInventorySlot>();
        foreach(var slot in Slots)
            if(slot?.Observation() is { } observation)list.Add(observation);
        return list.AsReadOnly();
    }

    internal string ComputeHash()
    {
        var normalized=new
        {
            Containers=Containers.OrderBy(c=>c.PublicId,StringComparer.Ordinal).Select(c=>new
            {
                c.PublicId,c.InternalContainerId,c.Kind,c.Capacity,c.Location,c.X,c.Y
            }).ToArray(),
            Slots=Slots.OrderBy(s=>s.Address.ContainerId,StringComparer.Ordinal)
                .ThenBy(s=>s.Address.SlotId,StringComparer.Ordinal).Select(s=>new
                {
                    s.Address.ContainerId,s.Address.SlotId,s.Exists,s.Empty,s.ItemId,s.Quantity,
                    s.MaximumStack,s.Quality,
                    Color=s.Color==null?null:new[]{s.Color.Red,s.Color.Green,s.Color.Blue,s.Color.Alpha},
                    ModData=s.Data.OrderBy(p=>p.Key,StringComparer.Ordinal)
                        .Select(p=>new[]{p.Key,p.Value}).ToArray(),
                    s.Fingerprint,s.BindingRaw,s.CarrierBindingRaw,s.TrackedId,s.TrackedKind,
                    s.SpeciesId,s.MaterialKind,s.CarrierDefinitionId,s.IsBlankCarrier,s.Invalid
                }).ToArray()
        };
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(normalized)));
    }
}

internal sealed record HostEngineeringEnvironment(
    long PlayerId,
    long GameDay,
    int TimeOfDay,
    string? Season,
    string? EquipmentId=null);

internal sealed record HostEngineeringPlainChange(
    InventoryAddress Address,
    string ItemId,
    int BeforeQuantity,
    int AfterQuantity,
    string? BeforeFingerprint,
    string? AfterFingerprint);

internal enum HostEngineeringPhysicalWriteKind { Remove, ReduceQuantity, CreateResult }

internal sealed record HostEngineeringPhysicalWrite(
    InventoryAddress Address,
    string PublicContainer,
    int SlotIndex,
    HostEngineeringPhysicalWriteKind Kind,
    string? ExpectedItemId,
    int ExpectedQuantity,
    string? ExpectedFingerprint,
    string? ExpectedBindingRaw,
    string? ExpectedCarrierBindingRaw,
    int AfterQuantity,
    string? AfterItemId,
    HostGeneBankTemplate? AfterTemplate,
    bool AfterCarrier,
    string? AfterTrackedId,
    string? AfterCarrierResourceId)
{
    /// <summary>新建产物所对应的遗传材料类型；旧工程默认个体，完整配子工程可指定配子。</summary>
    internal GeneticMaterialKind AfterKind {get;init;} = GeneticMaterialKind.Individual;
}

internal sealed record HostEngineeringResultDetails(
    string Kind,
    string SpeciesId,
    int? Ploidy,
    string? DefinitionId,
    string? ResourceId,
    string? LocusId,
    string? AlleleId,
    IReadOnlyList<HostEngineeringChangePreview> Changes)
{
    internal IReadOnlyDictionary<int,int>? Chromosomes {get;init;}
    internal IReadOnlyDictionary<string,IReadOnlyList<string>>? Genes {get;init;}
    internal IReadOnlyDictionary<string,IReadOnlyList<int>>? CopyIndices {get;init;}
}

/// <summary>工程联合事务事件载荷；用于恢复日志/回执白名单校验与持久幂等重放结果读取</summary>
internal sealed record HostEngineeringEventPayload(
    string Kind,
    string RulesRevision,
    string RequestId,
    string RequestFingerprint,
    string SourceId,
    string ResultId,
    string ResultKind,
    string ResultItemId,
    string? ResultSpeciesId,
    string? ResultDefinitionId,
    string TraceId,
    int BlankConsumed,
    IReadOnlyList<HostEngineeringCarrierConsumptionPayload> CarrierConsumptions,
    IReadOnlyList<HostEngineeringPlainChange> BlankChanges,
    int GoldBaseCost,
    int ModificationSurcharge,
    int GoldCost,
    int MoneyBefore,
    int MoneyAfter,
    GeneticInventoryPlan Plan,
    GeneticTime Time,
    string PlanToken="");

internal sealed record HostEngineeringCarrierConsumptionPayload(string CarrierMaterialId,int Quantity);

internal sealed class HostEngineeringPlan
{
    internal bool Prepared {get;init;}
    internal bool Blocked {get;init;}
    internal bool Unlocked {get;init;}=true;
    internal IReadOnlyList<string> FailedUnlocks {get;init;}=Array.Empty<string>();
    internal string? ErrorCode {get;init;}
    internal string? CoreErrorCode {get;init;}
    internal HostEngineeringOperation? Operation {get;init;}
    internal long CoreRevision {get;init;}
    internal GeneticInventorySnapshot? Baseline {get;init;}
    internal GeneticInventorySnapshot? Projected {get;init;}
    internal GeneticInventoryPlan? Inventory {get;init;}
    internal PreparedTransaction? Core {get;init;}
    internal Func<CoreSaveState,bool>? ApplyCore {get;init;}
    internal IReadOnlyList<GeneticEventDraft> Events {get;init;}=Array.Empty<GeneticEventDraft>();
    internal string TransactionId {get;init;}=string.Empty;
    internal string TransactionFingerprint {get;init;}=string.Empty;
    internal string RequestFingerprint {get;init;}=string.Empty;
    internal string PlanToken {get;init;}=string.Empty;
    internal string? ResultId {get;init;}
    internal string? ResultKind {get;init;}
    internal string? ResultItemId {get;init;}
    internal string? ResultSpeciesId {get;init;}
    internal string? TraceId {get;init;}
    internal string? EventPayloadJson {get;init;}=string.Empty;
    internal HostEngineeringResultDetails? ResultDetails {get;init;}
    internal HostEngineeringSlotRef? Target {get;init;}
    internal HostEngineeringFeeQuote? Fee {get;init;}
    internal int SourceMaterialCost {get;init;}
    internal int BlankCarrierCost {get;init;}
    internal int LoadedCarrierCost {get;init;}
    internal int MoneyBefore {get;init;}
    internal int MoneyAfter {get;init;}
    internal GeneticTime? Time {get;init;}
    internal IReadOnlyList<HostEngineeringPlainChange> PlainChanges {get;init;}=Array.Empty<HostEngineeringPlainChange>();
    internal IReadOnlyList<HostEngineeringPhysicalWrite> PhysicalWrites {get;init;}=Array.Empty<HostEngineeringPhysicalWrite>();
    internal IReadOnlyList<HostEngineeringCarrierConsumptionPayload> CarrierConsumptions {get;init;}=Array.Empty<HostEngineeringCarrierConsumptionPayload>();
    internal HostGeneBankState? BeforeBank {get;init;}
    internal HostGeneBankState? AfterBank {get;init;}
    internal int BankRevision {get;init;}
    internal bool BankChanged {get;init;}
    internal int AfterBankRevision {get;init;}
    internal HostEngineeringInventoryView? BeforeView {get;init;}
    internal HostEngineeringInventoryView? AfterView {get;init;}
    internal HostEngineeringRequest? Request {get;init;}
    internal HostEngineeringPhenotypePrediction? PhenotypePrediction {get;init;}
    internal HostGametePlanDetails? Gamete {get;init;}
    internal HostGeneBankState? Bank=>BeforeBank;
}



/// <summary>预览遗传结果字段可见性过滤；隐藏字段返回 null，避免调用方误判未生成身份</summary>
internal static class HostEngineeringPreviewProjection
{
    internal static HostEngineeringResultPreview? FilterResult(HostEngineeringResultDetails? details,
        HostEngineeringInfoVisibility visibility)
    {
        if(details==null)return null;
        bool full=visibility==HostEngineeringInfoVisibility.Full;
        var preview=visibility switch
        {
            HostEngineeringInfoVisibility.SpeciesOnly=>new HostEngineeringResultPreview(
                details.Kind,details.SpeciesId),
            HostEngineeringInfoVisibility.NoAlleleDetails=>new HostEngineeringResultPreview(
                details.Kind,details.SpeciesId,details.Ploidy,details.DefinitionId,details.ResourceId),
            _=>new HostEngineeringResultPreview(details.Kind,details.SpeciesId,details.Ploidy,
                details.DefinitionId,details.ResourceId,details.Changes,details.LocusId,details.AlleleId)
        };
        return preview with
        {
            Chromosomes=full?details.Chromosomes:null,
            Genes=full?details.Genes:visibility==HostEngineeringInfoVisibility.NoChromosomeStructure
                ?CanonicalGenes(details.Genes):null,
            CopyIndices=full?details.CopyIndices:null
        };
    }

    /// <summary>Normal 只暴露实际等位基因多重集合：逐位点独立排序，顺序不再对应真实相位/连锁。</summary>
    private static IReadOnlyDictionary<string,IReadOnlyList<string>>? CanonicalGenes(
        IReadOnlyDictionary<string,IReadOnlyList<string>>? source)
    {
        if(source==null)return null;
        return new Dictionary<string,IReadOnlyList<string>>(source.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .ToDictionary(pair=>pair.Key,pair=>(IReadOnlyList<string>)Array.AsReadOnly(
                pair.Value.OrderBy(allele=>allele,StringComparer.Ordinal).ToArray()),StringComparer.Ordinal));
    }
}

/// <summary>执行前校验调用方引用的预览费用/计划凭证；任何不一致拒绝旧计划并要求重新预览</summary>
internal static class HostEngineeringExpectations
{
    internal static string? Check(HostEngineeringPlan plan,HostEngineeringRequest? request)
    {
        if(plan==null||!plan.Prepared||plan.Fee==null||request==null)return null;
        if(request.ExpectedGoldCost.HasValue&&request.ExpectedGoldCost.Value!=plan.Fee.FinalCost)
            return HostEngineeringErrors.PlanChanged;
        if(!string.IsNullOrWhiteSpace(request.ExpectedPlanToken)&&
            !string.Equals(request.ExpectedPlanToken,plan.PlanToken,StringComparison.Ordinal))
            return HostEngineeringErrors.PlanChanged;
        return null;
    }
}

/// <summary>
/// B6.5 载体只读投影的共享可见性规则；种质库与背包查询共用同一遮蔽表，避免两处投影漂移或侧漏。
/// </summary>
internal sealed record HostCarrierVisibleFields(
    HostEngineeringInfoVisibility Visibility,
    string SpeciesId,
    string? DefinitionId,
    string? ResourceId,
    string? LocusId,
    int? SourceCopyPosition,
    string? AlleleId,
    string? SourceMaterialId,
    string? TraceId,
    string? ExtractedAtClockId,
    long? ExtractedAtTick);

internal static class HostCarrierVisibilityProjection
{
    internal static HostCarrierVisibleFields Project(InheritanceCarrierPayload payload,
        HostEngineeringInfoVisibility visibility)
    {
        if(payload==null)throw new ArgumentNullException(nameof(payload));
        bool full=visibility==HostEngineeringInfoVisibility.Full;
        bool structure=full||visibility==HostEngineeringInfoVisibility.NoChromosomeStructure;
        bool allele=structure||visibility==HostEngineeringInfoVisibility.NoAlleleDetails;
        bool definition=allele;
        return new HostCarrierVisibleFields(visibility,payload.SourceSpeciesId,
            definition?payload.DefinitionId:null,allele?payload.ResourceId:null,
            structure?payload.LocusId:null,full?payload.SourceCopyPosition:null,
            structure?payload.AlleleId:null,allele?payload.SourceMaterialId:null,
            allele?payload.TraceId:null,allele?payload.ExtractedAt.ClockId:null,
            allele?payload.ExtractedAt.Tick:null);
    }

    internal static bool ValidVisibility(HostEngineeringInfoVisibility visibility)=>
        Enum.IsDefined(typeof(HostEngineeringInfoVisibility),visibility);

    internal static bool ValidFilterValue(string? value)=>
        value==null||HostGeneBank.ValidIdentifier(value)&&value.Length<=128;

    internal static bool RestrictedFilter(HostEngineeringInfoVisibility visibility,string? locusId,
        string? alleleId,string? definitionId)=>
        ((locusId!=null||alleleId!=null)&&
            visibility is not (HostEngineeringInfoVisibility.Full or HostEngineeringInfoVisibility.NoChromosomeStructure))||
        (definitionId!=null&&visibility==HostEngineeringInfoVisibility.SpeciesOnly);
}

/// <summary>
/// B6.5 Host 对当前玩家背包槽位的只读观察输入；由 Host 从真实物品与 ModData 绑定读取，
/// 纯投影器从不接触游戏实体或 Base，并始终回到权威 Core 记录校验。
/// </summary>
internal sealed record HostEngineeringCarrierObservation(
    int SlotIndex,
    string QualifiedItemId,
    int Quantity,
    bool HasCarrierBinding,
    bool HasMaterialBinding,
    bool BindingDecoded,
    int BindingVersion=0,
    string? BindingSaveId=null,
    string? BindingCarrierMaterialId=null);

/// <summary>
/// B6.5 背包已装载载体只读投影：仅解析权威 Core 载体记录，隐藏字段按共享四档表置空，
/// 无法确认的槽位返回 Resolved=false 且不携带身份/载荷；隐藏筛选条件与非法请求安全拒绝。
/// </summary>
internal static class HostEngineeringCarrierProjection
{
    internal const string InvalidRequest="host.engineering.invalid_request";
    internal const string FilterRestricted="host.engineering.filter_restricted";
    internal const string Unavailable="host.engineering.carrier_unavailable";
    internal const string InvalidState="host.engineering.invalid_state";

    internal static IReadOnlyList<HostEngineeringCarrierEntry>? Build(CoreSaveState? state,string? saveId,
        IEnumerable<HostEngineeringCarrierObservation>? observations,InheritanceDefinitionRegistry? definitions,
        HostEngineeringCarrierFilter? filter,out string? error)
    {
        error=null;
        if(filter==null||!HostCarrierVisibilityProjection.ValidVisibility(filter.Visibility)||
            !HostCarrierVisibilityProjection.ValidFilterValue(filter.SpeciesId)||
            !HostCarrierVisibilityProjection.ValidFilterValue(filter.LocusId)||
            !HostCarrierVisibilityProjection.ValidFilterValue(filter.AlleleId)||
            !HostCarrierVisibilityProjection.ValidFilterValue(filter.DefinitionId))
        {
            error=InvalidRequest;
            return null;
        }
        if(HostCarrierVisibilityProjection.RestrictedFilter(filter.Visibility,filter.LocusId,
            filter.AlleleId,filter.DefinitionId))
        {
            error=FilterRestricted;
            return null;
        }
        if(state==null||definitions==null||string.IsNullOrWhiteSpace(saveId))
        {
            error=Unavailable;
            return null;
        }
        var source=observations?.ToArray()??Array.Empty<HostEngineeringCarrierObservation>();
        if(source.Any(item=>item==null))
        {
            error=InvalidState;
            return null;
        }
        var entries=new List<HostEngineeringCarrierEntry>();
        var seenSlots=new HashSet<int>();
        foreach(var observation in source.OrderBy(item=>item.SlotIndex))
        {
            if(observation.SlotIndex<0||observation.Quantity<=0||
                string.IsNullOrWhiteSpace(observation.QualifiedItemId)||
                !seenSlots.Add(observation.SlotIndex))
            {
                error=InvalidState;
                return null;
            }
            var carrier=Resolve(state,saveId,definitions,observation);
            if(carrier==null)
            {
                // 带可见载荷筛选时，无法确认的槽位不匹配任何筛选；无筛选时保留槽位与数量，载荷字段为空。
                if(filter.SpeciesId==null&&filter.LocusId==null&&filter.AlleleId==null&&
                    filter.DefinitionId==null)
                    entries.Add(new HostEngineeringCarrierEntry(observation.SlotIndex,false,null,
                        observation.Quantity,observation.QualifiedItemId,filter.Visibility));
                continue;
            }
            var payload=carrier.Carrier.Payload!;
            var visible=HostCarrierVisibilityProjection.Project(payload,filter.Visibility);
            if(filter.SpeciesId!=null&&!string.Equals(filter.SpeciesId,visible.SpeciesId,StringComparison.Ordinal))
                continue;
            if(filter.DefinitionId!=null&&!string.Equals(filter.DefinitionId,visible.DefinitionId,StringComparison.Ordinal))
                continue;
            if(filter.LocusId!=null&&!string.Equals(filter.LocusId,visible.LocusId,StringComparison.Ordinal))
                continue;
            if(filter.AlleleId!=null&&!string.Equals(filter.AlleleId,visible.AlleleId,StringComparison.Ordinal))
                continue;
            entries.Add(new HostEngineeringCarrierEntry(observation.SlotIndex,true,carrier.Carrier.MaterialId,
                observation.Quantity,observation.QualifiedItemId,filter.Visibility,visible.SpeciesId,
                visible.DefinitionId,visible.ResourceId,visible.LocusId,visible.SourceCopyPosition,
                visible.AlleleId,visible.SourceMaterialId,visible.TraceId,visible.ExtractedAtClockId,
                visible.ExtractedAtTick));
        }
        return entries.AsReadOnly();
    }

    private static TrackedCarrier? Resolve(CoreSaveState state,string saveId,
        InheritanceDefinitionRegistry definitions,HostEngineeringCarrierObservation observation)
    {
        if(!observation.HasCarrierBinding||observation.HasMaterialBinding||
            !observation.BindingDecoded||observation.BindingVersion!=1||
            string.IsNullOrWhiteSpace(observation.BindingSaveId)||
            !string.Equals(observation.BindingSaveId,saveId,StringComparison.Ordinal)||
            string.IsNullOrWhiteSpace(observation.BindingCarrierMaterialId))return null;
        var tracked=state.Lifecycle.FindCarrier(observation.BindingCarrierMaterialId);
        if(tracked?.Carrier?.Payload==null||tracked.Carrier.MaterialId!=observation.BindingCarrierMaterialId||
            tracked.State is not ("core.active" or "core.stored")||tracked.Quantity!=observation.Quantity||
            !string.Equals(tracked.Carrier.Payload.ResourceId,observation.QualifiedItemId,StringComparison.Ordinal)||
            InheritanceCarrierValidation.Validate(tracked.Carrier,definitions).Count!=0)return null;
        return tracked;
    }
}

/// <summary>
/// B6.5 工程预览表型投影：直接对目标与 Core 规划产生的权威候选记录调用现有 PhenotypeService，
/// 不实现第二套遗传算法；仅在可见性允许且候选可评估时返回 Known，不保证随机或环境结果。
/// </summary>
internal static class HostEngineeringPhenotypeProjection
{
    internal const string ExtractionRequiresRecipient="extraction_requires_recipient";
    internal const string VisibilityRestricted="visibility_restricted";
    internal const string PredictionUnavailable="prediction_unavailable";

    internal static HostEngineeringPhenotypePrediction Build(GeneticsCore? core,
        HostEngineeringOperation operation,GeneticRecord? before,GeneticRecord? candidate,
        HostEngineeringInfoVisibility visibility)
    {
        if(visibility is HostEngineeringInfoVisibility.NoAlleleDetails or HostEngineeringInfoVisibility.SpeciesOnly)
            return new(HostEngineeringPhenotypePredictionStatus.Restricted,VisibilityRestricted);
        if(operation==HostEngineeringOperation.Extraction)
            return new(HostEngineeringPhenotypePredictionStatus.Unknown,ExtractionRequiresRecipient);
        if(core?.Phenotypes==null||candidate?.Material==null||
            candidate.Material.Kind!=GeneticMaterialKind.Individual)
            return new(HostEngineeringPhenotypePredictionStatus.Unknown,PredictionUnavailable);
        try
        {
            var beforeEffects=before?.Material!=null&&before.Material.Kind==GeneticMaterialKind.Individual
                ?core.Phenotypes.Evaluate(before):Array.Empty<PhenotypeEffect>();
            var afterEffects=core.Phenotypes.Evaluate(candidate);
            var beforeById=new Dictionary<string,HostEngineeringPhenotypeValue>(StringComparer.Ordinal);
            foreach(var effect in beforeEffects)
                if(effect!=null&&!string.IsNullOrWhiteSpace(effect.EffectId))
                    beforeById[effect.EffectId]=ToValue(effect);
            var afterById=new Dictionary<string,HostEngineeringPhenotypeValue>(StringComparer.Ordinal);
            foreach(var effect in afterEffects)
                if(effect!=null&&!string.IsNullOrWhiteSpace(effect.EffectId))
                    afterById[effect.EffectId]=ToValue(effect);
            var ids=beforeById.Keys.Concat(afterById.Keys).Distinct(StringComparer.Ordinal)
                .OrderBy(id=>id,StringComparer.Ordinal).ToArray();
            var projection=new List<HostEngineeringPhenotypeEffect>(ids.Length);
            foreach(var id in ids)
            {
                beforeById.TryGetValue(id,out var previous);
                afterById.TryGetValue(id,out var next);
                bool changed=!ValueEquals(previous,next);
                projection.Add(new HostEngineeringPhenotypeEffect(id,previous,next,changed));
            }
            return new HostEngineeringPhenotypePrediction(HostEngineeringPhenotypePredictionStatus.Known,null,
                projection.AsReadOnly());
        }
        catch(Exception)
        {
            return new HostEngineeringPhenotypePrediction(HostEngineeringPhenotypePredictionStatus.Unknown,
                PredictionUnavailable);
        }
    }

    private static HostEngineeringPhenotypeValue ToValue(PhenotypeEffect effect)
    {
        IReadOnlyList<string>? discrete=null;
        if(effect.DiscreteValues!=null&&effect.DiscreteValues.Count>0)
        {
            var copy=new string[effect.DiscreteValues.Count];
            for(int i=0;i<copy.Length;i++)copy[i]=effect.DiscreteValues[i];
            discrete=Array.AsReadOnly(copy);
        }
        return new HostEngineeringPhenotypeValue(effect.Blocked?null:effect.NumericValue,discrete,effect.Blocked);
    }

    private static bool ValueEquals(HostEngineeringPhenotypeValue? first,HostEngineeringPhenotypeValue? second)
    {
        if(ReferenceEquals(first,second))return true;
        if(first==null||second==null)return false;
        if(first.Blocked!=second.Blocked||first.NumericValue!=second.NumericValue)return false;
        var left=first.DiscreteValues??Array.Empty<string>();
        var right=second.DiscreteValues??Array.Empty<string>();
        return left.SequenceEqual(right,StringComparer.Ordinal);
    }
}
