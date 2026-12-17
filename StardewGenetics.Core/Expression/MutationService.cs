using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Expression;

public sealed record MutationDefinition(string Id,SchemaReference Schema,string TriggerId,string LocusId,
    string From,string To,double Chance,IReadOnlyList<AlleleCondition> Conditions)
{
    public string? SpeciesId {get;init;}
}
public sealed record MutationEvent(string RuleId,string LocusId,int CopyIndex,string From,string To);
public sealed record MutationOutcome(GeneticRecord Record,IReadOnlyList<MutationEvent> Events);
/// <summary>按触发器配置的自然突变稳定性门槛；稳定与不稳定等位基因由内容定义。</summary>
public sealed record MutationStabilityRule(string Id,SchemaReference Schema,string TriggerId,string LocusId,
    string StableAlleleId,string UnstableAlleleId,double BaseChance,double MissingChance=0.75,
    bool AllowStabilityMutation=false)
{
    public string? SpeciesId {get;init;}
}

/// <summary>按触发器执行突变；每个副本最多一次，所有条件读取突变前快照。</summary>
public sealed class MutationService
{
    public bool IsFrozen {get;private set;}
    public void Freeze()=>IsFrozen=true;
    public IReadOnlyList<MutationDefinition> Export()=>Array.AsReadOnly(rules.Values.OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray());
    public IReadOnlyList<MutationStabilityRule> ExportStabilityRules()=>Array.AsReadOnly(stabilityRules.Values.OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray());
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    private readonly Dictionary<string,MutationDefinition> rules=new(StringComparer.Ordinal);
    private readonly Dictionary<string,MutationStabilityRule> stabilityRules=new(StringComparer.Ordinal);
    public MutationService(DefinitionRegistry definitions)
    { this.definitions=definitions; validation=new(definitions); }

    public bool RegisterStability(MutationStabilityRule rule)
    {
        if(IsFrozen)return false;
        if(rule==null || string.IsNullOrWhiteSpace(rule.Id) || string.IsNullOrWhiteSpace(rule.TriggerId) ||
            !definitions.TryGetSchema(rule.Schema,out var schema) ||
            !double.IsFinite(rule.BaseChance) || rule.BaseChance is <0 or >1 ||
            !double.IsFinite(rule.MissingChance) || rule.MissingChance is <0 or >1 ||
            rule.StableAlleleId==rule.UnstableAlleleId ||
            (rule.SpeciesId!=null && (string.IsNullOrWhiteSpace(rule.SpeciesId) ||
                !definitions.TryGetSpecies(rule.SpeciesId,out var species) || species!.Schema!=rule.Schema)) ||
            !schema!.Loci.Any(l=>l.Id==rule.LocusId && l.Alleles.Any(a=>a.Id==rule.StableAlleleId) &&
                l.Alleles.Any(a=>a.Id==rule.UnstableAlleleId)) ||
            stabilityRules.Values.Any(r=>r.Schema==rule.Schema && r.TriggerId==rule.TriggerId &&
                r.SpeciesId==rule.SpeciesId))
            return false;
        return stabilityRules.TryAdd(rule.Id,rule);
    }

    public bool Register(MutationDefinition rule)
    {
        if(IsFrozen)return false;
        if(rule==null || string.IsNullOrWhiteSpace(rule.Id) || string.IsNullOrWhiteSpace(rule.TriggerId) ||
            !definitions.TryGetSchema(rule.Schema,out var schema) || rule.From==rule.To ||
            !double.IsFinite(rule.Chance) || rule.Chance is <0 or >1 || rule.Conditions==null ||
            (rule.SpeciesId!=null && (string.IsNullOrWhiteSpace(rule.SpeciesId) ||
                !definitions.TryGetSpecies(rule.SpeciesId,out var species) || species!.Schema!=rule.Schema)) ||
            !schema!.Loci.Any(l=>l.Id==rule.LocusId && l.Alleles.Any(a=>a.Id==rule.From) && l.Alleles.Any(a=>a.Id==rule.To)) ||
            rule.Conditions.Any(c=>c==null || c.Minimum<0 || c.Maximum<c.Minimum ||
                !schema.Loci.Any(l=>l.Id==c.LocusId && l.Alleles.Any(a=>a.Id==c.AlleleId))))
            return false;
        return rules.TryAdd(rule.Id,rule with { Conditions=Array.AsReadOnly(rule.Conditions.ToArray()) });
    }

    /// <summary>人工诱导仅作用于指定副本，按已注册突变方向权重选择。</summary>
    public MutationOutcome Induce(GeneticRecord record,string triggerId,string locusId,int index,Random random)
    {
        if(string.IsNullOrWhiteSpace(triggerId) || validation.Validate(record).Count!=0 ||
            !record.Material.Genes.TryGetValue(locusId,out var copies) ||
            index<0 || index>=copies.Count) throw new ArgumentException("Invalid induction input.");
        ArgumentNullException.ThrowIfNull(random);
        var options=rules.Values.Where(r=>r.Schema==record.Material.Identity.Schema && r.TriggerId==triggerId &&
            (r.SpeciesId==null || r.SpeciesId==record.Material.Identity.SpeciesId) &&
            r.LocusId==locusId && r.From==copies[index] && r.Chance>0 &&
            GeneticConditions.Matches(record.Material,r.Conditions)).OrderBy(r=>r.Id,StringComparer.Ordinal).ToArray();
        if(options.Length==0) return new(record,Array.Empty<MutationEvent>());
        double pick=random.NextDouble()*options.Sum(r=>r.Chance);
        var chosen=options[^1];
        foreach(var option in options) { pick-=option.Chance; if(pick<0){chosen=option;break;} }
        var changed=copies.ToArray(); changed[index]=chosen.To;
        var genes=record.Material.Genes.ToDictionary(p=>p.Key,
            p=>(IReadOnlyList<string>)Array.AsReadOnly(p.Value.ToArray()),StringComparer.Ordinal);
        genes[locusId]=Array.AsReadOnly(changed);
        var result=record with { Material=CopyCollections(record.Material,genes) };
        if(validation.Validate(result).Count!=0) throw new InvalidOperationException("Mutation produced invalid material.");
        return new(result,new[]{new MutationEvent(chosen.Id,locusId,index,copies[index],chosen.To)});
    }

    /// <summary>计算指定触发器的自然突变门槛概率；不消耗随机状态或写入计算日志。</summary>
    public bool TryEvaluateStabilityChance(GeneticRecord record,string triggerId,out double chance)
    {
        if(validation.Validate(record).Count!=0 || string.IsNullOrWhiteSpace(triggerId))
            throw new ArgumentException("Invalid stability input.");
        var rule=FindStabilityRule(record,triggerId);
        chance=rule==null?0:StabilityChance(record.Material,rule);
        return rule!=null;
    }

    public MutationOutcome Apply(GeneticRecord record,string triggerId,Random random,double environmentFactor=1)
    {
        if(validation.Validate(record).Count!=0 || string.IsNullOrWhiteSpace(triggerId) ||
            !double.IsFinite(environmentFactor) || environmentFactor<0)
            throw new ArgumentException("Invalid mutation input.");
        ArgumentNullException.ThrowIfNull(random);
        var stability=FindStabilityRule(record,triggerId);
        if(stability!=null)
        {
            double gate=Math.Min(1,StabilityChance(record.Material,stability)*environmentFactor);
            if(gate<=0 || random.NextDouble()>=gate) return new(record,Array.Empty<MutationEvent>());
        }
        double copyFactor=stability==null?environmentFactor:1;
        var applicable=rules.Values.Where(r=>r.Schema==record.Material.Identity.Schema && r.TriggerId==triggerId &&
            (r.SpeciesId==null || r.SpeciesId==record.Material.Identity.SpeciesId) &&
            (stability==null || stability.AllowStabilityMutation || r.LocusId!=stability.LocusId) &&
            GeneticConditions.Matches(record.Material,r.Conditions)).OrderBy(r=>r.Id,StringComparer.Ordinal).ToArray();
        var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        var events=new List<MutationEvent>();
        foreach(var (id,original) in record.Material.Genes.OrderBy(p=>p.Key,StringComparer.Ordinal))
        {
            var copies=original.ToArray();
            for(int i=0;i<copies.Length;i++)
            {
                var options=applicable.Where(r=>r.LocusId==id && r.From==original[i] && r.Chance>0).ToArray();
                if(options.Length==0 || copyFactor==0) continue;
                double total=options.Sum(r=>r.Chance);
                if(random.NextDouble()>=Math.Min(1,total*copyFactor)) continue;
                double pick=random.NextDouble()*total;
                var chosen=options[^1];
                foreach(var option in options) { pick-=option.Chance; if(pick<0){chosen=option;break;} }
                copies[i]=chosen.To;
                events.Add(new(chosen.Id,id,i,original[i],chosen.To));
            }
            genes.Add(id,Array.AsReadOnly(copies));
        }
        if(events.Count==0) return new(record,events.AsReadOnly());
        var changed=record with { Material=CopyCollections(record.Material,genes) };
        if(validation.Validate(changed).Count!=0) throw new InvalidOperationException("Mutation produced invalid material.");
        return new(changed,events.AsReadOnly());
    }

    private static GeneticMaterial CopyCollections(GeneticMaterial material,
        Dictionary<string,IReadOnlyList<string>> genes)=>
        material with {
            Genes=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(genes),
            Chromosomes=new System.Collections.ObjectModel.ReadOnlyDictionary<int,int>(
                material.Chromosomes.ToDictionary(p=>p.Key,p=>p.Value)),
            CopyIndices=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<int>>(
                material.CopyIndices.ToDictionary(p=>p.Key,
                    p=>(IReadOnlyList<int>)Array.AsReadOnly(p.Value.ToArray()),StringComparer.Ordinal))
        };

    private MutationStabilityRule? FindStabilityRule(GeneticRecord record,string triggerId)
    {
        var species=record.Material.Identity.SpeciesId;
        return stabilityRules.Values.Where(r=>r.Schema==record.Material.Identity.Schema &&
                r.TriggerId==triggerId && (r.SpeciesId==null || r.SpeciesId==species))
            .OrderByDescending(r=>r.SpeciesId==species).ThenBy(r=>r.Id,StringComparer.Ordinal).FirstOrDefault();
    }

    private static double StabilityChance(GeneticMaterial material,MutationStabilityRule rule)
    {
        if(!material.Genes.TryGetValue(rule.LocusId,out var copies) || copies.Count==0)
            return rule.MissingChance;
        int unstable=copies.Count(a=>a==rule.UnstableAlleleId);
        if(unstable==0) return 0;
        if(material.Ploidy<=0) return rule.BaseChance;
        return Math.Min(1,rule.BaseChance*unstable/material.Ploidy);
    }
}
