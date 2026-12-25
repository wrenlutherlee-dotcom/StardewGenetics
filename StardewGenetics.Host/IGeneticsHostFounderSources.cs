namespace StardewGenetics.Host;

/// <summary>首次始祖初始化的可选来源上下文；来源类型与可选来源标识均为确定性字符串标识。</summary>
public sealed record HostFounderSourceRequest(string SpeciesId,string SourceType,string? SourceId=null)
{
    /// <summary>是否声明了精确来源标识；为 false 时仅允许通用来源类型匹配。</summary>
    public bool HasSourceId=>SourceId!=null;
}

/// <summary>来源上下文解析状态；Default 表示无匹配并走既有默认初始化，Failed 表示配置或解析失败必须拒绝。</summary>
public enum HostFounderSourceResolutionStatus
{
    Default,
    Mapped,
    Failed
}

/// <summary>来源上下文解析结果；Mapped 必须携带已注册命名始祖群名称，其余状态不得携带群体。</summary>
public sealed record HostFounderSourceResolution(HostFounderSourceResolutionStatus Status,string? Population=null)
{
    /// <summary>商店来源可选回传的单件变异概率；其他来源或未提供时为 null（按 0 处理）。</summary>
    public double? ShopVariantChance {get;init;}
    /// <summary>无匹配，走既有默认初始化路径。</summary>
    public static HostFounderSourceResolution Default=>new(HostFounderSourceResolutionStatus.Default);
    /// <summary>解析失败；Host 必须拒绝本次初始化且不产生部分写入。</summary>
    public static HostFounderSourceResolution Failed=>new(HostFounderSourceResolutionStatus.Failed);
    /// <summary>解析到指定命名始祖群。</summary>
    public static HostFounderSourceResolution Mapped(string population)=>new(HostFounderSourceResolutionStatus.Mapped,population);
}

/// <summary>Host 来源解析器注册结果；重复注册不覆盖既有解析器。</summary>
public enum HostFounderSourceRegistrationStatus
{
    Registered,
    Closed,
    Unauthorized,
    InvalidOrDuplicate
}

/// <summary>来源类型/来源标识的确定性标识规则与解析边界。</summary>
public static class HostFounderSourceIdentifier
{
    /// <summary>来源类型与来源标识允许的最大长度。</summary>
    public const int MaxLength=128;

    /// <summary>校验标识是否为 1–128 字符的点分段标识（段字符限字母/数字/下划线/连字符，Ordinal 区分大小写）。</summary>
    public static bool IsValid(string? value)
    {
        if(string.IsNullOrWhiteSpace(value)||value.Length>MaxLength)return false;
        if(value[0]=='.'||value[^1]=='.')return false;
        foreach(string segment in value.Split('.'))
        {
            if(segment.Length==0)return false;
            foreach(char c in segment)
                if(!((c>='a'&&c<='z')||(c>='A'&&c<='Z')||(c>='0'&&c<='9')||c=='_'||c=='-'))
                    return false;
        }
        return true;
    }

    /// <summary>
    /// 规范化可选来源上下文：两字段均为 null 表示无来源；来源标识非 null 时必须同时提供合法来源类型；
    /// 空白、空字符串或非法字符不被视为有效标识，也不会被当作 null。
    /// </summary>
    public static bool TryNormalizeOptional(string? sourceType,string? sourceId,
        out string? normalizedType,out string? normalizedId)
    {
        normalizedType=null;
        normalizedId=null;
        if(sourceType==null)return sourceId==null;
        if(!IsValid(sourceType))return false;
        if(sourceId!=null&&!IsValid(sourceId))return false;
        normalizedType=sourceType;
        normalizedId=sourceId;
        return true;
    }
}

/// <summary>
/// Host 来源映射解析接入契约：已安装扩展可在 Host 初始化后注册唯一解析器；
/// 解析策略与内容加载由注册方负责，Host 仅在首次始祖初始化前调用并验证结果。
/// </summary>
public interface IGeneticsHostFounderSources
{
    /// <summary>注册唯一来源解析器；未安装所有者、非法参数、重复注册或已关闭均明确失败，不覆盖既有解析器。</summary>
    HostFounderSourceRegistrationStatus RegisterFounderSourceResolver(string ownerId,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolve);
}

/// <summary>Host 内部来源解析器注册表；最多一个解析器，无解析器时按无匹配默认路径处理。</summary>
internal sealed class HostFounderSourceRegistry
{
    private readonly object sync=new();
    private Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolver;
    private bool closed;

    internal HostFounderSourceRegistrationStatus Register(string? ownerId,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolve,Func<string,bool>? installed)
    {
        lock(sync)
        {
            if(closed)return HostFounderSourceRegistrationStatus.Closed;
            if(string.IsNullOrWhiteSpace(ownerId)||installed==null||!installed(ownerId))
                return HostFounderSourceRegistrationStatus.Unauthorized;
            if(resolve==null||resolver!=null)return HostFounderSourceRegistrationStatus.InvalidOrDuplicate;
            resolver=resolve;
            return HostFounderSourceRegistrationStatus.Registered;
        }
    }

    /// <summary>解析来源上下文；无注册解析器或无匹配返回 Default，非法请求/异常/非法结果返回 Failed。</summary>
    internal HostFounderSourceResolution Resolve(HostFounderSourceRequest? request)
    {
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? current;
        lock(sync)current=resolver;
        if(current==null)return HostFounderSourceResolution.Default;
        if(request==null||string.IsNullOrWhiteSpace(request.SpeciesId)||
            !HostFounderSourceIdentifier.IsValid(request.SourceType)||
            (request.SourceId!=null&&!HostFounderSourceIdentifier.IsValid(request.SourceId)))
            return HostFounderSourceResolution.Failed;
        HostFounderSourceResolution? result;
        try{result=current(request);}
        catch{return HostFounderSourceResolution.Failed;}
        if(result==null)return HostFounderSourceResolution.Failed;
        if(result.ShopVariantChance is double chance&&
            (!double.IsFinite(chance)||chance<0||chance>1))
            return HostFounderSourceResolution.Failed;
        return result.Status switch
        {
            HostFounderSourceResolutionStatus.Default when result.Population==null=>result,
            HostFounderSourceResolutionStatus.Mapped when !string.IsNullOrWhiteSpace(result.Population)=>result,
            HostFounderSourceResolutionStatus.Failed when result.Population==null=>result,
            _=>HostFounderSourceResolution.Failed
        };
    }

    internal void Close()
    {
        lock(sync)
        {
            closed=true;
            resolver=null;
        }
    }
}
