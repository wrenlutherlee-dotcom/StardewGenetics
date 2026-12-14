namespace StardewGenetics.Core.Integration;

public enum NumericModifierMode { Add, Multiply, Override }
public sealed record NumericPropertyBaseline(string PropertyId,double Value,double Minimum,double Maximum);
public sealed record NumericPropertyModifier(string PropertyId,string SourceId,NumericModifierMode Mode,double Value,int Priority=0);
public sealed record NumericPropertyTarget(string PropertyId,double Baseline,double Value);

/// <summary>从宿主提供的未修正基准重新计算持续性效果；不读取或累加上次目标值。</summary>
public static class NumericEffectProjection
{
    public static IReadOnlyList<NumericPropertyTarget>? Calculate(
        IReadOnlyList<NumericPropertyBaseline> baselines,IReadOnlyList<NumericPropertyModifier> modifiers)
    {
        if(baselines==null||modifiers==null||
            baselines.Any(b=>b==null||string.IsNullOrWhiteSpace(b.PropertyId)||
                !double.IsFinite(b.Value)||!double.IsFinite(b.Minimum)||!double.IsFinite(b.Maximum)||
                b.Minimum>b.Maximum||b.Value<b.Minimum||b.Value>b.Maximum)||
            baselines.Select(b=>b.PropertyId).Distinct(StringComparer.Ordinal).Count()!=baselines.Count)return null;
        var known=baselines.Select(b=>b.PropertyId).ToHashSet(StringComparer.Ordinal);
        if(modifiers.Any(m=>m==null||string.IsNullOrWhiteSpace(m.SourceId)||!known.Contains(m.PropertyId)||
            !Enum.IsDefined(typeof(NumericModifierMode),m.Mode)||!double.IsFinite(m.Value)||
            m.Mode==NumericModifierMode.Multiply&&m.Value<0)||
            modifiers.Select(m=>(m.PropertyId,m.SourceId)).Distinct().Count()!=modifiers.Count)return null;
        var result=new List<NumericPropertyTarget>();
        foreach(var baseline in baselines.OrderBy(b=>b.PropertyId,StringComparer.Ordinal))
        {
            var group=modifiers.Where(m=>m.PropertyId==baseline.PropertyId)
                .OrderBy(m=>m.SourceId,StringComparer.Ordinal).ToArray();
            var overrides=group.Where(m=>m.Mode==NumericModifierMode.Override).OrderByDescending(m=>m.Priority).ToArray();
            double value;
            if(overrides.Length>0)
            {
                // 同优先级的不同覆盖值视为冲突，不按注册顺序选择。
                if(overrides.Where(m=>m.Priority==overrides[0].Priority).Any(m=>m.Value!=overrides[0].Value))return null;
                value=overrides[0].Value;
            }
            else
            {
                value=baseline.Value+group.Where(m=>m.Mode==NumericModifierMode.Add).Sum(m=>m.Value);
                foreach(var modifier in group.Where(m=>m.Mode==NumericModifierMode.Multiply))
                    value*=modifier.Value;
            }
            if(!double.IsFinite(value))return null;
            result.Add(new(baseline.PropertyId,baseline.Value,Math.Clamp(value,baseline.Minimum,baseline.Maximum)));
        }
        return result.AsReadOnly();
    }
}
