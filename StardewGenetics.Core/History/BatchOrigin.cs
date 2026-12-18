namespace StardewGenetics.Core.History;

public enum BatchOriginKind { Split, Merge }
public sealed record BatchContribution(string MaterialId,int Quantity);
public sealed record BatchOrigin(string MaterialId,BatchOriginKind Kind,long Sequence,
    IReadOnlyList<BatchContribution> Sources);

public sealed partial class LifecycleService
{
    private readonly Dictionary<string,BatchOrigin> batchOrigins=new(StringComparer.Ordinal);
    public BatchOrigin? FindBatchOrigin(string id)=>batchOrigins.GetValueOrDefault(id);
    private void RecordOrigin(string id,BatchOriginKind kind,params BatchContribution[] sources)=>
        batchOrigins.Add(id,new(id,kind,sequence,Array.AsReadOnly(sources)));
    private static bool ValidateOrigins(IReadOnlyList<BatchOrigin> origins,
        Dictionary<string,TrackedMaterial> materials,Dictionary<string,TrackedCarrier> carriers,long sequence,
        out Dictionary<string,BatchOrigin> result)
    {
        result=new(StringComparer.Ordinal);
        if(origins==null)return false;
        bool Known(string id)=>materials.ContainsKey(id)||carriers.ContainsKey(id);
        var orders=new HashSet<long>();
        foreach(var origin in origins)
        {
            if(origin==null||string.IsNullOrWhiteSpace(origin.MaterialId)||!Known(origin.MaterialId)||
                origin.Sequence<=0||origin.Sequence>sequence||!orders.Add(origin.Sequence)||
                !Enum.IsDefined(typeof(BatchOriginKind),origin.Kind)||origin.Sources==null||
                origin.Sources.Count!=(origin.Kind==BatchOriginKind.Split?1:2))return false;
            var ids=new HashSet<string>(StringComparer.Ordinal);
            foreach(var source in origin.Sources)
                if(source==null||string.IsNullOrWhiteSpace(source.MaterialId)||source.MaterialId==origin.MaterialId||
                    !Known(source.MaterialId)||source.Quantity<=0||!ids.Add(source.MaterialId))return false;
            if(origin.Sources.Sum(x=>(long)x.Quantity)>int.MaxValue||
                !result.TryAdd(origin.MaterialId,origin with {Sources=Array.AsReadOnly(origin.Sources.ToArray())}))return false;
        }
        foreach(var origin in result.Values)
            foreach(var source in origin.Sources)
                if(result.TryGetValue(source.MaterialId,out var parent)&&parent.Sequence>=origin.Sequence)return false;
        return true;
    }
}
