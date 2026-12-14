namespace StardewGenetics.Core.Integration;

public enum DiscretePropertyMode { Single, Set }
public enum DiscreteModifierMode { Add, Remove, Override }
public sealed record DiscretePropertyBaseline(string PropertyId,DiscretePropertyMode Mode,
    IReadOnlyList<string> Values,IReadOnlyList<string> AllowedValues);
public sealed record DiscretePropertyModifier(string PropertyId,string SourceId,DiscreteModifierMode Mode,
    IReadOnlyList<string> Values,int Priority=0);
public sealed record DiscretePropertyTarget(string PropertyId,IReadOnlyList<string> Values);

/// <summary>从原始离散属性计算绝对目标；不累积旧效果，不隐式混合颜色。</summary>
public static class DiscreteEffectProjection
{
    private static bool Names(IReadOnlyList<string>? values)=>values!=null&&
        values.All(v=>!string.IsNullOrWhiteSpace(v))&&values.Distinct(StringComparer.Ordinal).Count()==values.Count;
    public static IReadOnlyList<DiscretePropertyTarget>? Calculate(
        IReadOnlyList<DiscretePropertyBaseline> baselines,IReadOnlyList<DiscretePropertyModifier> modifiers)
    {
        if(baselines==null||modifiers==null||baselines.Any(b=>b==null||string.IsNullOrWhiteSpace(b.PropertyId)||
            !Enum.IsDefined(typeof(DiscretePropertyMode),b.Mode)||!Names(b.Values)||!Names(b.AllowedValues)||
            b.AllowedValues.Count==0||b.Values.Any(v=>!b.AllowedValues.Contains(v,StringComparer.Ordinal))||
            b.Mode==DiscretePropertyMode.Single&&b.Values.Count!=1)||
            baselines.Select(b=>b.PropertyId).Distinct(StringComparer.Ordinal).Count()!=baselines.Count)return null;
        var known=baselines.ToDictionary(b=>b.PropertyId,StringComparer.Ordinal);
        if(modifiers.Any(m=>m==null||string.IsNullOrWhiteSpace(m.PropertyId)||string.IsNullOrWhiteSpace(m.SourceId)||
            !known.TryGetValue(m.PropertyId,out var b)||!Enum.IsDefined(typeof(DiscreteModifierMode),m.Mode)||
            !Names(m.Values)||m.Values.Any(v=>!b.AllowedValues.Contains(v,StringComparer.Ordinal))||
            b.Mode==DiscretePropertyMode.Single&&(m.Mode!=DiscreteModifierMode.Override||m.Values.Count!=1))||
            modifiers.Select(m=>(m.PropertyId,m.SourceId)).Distinct().Count()!=modifiers.Count)return null;
        var result=new List<DiscretePropertyTarget>();
        foreach(var b in baselines.OrderBy(b=>b.PropertyId,StringComparer.Ordinal))
        {
            var group=modifiers.Where(m=>m.PropertyId==b.PropertyId).ToArray();
            var overrides=group.Where(m=>m.Mode==DiscreteModifierMode.Override).OrderByDescending(m=>m.Priority).ToArray();
            var values=b.Values.ToHashSet(StringComparer.Ordinal);
            if(overrides.Length>0)
            {
                values=overrides[0].Values.ToHashSet(StringComparer.Ordinal);
                if(overrides.Where(m=>m.Priority==overrides[0].Priority).Any(m=>!values.SetEquals(m.Values)))return null;
            }
            else
            {
                var added=group.Where(m=>m.Mode==DiscreteModifierMode.Add).SelectMany(m=>m.Values).ToHashSet(StringComparer.Ordinal);
                var removed=group.Where(m=>m.Mode==DiscreteModifierMode.Remove).SelectMany(m=>m.Values).ToHashSet(StringComparer.Ordinal);
                if(added.Overlaps(removed))return null;
                values.UnionWith(added);values.ExceptWith(removed);
            }
            result.Add(new(b.PropertyId,Array.AsReadOnly(values.OrderBy(v=>v,StringComparer.Ordinal).ToArray())));
        }
        return result.AsReadOnly();
    }
}
