namespace StardewGenetics.Core.Integration;

public sealed record ObservedNumericProperty(string PropertyId,double Value);
public sealed record ObservedDiscreteProperty(string PropertyId,IReadOnlyList<string> Values);
public sealed record PropertyObservation(string SubjectId,long Revision,
    IReadOnlyList<ObservedNumericProperty> Numeric,IReadOnlyList<ObservedDiscreteProperty> Discrete);
public sealed record NumericPropertyWrite(string PropertyId,double Before,double After);
public sealed record DiscretePropertyWrite(string PropertyId,IReadOnlyList<string> Before,IReadOnlyList<string> After);
public sealed record PropertyWritePlan(string SubjectId,long Revision,
    IReadOnlyList<NumericPropertyWrite> Numeric,IReadOnlyList<DiscretePropertyWrite> Discrete)
{
    /// <summary>写入前比较完整观察值；不执行实际写入。</summary>
    public bool Matches(PropertyObservation current)
    {
        if(!PropertyWritePlanning.Valid(current)||current.SubjectId!=SubjectId||current.Revision!=Revision||
            current.Numeric.Count!=Numeric.Count||current.Discrete.Count!=Discrete.Count)return false;
        return Numeric.All(w=>current.Numeric.Any(p=>p.PropertyId==w.PropertyId&&p.Value==w.Before))&&
            Discrete.All(w=>current.Discrete.Any(p=>p.PropertyId==w.PropertyId&&
                p.Values.ToHashSet(StringComparer.Ordinal).SetEquals(w.Before)));
    }
}

/// <summary>将绝对属性目标与当前观察组合成比较后写入计划，保留无变化属性作为校验条件。</summary>
public static class PropertyWritePlanning
{
    internal static bool Names(IReadOnlyList<string>? values)=>values!=null&&
        values.All(v=>!string.IsNullOrWhiteSpace(v))&&values.Distinct(StringComparer.Ordinal).Count()==values.Count;
    internal static bool Valid(PropertyObservation observation)=>observation!=null&&
        !string.IsNullOrWhiteSpace(observation.SubjectId)&&observation.Revision>=0&&
        observation.Numeric!=null&&observation.Discrete!=null&&
        observation.Numeric.All(p=>p!=null&&!string.IsNullOrWhiteSpace(p.PropertyId)&&double.IsFinite(p.Value))&&
        observation.Discrete.All(p=>p!=null&&!string.IsNullOrWhiteSpace(p.PropertyId)&&Names(p.Values))&&
        observation.Numeric.Select(p=>p.PropertyId).Concat(observation.Discrete.Select(p=>p.PropertyId))
            .Distinct(StringComparer.Ordinal).Count()==observation.Numeric.Count+observation.Discrete.Count;

    public static PropertyWritePlan? Prepare(PropertyObservation observed,
        IReadOnlyList<NumericPropertyTarget> numeric,IReadOnlyList<DiscretePropertyTarget> discrete)
    {
        if(!Valid(observed)||numeric==null||discrete==null||
            numeric.Count!=observed.Numeric.Count||discrete.Count!=observed.Discrete.Count||
            numeric.Any(p=>p==null||string.IsNullOrWhiteSpace(p.PropertyId)||!double.IsFinite(p.Value)||!double.IsFinite(p.Baseline))||
            discrete.Any(p=>p==null||string.IsNullOrWhiteSpace(p.PropertyId)||!Names(p.Values))||
            numeric.Select(p=>p.PropertyId).Distinct(StringComparer.Ordinal).Count()!=numeric.Count||
            discrete.Select(p=>p.PropertyId).Distinct(StringComparer.Ordinal).Count()!=discrete.Count)return null;
        var numbers=numeric.ToDictionary(p=>p.PropertyId,StringComparer.Ordinal);
        var categories=discrete.ToDictionary(p=>p.PropertyId,StringComparer.Ordinal);
        if(observed.Numeric.Any(p=>!numbers.ContainsKey(p.PropertyId))||
            observed.Discrete.Any(p=>!categories.ContainsKey(p.PropertyId)))return null;
        var n=observed.Numeric.OrderBy(p=>p.PropertyId,StringComparer.Ordinal)
            .Select(p=>new NumericPropertyWrite(p.PropertyId,p.Value,numbers[p.PropertyId].Value)).ToArray();
        var d=observed.Discrete.OrderBy(p=>p.PropertyId,StringComparer.Ordinal)
            .Select(p=>new DiscretePropertyWrite(p.PropertyId,Copy(p.Values),Copy(categories[p.PropertyId].Values))).ToArray();
        return new(observed.SubjectId,observed.Revision,Array.AsReadOnly(n),Array.AsReadOnly(d));
    }
    private static IReadOnlyList<string> Copy(IReadOnlyList<string> values)=>
        Array.AsReadOnly(values.OrderBy(v=>v,StringComparer.Ordinal).ToArray());
}
