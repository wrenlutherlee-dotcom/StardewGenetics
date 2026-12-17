using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Expression;

public enum EffectAggregation { Sum, Product, Minimum, Maximum, Priority, DiscreteSet }
public sealed record EffectDefinition(string Id,EffectAggregation Aggregation,double? Minimum=null,double? Maximum=null);
public sealed record PhenotypeEffect(string EffectId,double? NumericValue,IReadOnlyList<string> DiscreteValues,
    bool Blocked,IReadOnlyList<string> Contributors,IReadOnlyList<string> Interactions);

/// <summary>统一性状查询：条件及剂量贡献、聚合、互作、最终限制。</summary>
public sealed class PhenotypeService
{
    public bool IsFrozen {get;private set;}
    public void Freeze()=>IsFrozen=true;
    public IReadOnlyList<EffectDefinition> Export()=>Array.AsReadOnly(effects.Values.OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray());
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    private readonly TraitExpression conditions;
    private readonly DosageTraits dosage;
    private readonly GeneInteractions interactions;
    private readonly Dictionary<string,EffectDefinition> effects=new(StringComparer.Ordinal);
    public PhenotypeService(DefinitionRegistry definitions,TraitExpression conditions,DosageTraits dosage,GeneInteractions interactions)
    { this.definitions=definitions; validation=new(definitions); this.conditions=conditions; this.dosage=dosage; this.interactions=interactions; }
    public bool Register(EffectDefinition effect)
    {
        if(IsFrozen)return false;
        if(effect==null || string.IsNullOrWhiteSpace(effect.Id) ||
            !Enum.IsDefined(typeof(EffectAggregation),effect.Aggregation) ||
            effect.Minimum is double min && !double.IsFinite(min) ||
            effect.Maximum is double max && !double.IsFinite(max) || effect.Minimum>effect.Maximum ||
            effect.Aggregation==EffectAggregation.DiscreteSet && (effect.Minimum!=null || effect.Maximum!=null))
            return false;
        return effects.TryAdd(effect.Id,effect);
    }
    public IReadOnlyList<PhenotypeEffect> Evaluate(GeneticRecord record)
    {
        if(validation.Validate(record).Count!=0 || record.Material.Kind!=GeneticMaterialKind.Individual ||
            !definitions.TryGetSchema(record.Material.Identity.Schema,out var schema))
            throw new ArgumentException("Invalid individual.",nameof(record));
        var result=new List<PhenotypeEffect>();
        foreach(var group in conditions.EvaluateAllValidated(record).Concat(dosage.EvaluateValidated(record,schema!))
            .GroupBy(c=>c.EffectId,StringComparer.Ordinal).OrderBy(g=>g.Key,StringComparer.Ordinal))
        {
            if(!effects.TryGetValue(group.Key,out var effect))
                throw new InvalidOperationException("Unregistered effect: "+group.Key);
            var contributions=group.OrderByDescending(c=>c.Priority).ThenBy(c=>c.RuleId,StringComparer.Ordinal).ToArray();
            if(contributions.Select(c=>c.RuleId).Distinct(StringComparer.Ordinal).Count()!=contributions.Length)
                throw new InvalidOperationException("Duplicate trait contribution ID.");
            var ids=Array.AsReadOnly(contributions.Select(c=>c.RuleId).ToArray());
            if(effect.Aggregation==EffectAggregation.DiscreteSet)
            {
                if(contributions.Any(c=>c.DiscreteValue==null)) throw new InvalidOperationException("Expected discrete effect.");
                result.Add(new(group.Key,null,Array.AsReadOnly(contributions.Select(c=>c.DiscreteValue!).Distinct(StringComparer.Ordinal).ToArray()),
                    false,ids,Array.Empty<string>()));
                continue;
            }
            if(contributions.Any(c=>c.NumericValue==null)) throw new InvalidOperationException("Expected numeric effect.");
            var values=contributions.Select(c=>c.NumericValue!.Value).ToArray();
            double value=effect.Aggregation switch {
                EffectAggregation.Sum=>values.Sum(),
                EffectAggregation.Product=>values.Aggregate(1d,(a,b)=>a*b),
                EffectAggregation.Minimum=>values.Min(),
                EffectAggregation.Maximum=>values.Max(),
                EffectAggregation.Priority=>values[0],
                _=>throw new InvalidOperationException("Unknown aggregation.")
            };
            if(!double.IsFinite(value)) throw new InvalidOperationException("Nonfinite aggregated effect.");
            var adjusted=interactions.EvaluateValidated(record,schema!,"phenotype",group.Key,value);
            value=Math.Clamp(adjusted.Value,effect.Minimum??double.MinValue,effect.Maximum??double.MaxValue);
            result.Add(new(group.Key,adjusted.Blocked?null:value,Array.Empty<string>(),adjusted.Blocked,ids,adjusted.AppliedRules));
        }
        return result.AsReadOnly();
    }
}
