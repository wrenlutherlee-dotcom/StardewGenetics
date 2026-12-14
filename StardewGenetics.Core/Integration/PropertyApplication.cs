namespace StardewGenetics.Core.Integration;

public enum PropertyApplicationStatus { Applied, Unchanged, Conflict, Rejected, RecoveryRequired }

/// <summary>适配器须在宿主写入锁内比较并原子应用全部属性；失败不得留下部分写入。</summary>
public interface IPropertyWriteAdapter
{
    PropertyObservation? Read(string subjectId);
    bool TryApply(PropertyWritePlan plan);
}

/// <summary>执行绝对属性计划并验证结果；不自动重试未知写入结果。</summary>
public static class PropertyApplication
{
    public static PropertyApplicationStatus Apply(IPropertyWriteAdapter adapter,PropertyWritePlan plan)
    {
        if(adapter==null||plan==null||string.IsNullOrWhiteSpace(plan.SubjectId)||plan.Revision<0||
            plan.Numeric==null||plan.Discrete==null)return PropertyApplicationStatus.Rejected;
        PropertyObservation? before;
        try {before=adapter.Read(plan.SubjectId);}
        catch(Exception){return PropertyApplicationStatus.Rejected;}
        if(before==null||!PropertyWritePlanning.Valid(before)||before.SubjectId!=plan.SubjectId)
            return PropertyApplicationStatus.Conflict;
        if(plan.Numeric.Any(w=>w==null)||plan.Discrete.Any(w=>w==null||!PropertyWritePlanning.Names(w.Before)))
            return PropertyApplicationStatus.Rejected;
        var expected=PropertyWritePlanning.Prepare(before,
            plan.Numeric.Select(w=>new NumericPropertyTarget(w.PropertyId,w.Before,w.After)).ToArray(),
            plan.Discrete.Select(w=>new DiscretePropertyTarget(w.PropertyId,w.After)).ToArray());
        if(expected==null)return PropertyApplicationStatus.Rejected;
        if(!plan.Matches(before))return PropertyApplicationStatus.Conflict;
        if(plan.Numeric.All(w=>w.Before==w.After)&&plan.Discrete.All(w=>
            w.Before.ToHashSet(StringComparer.Ordinal).SetEquals(w.After)))return PropertyApplicationStatus.Unchanged;
        try
        {
            bool accepted=adapter.TryApply(expected);
            var after=adapter.Read(plan.SubjectId);
            if(after==null||!PropertyWritePlanning.Valid(after)||after.SubjectId!=plan.SubjectId)
                return PropertyApplicationStatus.RecoveryRequired;
            if(!accepted)return plan.Matches(after)?PropertyApplicationStatus.Conflict:PropertyApplicationStatus.RecoveryRequired;
            bool matches=after.Revision>=plan.Revision&&after.Numeric.Count==plan.Numeric.Count&&
                after.Discrete.Count==plan.Discrete.Count&&
                plan.Numeric.All(w=>after.Numeric.Any(p=>p.PropertyId==w.PropertyId&&p.Value==w.After))&&
                plan.Discrete.All(w=>after.Discrete.Any(p=>p.PropertyId==w.PropertyId&&
                    p.Values.ToHashSet(StringComparer.Ordinal).SetEquals(w.After)));
            return matches?PropertyApplicationStatus.Applied:PropertyApplicationStatus.RecoveryRequired;
        }
        catch(Exception){return PropertyApplicationStatus.RecoveryRequired;}
    }
}
