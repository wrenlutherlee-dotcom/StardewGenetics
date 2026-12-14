using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Lineage;

public enum LineageOperation { Initial, Sexual, Clonal, Mutation, Engineering }
public enum HybridFamilyPolicy { NewFamily, FirstParent }
public sealed record LineageNode(string Id,string FamilyId,string SpeciesId,LineageOperation Operation,
    string RuleId,IReadOnlyList<string> Parents,int? Generation,LineageStatus Status);

/// <summary>家系身份由宿主提供稳定 ID；不使用基因型作为身份。</summary>
public sealed partial class LineageService
{
    private readonly MaterialValidation validation;
    private readonly DefinitionRegistry definitions;
    private readonly Dictionary<string,LineageNode> nodes=new(StringComparer.Ordinal);
    public LineageService(DefinitionRegistry definitions) { this.definitions=definitions; validation=new(definitions); }
    public bool TryGet(string id,out LineageNode? node)=>nodes.TryGetValue(id,out node);

    public GeneticRecord Found(GeneticRecord record,string nodeId,string familyId,string ruleId="core.lineage.initial")
    {
        if(record.Lineage!=null) throw new ArgumentException("Record already has lineage.");
        if(nodes.Values.Any(n=>n.FamilyId==familyId)) throw new ArgumentException("Family already exists.");
        return Attach(record,new(nodeId,familyId,record.Material.Identity.SpeciesId,LineageOperation.Initial,
            ruleId,Array.Empty<string>(),0,LineageStatus.Known));
    }

    public GeneticRecord Descend(GeneticRecord child,string nodeId,string ruleId,LineageOperation operation,
        IReadOnlyList<GeneticRecord> parents,string? newFamilyId=null,
        HybridFamilyPolicy hybridPolicy=HybridFamilyPolicy.NewFamily)
    {
        if(operation==LineageOperation.Initial || !Enum.IsDefined(typeof(LineageOperation),operation) ||
            !Enum.IsDefined(typeof(HybridFamilyPolicy),hybridPolicy) || parents==null ||
            parents.Count!=(operation==LineageOperation.Sexual?2:1))
            throw new ArgumentException("Invalid lineage operation.");
        var references=parents.Select(p=>{
            if(validation.Validate(p).Count!=0) throw new ArgumentException("Invalid parent.");
            var reference=p.Lineage;
            if(reference?.NodeId!=null && (!nodes.TryGetValue(reference.NodeId,out var n) ||
                n.FamilyId!=reference.FamilyId || n.Generation!=reference.Generation || n.Status!=reference.Status ||
                n.SpeciesId!=p.Material.Identity.SpeciesId))
                throw new ArgumentException("Unresolved parent node.");
            return reference;
        }).ToArray();
        bool known=references.All(p=>p is {Status:LineageStatus.Known,NodeId:not null,Generation:not null});
        bool mixed=references.Any(p=>p?.Status==LineageStatus.Mixed);
        var status=known?LineageStatus.Known:mixed?LineageStatus.Mixed:LineageStatus.Unknown;
        var families=references.Where(p=>p!=null).Select(p=>p!.FamilyId).Distinct(StringComparer.Ordinal).ToArray();
        bool hybrid=families.Length>1;
        string? family=known && (!hybrid || hybridPolicy==HybridFamilyPolicy.FirstParent)
            ?references[0]!.FamilyId:newFamilyId;
        if(string.IsNullOrWhiteSpace(family)) throw new ArgumentException("New family ID required.");
        if((!known || hybrid && hybridPolicy==HybridFamilyPolicy.NewFamily) && nodes.Values.Any(n=>n.FamilyId==family))
            throw new ArgumentException("New family ID already exists.");
        int? generation=known?checked(references.Max(p=>p!.Generation!.Value)+(operation==LineageOperation.Sexual?1:0)):null;
        return Attach(child,new(nodeId,family,child.Material.Identity.SpeciesId,operation,ruleId,
            Array.AsReadOnly(references.Where(p=>p?.NodeId!=null).Select(p=>p!.NodeId!).ToArray()),generation,status));
    }

    private GeneticRecord Attach(GeneticRecord record,LineageNode node)
    {
        if(validation.Validate(record).Count!=0 || string.IsNullOrWhiteSpace(node.Id) ||
            string.IsNullOrWhiteSpace(node.FamilyId) || string.IsNullOrWhiteSpace(node.RuleId) ||
            nodes.ContainsKey(node.Id)) throw new ArgumentException("Invalid or duplicate lineage node.");
        var result=record with { Lineage=new(node.FamilyId,node.Id,node.Generation,node.Status) };
        if(validation.Validate(result).Count!=0) throw new ArgumentException("Invalid lineage reference.");
        nodes.Add(node.Id,node);
        return result;
    }

    public IReadOnlyList<LineageNode> Ancestors(string nodeId)
    {
        var result=new List<LineageNode>();
        var seen=new HashSet<string>(StringComparer.Ordinal){nodeId};
        var pending=new Queue<string>();
        if(nodes.TryGetValue(nodeId,out var root)) foreach(var p in root.Parents) pending.Enqueue(p);
        while(pending.Count>0)
        {
            var id=pending.Dequeue();
            if(!seen.Add(id)||!nodes.TryGetValue(id,out var node)) continue;
            result.Add(node);
            foreach(var p in node.Parents) pending.Enqueue(p);
        }
        return result.AsReadOnly();
    }
}
