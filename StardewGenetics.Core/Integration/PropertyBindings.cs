namespace StardewGenetics.Core.Integration;

public sealed record NumericPropertyBinding(string Id,Func<double> Read,Action<double> Write);
public sealed record DiscretePropertyBinding(string Id,Func<IReadOnlyList<string>> Read,Action<IReadOnlyList<string>> Write);

/// <summary>单个宿主实体的属性访问绑定。调用者须保证游戏线程、实体身份及写入边界。</summary>
public sealed class PropertyBindings:IPropertyWriteAdapter
{
    private readonly string subjectId;
    private readonly Func<long> revision;
    private readonly NumericPropertyBinding[] numeric;
    private readonly DiscretePropertyBinding[] discrete;
    private readonly object gate=new();
    public PropertyBindings(string subjectId,Func<long> revision,
        IEnumerable<NumericPropertyBinding> numeric,IEnumerable<DiscretePropertyBinding> discrete)
    {
        this.subjectId=subjectId;this.revision=revision??throw new ArgumentNullException(nameof(revision));
        this.numeric=numeric.OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        this.discrete=discrete.OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        var ids=this.numeric.Select(x=>x.Id).Concat(this.discrete.Select(x=>x.Id)).ToArray();
        if(string.IsNullOrWhiteSpace(subjectId)||ids.Any(string.IsNullOrWhiteSpace)||
            ids.Distinct(StringComparer.Ordinal).Count()!=ids.Length||
            this.numeric.Any(x=>x.Read==null||x.Write==null)||this.discrete.Any(x=>x.Read==null||x.Write==null))
            throw new ArgumentException("Invalid property bindings.");
    }
    public PropertyObservation? Read(string id)
    {
        lock(gate)
        {
            if(id!=subjectId)return null;
            long before=revision();
            var observation=new PropertyObservation(subjectId,before,
                Array.AsReadOnly(numeric.Select(x=>new ObservedNumericProperty(x.Id,x.Read())).ToArray()),
                Array.AsReadOnly(discrete.Select(x=>new ObservedDiscreteProperty(x.Id,
                    Array.AsReadOnly(x.Read().ToArray()))).ToArray()));
            return before==revision()&&PropertyWritePlanning.Valid(observation)?observation:null;
        }
    }
    public bool TryApply(PropertyWritePlan plan)
    {
        lock(gate)
        {
            var before=Read(subjectId);
            if(before==null||!plan.Matches(before))return false;
            var safe=PropertyWritePlanning.Prepare(before,
                plan.Numeric.Select(w=>new NumericPropertyTarget(w.PropertyId,w.Before,w.After)).ToArray(),
                plan.Discrete.Select(w=>new DiscretePropertyTarget(w.PropertyId,w.After)).ToArray());
            if(safe==null)return false;
            var undo=new Stack<Action>();
            try
            {
                foreach(var w in safe.Numeric.Where(w=>w.Before!=w.After))
                {
                    var binding=numeric.Single(x=>x.Id==w.PropertyId);
                    undo.Push(()=>binding.Write(w.Before));binding.Write(w.After);
                }
                foreach(var w in safe.Discrete.Where(w=>!w.Before.ToHashSet(StringComparer.Ordinal).SetEquals(w.After)))
                {
                    var binding=discrete.Single(x=>x.Id==w.PropertyId);
                    undo.Push(()=>binding.Write(w.Before));binding.Write(w.After);
                }
                return true;
            }
            catch(Exception error)
            {
                var errors=new List<Exception>{error};
                while(undo.Count>0)
                {
                    try{undo.Pop()();}
                    catch(Exception rollback){errors.Add(rollback);}
                }
                // 即使补偿成功，也不能证明游戏副作用已撤销。
                throw new AggregateException("Property write requires reconciliation.",errors);
            }
        }
    }
}
