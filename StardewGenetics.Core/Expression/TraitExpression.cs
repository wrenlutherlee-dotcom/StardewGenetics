using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Expression;

public sealed record TraitRule(string Id,SchemaReference Schema,string EffectId,
    IReadOnlyList<AlleleCondition> Conditions,int Priority,double? NumericValue=null,string? DiscreteValue=null);
public sealed record TraitEffect(string EffectId,string RuleId,double? NumericValue,string? DiscreteValue);

/// <summary>每个效果选择最高优先级匹配规则；不执行游戏效果。</summary>
public sealed class TraitExpression
{
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    private readonly Dictionary<string,TraitRule> rules=new(StringComparer.Ordinal);
    public TraitExpression(DefinitionRegistry definitions)
    { this.definitions=definitions; validation=new(definitions); }

    public bool Register(TraitRule rule)
    {
        if(rule==null || string.IsNullOrWhiteSpace(rule.Id) || string.IsNullOrWhiteSpace(rule.EffectId) ||
            !definitions.TryGetSchema(rule.Schema,out var schema) || rule.Conditions==null ||
            (rule.NumericValue==null)==(rule.DiscreteValue==null) ||
            rule.NumericValue is double n && !double.IsFinite(n) ||
            rule.DiscreteValue!=null && string.IsNullOrWhiteSpace(rule.DiscreteValue) ||
            rule.Conditions.Any(c=>c==null || c.Minimum<0 || c.Maximum<c.Minimum ||
                !schema!.Loci.Any(l=>l.Id==c.LocusId && l.Alleles.Any(a=>a.Id==c.AlleleId))))
            return false;
        return rules.TryAdd(rule.Id,rule with { Conditions=Array.AsReadOnly(rule.Conditions.ToArray()) });
    }

    public IReadOnlyList<TraitEffect> Evaluate(GeneticRecord record)
    {
        if(validation.Validate(record).Count!=0 || record.Material.Kind!=GeneticMaterialKind.Individual)
            throw new ArgumentException("Invalid individual.",nameof(record));
        return Array.AsReadOnly(rules.Values.Where(r=>r.Schema==record.Material.Identity.Schema &&
            GeneticConditions.Matches(record.Material,r.Conditions))
            .GroupBy(r=>r.EffectId,StringComparer.Ordinal)
            .OrderBy(g=>g.Key,StringComparer.Ordinal)
            .Select(g=>g.OrderByDescending(r=>r.Priority).ThenBy(r=>r.Id,StringComparer.Ordinal).First())
            .Select(r=>new TraitEffect(r.EffectId,r.Id,r.NumericValue,r.DiscreteValue)).ToArray());
    }
}
