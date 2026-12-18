using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Host;

/// <summary>B6.2 即时基因工程操作类型；执行在单一联合事务中完成，不创建异步任务或队列</summary>
public enum HostEngineeringOperation
{
    /// <summary>破坏性定向提取：消耗 1 来源材料、1 空白承载物与费用，立即交付已装载承载物</summary>
    Extraction,
    /// <summary>精准等位基因编辑：消耗 1 目标材料、匹配已装载承载物与费用，立即交付新材料</summary>
    GeneEditing
}

/// <summary>工程权威预览结果状态；Blocked 携带稳定错误码且预览无副作用</summary>
public enum HostEngineeringPreviewStatus
{
    Available,
    Unavailable,
    Unauthorized,
    Uninitialized,
    InvalidRequest,
    Blocked
}

/// <summary>
/// 预览遗传结果字段可见性档位；与 Base 四档科研难度对应（Full/NoChromosomeStructure/
/// NoAlleleDetails/SpeciesOnly），隐藏字段不返回，避免经预览侧漏未掌握遗传信息。
/// </summary>
public enum HostEngineeringInfoVisibility
{
    Full = 0,
    NoChromosomeStructure = 1,
    NoAlleleDetails = 2,
    SpeciesOnly = 3
}

/// <summary>
/// 工程槽位引用。Container 仅接受 "player"（当前主机玩家背包）、"gene-bank"（权威种质库）
/// 或 "chest:&lt;location&gt;:&lt;x&gt;,&lt;y&gt;"（玩家明确选择且可合法访问的普通箱子）；
/// Slot 为背包/箱子索引或种质库记录 ID；输出容器的空 Slot 表示在该容器内自动选择/新建。
/// </summary>
public sealed record HostEngineeringSlotRef(string Container, string Slot = "");

/// <summary>编辑方案中的单个等位基因替换；Carrier 指向物理/种质库中的已装载承载物堆叠</summary>
public sealed record HostEngineeringReplacement(
    string LocusId,
    int CopyPosition,
    HostEngineeringSlotRef Carrier);

/// <summary>
/// 工程预览/执行请求：调用方只提交槽位、操作、位点/副本/角色、修订及预期凭证，
/// 不能提交任意遗传结果、费用、库存数量或核心计划字段；执行始终重新规划与校验。
/// </summary>
public sealed record HostEngineeringRequest(
    string RequestId,
    HostEngineeringOperation Operation,
    long ExpectedCoreRevision,
    HostEngineeringSlotRef Source,
    string Role,
    string? LocusId = null,
    int CopyPosition = -1,
    string? CarrierDefinitionId = null,
    IReadOnlyList<HostEngineeringReplacement>? Replacements = null,
    HostEngineeringSlotRef? BlankCarrier = null,
    HostEngineeringSlotRef? Output = null,
    HostEngineeringInfoVisibility Visibility = HostEngineeringInfoVisibility.Full,
    int? ExpectedGoldCost = null,
    string? ExpectedPlanToken = null);

/// <summary>编辑后单个实际替换的可见预览；受可见性档位过滤</summary>
public sealed record HostEngineeringChangePreview(
    string LocusId,
    int CopyPosition,
    string BeforeAllele,
    string AfterAllele);

/// <summary>合法预期遗传结果摘要；隐藏字段为 null，不暴露未生成的实际身份或事务状态</summary>
public sealed record HostEngineeringResultPreview(
    string Kind,
    string SpeciesId,
    int? Ploidy = null,
    string? DefinitionId = null,
    string? ResourceId = null,
    IReadOnlyList<HostEngineeringChangePreview>? Changes = null,
    string? LocusId = null,
    string? AlleleId = null);

/// <summary>B6.5 工程预览表型预测状态；明确区分权威已知、不可确认的未知与可见性受限。</summary>
public enum HostEngineeringPhenotypePredictionStatus
{
    /// <summary>Host 使用与执行相同的 Core 候选与表型规则得到确定结果。</summary>
    Known = 0,
    /// <summary>当前操作或环境无法提供权威预测（例如提取只产生承载物）；不代表失败。</summary>
    Unknown = 1,
    /// <summary>当前可见性档位禁止返回预测载荷，避免反推隐藏位点、等位基因或表型。</summary>
    Restricted = 2
}

/// <summary>单个预测表型值；仅包含显示所需的数值、离散值或受抑标记，不携带隐藏规则细节。</summary>
public sealed record HostEngineeringPhenotypeValue(
    double? NumericValue,
    IReadOnlyList<string>? DiscreteValues,
    bool Blocked);

/// <summary>单个性状效应在编辑前后的权威表型预测；不包含贡献位点、等位基因或互作内部规则。</summary>
public sealed record HostEngineeringPhenotypeEffect(
    string EffectId,
    HostEngineeringPhenotypeValue? Before,
    HostEngineeringPhenotypeValue? After,
    bool Changed);

/// <summary>
/// B6.5 工程预览只读表型预测投影：由 Host 在真实目标与 Core 权威候选记录上计算，
/// 与执行共享同一表型规则与配置；仅代表确定性遗传表达，不保证随机突变或环境相关结果。
/// 非 Known 状态不返回 Effects，避免经数量或内容侧漏。
/// </summary>
public sealed record HostEngineeringPhenotypePrediction(
    HostEngineeringPhenotypePredictionStatus Status,
    string? ReasonCode = null,
    IReadOnlyList<HostEngineeringPhenotypeEffect>? Effects = null);

/// <summary>
/// 权威工程预览结果：操作类型、材料/承载物数量、最终金币费用、策略明细、目标槽位、
/// 权限解锁、合法预期结果与计划凭证；不扣资源、不登记结果、不推进修订、不产生实际身份。
/// B6.5 起兼容追加只读 PredictedPhenotype，旧调用方未读取时行为不变。
/// </summary>
public sealed record HostEngineeringPreviewResult(
    HostEngineeringPreviewStatus Status,
    string? ErrorCode = null,
    HostEngineeringOperation? Operation = null,
    long CoreRevision = 0,
    int SourceMaterialCost = 0,
    int BlankCarrierCost = 0,
    int LoadedCarrierCost = 0,
    int GoldBaseCost = 0,
    int ModificationSurcharge = 0,
    int GoldCost = 0,
    decimal GoldMultiplier = 1m,
    IReadOnlyList<HostGameplayPolicyLine>? Policies = null,
    HostEngineeringSlotRef? TargetSlot = null,
    bool Unlocked = true,
    IReadOnlyList<string>? FailedUnlocks = null,
    HostEngineeringResultPreview? ExpectedResult = null,
    string? PlanToken = null)
{
    /// <summary>B6.5 Host 权威表型预测；为空表示旧 Host 未提供或预览不可用，Base 必须按未知处理。</summary>
    public HostEngineeringPhenotypePrediction? PredictedPhenotype {get;init;}
}

/// <summary>即时工程执行结果；Reused 表示相同请求指纹的持久事务回执重放，不重复扣费或生成身份</summary>
public sealed record HostEngineeringOperationResult(
    HostOperationStatus Status,
    string? ErrorCode = null,
    string? TransactionId = null,
    string? ResultId = null,
    string? ResultKind = null,
    string? ResultSpeciesId = null,
    string? ResultItemId = null,
    string? TraceId = null,
    int GoldSpent = 0,
    HostEngineeringSlotRef? TargetSlot = null,
    string? PlanToken = null);

/// <summary>B6.5 当前主机玩家背包已装载载体只读投影状态；不开放任何写入能力。</summary>
public enum HostEngineeringCarrierQueryStatus
{
    Available,
    Unavailable,
    Uninitialized,
    Unauthorized,
    Corrupt,
    InvalidRequest
}

/// <summary>B6.5 背包已装载载体只读筛选条件；隐藏字段筛选被拒绝，不提供旁路推断。</summary>
public sealed record HostEngineeringCarrierFilter(
    HostEngineeringInfoVisibility Visibility = HostEngineeringInfoVisibility.Full,
    string? SpeciesId = null,
    string? LocusId = null,
    string? AlleleId = null,
    string? DefinitionId = null);

/// <summary>
/// B6.5 当前主机玩家背包已装载载体的只读投影条目：Host 根据真实背包物品、绑定与权威 Core 载体记录解析；
/// Resolved=false 仅表示该槽位载体资源无法权威确认，绝不携带猜测载荷。隐藏字段为 null。
/// </summary>
public sealed record HostEngineeringCarrierEntry(
    int SlotIndex,
    bool Resolved,
    string? CarrierMaterialId,
    int Quantity,
    string QualifiedItemId,
    HostEngineeringInfoVisibility Visibility,
    string? SpeciesId = null,
    string? DefinitionId = null,
    string? ResourceId = null,
    string? LocusId = null,
    int? SourceCopyPosition = null,
    string? AlleleId = null,
    string? SourceMaterialId = null,
    string? TraceId = null,
    string? ExtractedAtClockId = null,
    long? ExtractedAtTick = null);

/// <summary>B6.5 背包载体只读查询结果；仅 Available 携带按可见性过滤的条目。</summary>
public sealed record HostEngineeringCarrierQueryResult(
    HostEngineeringCarrierQueryStatus Status,
    string? ErrorCode = null,
    long CoreRevision = 0,
    IReadOnlyList<HostEngineeringCarrierEntry>? Entries = null);

/// <summary>第三方/Base 注册的工程解锁规则定义；ID 须位于注册者命名空间且全局唯一</summary>
public sealed record HostEngineeringUnlockDefinition(
    string Id,
    HostGameplayPolicyScope Scope,
    string Name,
    int Version = 1,
    string? Description = null);

/// <summary>工程解锁规则只读上下文；由 Host 从真实玩家/存档/操作对象构建，不信任调用方声明</summary>
public sealed record HostEngineeringUnlockContext(
    long PlayerId,
    string SaveId,
    HostEngineeringOperation Operation,
    string? SpeciesId,
    string? MaterialId,
    string? ItemId,
    string? CarrierDefinitionId,
    string? EquipmentId,
    long GameDay,
    int TimeOfDay,
    string? Season);

/// <summary>
/// Host 工程权威预览与即时执行公共契约；仅主机本地真实玩家可调用，
/// 不暴露事务执行器、可写存储、计划冻结对象或可修改候选状态。
/// </summary>
public interface IGeneticsHostEngineering
{
    /// <summary>无副作用权威预览工程操作；遵循权限、解锁、策略、容器容量与遗传可见性</summary>
    HostEngineeringPreviewResult PreviewEngineering(string ownerId,HostEngineeringRequest? request);
    /// <summary>重新规划并校验权威状态后即时执行工程；相同请求指纹持久幂等，冲突拒绝</summary>
    HostEngineeringOperationResult ExecuteEngineering(string ownerId,HostEngineeringRequest? request);
    /// <summary>
    /// B6.5 只读查询当前主机玩家背包已装载载体并返回合法可见载荷、身份、来源与数量；
    /// 默认实现返回 Unavailable 以保持既有第三方实现方源/二进制兼容。
    /// </summary>
    HostEngineeringCarrierQueryResult QueryPlayerCarriers(string ownerId,HostEngineeringCarrierFilter? filter) =>
        new(HostEngineeringCarrierQueryStatus.Unavailable,"host.engineering.carrier_query.unsupported");
}

/// <summary>规范化工程请求内容指纹；用于同请求 ID 不同载荷冲突拒绝与持久回执校验</summary>
internal static class HostEngineeringRequestFingerprint
{
    internal static string Compute(HostEngineeringRequest? request)
    {
        if(request==null)return string.Empty;
        var normalized=new
        {
            request.RequestId,
            request.Operation,
            request.ExpectedCoreRevision,
            Source=Slot(request.Source),
            request.Role,
            request.LocusId,
            request.CopyPosition,
            request.CarrierDefinitionId,
            Replacements=request.Replacements?.Select(r=>new
            {
                r.LocusId,r.CopyPosition,Carrier=Slot(r.Carrier)
            }).ToArray(),
            BlankCarrier=Slot(request.BlankCarrier),
            Output=Slot(request.Output),
            request.Visibility,
            request.ExpectedGoldCost,
            request.ExpectedPlanToken
        };
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(normalized)));
    }

    /// <summary>仅供预览计划凭证使用的语义内容：不包含执行前才填写的预期费用/凭证及展示可见性</summary>
    internal static string ComputePlanContent(HostEngineeringRequest? request)
    {
        if(request==null)return string.Empty;
        var normalized=new
        {
            request.Operation,
            request.ExpectedCoreRevision,
            Source=Slot(request.Source),
            request.Role,
            request.LocusId,
            request.CopyPosition,
            request.CarrierDefinitionId,
            Replacements=request.Replacements?.Select(r=>new
            {
                r.LocusId,r.CopyPosition,Carrier=Slot(r.Carrier)
            }).ToArray(),
            BlankCarrier=Slot(request.BlankCarrier),
            Output=Slot(request.Output)
        };
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(normalized)));
    }

    private static object? Slot(HostEngineeringSlotRef? slot)=>slot==null?null:new{slot.Container,slot.Slot};
}
