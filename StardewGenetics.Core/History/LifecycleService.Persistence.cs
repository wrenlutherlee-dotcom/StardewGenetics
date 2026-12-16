using StardewGenetics.Core.Engineering;

namespace StardewGenetics.Core.History;

public sealed record LifecycleSnapshot(int Version,long Sequence,IReadOnlyList<TrackedMaterial> Materials,
    IReadOnlyList<string> EventIds,IReadOnlyList<MaterialHistoryEntry> History,
    IReadOnlyList<GeneticChangeEntry> GeneticChanges)
{
    public IReadOnlyList<BatchOrigin> BatchOrigins {get;init;}=Array.Empty<BatchOrigin>();
}

public sealed partial class LifecycleService
{
    private static GeneticChangeEntry CopyChange(GeneticChangeEntry e)=>e with {
        Before=OperationRegistry.Snapshot(e.Before),After=OperationRegistry.Snapshot(e.After),
        DonorMaterialIds=Array.AsReadOnly(e.DonorMaterialIds.ToArray())
    };

    public LifecycleSnapshot Export()=>new(1,sequence,
        Array.AsReadOnly(materials.OrderBy(p=>p.Key,StringComparer.Ordinal)
            .Select(p=>p.Value with {Record=OperationRegistry.Snapshot(p.Value.Record)}).ToArray()),
        Array.AsReadOnly(eventIds.OrderBy(x=>x,StringComparer.Ordinal).ToArray()),
        Array.AsReadOnly(history.ToArray()),Array.AsReadOnly(geneticChanges.Select(CopyChange).ToArray())) {BatchOrigins=Array.AsReadOnly(batchOrigins.Values.OrderBy(x=>x.Sequence).ToArray())};

    /// <summary>仅向空服务恢复；先完整验证并复制，再提交。自定义状态须提前注册。</summary>
    public bool Restore(LifecycleSnapshot snapshot)
    {
        if(snapshot==null || snapshot.Version!=1 || sequence!=0 || materials.Count!=0 ||
            eventIds.Count!=0 || history.Count!=0 || geneticChanges.Count!=0 ||
            snapshot.Sequence<0 || snapshot.Materials==null || snapshot.EventIds==null ||
            snapshot.History==null || snapshot.GeneticChanges==null ||
            snapshot.EventIds.Count!=snapshot.Sequence) return false;
        var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach(var id in snapshot.EventIds)
            if(string.IsNullOrWhiteSpace(id)||!ids.Add(id)) return false;
        var restored=new Dictionary<string,TrackedMaterial>(StringComparer.Ordinal);
        foreach(var m in snapshot.Materials)
        {
            if(m==null || validation.Validate(m.Record).Count!=0 ||
                string.IsNullOrWhiteSpace(m.Record.MaterialId) || m.Quantity<=0 ||
                string.IsNullOrWhiteSpace(m.State)||!states.ContainsKey(m.State) ||
                !Enum.IsDefined(typeof(HistoryLevel),m.Level) ||
                !Enum.IsDefined(typeof(BiologicalStatus),m.BiologicalStatus) ||
                m.BiologicalStatus!=BiologicalStatus.Unknown && (m.Quantity!=1 || m.Record.Material.Kind!=StardewGenetics.Core.Contracts.GeneticMaterialKind.Individual) ||
                !ValidTime(m.CreatedAt)||!ValidTime(m.UpdatedAt) ||
                m.CreatedAt.ClockId!=m.UpdatedAt.ClockId || m.CreatedAt.Tick>m.UpdatedAt.Tick ||
                !restored.TryAdd(m.Record.MaterialId,m with {Record=OperationRegistry.Snapshot(m.Record)}))
                return false;
        }
        var byEvent=new Dictionary<string,MaterialHistoryEntry>(StringComparer.Ordinal);
        long last=0;
        foreach(var e in snapshot.History)
        {
            if(e==null || string.IsNullOrWhiteSpace(e.EventId)||!ids.Contains(e.EventId) ||
                e.Sequence<=last || e.Sequence>snapshot.Sequence ||
                string.IsNullOrWhiteSpace(e.MaterialId)||!restored.TryGetValue(e.MaterialId,out var m) ||
                m.Level==HistoryLevel.Off || e.Quantity<=0 || !ValidTime(e.Time) ||
                e.Time.ClockId!=m.CreatedAt.ClockId || e.Time.Tick<m.CreatedAt.Tick || e.Time.Tick>m.UpdatedAt.Tick ||
                string.IsNullOrWhiteSpace(e.OperationId)||string.IsNullOrWhiteSpace(e.State)||!states.ContainsKey(e.State) ||
                e.PreviousState!=null && !transitions.Contains((e.PreviousState,e.State)) ||
                !byEvent.TryAdd(e.EventId,e)) return false;
            last=e.Sequence;
        }
        var changes=new List<GeneticChangeEntry>();
        last=0;
        foreach(var e in snapshot.GeneticChanges)
        {
            if(e==null || string.IsNullOrWhiteSpace(e.EventId)||!byEvent.TryGetValue(e.EventId,out var h) ||
                e.Sequence<=last || e.Sequence!=h.Sequence || e.MaterialId!=h.MaterialId ||
                e.Time!=h.Time || e.OperationId!=h.OperationId || h.PreviousState!=h.State ||
                validation.Validate(e.Before).Count!=0 || validation.Validate(e.After).Count!=0 ||
                e.Before.MaterialId!=e.MaterialId || e.After.MaterialId!=e.MaterialId ||
                e.Before.Material.Kind!=e.After.Material.Kind ||
                e.Before.Material.Identity.SpeciesId!=e.After.Material.Identity.SpeciesId ||
                e.Before.Material.Identity.Schema!=e.After.Material.Identity.Schema ||
                SameGenetics(e.Before.Material,e.After.Material) ||
                e.DonorMaterialIds==null || e.DonorMaterialIds.Any(d=>string.IsNullOrWhiteSpace(d)||!restored.ContainsKey(d)))
                return false;
            changes.Add(CopyChange(e));last=e.Sequence;
        }
        if(!ValidateOrigins(snapshot.BatchOrigins,restored,snapshot.Sequence,out var origins))return false;
        foreach(var p in origins)batchOrigins.Add(p.Key,p.Value);
        foreach(var p in restored) materials.Add(p.Key,p.Value);
        eventIds.UnionWith(ids);
        history.AddRange(byEvent.Values.OrderBy(e=>e.Sequence));
        geneticChanges.AddRange(changes);
        sequence=snapshot.Sequence;
        return true;
    }
}
