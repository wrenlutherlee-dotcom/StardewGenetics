namespace StardewGenetics.Core.History;

/// <summary>生命周期状态之间的有向转换定义（含同状态刷新）。</summary>
public sealed record LifecycleTransition(string From, string To);

/// <summary>
/// 核心级生命周期定义注册表：保存内置及扩展注册的状态与转换，
/// 创建或恢复每个存档会话时复用同一组定义。
/// </summary>
public sealed class LifecycleRegistry
{
    public bool IsFrozen {get;private set;}
    /// <summary>是否已注册内置之外的状态或转换定义。</summary>
    public bool HasCustom {get;private set;}
    public void Freeze()=>IsFrozen=true;
    private readonly Dictionary<string,LifecycleState> states=new(StringComparer.Ordinal);
    private readonly HashSet<LifecycleTransition> transitions=new();

    public LifecycleRegistry()
    {
        foreach(var state in LifecycleService.CoreStates)states.Add(state.Id,state);
        foreach(var transition in LifecycleService.CoreTransitions)transitions.Add(transition);
    }

    /// <summary>注册新状态；核心内置状态及重复标识不可重新注册。</summary>
    public bool RegisterState(LifecycleState? state)
    {
        if(IsFrozen || state==null || string.IsNullOrWhiteSpace(state.Id) || states.ContainsKey(state.Id))return false;
        if(!states.TryAdd(state.Id,state))return false;
        HasCustom=true;
        return true;
    }

    /// <summary>注册从非终止状态到已注册状态的转换；重复转换不可重复注册。</summary>
    public bool RegisterTransition(LifecycleTransition? transition)
    {
        if(IsFrozen || transition==null || string.IsNullOrWhiteSpace(transition.From) ||
            string.IsNullOrWhiteSpace(transition.To) ||
            !states.TryGetValue(transition.From,out var from) || from.Terminal ||
            !states.ContainsKey(transition.To) || !transitions.Add(transition))return false;
        HasCustom=true;
        return true;
    }

    /// <summary>导出核心级状态定义只读快照。</summary>
    public IReadOnlyList<LifecycleState> ExportStates()=>Array.AsReadOnly(
        states.Values.OrderBy(s=>s.Id,StringComparer.Ordinal).ToArray());

    /// <summary>导出核心级转换定义只读快照。</summary>
    public IReadOnlyList<LifecycleTransition> ExportTransitions()=>Array.AsReadOnly(
        transitions.OrderBy(t=>t.From,StringComparer.Ordinal).ThenBy(t=>t.To,StringComparer.Ordinal).ToArray());

    /// <summary>将全部核心级定义应用到存档生命周期服务；重复内置项被安全忽略。</summary>
    public void Apply(LifecycleService service)
    {
        ArgumentNullException.ThrowIfNull(service);
        foreach(var state in ExportStates())service.RegisterState(state);
        foreach(var transition in ExportTransitions())service.RegisterTransition(transition.From,transition.To);
    }
}
