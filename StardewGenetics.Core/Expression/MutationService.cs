using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Expression;

public sealed record MutationDefinition(string Id,SchemaReference Schema,string TriggerId,string LocusId,
    string From,string To,double Chance,IReadOnlyList<AlleleCondition> Conditions);
public sealed record MutationEvent(string RuleId,string LocusId,int CopyIndex,string From,string To);
public sealed record MutationOutcome(GeneticRecord Record,IReadOnlyList<MutationEvent> Events);

/// <summary>按触发器执行突变；每个副本最多一次，所有条件读取突变前快照。</summary>
public sealed class MutationService
{
    public bool IsFrozen {get;private set;}
    public void Freeze()=>IsFrozen=true;
    public IReadOnlyList<MutationDefinition> Export()=>Array.AsReadOnly(rules.Values.OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray());
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    private readonly Dictionary<string,MutationDefinition> rules=new(StringComparer.Ordinal);
    public MutationService(DefinitionRegistry definitions)
    { this.definitions=definitions; validation=new(definitions); }

    public bool Register(MutationDefinition rule)
    {
        if(IsFrozen)return false;
        if(rule==null || string.IsNullOrWhiteSpace(rule.Id) || string.IsNullOrWhiteSpace(rule.TriggerId) ||
            !definitions.TryGetSchema(rule.Schema,out var schema) || rule.From==rule.To ||
            !double.IsFinite(rule.Chance) || rule.Chance is <0 or >1 || rule.Conditions==null ||
            !schema!.Loci.Any(l=>l.Id==rule.LocusId && l.Alleles.Any(a=>a.Id==rule.From) && l.Alleles.Any(a=>a.Id==rule.To)) ||
            rule.Conditions.Any(c=>c==null || c.Minimum<0 || c.Maximum<c.Minimum ||
                !schema.Loci.Any(l=>l.Id==c.LocusId && l.Alleles.Any(a=>a.Id==c.AlleleId))))
            return false;
        return rules.TryAdd(rule.Id,rule with { Conditions=Array.AsReadOnly(rule.Conditions.ToArray()) });
    }

    /// <summary>人工诱导仅作用于指定副本，按已注册突变方向权重选择。</summary>
    public MutationOutcome Induce(GeneticRecord record,string triggerId,string locusId,int index,Random random)
    {
        if(validation.Validate(record).Count!=0 || !record.Material.Genes.TryGetValue(locusId,out var copies) ||
            index<0 || index>=copies.Count) throw new ArgumentException("Invalid induction input.");
        var options=rules.Values.Where(r=>r.Schema==record.Material.Identity.Schema && r.TriggerId==triggerId &&
            r.LocusId==locusId && r.From==copies[index] && r.Chance>0 &&
            GeneticConditions.Matches(record.Material,r.Conditions)).OrderBy(r=>r.Id,StringComparer.Ordinal).ToArray();
        if(options.Length==0) return new(record,Array.Empty<MutationEvent>());
        double pick=random.NextDouble()*options.Sum(r=>r.Chance);
        var chosen=options[^1];
        foreach(var option in options) { pick-=option.Chance; if(pick<0){chosen=option;break;} }
        var changed=copies.ToArray(); changed[index]=chosen.To;
        var genes=record.Material.Genes.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
        genes[locusId]=Array.AsReadOnly(changed);
        return new(record with { Material=record.Material with {
            Genes=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(genes)
        }},new[]{new MutationEvent(chosen.Id,locusId,index,copies[index],chosen.To)});
    }

    public MutationOutcome Apply(GeneticRecord record,string triggerId,Random random,double environmentFactor=1)
    {
        if(validation.Validate(record).Count!=0 || string.IsNullOrWhiteSpace(triggerId) ||
            !double.IsFinite(environmentFactor) || environmentFactor<0)
            throw new ArgumentException("Invalid mutation input.");
        var applicable=rules.Values.Where(r=>r.Schema==record.Material.Identity.Schema && r.TriggerId==triggerId &&
            GeneticConditions.Matches(record.Material,r.Conditions)).OrderBy(r=>r.Id,StringComparer.Ordinal).ToArray();
        var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        var events=new List<MutationEvent>();
        foreach(var (id,original) in record.Material.Genes.OrderBy(p=>p.Key,StringComparer.Ordinal))
        {
            var copies=original.ToArray();
            for(int i=0;i<copies.Length;i++)
            {
                var options=applicable.Where(r=>r.LocusId==id && r.From==original[i] && r.Chance>0).ToArray();
                if(options.Length==0 || environmentFactor==0) continue;
                double total=options.Sum(r=>r.Chance);
                if(random.NextDouble()>=Math.Min(1,total*environmentFactor)) continue;
                double pick=random.NextDouble()*total;
                var chosen=options[^1];
                foreach(var option in options) { pick-=option.Chance; if(pick<0){chosen=option;break;} }
                copies[i]=chosen.To;
                events.Add(new(chosen.Id,id,i,original[i],chosen.To));
            }
            genes.Add(id,Array.AsReadOnly(copies));
        }
        if(events.Count==0) return new(record,events.AsReadOnly());
        var changed=record with { Material=record.Material with {
            Genes=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(genes)
        }};
        if(validation.Validate(changed).Count!=0) throw new InvalidOperationException("Mutation produced invalid material.");
        return new(changed,events.AsReadOnly());
    }
}
