namespace StardewGenetics.Core.Operations;

public enum CalculationStatus { Calculated, Reused, Conflict, InProgress }
public sealed record CalculationEntry<T>(string Id,string RequestFingerprint,T Result);
public sealed record CalculationReceipt<T>(CalculationStatus Status,CalculationEntry<T>? Entry=null);

/// <summary>计算结果日志，不代表宿主资源事务已提交。调用方提供稳定请求指纹及结果快照函数。</summary>
public sealed class CalculationJournal<T>
{
    private readonly object gate=new();
    private readonly Dictionary<string,CalculationEntry<T>> entries=new(StringComparer.Ordinal);
    private readonly HashSet<string> running=new(StringComparer.Ordinal);
    private readonly Func<T,T> snapshot;
    public CalculationJournal(Func<T,T> snapshot) => this.snapshot=snapshot??throw new ArgumentNullException(nameof(snapshot));

    public CalculationReceipt<T> Calculate(string id,string fingerprint,Func<T> calculate)
    {
        if(string.IsNullOrWhiteSpace(id)||string.IsNullOrWhiteSpace(fingerprint)||calculate==null)
            throw new ArgumentException("Invalid calculation identity.");
        lock(gate)
        {
            if(entries.TryGetValue(id,out var previous))
                return previous.RequestFingerprint==fingerprint
                    ?new(CalculationStatus.Reused,Copy(previous)):new(CalculationStatus.Conflict);
            if(!running.Add(id)) return new(CalculationStatus.InProgress);
        }
        try
        {
            var entry=new CalculationEntry<T>(id,fingerprint,snapshot(calculate()));
            lock(gate)
            {
                entries.Add(id,entry);
                return new(CalculationStatus.Calculated,Copy(entry));
            }
        }
        finally { lock(gate) running.Remove(id); }
    }

    private CalculationEntry<T> Copy(CalculationEntry<T> entry)=>entry with { Result=snapshot(entry.Result) };

    public IReadOnlyList<CalculationEntry<T>> Export()
    {
        lock(gate) return Array.AsReadOnly(entries.Values.OrderBy(e=>e.Id,StringComparer.Ordinal).Select(Copy).ToArray());
    }

    /// <summary>只向空日志恢复；先验证全部条目，避免部分导入。</summary>
    public bool Restore(IEnumerable<CalculationEntry<T>> saved)
    {
        if(saved==null) return false;
        lock(gate)
        {
            if(entries.Count!=0||running.Count!=0) return false;
            var incoming=new Dictionary<string,CalculationEntry<T>>(StringComparer.Ordinal);
            foreach(var entry in saved)
            {
                if(entry==null||string.IsNullOrWhiteSpace(entry.Id)||string.IsNullOrWhiteSpace(entry.RequestFingerprint)||
                    !incoming.TryAdd(entry.Id,Copy(entry))) return false;
            }
            foreach(var pair in incoming) entries.Add(pair.Key,pair.Value);
            return true;
        }
    }
}
