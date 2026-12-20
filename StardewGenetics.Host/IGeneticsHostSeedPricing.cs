using StardewGenetics.Core.Expression;

namespace StardewGenetics.Host;

/// <summary>
/// Alpha R5 种子繁育价值评估策略定义：由可信玩法所有者在启动冻结前注册唯一策略，
/// 只声明元数据与纯计算回调，不包含性状数值、平衡上限或游戏写入能力。
/// </summary>
public sealed record HostSeedValuePolicyDefinition(
    string Name,
    int Version = 1,
    string? Description = null);

/// <summary>已注册种子繁育价值策略的只读快照；Frozen 表示 Host 已关闭注册窗口。</summary>
public sealed record HostSeedValuePolicySnapshot(
    bool Frozen,
    string? OwnerId,
    HostSeedValuePolicyDefinition? Policy);

/// <summary>Host 解析可信种子材料后交给玩法策略的只读表型上下文；不包含物品写入或材料修改能力。</summary>
public sealed record HostSeedValueRequest(
    string SpeciesId,
    string MaterialId,
    string ItemId,
    IReadOnlyList<PhenotypeEffect> Phenotype);

/// <summary>
/// Host 种子繁育价值公共契约：启动冻结前注册唯一纯计算策略，
/// 用于在原版种子最终售价读取层区分种子繁育价值与收获产物市场价值；不提供金币或库存写入入口。
/// </summary>
public interface IGeneticsHostSeedPricing
{
    /// <summary>注册种子繁育价值策略；未安装所有者、非法元数据、重复注册或冻结后明确拒绝。</summary>
    HostMarketPricingRegistrationStatus RegisterSeedValuePolicy(string ownerId,
        HostSeedValuePolicyDefinition? policy,Func<HostSeedValueRequest,double?>? evaluate,
        Func<long>? revisionProvider=null);
    /// <summary>读取已冻结的种子繁育价值策略快照；未授权所有者返回 null。</summary>
    HostSeedValuePolicySnapshot? GetSeedValuePolicy(string ownerId);
}

/// <summary>Host 内部种子繁育价值策略注册表；启动窗口内单策略、去重、有界，冻结后只读。</summary>
internal sealed class HostSeedValueRegistry
{
    internal const int MaximumNameLength=200;
    internal const int MaximumDescriptionLength=1000;

    private readonly object sync=new();
    private HostSeedValuePolicyDefinition? policy;
    private string? registeredOwner;
    private Func<HostSeedValueRequest,double?>? evaluate;
    private Func<long>? revisionProvider;
    private bool frozen;
    private bool closed;

    internal HostMarketPricingRegistrationStatus Register(string? ownerId,
        HostSeedValuePolicyDefinition? candidate,Func<HostSeedValueRequest,double?>? evaluator,
        Func<long>? revision,Func<string,bool>? installed)
    {
        lock(sync)
        {
            if(closed)return HostMarketPricingRegistrationStatus.Closed;
            if(string.IsNullOrWhiteSpace(ownerId)||installed==null||!installed(ownerId)||
                !HostGameplayPolicyRegistry.ValidOwnerId(ownerId))
                return HostMarketPricingRegistrationStatus.Unauthorized;
            if(candidate==null||string.IsNullOrWhiteSpace(candidate.Name)||
                candidate.Name.Length>MaximumNameLength||candidate.Name.Trim()!=candidate.Name||
                (candidate.Description!=null&&candidate.Description.Length>MaximumDescriptionLength)||
                candidate.Version<1||evaluator==null)
                return HostMarketPricingRegistrationStatus.InvalidOrDuplicate;
            if(policy!=null)return HostMarketPricingRegistrationStatus.InvalidOrDuplicate;
            registeredOwner=ownerId;
            policy=new HostSeedValuePolicyDefinition(candidate.Name,candidate.Version,candidate.Description);
            evaluate=evaluator;
            revisionProvider=revision;
            return HostMarketPricingRegistrationStatus.Registered;
        }
    }

    internal void Freeze()
    {
        lock(sync)
        {
            closed=true;
            frozen=true;
        }
    }

    internal void Close()
    {
        lock(sync)
        {
            closed=true;
            frozen=false;
            policy=null;
            registeredOwner=null;
            evaluate=null;
            revisionProvider=null;
        }
    }

    internal Func<HostSeedValueRequest,double?>? Resolver
    {
        get{lock(sync)return evaluate;}
    }

    internal Func<long>? RevisionProvider
    {
        get{lock(sync)return revisionProvider;}
    }

    internal HostSeedValuePolicySnapshot Snapshot()
    {
        lock(sync)
        {
            var copy=policy==null
                ?null
                :new HostSeedValuePolicyDefinition(policy.Name,policy.Version,policy.Description);
            return new HostSeedValuePolicySnapshot(frozen,registeredOwner,copy);
        }
    }
}
