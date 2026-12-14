using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Engineering;

namespace StardewGenetics.Core.Integration;

public sealed record ObservedInventorySlot(InventoryAddress Address,string? Binding,int Quantity,
    string? SpeciesId=null,GeneticMaterialKind? Kind=null,string? PhysicalFingerprint=null,bool RequireSpeciesMapping=false,string? CarrierDefinitionId=null);
public sealed record InventoryScanIssue(InventoryAddress Address,string Code);
public sealed record InventoryScanResult(GeneticInventorySnapshot? Snapshot,IReadOnlyList<InventoryScanIssue> Issues);

/// <summary>只读扫描指定容器范围；存在异常时不产生可提交快照。</summary>
public static class InventoryScan
{
    public static InventoryScanResult Scan(string adapterId,long revision,string saveId,
        IEnumerable<ObservedInventorySlot> observed,Func<string,TrackedMaterial?> find,CarrierService? carriers=null)
    {
        if(string.IsNullOrWhiteSpace(adapterId)||revision<0||string.IsNullOrWhiteSpace(saveId))
            throw new ArgumentException("Invalid scan scope.");
        var issues=new List<InventoryScanIssue>();
        var slots=new List<GeneticInventorySlot>();
        var addresses=new HashSet<InventoryAddress>();
        var identities=new Dictionary<string,InventoryAddress>(StringComparer.Ordinal);
        foreach(var item in observed)
        {
            var a=item.Address;
            if(a.AdapterId!=adapterId||string.IsNullOrWhiteSpace(a.ContainerId)||string.IsNullOrWhiteSpace(a.SlotId)||!addresses.Add(a))
            {issues.Add(new(a,"invalid-address"));continue;}
            if(item.CarrierDefinitionId!=null && (carriers==null || !carriers.IsValid(new GeneticCarrier("scan",item.CarrierDefinitionId))))
            {issues.Add(new(a,"invalid-carrier-definition"));continue;}
            if(item.Binding==null)continue;
            if(item.RequireSpeciesMapping&&item.CarrierDefinitionId==null&&string.IsNullOrWhiteSpace(item.SpeciesId))
            {issues.Add(new(a,"unmapped-species"));continue;}
            var result=MaterialBindingCodec.Resolve(item.Binding,saveId,item.Quantity,find,item.SpeciesId,item.Kind);
            if(result.Status!=MaterialBindingStatus.Resolved)
            {issues.Add(new(a,result.Status.ToString()));continue;}
            if(item.CarrierDefinitionId!=null && !carriers!.IsValid(new GeneticCarrier("scan",item.CarrierDefinitionId,result.Material!.Record)))
            {issues.Add(new(a,"invalid-carrier-content"));continue;}
            var id=result.Material!.Record.MaterialId!;
            if(identities.TryGetValue(id,out var first))
            {
                issues.Add(new(first,"duplicate-material"));
                issues.Add(new(a,"duplicate-material"));
                continue;
            }
            identities.Add(id,a);
            slots.Add(new(a,id,item.Quantity));
        }
        var snapshot=new GeneticInventorySnapshot(adapterId,revision,Array.AsReadOnly(slots.ToArray()));
        return new(issues.Count==0&&GeneticInventoryValidation.Valid(snapshot)?snapshot:null,
            Array.AsReadOnly(issues.Distinct().ToArray()));
    }
}
