namespace StardewGenetics.Host;

/// <summary>Host 通用玩法策略适用的权威玩法操作类型。</summary>
public enum HostGameplayOperationKind
{
    /// <summary>传统育苗：消耗成熟收获物并支付金币创建实验植株。</summary>
    Nursery,
    /// <summary>人工自交/杂交批次：占用实验植株亲本并支付批次费用。</summary>
    ArtificialHybridization,
    /// <summary>受控无性繁殖：原版种子制造机按已注册克隆规则生成遗传材料。</summary>
    ClonalProduction,
    /// <summary>B6.2 即时定向提取：来源材料与空白承载物消耗，独立基础费用</summary>
    Extraction,
    /// <summary>B6.2 即时精准编辑：按有效替换数计取附加费用，独立基础费用</summary>
    GeneEditing,
    /// <summary>Alpha.2 领取已完成育种批次产物；仅当可信模组注册解锁规则时受控，独立 Host 默认开放</summary>
    BatchClaim,
    /// <summary>Alpha.2 田间取苗为实验植株；仅当可信模组注册解锁规则时受控，独立 Host 默认开放</summary>
    UprootPlant,
    /// <summary>Alpha.2 放置/移栽实验植株；仅作用于显式 seedling 角色物品，普通种子与独立 Host 不受影响</summary>
    ExperimentalPlanting
}

/// <summary>Host 通用玩法策略类别；三类策略共享注册规范但具有明确类型约束。</summary>
public enum HostGameplayPolicyKind
{
    /// <summary>金币费用倍率：最终总费用统一取整，不计余数。</summary>
    GoldFee,
    /// <summary>材料消耗倍率：不可分割材料采用确定性余数累计。</summary>
    MaterialConsumption,
    /// <summary>产出数量倍率：不可分割产出采用确定性余数累计。</summary>
    OutputQuantity,
    /// <summary>B6.2 编辑有效替换附加费用基础值；仅供可信基础规则注册，按实际替换数累加后乘以 GoldFee 综合倍率</summary>
    ModificationSurcharge
}

/// <summary>玩法策略/基础规则初始化注册结果；运行冻结后所有注册返回 Closed。</summary>
public enum HostGameplayPolicyRegistrationStatus
{
    Registered,
    Closed,
    Unauthorized,
    ForeignNamespace,
    InvalidOrDuplicate,
    LimitReached
}

/// <summary>Host 权威玩法策略预览结果状态。</summary>
public enum HostGameplayQuoteStatus
{
    Available,
    Unavailable,
    Unauthorized,
    Uninitialized,
    InvalidRequest,
    Blocked
}

/// <summary>策略/基础规则适用范围：操作、可选物种/物品及人工繁殖模式（self/cross）。</summary>
public sealed record HostGameplayPolicyScope(
    HostGameplayOperationKind Operation,
    string? SpeciesId = null,
    string? ItemId = null,
    string? Variant = null);

/// <summary>由玩法所属可信模组注册的基础规则；BaseValue 为单位基础值且不接受玩家请求指定。</summary>
public sealed record HostGameplayBaseRuleDefinition(
    string Id,
    HostGameplayPolicyKind Kind,
    HostGameplayPolicyScope Scope,
    int BaseValue,
    string Name,
    int Version = 1,
    string? Description = null);

/// <summary>由可信模组注册的调整策略元数据；ID 必须位于注册者命名空间内且全局唯一。</summary>
public sealed record HostGameplayPolicyDefinition(
    string Id,
    HostGameplayPolicyKind Kind,
    HostGameplayPolicyScope Scope,
    string Name,
    int Version = 1,
    string? Description = null);

/// <summary>策略返回的受约束倍率；Active=false 表示当前条件未生效（倍率必须为 1）。</summary>
public readonly record struct HostGameplayPolicyAdjustment(decimal Multiplier, bool Active = true, string? Note = null);

/// <summary>
/// Host 构建的权威只读上下文：真实玩家身份、操作、数量、相关物种/材料/设备、日期与环境均由宿主读取，
/// 不信任调用方声明；策略只允许读取上下文并返回倍率，不得直接修改任何实体或存档。
/// </summary>
public sealed record HostGameplayPolicyContext(
    long PlayerId,
    string SaveId,
    HostGameplayOperationKind Operation,
    int Quantity,
    string? SpeciesId,
    string? MaterialId,
    string? ItemId,
    string? EquipmentId,
    long GameDay,
    int TimeOfDay,
    string? Season,
    string? Variant = null,
    int BaseConsumptionQuantity = 0,
    int BaseOutputQuantity = 0,
    string? OutputItemId = null)
{
    /// <summary>B6.2 编辑操作的 Core 校验后实际有效替换数量；提取恒为 0</summary>
    public int EffectiveModificationCount {get;init;}
}

/// <summary>单条匹配策略的展示与生效明细；未生效或阻塞状态明确标记。</summary>
public sealed record HostGameplayPolicyLine(
    string PolicyId,
    string OwnerId,
    HostGameplayPolicyKind Kind,
    string Name,
    string? Description,
    int Version,
    decimal Multiplier,
    bool Active,
    bool Effective,
    string? Note);

/// <summary>一次玩法操作的基础值、最终值、综合倍率及适用策略明细（不含余数原始数值）。</summary>
public sealed record HostGameplayQuote(
    HostGameplayOperationKind Operation,
    int Quantity,
    int GoldBasePerUnit,
    int GoldBaseCost,
    int GoldCost,
    decimal GoldMultiplier,
    int? MaterialConsumptionBase,
    int? MaterialConsumption,
    decimal MaterialConsumptionMultiplier,
    int? OutputQuantityBase,
    int? OutputQuantity,
    decimal OutputQuantityMultiplier,
    IReadOnlyList<HostGameplayPolicyLine> Policies);

/// <summary>权威玩法预览结果；Blocked 时携带稳定错误代码且不产生副作用。</summary>
public sealed record HostGameplayQuoteResult(
    HostGameplayQuoteStatus Status,
    string? ErrorCode = null,
    HostGameplayQuote? Quote = null,
    long CoreRevision = 0,
    long BreedingRevision = 0);

/// <summary>育种工作台玩法预览请求：仅提交槽位/数量/操作，由 Host 读取真实实体构建权威上下文。</summary>
public sealed record HostGameplayPreviewRequest(
    HostGameplayOperationKind Operation,
    int SourceSlot,
    int SecondSlot = -1,
    int Quantity = 1,
    bool Cross = false,
    int? TransplantReductionDays = null);

/// <summary>由可信模组注册的通用玩法解锁规则定义；仅以只读上下文求值，不直接修改实体或存档。</summary>
public sealed record HostGameplayUnlockDefinition(
    string Id,
    HostGameplayPolicyScope Scope,
    string Name,
    int Version = 1,
    string? Description = null);

/// <summary>当前已注册基础规则与策略的只读摘要（冻结后不可变）。</summary>
public sealed record HostGameplayPolicySnapshot(
    bool Frozen,
    IReadOnlyList<HostGameplayBaseRuleDefinition> BaseRules,
    IReadOnlyList<HostGameplayPolicyDefinition> Policies)
{
    /// <summary>B6.2 已注册工程解锁规则只读摘要；旧调用方未读取该增量属性时行为不变</summary>
    public IReadOnlyList<HostEngineeringUnlockDefinition> EngineeringUnlocks {get;init;}=Array.Empty<HostEngineeringUnlockDefinition>();
    /// <summary>Alpha.2 已注册通用玩法解锁规则（如 Base 科研技术）只读摘要；无规则时为空，独立 Host 保持默认开放</summary>
    public IReadOnlyList<HostGameplayUnlockDefinition> GameplayUnlocks {get;init;}=Array.Empty<HostGameplayUnlockDefinition>();
}

/// <summary>按注册者命名空间受限的基础规则与三类策略注册入口；不提供任意事务修改能力。</summary>
public interface IGeneticsHostPolicyRegistry
{
    HostGameplayPolicyRegistrationStatus RegisterBaseRule(HostGameplayBaseRuleDefinition rule);
    HostGameplayPolicyRegistrationStatus RegisterGoldFeePolicy(HostGameplayPolicyDefinition policy,
        Func<HostGameplayPolicyContext, HostGameplayPolicyAdjustment> evaluate);
    HostGameplayPolicyRegistrationStatus RegisterMaterialConsumptionPolicy(HostGameplayPolicyDefinition policy,
        Func<HostGameplayPolicyContext, HostGameplayPolicyAdjustment> evaluate);
    HostGameplayPolicyRegistrationStatus RegisterOutputQuantityPolicy(HostGameplayPolicyDefinition policy,
        Func<HostGameplayPolicyContext, HostGameplayPolicyAdjustment> evaluate);
    /// <summary>B6.2 注册工程操作解锁规则（只读上下文返回是否允许）；冻结后返回 Closed</summary>
    HostGameplayPolicyRegistrationStatus RegisterEngineeringUnlock(HostEngineeringUnlockDefinition definition,
        Func<HostEngineeringUnlockContext, bool> evaluate);
    /// <summary>
    /// Alpha.2 注册通用玩法解锁规则（只读上下文返回是否允许）；冻结后返回 Closed。
    /// 仅支持 Nursery、ArtificialHybridization、BatchClaim、UprootPlant、ExperimentalPlanting；
    /// Extraction 与 GeneEditing 必须通过 RegisterEngineeringUnlock 注册。
    /// 未注册规则的操作保持默认开放，独立 Host/第三方通用遗传能力不强制依赖 Base。
    /// </summary>
    HostGameplayPolicyRegistrationStatus RegisterGameplayUnlock(HostGameplayUnlockDefinition definition,
        Func<HostGameplayPolicyContext, bool> evaluate) => HostGameplayPolicyRegistrationStatus.Closed;
}

/// <summary>自然授粉成功率设置注册结果；仅在规则冻结前的启动窗口开放。</summary>
public enum HostNaturalPollinationSettingsRegistrationStatus
{
    Registered,
    Closed,
    Unauthorized,
    InvalidOrDuplicate
}

/// <summary>
/// 自然授粉基础成功率与最终成功率上限设置：取值 0..1，最终成功率按上限封顶。
/// 由已安装的可信玩法所有者在启动窗口注册；Host 未收到注册时使用内置默认 15% / 50%。
/// </summary>
public sealed record HostNaturalPollinationSettings(
    double BaseSuccessRate,
    double MaxSuccessRate,
    int Version = 1)
{
    /// <summary>官方默认基础成功率 15% 与最终上限 50%。</summary>
    public static HostNaturalPollinationSettings Default {get;}=new(0.15,0.50);
}

/// <summary>
/// Host 通用玩法权威策略公共契约：只读策略摘要、无副作用预览与初始化窗口注册；
/// 不暴露交易执行器、可写存储或任意事务修改入口，Host 不依赖 Base/SpaceCore 或具体职业 ID。
/// </summary>
public interface IGeneticsHostGameplayPolicies
{
    /// <summary>读取已注册基础规则与策略摘要；未授权返回 null。</summary>
    HostGameplayPolicySnapshot? GetGameplayPolicies(string ownerId);
    /// <summary>在规则冻结前的初始化窗口内注册本模组命名空间下的基础规则与策略；冻结后返回 false/Closed。</summary>
    bool RegisterGameplayPolicies(string ownerId, Action<IGeneticsHostPolicyRegistry> register);
    /// <summary>按当前权威上下文与已提交余数状态无副作用预览玩法费用/消耗/产出；执行时重新读取可信上下文。</summary>
    HostGameplayQuoteResult PreviewGameplayOperation(string ownerId, HostGameplayPreviewRequest? request);
    /// <summary>注册自然授粉基础成功率与最终上限；仅启动冻结前有效，不覆盖既有设置，非法值明确拒绝。</summary>
    HostNaturalPollinationSettingsRegistrationStatus RegisterNaturalPollinationSettings(string ownerId,
        HostNaturalPollinationSettings? settings);
    /// <summary>读取本所有者注册的自然授粉设置只读副本；未注册或未授权返回 null。</summary>
    HostNaturalPollinationSettings? GetNaturalPollinationSettings(string ownerId);
}

/// <summary>Host 内部自然授粉设置注册表；启动窗口内单次权威注册、冻结后只读、失败中止时清空。</summary>
internal sealed class HostNaturalPollinationSettingsRegistry
{
    private readonly object sync=new();
    private string? ownerId;
    private HostNaturalPollinationSettings? settings;
    private bool closed;

    internal HostNaturalPollinationSettingsRegistrationStatus Register(string? candidateOwner,
        HostNaturalPollinationSettings? candidate,Func<string,bool>? installed)
    {
        lock(sync)
        {
            if(closed)return HostNaturalPollinationSettingsRegistrationStatus.Closed;
            if(string.IsNullOrWhiteSpace(candidateOwner)||installed==null||!installed(candidateOwner)||
                !HostGameplayPolicyRegistry.ValidOwnerId(candidateOwner))
                return HostNaturalPollinationSettingsRegistrationStatus.Unauthorized;
            if(!Valid(candidate)||settings!=null)
                return HostNaturalPollinationSettingsRegistrationStatus.InvalidOrDuplicate;
            ownerId=candidateOwner;
            settings=Copy(candidate!);
            return HostNaturalPollinationSettingsRegistrationStatus.Registered;
        }
    }

    internal HostNaturalPollinationSettings? Get(string? candidateOwner)
    {
        lock(sync)
        {
            if(settings==null||string.IsNullOrWhiteSpace(candidateOwner)||candidateOwner!=ownerId)return null;
            return Copy(settings);
        }
    }

    internal HostNaturalPollinationSettings Effective
    {
        get
        {
            lock(sync)return settings==null?Copy(HostNaturalPollinationSettings.Default):Copy(settings);
        }
    }

    internal void Freeze()
    {
        lock(sync)closed=true;
    }

    internal void Close()
    {
        lock(sync)
        {
            closed=true;
            ownerId=null;
            settings=null;
        }
    }

    private static bool Valid(HostNaturalPollinationSettings? value)=>
        value!=null&&value.Version>=1&&double.IsFinite(value.BaseSuccessRate)&&
        double.IsFinite(value.MaxSuccessRate)&&value.BaseSuccessRate>=0&&value.BaseSuccessRate<=1&&
        value.MaxSuccessRate>=0&&value.MaxSuccessRate<=1;

    private static HostNaturalPollinationSettings Copy(HostNaturalPollinationSettings value)=>
        new(value.BaseSuccessRate,value.MaxSuccessRate,value.Version);
}
