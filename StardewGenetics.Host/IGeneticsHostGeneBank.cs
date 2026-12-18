namespace StardewGenetics.Host;

/// <summary>种质资源库只读快照状态。</summary>
public enum HostGeneBankReadStatus
{
    Available,
    Unavailable,
    Uninitialized,
    Unauthorized,
    Corrupt
}

/// <summary>由宿主正式接口校验并执行的种质库受限操作。</summary>
public enum HostGeneBankAction
{
    DepositInventory,
    WithdrawToInventory,
    MergeRecords,
    SetProtection
}

/// <summary>需要额外明确确认的操作原因。</summary>
[Flags]
public enum HostGeneBankConfirmationFlags
{
    None=0,
    ProtectedRecord=1,
    MixedLineage=2
}

/// <summary>种质库模板中保存的花色。</summary>
public sealed record HostGeneBankColor(byte Red,byte Green,byte Blue,byte Alpha=255);

/// <summary>种质库记录的公共只读快照；材料完整快照仅在该记录仍可权威解析时提供。</summary>
public sealed record HostGeneBankRecord(
    string RecordId,
    string MaterialId,
    int Quantity,
    string QualifiedItemId,
    string DisplayName,
    int Quality,
    HostGeneBankColor? Color,
    bool Protected,
    HostMaterialEntityLookup Lookup)
{
    /// <summary>B6.2 起标识该记录保存已装载单等位基因承载物而非普通遗传材料</summary>
    public bool IsCarrier {get;init;}
}

/// <summary>当前存档种质库只读快照；仅 Available 携带记录列表。</summary>
public sealed record HostGeneBankSnapshot(
    HostGeneBankReadStatus Status,
    string? ErrorCode=null,
    long CoreRevision=0,
    long BankRevision=0,
    IReadOnlyList<HostGeneBankRecord>? Records=null);

/// <summary>
/// 种质库受限操作请求：调用方只提交来源/目标地址、数量、预期身份与修订证据，
/// 不能提交任意 Core 快照、伪造物品属性或内部事务修改内容。
/// </summary>
public sealed record HostGeneBankRequest(
    string RequestId,
    HostGeneBankAction Action,
    long ExpectedCoreRevision,
    long ExpectedBankRevision,
    int SourceSlot=-1,
    string? RecordId=null,
    string? TargetRecordId=null,
    int TargetSlot=-1,
    int Quantity=1,
    string? ExpectedMaterialId=null,
    int ExpectedQuantity=0,
    string? ExpectedTargetMaterialId=null,
    int ExpectedTargetQuantity=0,
    bool? ProtectionValue=null,
    string? ConfirmationToken=null,
    bool ManualOperation=false);

/// <summary>种质库操作结果；确认要求携带绑定实际合并意图及前态的令牌。</summary>
public sealed record HostGeneBankOperationResult(
    HostOperationStatus Status,
    string? ErrorCode=null,
    IReadOnlyList<string>? AffectedRecordIds=null,
    HostGeneBankConfirmationFlags Confirmations=HostGeneBankConfirmationFlags.None,
    string? ConfirmationToken=null,
    int TargetSlot=-1);

/// <summary>宿主提供的种质资源库只读查询与受限写入入口。</summary>
public interface IGeneticsHostGeneBank
{
    /// <summary>按已安装所有者权限读取当前存档权威种质库快照；客机、未初始化或无存档时返回明确状态。</summary>
    HostGeneBankSnapshot GetGeneBank(string ownerId);
    /// <summary>由主机提交受限种质库操作；重复请求按请求标识与规范化内容幂等，确认要求绑定精确前态。</summary>
    HostGeneBankOperationResult SubmitGeneBankOperation(string ownerId,HostGeneBankRequest? request);
}

/// <summary>规范化种质库请求内容指纹；用于请求标识幂等冲突检测，不参与遗传权威判断。</summary>
internal static class HostGeneBankRequestFingerprint
{
    internal static string Compute(HostGeneBankRequest? request)
    {
        if(request==null)return string.Empty;
        return System.Text.Json.JsonSerializer.Serialize(new
        {
            request.Action,
            request.ExpectedCoreRevision,
            request.ExpectedBankRevision,
            request.SourceSlot,
            request.RecordId,
            request.TargetRecordId,
            request.TargetSlot,
            request.Quantity,
            request.ExpectedMaterialId,
            request.ExpectedQuantity,
            request.ExpectedTargetMaterialId,
            request.ExpectedTargetQuantity,
            request.ProtectionValue,
            request.ConfirmationToken,
            request.ManualOperation
        });
    }
}
