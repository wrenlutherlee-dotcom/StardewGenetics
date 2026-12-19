using StardewGenetics.Core.Api;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>宿主只读检查的游戏实体类别。</summary>
public enum HostMaterialEntityKind { Unknown, Item, Plant }

/// <summary>游戏实体只读解析遗传材料绑定的结果状态。</summary>
public enum HostMaterialLookupStatus
{
    Available, UnsupportedEntity, Unbound, InvalidBinding, ForeignSave, MissingMaterial,
    InactiveMaterial, QuantityMismatch, MappingMismatch, Unauthorized, Unavailable
}

/// <summary>游戏实体对应的只读遗传材料快照；仅 Available 携带已提交材料。</summary>
public sealed record HostMaterialEntityLookup(
    HostMaterialLookupStatus Status,
    string? MaterialId = null,
    string? SpeciesId = null,
    string? ObjectId = null,
    string? Role = null,
    HostMaterialEntityKind EntityKind = HostMaterialEntityKind.Unknown,
    TrackedMaterial? Material = null)
{
    /// <summary>是否解析到有效的已提交遗传材料快照。</summary>
    public bool Resolved => Status == HostMaterialLookupStatus.Available &&
        Material != null && !string.IsNullOrWhiteSpace(MaterialId);
}

/// <summary>宿主提供的游戏实体遗传材料只读查询入口；不授予写入、事务或跨玩家读取权限。</summary>
public interface IGeneticsHostEntityInspection
{
    /// <summary>按已安装所有者权限只读检查真实物品或植株并解析对应遗传材料，不修改实体或核心状态。</summary>
    HostMaterialEntityLookup InspectEntity(string ownerId, object? entity);
    /// <summary>只读实体解析代次；任何已提交材料/实体状态变化或存档切换后递增，用于使调用方缓存失效。</summary>
    long InspectionRevision => 0;
}

/// <summary>客机授权背包视图中的只读材料投影；只含所属玩家材料身份、数量与指纹，不含基因组或完整核心状态。</summary>
public sealed record HostAuthorizedMaterial(int Index,string MaterialId,int Quantity,string Fingerprint);

/// <summary>客机当前授权背包视图的只读快照；Core/物理/视图修订彼此独立。</summary>
public sealed record HostAuthorizedInventoryView(long CoreRevision,long PhysicalRevision,long ViewRevision,
    IReadOnlyList<HostAuthorizedMaterial> Materials);

/// <summary>Host 公共 API 能力位。</summary>
[Flags]
public enum HostApiCapabilities
{
    None=0,
    Query=1<<0,
    Definitions=1<<1,
    StartupRegistration=1<<2,
    AuthorizedInventoryView=1<<3,
    EventSubscription=1<<4,
    SaveStatus=1<<5,
    HostOperations=1<<6,
    Resources=1<<7,
    EntityInspection=1<<8,
    GeneBank=1<<9,
    Breeding=1<<10,
    GameplayPolicies=1<<11,
    Engineering=1<<12,
    /// <summary>B6.5 当前主机玩家背包已装载载体 Host 权威只读投影</summary>
    EngineeringCarrierProjection=1<<13,
    /// <summary>B6.5 工程预览 Host 权威只读表型预测投影</summary>
    EngineeringPhenotypePrediction=1<<14,
    /// <summary>X03 首次始祖来源映射解析器接入</summary>
    FounderSources=1<<15,
    /// <summary>B9.4 遗传市场售价策略注册与只读快照</summary>
    MarketPricing=1<<16,
    /// <summary>B9.5 遗传产量与再生周期性状策略注册与只读快照</summary>
    HarvestTraits=1<<17
}

/// <summary>当前进程的多人角色；未进入存档世界时为 Unknown。</summary>
public enum HostMultiplayerRole { Unknown, SinglePlayer, Host, Guest }

/// <summary>Host 存档会话对外可见的生命周期状态；用于状态查询与变化通知。</summary>
public enum HostSaveSessionState { Unavailable, Available, Saving, Saved, Frozen }

/// <summary>当前 Host 正式入口能够由宿主验证并执行的遗传操作类别。</summary>
public enum HostOperationKind { RegisterInventoryFounder, SplitInventoryMaterial, MergeInventoryMaterial }

/// <summary>Host 操作提交结果；不暴露内部事务簿、恢复日志或物理写入细节。</summary>
public enum HostOperationStatus
{
    Completed, Reused, Rejected, Unavailable, Uninitialized, Unauthorized, Unsupported,
    InvalidRequest, RecoveryRequired, ConfirmationRequired
}

/// <summary>Host 遗传操作请求；请求标识用于同存档内重复提交幂等。</summary>
public sealed record HostOperationRequest(string RequestId,HostOperationKind Kind,
    int SourceSlot,int TargetSlot=-1,int Quantity=1)
{
    /// <summary>可选命名始祖群；null 沿用原有默认初始化，显式非法或未知名称由 Host 拒绝。</summary>
    public string? FounderPopulation {get;init;}
    /// <summary>可选首次始祖来源类型；null 表示无来源上下文，非 null 须为合法标识且仅用于 RegisterInventoryFounder。</summary>
    public string? FounderSourceType {get;init;}
    /// <summary>可选来源标识；null 表示仅按来源类型通用匹配，非 null 须为合法标识且须同时提供来源类型。</summary>
    public string? FounderSourceId {get;init;}
}

/// <summary>Host 遗传操作结果及稳定失败代码。</summary>
public sealed record HostOperationResult(HostOperationStatus Status,string? ErrorCode=null);

/// <summary>Host API 版本、能力、初始化、存档会话与多人写入能力快照。</summary>
public sealed record HostApiStatus(string ApiVersion,HostApiCapabilities Capabilities,
    bool IsInitialized,bool IsSaveSessionAvailable,bool CanWrite,HostMultiplayerRole Role,
    bool RemoteWritesEnabled);

/// <summary>
/// 开发阶段公共 Host API；提供正式遗传查询、映射、只读授权视图及受验证的宿主操作入口，
/// 不暴露 Core 内部状态、Host 事务执行器、恢复日志或可写存储。
/// </summary>
public interface IGeneticsHostApi
{
    string ApiVersion {get;}
    /// <summary>查询当前 API 版本、能力及初始化/存档/多人写入状态。</summary>
    HostApiStatus GetStatus();
    bool RegisterStartup(string ownerId,Action<IGeneticsRegistry> register);
    IGeneticsQuery? GetQuery();
    /// <summary>取得当前存档已提交材料的只读资源查询入口；未初始化、无存档或未授权时返回 null。</summary>
    IGeneticsResources? GetResources(string ownerId);
    /// <summary>返回已注册的物种/物品角色映射只读快照；未初始化时返回 null。</summary>
    IReadOnlyList<SpeciesBinding>? GetMappings();
    /// <summary>为已安装的所有者取得当前存档级事件订阅入口；不可用时返回 null。</summary>
    IGeneticsEvents? GetEvents(string ownerId);
    /// <summary>提交宿主当前支持的遗传操作；未初始化、无权限或不支持时返回明确状态。</summary>
    HostOperationResult SubmitOperation(HostOperationRequest request);
    /// <summary>取得当前仍有效的客机只读授权视图；未初始化、过期或无效时返回 null。</summary>
    HostAuthorizedInventoryView? GetAuthorizedInventoryView();
    /// <summary>请求一次有界只读视图刷新；不触发任何遗传写入或事务授权。</summary>
    bool RequestAuthorizedInventoryViewRefresh();
    /// <summary>授权视图变化、清空或过期时触发的最小通知。</summary>
    event Action? AuthorizedInventoryViewChanged;
    /// <summary>启动注册及规则冻结完成通知；订阅者异常不影响完成流程。</summary>
    event Action? RegistrationCompleted;
    /// <summary>存档会话状态变化通知；不保证跨进程或跨读档重放。</summary>
    event Action<HostSaveSessionState>? SaveSessionChanged;
}
