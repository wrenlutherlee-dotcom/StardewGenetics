namespace StardewGenetics.Host;

/// <summary>收获遗传性状策略注册结果；注册只在规则冻结前的启动窗口开放。</summary>
public enum HostHarvestTraitRegistrationStatus
{
    Registered,
    Closed,
    Unauthorized,
    ForeignNamespace,
    InvalidOrDuplicate,
    LimitReached
}

/// <summary>作物遗传性状效果类别：产量、再生速度、持续收获与抗鸟害。</summary>
public enum HostHarvestTraitKind
{
    /// <summary>额外产量期望：整数部分固定获得，小数部分为一次概率抽取。</summary>
    YieldBonus,
    /// <summary>再生速度倍率：按原版再生天数除以倍率计算整数天，最低 1 天。</summary>
    RegrowthSpeed,
    /// <summary>持续收获：一次性作物表达后保留原植株并进入再生状态。</summary>
    ContinuousHarvest,
    /// <summary>抗鸟害：表型值 0–1 表示乌鸦侵害时的抵抗概率。</summary>
    BirdResistance
}

/// <summary>
/// B9.5 收获遗传性状策略：由可信玩法所有者声明用于收获产量与再生周期的数值效果 ID，
/// 只描述效果语义归属，不包含性状数值、平衡上限、概率规则或游戏写入能力。
/// </summary>
public sealed record HostHarvestTraitPolicyDefinition(
    string EffectId,
    HostHarvestTraitKind Kind,
    string Name,
    int Version = 1,
    string? Description = null);

/// <summary>已注册收获遗传性状策略的只读快照；Frozen 表示 Host 已关闭注册窗口。</summary>
public sealed record HostHarvestTraitPolicySnapshot(
    bool Frozen,
    IReadOnlyList<HostHarvestTraitPolicyDefinition> Policies);

/// <summary>
/// Host 遗传收获性状策略公共契约：启动冻结前注册本模组命名空间内的产量/再生效果 ID，
/// 由 Host 统一解析植株表型并接入既有收获联合事务；不提供材料、库存或金币写入入口。
/// </summary>
public interface IGeneticsHostHarvestTraits
{
    /// <summary>注册产量或再生效果 ID；未安装所有者、跨命名空间、非法元数据、重复 ID 或冻结后明确拒绝。</summary>
    HostHarvestTraitRegistrationStatus RegisterHarvestTraitPolicy(string ownerId,
        HostHarvestTraitPolicyDefinition? policy);
    /// <summary>读取已冻结的收获性状策略快照；未授权所有者返回 null。</summary>
    HostHarvestTraitPolicySnapshot? GetHarvestTraitPolicies(string ownerId);
}

/// <summary>Host 内部收获性状策略注册表；启动窗口内命名空间隔离、去重、有界，冻结后只读。</summary>
internal sealed class HostHarvestTraitRegistry
{
    internal const int MaximumRegistrations=16;
    internal const int MaximumIdentifierLength=200;
    internal const int MaximumNameLength=200;
    internal const int MaximumDescriptionLength=1000;

    private readonly object sync=new();
    private readonly List<HostHarvestTraitPolicyDefinition> entries=new();
    private readonly Dictionary<string,HostHarvestTraitPolicyDefinition> byEffect=new(StringComparer.Ordinal);
    private IReadOnlySet<string> yieldEffectIds=new HashSet<string>(StringComparer.Ordinal);
    private IReadOnlySet<string> regrowthEffectIds=new HashSet<string>(StringComparer.Ordinal);
    private IReadOnlySet<string> continuousHarvestEffectIds=new HashSet<string>(StringComparer.Ordinal);
    private IReadOnlySet<string> birdResistanceEffectIds=new HashSet<string>(StringComparer.Ordinal);
    private bool frozen;
    private bool closed;

    internal HostHarvestTraitRegistrationStatus Register(string? ownerId,
        HostHarvestTraitPolicyDefinition? policy,Func<string,bool>? installed)
    {
        lock(sync)
        {
            if(closed)return HostHarvestTraitRegistrationStatus.Closed;
            if(string.IsNullOrWhiteSpace(ownerId)||installed==null||!installed(ownerId)||
                !HostGameplayPolicyRegistry.ValidOwnerId(ownerId))
                return HostHarvestTraitRegistrationStatus.Unauthorized;
            if(policy==null||string.IsNullOrWhiteSpace(policy.EffectId)||
                policy.EffectId.Length>MaximumIdentifierLength||policy.EffectId.Trim()!=policy.EffectId)
                return HostHarvestTraitRegistrationStatus.InvalidOrDuplicate;
            string prefix=ownerId+".";
            if(!policy.EffectId.StartsWith(prefix,StringComparison.Ordinal))
                return HostHarvestTraitRegistrationStatus.ForeignNamespace;
            if(!HostGameplayPolicyRegistry.ValidScopedId(ownerId,policy.EffectId)||
                !Enum.IsDefined(typeof(HostHarvestTraitKind),policy.Kind)||
                string.IsNullOrWhiteSpace(policy.Name)||policy.Name.Length>MaximumNameLength||
                policy.Name.Trim()!=policy.Name||(policy.Description!=null&&
                    policy.Description.Length>MaximumDescriptionLength)||policy.Version<1)
                return HostHarvestTraitRegistrationStatus.InvalidOrDuplicate;
            if(byEffect.ContainsKey(policy.EffectId))
                return HostHarvestTraitRegistrationStatus.InvalidOrDuplicate;
            if(entries.Count>=MaximumRegistrations)
                return HostHarvestTraitRegistrationStatus.LimitReached;
            var normalized=new HostHarvestTraitPolicyDefinition(policy.EffectId,policy.Kind,policy.Name,
                policy.Version,policy.Description);
            entries.Add(normalized);
            byEffect.Add(normalized.EffectId,normalized);
            return HostHarvestTraitRegistrationStatus.Registered;
        }
    }

    internal void Freeze()
    {
        lock(sync)
        {
            closed=true;
            frozen=true;
            yieldEffectIds=new HashSet<string>(entries
                .Where(item=>item.Kind==HostHarvestTraitKind.YieldBonus)
                .Select(item=>item.EffectId),StringComparer.Ordinal);
            regrowthEffectIds=new HashSet<string>(entries
                .Where(item=>item.Kind==HostHarvestTraitKind.RegrowthSpeed)
                .Select(item=>item.EffectId),StringComparer.Ordinal);
            continuousHarvestEffectIds=new HashSet<string>(entries
                .Where(item=>item.Kind==HostHarvestTraitKind.ContinuousHarvest)
                .Select(item=>item.EffectId),StringComparer.Ordinal);
            birdResistanceEffectIds=new HashSet<string>(entries
                .Where(item=>item.Kind==HostHarvestTraitKind.BirdResistance)
                .Select(item=>item.EffectId),StringComparer.Ordinal);
        }
    }

    internal void Close()
    {
        lock(sync)
        {
            closed=true;
            frozen=false;
            entries.Clear();
            byEffect.Clear();
            yieldEffectIds=new HashSet<string>(StringComparer.Ordinal);
            regrowthEffectIds=new HashSet<string>(StringComparer.Ordinal);
            continuousHarvestEffectIds=new HashSet<string>(StringComparer.Ordinal);
            birdResistanceEffectIds=new HashSet<string>(StringComparer.Ordinal);
        }
    }

    internal IReadOnlySet<string> YieldEffectIds
    {
        get{lock(sync)return yieldEffectIds;}
    }

    internal IReadOnlySet<string> RegrowthEffectIds
    {
        get{lock(sync)return regrowthEffectIds;}
    }

    internal IReadOnlySet<string> ContinuousHarvestEffectIds
    {
        get{lock(sync)return continuousHarvestEffectIds;}
    }

    internal IReadOnlySet<string> BirdResistanceEffectIds
    {
        get{lock(sync)return birdResistanceEffectIds;}
    }

    internal HostHarvestTraitPolicySnapshot Snapshot()
    {
        lock(sync)
        {
            var policies=entries.OrderBy(item=>item.EffectId,StringComparer.Ordinal)
                .Select(item=>new HostHarvestTraitPolicyDefinition(item.EffectId,item.Kind,item.Name,
                    item.Version,item.Description)).ToArray();
            return new HostHarvestTraitPolicySnapshot(frozen,policies);
        }
    }
}
