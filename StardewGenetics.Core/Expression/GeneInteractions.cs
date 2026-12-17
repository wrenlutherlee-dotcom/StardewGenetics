using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Expression;

public sealed record PhaseAllele(string LocusId,string AlleleId);
public sealed record PhaseCondition(IReadOnlyList<PhaseAllele> Alleles);
public enum InteractionAction { Multiply, Add, Block }
public sealed record GeneInteractionRule(string Id,SchemaReference Schema,string StageId,string TargetId,
    IReadOnlyList<AlleleCondition> Conditions,IReadOnlyList<PhaseCondition> PhaseConditions,
    InteractionAction Action,double Value=0,int Priority=0)
{
    public string? SpeciesId {get;init;}
}
public sealed record InteractionResult(double Value,bool Blocked,IReadOnlyList<string> AppliedRules);

/// <summary>在固定遗传快照上计算互作，不递归触发其他互作。</summary>
public sealed class GeneInteractions
{
    public bool IsFrozen {get;private set;}
    public void Freeze()=>IsFrozen=true;
    public IReadOnlyList<GeneInteractionRule> Export()=>Array.AsReadOnly(rules.Values.OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray());
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    private readonly Dictionary<string,GeneInteractionRule> rules=new(StringComparer.Ordinal);
    public GeneInteractions(DefinitionRegistry definitions)
    { this.definitions=definitions; validation=new(definitions); }

    public bool Register(GeneInteractionRule rule)
    {
        if(IsFrozen)return false;
        if(rule==null || string.IsNullOrWhiteSpace(rule.Id) || string.IsNullOrWhiteSpace(rule.StageId) ||
            string.IsNullOrWhiteSpace(rule.TargetId) || !definitions.TryGetSchema(rule.Schema,out var schema) ||
            rule.Conditions==null || rule.PhaseConditions==null || !double.IsFinite(rule.Value) ||
            !Enum.IsDefined(typeof(InteractionAction),rule.Action) ||
            (rule.SpeciesId!=null && (string.IsNullOrWhiteSpace(rule.SpeciesId) ||
                !definitions.TryGetSpecies(rule.SpeciesId,out var species) || species!.Schema!=rule.Schema)) ||
            rule.Action==InteractionAction.Multiply && rule.Value<0) return false;
        bool Known(string locus,string allele)=>schema!.Loci.Any(l=>l.Id==locus && l.Alleles.Any(a=>a.Id==allele));
        if(rule.Conditions.Any(c=>c==null || c.Minimum<0 || c.Maximum<c.Minimum || !Known(c.LocusId,c.AlleleId)))
            return false;
        foreach(var phase in rule.PhaseConditions)
        {
            if(phase==null || phase.Alleles==null || phase.Alleles.Count<2 ||
                phase.Alleles.Any(a=>a==null || !Known(a.LocusId,a.AlleleId)) ||
                phase.Alleles.Select(a=>a.LocusId).Distinct(StringComparer.Ordinal).Count()!=phase.Alleles.Count ||
                phase.Alleles.Select(a=>schema!.Loci.Single(l=>l.Id==a.LocusId).Chromosome).Distinct().Count()!=1)
                return false;
        }
        return rules.TryAdd(rule.Id,rule with {
            Conditions=Array.AsReadOnly(rule.Conditions.ToArray()),
            PhaseConditions=Array.AsReadOnly(rule.PhaseConditions.Select(p=>p with {
                Alleles=Array.AsReadOnly(p.Alleles.ToArray())
            }).ToArray())
        });
    }

    private static bool MatchesPhase(GeneticMaterial material,GenomeSchema schema,PhaseCondition phase)
    {
        int chromosome=schema.Loci.Single(l=>l.Id==phase.Alleles[0].LocusId).Chromosome;
        var matches=new List<HashSet<int>>();
        foreach(var allele in phase.Alleles)
        {
            if(!material.Genes.TryGetValue(allele.LocusId,out var copies) ||
                !CopyPositions.TryGet(material,allele.LocusId,chromosome,out var positions)) return false;
            matches.Add(positions.Where((p,i)=>copies[i]==allele.AlleleId).ToHashSet());
        }
        return matches[0].Any(p=>matches.All(set=>set.Contains(p)));
    }

    public InteractionResult Evaluate(GeneticRecord record,string stageId,string targetId,double initialValue)
    {
        if(validation.Validate(record).Count!=0 || !double.IsFinite(initialValue) ||
            !definitions.TryGetSchema(record.Material.Identity.Schema,out var schema))
            throw new ArgumentException("Invalid interaction input.");
        return EvaluateValidated(record,schema!,stageId,targetId,initialValue);
    }

    internal InteractionResult EvaluateValidated(GeneticRecord record,GenomeSchema schema,
        string stageId,string targetId,double initialValue)
    {
        double value=initialValue;
        bool blocked=false;
        var applied=new List<string>();
        foreach(var rule in rules.Values.Where(r=>r.Schema==record.Material.Identity.Schema &&
            (r.SpeciesId==null || r.SpeciesId==record.Material.Identity.SpeciesId) &&
            r.StageId==stageId && r.TargetId==targetId).OrderBy(r=>r.Priority).ThenBy(r=>r.Id,StringComparer.Ordinal))
        {
            if(!GeneticConditions.Matches(record.Material,rule.Conditions) ||
                !rule.PhaseConditions.All(p=>MatchesPhase(record.Material,schema,p))) continue;
            applied.Add(rule.Id);
            switch(rule.Action)
            {
                case InteractionAction.Multiply: value*=rule.Value; break;
                case InteractionAction.Add: value+=rule.Value; break;
                case InteractionAction.Block: blocked=true; break;
            }
            if(!double.IsFinite(value)) throw new InvalidOperationException("Interaction result overflow.");
        }
        return new(value,blocked,applied.AsReadOnly());
    }
}
