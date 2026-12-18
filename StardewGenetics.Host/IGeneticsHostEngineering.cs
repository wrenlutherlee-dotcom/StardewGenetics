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

/// <summary>
/// 权威工程预览结果：操作类型、材料/承载物数量、最终金币费用、策略明细、目标槽位、
/// 权限解锁、合法预期结果与计划凭证；不扣资源、不登记结果、不推进修订、不产生实际身份。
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
    string? PlanToken = null);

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
