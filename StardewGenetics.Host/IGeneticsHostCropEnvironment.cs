namespace StardewGenetics.Host;

/// <summary>作物抗逆环境策略的启动期注册结果。</summary>
public enum HostCropEnvironmentRegistrationStatus
{
    Registered,
    Closed,
    Unauthorized,
    ForeignNamespace,
    InvalidOrDuplicate,
    LimitReached
}

/// <summary>原版季节的无依赖抽象；数值与 HostCropSeasonMask 的位定义一致。</summary>
public enum HostCropSeason
{
    Spring=0,
    Summer=1,
    Fall=2,
    Winter=3
}

/// <summary>一个或多个原版季节的掩码。</summary>
[Flags]
public enum HostCropSeasonMask
{
    None=0,
    Spring=1<<0,
    Summer=1<<1,
    Fall=1<<2,
    Winter=1<<3,
    All=Spring|Summer|Fall|Winter
}

/// <summary>季节扩展规则可要求的抗性类别；“冷热任一较高值”使用 Cold|Heat。</summary>
[Flags]
public enum HostCropToleranceKind
{
    None=0,
    Cold=1,
    Heat=2
}

/// <summary>
/// 一条跨季扩展规则：所有 NativeSeasons 中的适宜季节分别指向 TargetSeasons；
/// GrowthThreshold 用于继续生长、存活和冬季保留，PlantingThreshold 仅用于播种。阈值均为包含边界值。
/// </summary>
public sealed record HostCropSeasonExtensionRule(
    HostCropSeasonMask NativeSeasons,
    HostCropSeasonMask TargetSeasons,
    HostCropToleranceKind RequiredTolerances,
    double GrowthThreshold,
    double PlantingThreshold);

/// <summary>一条耐旱保护阈值：抗性达到 MinimumResistance 时，连续缺水 ProtectedDays 天内仍可生长。</summary>
public sealed record HostCropDroughtProtectionRule(double MinimumResistance,int ProtectedDays);

/// <summary>
/// 由已安装的可信玩法所有者维护的完整作物环境策略：三个抗性效果 ID、季节扩展规则与耐旱保护阈值。
/// Host 只保存并执行该数据，不内置官方平衡数值或物种模板。
/// </summary>
public sealed record HostCropEnvironmentPolicyDefinition(
    string ColdEffectId,
    string HeatEffectId,
    string DroughtEffectId,
    IReadOnlyList<HostCropSeasonExtensionRule> SeasonRules,
    IReadOnlyList<HostCropDroughtProtectionRule> DroughtProtectionRules,
    string Name,
    int Version=1,
    string? Description=null);

/// <summary>单次表型读取得到的三种抗性原始值；缺失或非法值以 null 表示且不赋予额外保护。</summary>
public sealed record HostCropToleranceValues(double? ColdTolerance,double? HeatTolerance,double? DroughtTolerance)
{
    /// <summary>没有可用抗性表达时的安全空值。</summary>
    public static HostCropToleranceValues Empty {get;}=new(null,null,null);
}

/// <summary>已注册作物环境策略的只读快照。</summary>
public sealed record HostCropEnvironmentPolicySnapshot(
    bool Frozen,
    IReadOnlyList<HostCropEnvironmentPolicyDefinition> Policies);

/// <summary>
/// 作物环境策略公共契约：启动冻结前注册本模组命名空间内的抗逆效果与阈值规则，
/// 由 Host 统一接入季节生长/存活、播种与每日缺水判断；不提供作物、库存或存档写入入口。
/// </summary>
public interface IGeneticsHostCropEnvironment
{
    /// <summary>注册完整作物环境策略；未安装所有者、跨命名空间、非法规则、重复策略或冻结后明确拒绝。</summary>
    HostCropEnvironmentRegistrationStatus RegisterCropEnvironmentPolicy(string ownerId,
        HostCropEnvironmentPolicyDefinition? policy);
    /// <summary>读取已冻结的作物环境策略快照；未授权所有者返回 null。</summary>
    HostCropEnvironmentPolicySnapshot? GetCropEnvironmentPolicies(string ownerId);
}

/// <summary>
/// 季节与耐旱的统一纯规则计算。所有阈值来自已注册策略，使用未四舍五入的原始数值并采用包含边界值比较；
/// 不读取游戏地点、水分或存档，不修改任何实体。
/// </summary>
public static class HostCropEnvironmentRules
{
    /// <summary>策略允许的最大季节规则数量。</summary>
    public const int MaximumSeasonRules=32;
    /// <summary>策略允许的最大耐旱阈值数量。</summary>
    public const int MaximumDroughtRules=16;
    /// <summary>策略允许的最大连续保护天数。</summary>
    public const int MaximumProtectedDays=3650;
    private const int MaximumIdentifierLength=200;
    private const int MaximumNameLength=200;
    private const int MaximumDescriptionLength=1000;

    /// <summary>校验策略结构、阈值范围、位掩码与重复项；不检查所有者命名空间。</summary>
    public static bool IsValidPolicy(HostCropEnvironmentPolicyDefinition? policy)
    {
        if(policy==null||!ValidIdentifier(policy.ColdEffectId)||!ValidIdentifier(policy.HeatEffectId)||
            !ValidIdentifier(policy.DroughtEffectId)||
            string.Equals(policy.ColdEffectId,policy.HeatEffectId,StringComparison.Ordinal)||
            string.Equals(policy.ColdEffectId,policy.DroughtEffectId,StringComparison.Ordinal)||
            string.Equals(policy.HeatEffectId,policy.DroughtEffectId,StringComparison.Ordinal)||
            !ValidName(policy.Name)||(policy.Description!=null&&
                (policy.Description.Length>MaximumDescriptionLength||policy.Description.Trim()!=policy.Description))||
            policy.Version<1||policy.SeasonRules==null||policy.DroughtProtectionRules==null||
            policy.SeasonRules.Count>MaximumSeasonRules||
            policy.DroughtProtectionRules.Count>MaximumDroughtRules||
            (policy.SeasonRules.Count==0&&policy.DroughtProtectionRules.Count==0))
            return false;

        var seasonKeys=new HashSet<string>(StringComparer.Ordinal);
        foreach(var rule in policy.SeasonRules)
        {
            if(rule==null||!ValidSeasonMask(rule.NativeSeasons)||!ValidSeasonMask(rule.TargetSeasons)||
                (rule.NativeSeasons&rule.TargetSeasons)!=HostCropSeasonMask.None||
                rule.RequiredTolerances is not (HostCropToleranceKind.Cold or HostCropToleranceKind.Heat or
                    (HostCropToleranceKind.Cold|HostCropToleranceKind.Heat))||
                !ValidThreshold(rule.GrowthThreshold)||!ValidThreshold(rule.PlantingThreshold)||
                rule.GrowthThreshold>rule.PlantingThreshold)
                return false;
            string key=((int)rule.NativeSeasons).ToString(System.Globalization.CultureInfo.InvariantCulture)+"|"+
                ((int)rule.TargetSeasons).ToString(System.Globalization.CultureInfo.InvariantCulture)+"|"+
                ((int)rule.RequiredTolerances).ToString(System.Globalization.CultureInfo.InvariantCulture);
            if(!seasonKeys.Add(key))return false;
        }
        var droughtThresholds=new HashSet<double>();
        foreach(var rule in policy.DroughtProtectionRules)
        {
            if(rule==null||!double.IsFinite(rule.MinimumResistance)||
                rule.MinimumResistance<=0||rule.MinimumResistance>1||
                rule.ProtectedDays<1||rule.ProtectedDays>MaximumProtectedDays||
                !droughtThresholds.Add(rule.MinimumResistance))
                return false;
        }
        return true;
    }

    /// <summary>按未四舍五入的支持值与包含边界值阈值，返回允许生长/存活的原版季节集合。</summary>
    public static HostCropSeasonMask AllowedSeasons(HostCropEnvironmentPolicyDefinition? policy,
        IReadOnlyList<HostCropSeason>? nativeSeasons,HostCropToleranceValues? values,bool forPlanting,
        bool ignoreSeasons)
    {
        if(ignoreSeasons)return HostCropSeasonMask.All;
        HostCropSeasonMask native=NativeMask(nativeSeasons);
        if(!IsValidPolicy(policy))return native;
        HostCropSeasonMask allowed=native;
        for(int season=0;season<4;season++)
        {
            HostCropSeasonMask target=(HostCropSeasonMask)(1<<season);
            if((native&target)!=HostCropSeasonMask.None||(allowed&target)!=HostCropSeasonMask.None)continue;
            foreach(var rule in policy!.SeasonRules)
            {
                if((rule.NativeSeasons&native)==HostCropSeasonMask.None||
                    (rule.TargetSeasons&target)==HostCropSeasonMask.None)continue;
                double threshold=forPlanting?rule.PlantingThreshold:rule.GrowthThreshold;
                if(Meets(values,rule.RequiredTolerances,threshold))
                {
                    allowed|=target;
                    break;
                }
            }
        }
        return allowed;
    }

    /// <summary>判定目标季节是否允许继续生长/存活或播种；原版不限季节环境始终返回 true。</summary>
    public static bool AllowsSeason(HostCropEnvironmentPolicyDefinition? policy,
        IReadOnlyList<HostCropSeason>? nativeSeasons,HostCropSeason target,HostCropToleranceValues? values,
        bool forPlanting,bool ignoreSeasons)=>
        (AllowedSeasons(policy,nativeSeasons,values,forPlanting,ignoreSeasons)&MaskFor(target))!=HostCropSeasonMask.None;

    /// <summary>按原始耐旱值返回当前连续缺水可无水的最大天数；无保护返回 0。</summary>
    public static int DroughtProtectionDays(HostCropEnvironmentPolicyDefinition? policy,
        HostCropToleranceValues? values)
    {
        if(!IsValidPolicy(policy)||values?.DroughtTolerance is not double value||
            !double.IsFinite(value)||value<=0)return 0;
        int days=0;
        foreach(var rule in policy!.DroughtProtectionRules)
            if(value>=rule.MinimumResistance&&rule.ProtectedDays>days)days=rule.ProtectedDays;
        return days;
    }

    /// <summary>返回单个季节对应的单位掩码。</summary>
    public static HostCropSeasonMask MaskFor(HostCropSeason season)=>season switch
    {
        HostCropSeason.Spring=>HostCropSeasonMask.Spring,
        HostCropSeason.Summer=>HostCropSeasonMask.Summer,
        HostCropSeason.Fall=>HostCropSeasonMask.Fall,
        HostCropSeason.Winter=>HostCropSeasonMask.Winter,
        _=>HostCropSeasonMask.None
    };

    /// <summary>将季节列表合并为掩码；忽略重复项。</summary>
    public static HostCropSeasonMask NativeMask(IReadOnlyList<HostCropSeason>? seasons)
    {
        HostCropSeasonMask mask=HostCropSeasonMask.None;
        if(seasons==null)return mask;
        foreach(var season in seasons)
        {
            if(!Enum.IsDefined(typeof(HostCropSeason),season))continue;
            mask|=MaskFor(season);
        }
        return mask;
    }

    private static bool Meets(HostCropToleranceValues? values,HostCropToleranceKind required,double threshold)
    {
        if(values==null||!double.IsFinite(threshold))return false;
        double cold=FiniteOrZero(values.ColdTolerance);
        double heat=FiniteOrZero(values.HeatTolerance);
        return required switch
        {
            HostCropToleranceKind.Cold=>cold>=threshold,
            HostCropToleranceKind.Heat=>heat>=threshold,
            HostCropToleranceKind.Cold|HostCropToleranceKind.Heat=>Math.Max(cold,heat)>=threshold,
            _=>false
        };
    }

    private static double FiniteOrZero(double? value)=>
        value is double numeric&&double.IsFinite(numeric)?numeric:0d;

    private static bool ValidSeasonMask(HostCropSeasonMask mask)=>
        mask!=HostCropSeasonMask.None&&(mask&~HostCropSeasonMask.All)==HostCropSeasonMask.None;

    private static bool ValidThreshold(double value)=>double.IsFinite(value)&&value>0&&value<=1;

    private static bool ValidIdentifier(string? value)=>
        !string.IsNullOrWhiteSpace(value)&&value.Length<=MaximumIdentifierLength&&value.Trim()==value;

    private static bool ValidName(string? value)=>
        !string.IsNullOrWhiteSpace(value)&&value.Length<=MaximumNameLength&&value.Trim()==value;
}

/// <summary>Host 内部作物环境策略注册表；启动窗口内命名空间隔离、每所有者单策略、冻结后只读。</summary>
internal sealed class HostCropEnvironmentRegistry
{
    internal const int MaximumRegistrations=8;

    private readonly object sync=new();
    private readonly List<HostCropEnvironmentPolicyDefinition> entries=new();
    private readonly HashSet<string> owners=new(StringComparer.Ordinal);
    private readonly HashSet<string> effectIds=new(StringComparer.Ordinal);
    private bool frozen;
    private bool closed;

    internal HostCropEnvironmentRegistrationStatus Register(string? ownerId,
        HostCropEnvironmentPolicyDefinition? policy,Func<string,bool>? installed)
    {
        lock(sync)
        {
            if(closed)return HostCropEnvironmentRegistrationStatus.Closed;
            if(string.IsNullOrWhiteSpace(ownerId)||installed==null||!installed(ownerId)||
                !HostGameplayPolicyRegistry.ValidOwnerId(ownerId))
                return HostCropEnvironmentRegistrationStatus.Unauthorized;
            if(policy==null||!HostCropEnvironmentRules.IsValidPolicy(policy))
                return HostCropEnvironmentRegistrationStatus.InvalidOrDuplicate;
            string[] ids={policy.ColdEffectId,policy.HeatEffectId,policy.DroughtEffectId};
            if(ids.Any(id=>!id.StartsWith(ownerId+".",StringComparison.Ordinal)))
                return HostCropEnvironmentRegistrationStatus.ForeignNamespace;
            if(ids.Any(id=>!HostGameplayPolicyRegistry.ValidScopedId(ownerId,id)))
                return HostCropEnvironmentRegistrationStatus.InvalidOrDuplicate;
            if(owners.Contains(ownerId)||ids.Any(effectIds.Contains))
                return HostCropEnvironmentRegistrationStatus.InvalidOrDuplicate;
            if(entries.Count>=MaximumRegistrations)
                return HostCropEnvironmentRegistrationStatus.LimitReached;
            var normalized=Copy(policy);
            entries.Add(normalized);
            owners.Add(ownerId);
            foreach(var id in ids)effectIds.Add(id);
            return HostCropEnvironmentRegistrationStatus.Registered;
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
            entries.Clear();
            owners.Clear();
            effectIds.Clear();
        }
    }

    internal IReadOnlyList<HostCropEnvironmentPolicyDefinition> Policies
    {
        get{lock(sync)return entries.ToArray();}
    }

    internal HostCropEnvironmentPolicySnapshot Snapshot()
    {
        lock(sync)
        {
            var policies=entries.OrderBy(item=>item.Name,StringComparer.Ordinal)
                .ThenBy(item=>item.ColdEffectId,StringComparer.Ordinal)
                .Select(Copy).ToArray();
            return new(frozen,policies);
        }
    }

    private static HostCropEnvironmentPolicyDefinition Copy(HostCropEnvironmentPolicyDefinition policy)=>
        new(policy.ColdEffectId,policy.HeatEffectId,policy.DroughtEffectId,
            Array.AsReadOnly(policy.SeasonRules.ToArray()),
            Array.AsReadOnly(policy.DroughtProtectionRules.ToArray()),
            policy.Name,policy.Version,policy.Description);
}
