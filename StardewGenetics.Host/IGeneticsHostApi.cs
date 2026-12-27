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

/// <summary>材料资格查询对应的玩法用途；仅用于只读预检，不代表写入授权。</summary>
public enum HostMaterialUse
{
    /// <summary>育种工作台育苗：需要已证明的收获物角色及可存活个体。</summary>
    BreedingNursery,
    /// <summary>育种工作台亲本：需要实验植株物品身份。</summary>
    BreedingParent,
    /// <summary>种质资源库存入：需要活动个体及可存储物品映射。</summary>
    GeneBankDeposit,
    /// <summary>基因工程提取来源：按已证明角色与物种提取能力判定。</summary>
    EngineeringExtraction,
    /// <summary>基因工程编辑目标：按已证明的可编辑角色判定。</summary>
    EngineeringGeneEditing
}

/// <summary>
/// 材料资格只读查询结果：只表达相关性、当前用途资格、已证明角色、操作角色与稳定原因码，
/// 不包含原始事务日志、回执对象、遗传详情或任何写入授权；Lookup 为既有只读实体快照。
/// </summary>
public sealed record HostMaterialEligibility(
    HostMaterialLookupStatus Status,
    bool Relevant,
    bool Eligible,
    string? ReasonCode,
    IReadOnlyList<string> ProvenRoles,
    string? OperationRole,
    HostMaterialEntityLookup Lookup);

/// <summary>
/// 宿主提供的材料资格统一只读查询入口；所有实际执行仍由 Host 写入入口重新校验。
/// 仅主玩家本地当前实体或当前种质库记录可查询，不授予写入、事务或跨玩家读取权限。
/// </summary>
public interface IGeneticsHostMaterialEligibility
{
    /// <summary>只读评估当前主玩家本地物品/植株对指定玩法用途的相关性与资格。</summary>
    HostMaterialEligibility QueryMaterialEligibility(string ownerId, object? entity, HostMaterialUse use);
    /// <summary>只读评估当前存档种质库记录对指定玩法用途的相关性与资格。</summary>
    HostMaterialEligibility QueryGeneBankMaterialEligibility(string ownerId, string recordId, HostMaterialUse use);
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
    HarvestTraits=1<<17,
    /// <summary>Alpha R03-R1 统一材料资格只读查询（角色、来源证明与用途资格）</summary>
    MaterialEligibility=1<<18,
    /// <summary>Alpha R5 种子繁育价值策略注册与只读快照</summary>
    SeedPricing=1<<19,
    /// <summary>Alpha R6 育种委托遗传材料交付与托管消耗</summary>
    Commissions=1<<20,
    /// <summary>Alpha.5-B 完整配子工程：配子/染色体/稀疏位点操作、授权供体与人工融合</summary>
    GameteEngineering=1<<21,
    /// <summary>Alpha.5-C 作物环境策略注册、季节抗性与耐旱统一规则</summary>
    CropEnvironment=1<<22
}

/// <summary>Alpha R6 育种委托普通交付（从主玩家背包精确消耗遗传材料）请求；仅包含槽位与预期身份，不提交物品模板或基因型</summary>
public sealed record HostCommissionConsumeRequest(
    string RequestId,
    int SourceSlot,
    int Quantity,
    string ExpectedMaterialId,
    int ExpectedSourceStack);

/// <summary>Alpha R6 育种委托普通交付结果；仅 Completed 表示 Core 与物理槽位均已精确消耗</summary>
public sealed record HostCommissionConsumeResult(
    HostOperationStatus Status,
    string? ErrorCode=null,
    int ConsumedQuantity=0,
    string? MaterialId=null,
    int RemainingQuantity=0);

/// <summary>Alpha R6 育种委托特别订单托管交付请求；将指定数量拆分为独立遗传材料并转入原版订单 donatedItems 托管</summary>
public sealed record HostCommissionDepositRequest(
    string RequestId,
    int SourceSlot,
    int Quantity,
    string ExpectedMaterialId,
    int ExpectedSourceStack,
    string OrderKey,
    int GenerationSeed);

/// <summary>Alpha R6 育种委托特别订单托管交付结果；仅 Completed 表示材料已保留完整身份进入原版订单托管</summary>
public sealed record HostCommissionDepositResult(
    HostOperationStatus Status,
    string? ErrorCode=null,
    int DepositedQuantity=0,
    string? DepositedMaterialId=null,
    int RemainingSourceQuantity=0,
    int DonatedSlot=-1);

/// <summary>Alpha R6 已完成特别订单托管消耗请求；按订单键与生成种子定位原版订单实例</summary>
public sealed record HostCommissionEscrowRequest(string OrderKey,int GenerationSeed);

/// <summary>Alpha R6 已完成特别订单托管消耗结果；所有托管材料被精确消耗后才返回 Completed</summary>
public sealed record HostCommissionEscrowResult(
    HostOperationStatus Status,
    string? ErrorCode=null,
    int ConsumedStacks=0,
    int ConsumedQuantity=0);

/// <summary>Alpha R6 育种委托受限交付入口；仅主机单人当前主玩家可用，所有材料身份、拆分与消耗均由 Host 权威事务处理</summary>
public interface IGeneticsHostCommissions
{
    /// <summary>从主玩家当前背包槽位精确消耗指定数量的合格遗传材料（普通委托）</summary>
    HostCommissionConsumeResult ConsumeCommissionMaterial(string ownerId,HostCommissionConsumeRequest? request);
    /// <summary>将主玩家当前背包槽位中的遗传材料交付至进行中的原版特别订单托管，保留完整遗传身份</summary>
    HostCommissionDepositResult DepositCommissionToSpecialOrder(string ownerId,HostCommissionDepositRequest? request);
    /// <summary>在特别订单完成后精确消耗其托管中的全部遗传材料，并移除对应托管物品</summary>
    HostCommissionEscrowResult ConsumeCompletedSpecialOrderEscrow(string ownerId,HostCommissionEscrowRequest? request);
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
