using StardewGenetics.Core.History;

namespace StardewGenetics.Host;

/// <summary>传统育种与实验植株权威只读快照状态。</summary>
public enum HostBreedingReadStatus
{
    Available,
    Unavailable,
    Uninitialized,
    Unauthorized,
    Corrupt
}

/// <summary>由宿主正式接口校验并执行的育种操作。</summary>
public enum HostBreedingAction
{
    Nursery,
    StartSelfBatch,
    StartCrossBatch,
    ClaimBatch,
    UprootPlant
}

/// <summary>育种批次的对外可见状态；Ready 由权威提交日与完成日推导。</summary>
public enum HostBreedingBatchStatus
{
    InProgress,
    Ready,
    Claimed,
    Failed
}

/// <summary>实验植株亲本的只读快照。</summary>
public sealed record HostBreedingParentView(
    int Index,
    string MaterialId,
    string QualifiedItemId,
    string DisplayName,
    int Quality,
    HostGeneBankColor? Color,
    HostMaterialEntityLookup Lookup);

/// <summary>一次繁殖尝试的只读结果；不包含额外的隐藏遗传推断。</summary>
public sealed record HostBreedingAttemptView(
    int Index,
    string Status,
    string? FusionStatus,
    bool? Viable,
    bool? Fertile,
    int? Ploidy,
    string? OutputMaterialId);

/// <summary>批次产出（等待领取或已领取）的只读快照。</summary>
public sealed record HostBreedingOutputView(
    int Index,
    int AttemptIndex,
    string MaterialId,
    string QualifiedItemId,
    string DisplayName,
    HostMaterialEntityLookup Lookup);

/// <summary>育种批次只读快照。</summary>
public sealed record HostBreedingBatchView(
    string BatchId,
    string Kind,
    string RuleId,
    string SpeciesId,
    HostBreedingBatchStatus Status,
    long SubmittedDay,
    long ReadyDay,
    int Attempts,
    int OutputCount,
    IReadOnlyList<HostBreedingParentView> Parents,
    IReadOnlyList<HostBreedingAttemptView> AttemptResults,
    IReadOnlyList<HostBreedingOutputView> Outputs)
{
    /// <summary>已成功领取的子代产物数；部分领取时介于 0 与 OutputCount 之间。</summary>
    public int ClaimedOutputCount {get;init;}
    /// <summary>尚待领取的子代产物数。</summary>
    public int RemainingOutputCount=>Math.Max(0,OutputCount-ClaimedOutputCount);
}

/// <summary>当前存档育种权威只读快照；仅 Available 携带批次数据。</summary>
public sealed record HostBreedingSnapshot(
    HostBreedingReadStatus Status,
    string? ErrorCode = null,
    long CoreRevision = 0,
    long BreedingRevision = 0,
    long CurrentDay = 0,
    IReadOnlyList<HostBreedingBatchView>? Batches = null);

/// <summary>
/// 育种受限操作请求：调用方只提交槽位/位置、数量、预期修订与身份及玩法参数，
/// 不能提交任意遗传结果、伪造物品模板或绕过 Host 权威事务。
/// </summary>
public sealed record HostBreedingRequest(
    string RequestId,
    HostBreedingAction Action,
    long ExpectedCoreRevision,
    long ExpectedBreedingRevision,
    int SourceSlot = -1,
    int SecondSlot = -1,
    int Quantity = 1,
    int ExpectedSourceQuantity = 0,
    int ExpectedSecondQuantity = 0,
    string? ExpectedMaterialId = null,
    string? ExpectedSecondMaterialId = null,
    int? ExpectedMoney = null,
    string? BatchId = null,
    string? LocationName = null,
    int TileX = -1,
    int TileY = -1,
    bool Pot = false,
    int FeePerItem = 0,
    int DurationDays = 1,
    int TransplantReductionDays = 1,
    string? RuleId = null)
{
    /// <summary>预览时看到的最终金币总费用；提供后执行时若权威费用变化则拒绝并要求重新确认。</summary>
    public int? ExpectedGoldCost {get;init;}
    /// <summary>预览时看到的最终材料消耗数量；提供后执行时若变化则拒绝并要求重新确认。</summary>
    public int? ExpectedMaterialConsumption {get;init;}
    /// <summary>预览时看到的最终产出数量；提供后执行时若变化则拒绝并要求重新确认。</summary>
    public int? ExpectedOutputQuantity {get;init;}
}

/// <summary>育种操作结果；稳定错误代码与非遗传计数用于 UI 反馈。</summary>
public sealed record HostBreedingOperationResult(
    HostOperationStatus Status,
    string? ErrorCode = null,
    string? BatchId = null,
    int CreatedCount = 0,
    int OutputCount = 0,
    int FailedCount = 0,
    int MoneySpent = 0,
    int? TargetSlot = -1,
    IReadOnlyList<string>? OutputMaterialIds = null);

/// <summary>宿主提供的传统育种与实验植株只读查询及受限写入入口。</summary>
public interface IGeneticsHostBreeding
{
    /// <summary>按已安装所有者权限读取当前存档权威育种快照；客机、未初始化或无存档返回明确状态。</summary>
    HostBreedingSnapshot GetBreeding(string ownerId);
    /// <summary>仅主机提交受限育种操作；重复请求按请求标识与规范化内容幂等。</summary>
    HostBreedingOperationResult SubmitBreedingOperation(string ownerId,HostBreedingRequest? request);
}

/// <summary>规范化育种请求内容指纹；用于请求标识幂等冲突检测，不参与遗传权威判断。</summary>
internal static class HostBreedingRequestFingerprint
{
    internal static string Compute(HostBreedingRequest? request)
    {
        if(request==null)return string.Empty;
        return System.Text.Json.JsonSerializer.Serialize(new
        {
            request.Action,
            request.ExpectedCoreRevision,
            request.ExpectedBreedingRevision,
            request.SourceSlot,
            request.SecondSlot,
            request.Quantity,
            request.ExpectedSourceQuantity,
            request.ExpectedSecondQuantity,
            request.ExpectedMaterialId,
            request.ExpectedSecondMaterialId,
            request.ExpectedMoney,
            request.BatchId,
            request.LocationName,
            request.TileX,
            request.TileY,
            request.Pot,
            request.FeePerItem,
            request.DurationDays,
            request.TransplantReductionDays,
            request.RuleId,
            request.ExpectedGoldCost,
            request.ExpectedMaterialConsumption,
            request.ExpectedOutputQuantity
        });
    }
}
