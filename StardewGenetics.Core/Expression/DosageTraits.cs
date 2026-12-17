using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Expression;

public sealed record DosageTraitRule(string Id,SchemaReference Schema,string LocusId,string EffectId,
    AlleleExpressionMode Mode,DosageBasis Basis,IReadOnlyDictionary<string,double> AlleleValues,
    double Baseline=0,double? Minimum=null,double? Maximum=null,int Priority=0,string? SpeciesId=null);

/// <summary>以表达的等位基因计算数值性状；互作及游戏应用由上层处理。</summary>
public sealed class DosageTraits
{
    public bool IsFrozen {get;private set;}
    public void Freeze()=>IsFrozen=true;
    public IReadOnlyList<DosageTraitRule> Export()=>Array.AsReadOnly(rules.Values.OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray());
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    private readonly AlleleExpression expression;
    private readonly Dictionary<string,DosageTraitRule> rules=new(StringComparer.Ordinal);
    public DosageTraits(DefinitionRegistry definitions)
    { this.definitions=definitions; validation=new(definitions); expression=new(definitions); }
    public bool Register(DosageTraitRule rule)
    {
        if(IsFrozen)return false;
        if(rule==null || string.IsNullOrWhiteSpace(rule.Id) || string.IsNullOrWhiteSpace(rule.EffectId) ||
            !definitions.TryGetSchema(rule.Schema,out var schema) ||
            rule.SpeciesId!=null && (!definitions.TryGetSpecies(rule.SpeciesId,out var species) || species!.Schema!=rule.Schema) ||
            schema!.Loci.FirstOrDefault(l=>l.Id==rule.LocusId) is not { } locus ||
            !Enum.IsDefined(typeof(AlleleExpressionMode),rule.Mode) ||
            !Enum.IsDefined(typeof(DosageBasis),rule.Basis) ||
            rule.AlleleValues==null || rule.AlleleValues.Any(p=>!double.IsFinite(p.Value)||!locus.Alleles.Any(a=>a.Id==p.Key)) ||
            !double.IsFinite(rule.Baseline) || rule.Minimum is double min && !double.IsFinite(min) ||
            rule.Maximum is double max && !double.IsFinite(max) || rule.Minimum>rule.Maximum) return false;
        return rules.TryAdd(rule.Id,rule with { AlleleValues=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(
            rule.AlleleValues.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal)) });
    }
    public IReadOnlyList<TraitEffect> Evaluate(GeneticRecord record)
    {
        if(validation.Validate(record).Count!=0 || record.Material.Kind!=GeneticMaterialKind.Individual ||
            !definitions.TryGetSchema(record.Material.Identity.Schema,out var schema))
            throw new ArgumentException("Invalid individual.",nameof(record));
        return EvaluateValidated(record,schema!);
    }

    internal IReadOnlyList<TraitEffect> EvaluateValidated(GeneticRecord record,GenomeSchema schema)
    {
        var result=new List<TraitEffect>();
        foreach(var rule in rules.Values.Where(r=>r.Schema==record.Material.Identity.Schema && (r.SpeciesId==null || r.SpeciesId==record.Material.Identity.SpeciesId)).OrderBy(r=>r.Id,StringComparer.Ordinal))
        {
            var locus=expression.EvaluateValidated(record,rule.LocusId,rule.Mode,rule.Basis,schema);
            var active=locus.Alleles.Where(a=>a.Expressed).ToArray();
            double value=rule.Baseline;
            if(rule.Mode==AlleleExpressionMode.Dominance)
                value+=active.Select(a=>rule.AlleleValues.GetValueOrDefault(a.AlleleId)).DefaultIfEmpty(0).Average();
            else
                value+=active.Sum(a=>a.Fraction*rule.AlleleValues.GetValueOrDefault(a.AlleleId));
            if(!double.IsFinite(value)) throw new InvalidOperationException("Nonfinite trait expression.");
            value=Math.Clamp(value,rule.Minimum??double.MinValue,rule.Maximum??double.MaxValue);
            result.Add(new TraitEffect(rule.EffectId,rule.Id,value,null,rule.Priority));
        }
        return result.AsReadOnly();
    }
}
