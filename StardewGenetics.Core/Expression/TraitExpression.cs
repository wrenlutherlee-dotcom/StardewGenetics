using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Expression;

public sealed record TraitRule(string Id,SchemaReference Schema,string EffectId,
    IReadOnlyList<AlleleCondition> Conditions,int Priority,double? NumericValue=null,string? DiscreteValue=null,string? SpeciesId=null);
public sealed record TraitEffect(string EffectId,string RuleId,double? NumericValue,string? DiscreteValue,int Priority=0);

/// <summary>每个效果选择最高优先级匹配规则；不执行游戏效果。</summary>
public sealed class TraitExpression
{
    public bool IsFrozen {get;private set;}
    public void Freeze()=>IsFrozen=true;
    public IReadOnlyList<TraitRule> Export()=>Array.AsReadOnly(rules.Values.OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray());
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    private readonly Dictionary<string,TraitRule> rules=new(StringComparer.Ordinal);
    public TraitExpression(DefinitionRegistry definitions)
    { this.definitions=definitions; validation=new(definitions); }

    public bool Register(TraitRule rule)
    {
        if(IsFrozen)return false;
        if(rule==null || string.IsNullOrWhiteSpace(rule.Id) || string.IsNullOrWhiteSpace(rule.EffectId) ||
            !definitions.TryGetSchema(rule.Schema,out var schema) || rule.Conditions==null ||
            rule.SpeciesId!=null && (!definitions.TryGetSpecies(rule.SpeciesId,out var species) || species!.Schema!=rule.Schema) ||
            (rule.NumericValue==null)==(rule.DiscreteValue==null) ||
            rule.NumericValue is double n && !double.IsFinite(n) ||
            rule.DiscreteValue!=null && string.IsNullOrWhiteSpace(rule.DiscreteValue) ||
            rule.Conditions.Any(c=>c==null || c.Minimum<0 || c.Maximum<c.Minimum ||
                !schema!.Loci.Any(l=>l.Id==c.LocusId && l.Alleles.Any(a=>a.Id==c.AlleleId))))
            return false;
        return rules.TryAdd(rule.Id,rule with { Conditions=Array.AsReadOnly(rule.Conditions.ToArray()) });
    }

    public IReadOnlyList<TraitEffect> Evaluate(GeneticRecord record) => EvaluateAll(record)
        .GroupBy(r=>r.EffectId,StringComparer.Ordinal).Select(g=>g.First()).ToArray();

    public IReadOnlyList<TraitEffect> EvaluateAll(GeneticRecord record)
    {
        if(validation.Validate(record).Count!=0 || record.Material.Kind!=GeneticMaterialKind.Individual)
            throw new ArgumentException("Invalid individual.",nameof(record));
        return EvaluateAllValidated(record);
    }

    internal IReadOnlyList<TraitEffect> EvaluateAllValidated(GeneticRecord record)
        =>Array.AsReadOnly(rules.Values.Where(r=>r.Schema==record.Material.Identity.Schema &&
            (r.SpeciesId==null || r.SpeciesId==record.Material.Identity.SpeciesId) &&
            GeneticConditions.Matches(record.Material,r.Conditions))
            .OrderBy(r=>r.EffectId,StringComparer.Ordinal).ThenByDescending(r=>r.Priority).ThenBy(r=>r.Id,StringComparer.Ordinal)
            .Select(r=>new TraitEffect(r.EffectId,r.Id,r.NumericValue,r.DiscreteValue,r.Priority)).ToArray());
}
