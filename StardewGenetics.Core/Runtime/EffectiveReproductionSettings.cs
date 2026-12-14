using System.Collections.ObjectModel;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Core.Runtime;

/// <summary>冻结宿主提供的生殖参数，避免运行时重新读取可变配置。</summary>
public sealed class EffectiveReproductionSettings
{
    public IReadOnlyDictionary<string,SegregationOptions> Segregation {get;}
    public IReadOnlyDictionary<string,string?> BirthTriggers {get;}
    private EffectiveReproductionSettings(Dictionary<string,SegregationOptions> segregation,Dictionary<string,string?> triggers)
    {Segregation=new ReadOnlyDictionary<string,SegregationOptions>(segregation);BirthTriggers=new ReadOnlyDictionary<string,string?>(triggers);}
    public SegregationOptions GetSegregation(string species)=>Segregation[species];
    public string? GetBirthTrigger(string rule)=>BirthTriggers[rule];
    internal static EffectiveReproductionSettings Capture(IEnumerable<SpeciesDefinition> species,
        IEnumerable<ReproductionDefinition> rules,Func<string,SegregationOptions> options,Func<string,string?>? trigger)
    {
        var values=new Dictionary<string,SegregationOptions>(StringComparer.Ordinal);
        foreach(var s in species)
        {
            var o=options(s.Id);
            if(o==null || o.Mode!=SegregationMode.SingleGamete || !Enum.IsDefined(typeof(OddSplit),o.Odd) ||
                !double.IsFinite(o.NondisjunctionChance)||o.NondisjunctionChance is <0 or >1 ||
                o.LossChance!=0 || !double.IsFinite(o.RecombinationPer100)||o.RecombinationPer100<0)
                throw new InvalidOperationException("Invalid natural segregation settings: "+s.Id);
            values.Add(s.Id,o);
        }
        var triggers=new Dictionary<string,string?>(StringComparer.Ordinal);
        foreach(var rule in rules)
        {
            var t=trigger?.Invoke(rule.Id);
            if(t!=null && string.IsNullOrWhiteSpace(t))throw new InvalidOperationException("Invalid birth trigger: "+rule.Id);
            triggers.Add(rule.Id,t);
        }
        return new(values,triggers);
    }
}
