namespace StardewGenetics.Host;

/// <summary>遗传市场售价策略注册结果；注册只在规则冻结前的启动窗口开放。</summary>
public enum HostMarketPricingRegistrationStatus
{
    Registered,
    Closed,
    Unauthorized,
    ForeignNamespace,
    InvalidOrDuplicate,
    LimitReached
}

/// <summary>
/// B9.4 市场价值效果策略：由可信玩法所有者声明用于遗传售价的数值效果 ID，
/// 只描述效果语义归属，不包含性状数值、平衡上限或游戏写入能力。
/// </summary>
public sealed record HostMarketValuePolicyDefinition(
    string EffectId,
    string Name,
    int Version = 1,
    string? Description = null);

/// <summary>已注册市场价值效果策略的只读快照；Frozen 表示 Host 已关闭注册窗口。</summary>
public sealed record HostMarketValuePolicySnapshot(
    bool Frozen,
    IReadOnlyList<HostMarketValuePolicyDefinition> Policies);

/// <summary>
/// Host 遗传售价经济策略公共契约：启动冻结前注册本模组命名空间内的市场价值效果 ID，
/// 由 Host 统一解析材料身份、读取当前表型并接入原版售价读取层；不提供金币/库存写入入口。
/// </summary>
public interface IGeneticsHostMarketPricing
{
    /// <summary>注册市场价值效果 ID；未安装所有者、跨命名空间、非法元数据、重复 ID 或冻结后明确拒绝。</summary>
    HostMarketPricingRegistrationStatus RegisterMarketValuePolicy(string ownerId,
        HostMarketValuePolicyDefinition? policy);
    /// <summary>读取已冻结的市场价值策略快照；未授权所有者返回 null。</summary>
    HostMarketValuePolicySnapshot? GetMarketValuePolicies(string ownerId);
}

/// <summary>Host 内部市场价值效果策略注册表；启动窗口内命名空间隔离、去重、有界，冻结后只读。</summary>
internal sealed class HostMarketPricingRegistry
{
    internal const int MaximumRegistrations=16;
    internal const int MaximumIdentifierLength=200;
    internal const int MaximumNameLength=200;
    internal const int MaximumDescriptionLength=1000;

    private readonly object sync=new();
    private readonly List<HostMarketValuePolicyDefinition> entries=new();
    private readonly Dictionary<string,HostMarketValuePolicyDefinition> byEffect=new(StringComparer.Ordinal);
    private IReadOnlySet<string> effectIds=new HashSet<string>(StringComparer.Ordinal);
    private bool frozen;
    private bool closed;

    internal HostMarketPricingRegistrationStatus Register(string? ownerId,HostMarketValuePolicyDefinition? policy,
        Func<string,bool>? installed)
    {
        lock(sync)
        {
            if(closed)return HostMarketPricingRegistrationStatus.Closed;
            if(string.IsNullOrWhiteSpace(ownerId)||installed==null||!installed(ownerId)||
                !HostGameplayPolicyRegistry.ValidOwnerId(ownerId))
                return HostMarketPricingRegistrationStatus.Unauthorized;
            if(policy==null||string.IsNullOrWhiteSpace(policy.EffectId)||
                policy.EffectId.Length>MaximumIdentifierLength||policy.EffectId.Trim()!=policy.EffectId)
                return HostMarketPricingRegistrationStatus.InvalidOrDuplicate;
            string prefix=ownerId+".";
            if(!policy.EffectId.StartsWith(prefix,StringComparison.Ordinal))
                return HostMarketPricingRegistrationStatus.ForeignNamespace;
            if(!HostGameplayPolicyRegistry.ValidScopedId(ownerId,policy.EffectId)||
                string.IsNullOrWhiteSpace(policy.Name)||policy.Name.Length>MaximumNameLength||
                policy.Name.Trim()!=policy.Name||(policy.Description!=null&&
                    policy.Description.Length>MaximumDescriptionLength)||policy.Version<1)
                return HostMarketPricingRegistrationStatus.InvalidOrDuplicate;
            if(byEffect.ContainsKey(policy.EffectId))return HostMarketPricingRegistrationStatus.InvalidOrDuplicate;
            if(entries.Count>=MaximumRegistrations)return HostMarketPricingRegistrationStatus.LimitReached;
            var normalized=new HostMarketValuePolicyDefinition(policy.EffectId,policy.Name,policy.Version,
                policy.Description);
            entries.Add(normalized);
            byEffect.Add(normalized.EffectId,normalized);
            return HostMarketPricingRegistrationStatus.Registered;
        }
    }

    internal void Freeze()
    {
        lock(sync)
        {
            closed=true;
            frozen=true;
            effectIds=new HashSet<string>(entries.Select(item=>item.EffectId),StringComparer.Ordinal);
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
            effectIds=new HashSet<string>(StringComparer.Ordinal);
        }
    }

    internal IReadOnlySet<string> EffectIds
    {
        get{lock(sync)return effectIds;}
    }

    internal HostMarketValuePolicySnapshot Snapshot()
    {
        lock(sync)
        {
            var policies=entries.OrderBy(item=>item.EffectId,StringComparer.Ordinal)
                .Select(item=>new HostMarketValuePolicyDefinition(item.EffectId,item.Name,item.Version,
                    item.Description)).ToArray();
            return new HostMarketValuePolicySnapshot(frozen,policies);
        }
    }
}
