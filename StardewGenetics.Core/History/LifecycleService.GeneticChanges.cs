using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Engineering;

namespace StardewGenetics.Core.History;

public sealed record GeneticChangeEntry(long Sequence,string EventId,string MaterialId,GeneticTime Time,
    string OperationId,GeneticRecord Before,GeneticRecord After,IReadOnlyList<string> DonorMaterialIds);

public sealed partial class LifecycleService
{
    private readonly List<GeneticChangeEntry> geneticChanges=new();

    /// <summary>提交同一份材料的遗传变化；批次部分变化必须先拆分。供体不在此处消耗。</summary>
    public bool ChangeGenetics(string materialId,GeneticRecord replacement,GeneticTime time,string eventId,
        string operationId,IReadOnlyList<string>? donorMaterialIds=null)
    {
        if(!materials.TryGetValue(materialId,out var current) || states[current.State].Terminal || current.BiologicalStatus==BiologicalStatus.Dead ||
            current.State!="core.active" && current.State!="core.stored" ||
            !ValidTime(time) || !ValidEvent(eventId) || string.IsNullOrWhiteSpace(operationId) ||
            time.ClockId!=current.UpdatedAt.ClockId || time.Tick<current.UpdatedAt.Tick ||
            validation.Validate(replacement).Count!=0 ||
            replacement.MaterialId!=null && replacement.MaterialId!=materialId ||
            replacement.Material.Kind!=current.Record.Material.Kind ||
            replacement.Material.Identity.SpeciesId!=current.Record.Material.Identity.SpeciesId ||
            replacement.Material.Identity.Schema!=current.Record.Material.Identity.Schema) return false;
        var donors=(donorMaterialIds??Array.Empty<string>()).ToArray();
        if(donors.Any(d=>string.IsNullOrWhiteSpace(d) || !materials.ContainsKey(d))) return false;
        var before=OperationRegistry.Snapshot(current.Record);
        var after=OperationRegistry.Snapshot(replacement with {MaterialId=materialId});
        if(SameGenetics(before.Material,after.Material)) return false;
        var entry=new GeneticChangeEntry(sequence+1,eventId,materialId,time,operationId,before,after,
            Array.AsReadOnly(donors));
        materials[materialId]=current with {Record=after,UpdatedAt=time};
        Append(materialId,eventId,time,operationId,current.State,current.State,current.Quantity,null,
            current.Level!=HistoryLevel.Off);
        if(current.Level!=HistoryLevel.Off) geneticChanges.Add(entry);
        return true;
    }

    private static bool SameGenetics(GeneticMaterial a,GeneticMaterial b)
    {
        if(a.Ploidy!=b.Ploidy || a.Chromosomes.Count!=b.Chromosomes.Count ||
            a.Chromosomes.Any(p=>!b.Chromosomes.TryGetValue(p.Key,out var n)||n!=p.Value) ||
            a.Genes.Count!=b.Genes.Count || a.CopyIndices.Count!=b.CopyIndices.Count) return false;
        return a.Genes.All(p=>b.Genes.TryGetValue(p.Key,out var v)&&p.Value.SequenceEqual(v)) &&
            a.CopyIndices.All(p=>b.CopyIndices.TryGetValue(p.Key,out var v)&&p.Value.SequenceEqual(v));
    }

    public IReadOnlyList<GeneticChangeEntry> GeneticHistory(string materialId)=>
        Array.AsReadOnly(geneticChanges.Where(e=>e.MaterialId==materialId).Select(e=>e with {
            Before=OperationRegistry.Snapshot(e.Before),After=OperationRegistry.Snapshot(e.After)
        }).ToArray());
}
