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
        if(!TryPrepareDescend(child,nodeId,ruleId,operation,parents,newFamilyId,hybridPolicy,
            out var result,out var node) || result==null || node==null)
            throw new ArgumentException("Invalid lineage operation.");
        nodes.Add(node.Id,node);
        return result;
    }

    /// <summary>纯预览校验 Engineering 等单亲家系挂接；不修改节点集合。</summary>
    internal bool TryPlanDescend(GeneticRecord? child,string? nodeId,string? ruleId,LineageOperation operation,
        IReadOnlyList<GeneticRecord>? parents,string? newFamilyId,HybridFamilyPolicy hybridPolicy,
        out GeneticRecord? result)
    {
        result=null;
        if(!TryPrepareDescend(child,nodeId,ruleId,operation,parents,newFamilyId,hybridPolicy,out var prepared,out _))
            return false;
        result=prepared;
        return true;
    }

    private bool TryPrepareDescend(GeneticRecord? child,string? nodeId,string? ruleId,LineageOperation operation,
        IReadOnlyList<GeneticRecord>? parents,string? newFamilyId,HybridFamilyPolicy hybridPolicy,
        out GeneticRecord? result,out LineageNode? node)
    {
        result=null; node=null;
        if(child==null || string.IsNullOrWhiteSpace(nodeId) || string.IsNullOrWhiteSpace(ruleId) ||
            operation==LineageOperation.Initial || !Enum.IsDefined(typeof(LineageOperation),operation) ||
            !Enum.IsDefined(typeof(HybridFamilyPolicy),hybridPolicy) || parents==null ||
            parents.Count!=(operation==LineageOperation.Sexual?2:1) ||
            validation.Validate(child).Count!=0 || nodes.ContainsKey(nodeId)) return false;
        var references=new LineageReference?[parents.Count];
        for(int i=0;i<parents.Count;i++)
        {
            var p=parents[i];
            if(p==null || validation.Validate(p).Count!=0) return false;
            var reference=p.Lineage;
            if(reference?.NodeId!=null && (!nodes.TryGetValue(reference.NodeId,out var n) ||
                n.FamilyId!=reference.FamilyId || n.Generation!=reference.Generation || n.Status!=reference.Status ||
                n.SpeciesId!=p.Material.Identity.SpeciesId)) return false;
            references[i]=reference;
        }
        bool known=references.All(p=>p is {Status:LineageStatus.Known,NodeId:not null,Generation:not null});
        bool mixed=references.Any(p=>p?.Status==LineageStatus.Mixed);
        var status=known?LineageStatus.Known:mixed?LineageStatus.Mixed:LineageStatus.Unknown;
        var families=references.Where(p=>p!=null).Select(p=>p!.FamilyId).Distinct(StringComparer.Ordinal).ToArray();
        bool hybrid=families.Length>1;
        string? family=known && (!hybrid || hybridPolicy==HybridFamilyPolicy.FirstParent)
            ?references[0]!.FamilyId:newFamilyId;
        if(string.IsNullOrWhiteSpace(family)) return false;
        if((!known || hybrid && hybridPolicy==HybridFamilyPolicy.NewFamily) && nodes.Values.Any(n=>n.FamilyId==family))
            return false;
        int? generation;
        try
        {
            generation=known?checked(references.Max(p=>p!.Generation!.Value)+(operation==LineageOperation.Sexual?1:0)):null;
        }
        catch(OverflowException){return false;}
        var prepared=new LineageNode(nodeId!,family,child.Material.Identity.SpeciesId,operation,ruleId!,
            Array.AsReadOnly(references.Where(p=>p?.NodeId!=null).Select(p=>p!.NodeId!).ToArray()),generation,status);
        var attached=child with { Lineage=new(prepared.FamilyId,prepared.Id,prepared.Generation,prepared.Status) };
        if(validation.Validate(attached).Count!=0) return false;
        result=attached; node=prepared;
        return true;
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
