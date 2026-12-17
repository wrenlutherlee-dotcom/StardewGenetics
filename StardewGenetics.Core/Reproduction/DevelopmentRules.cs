using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Reproduction;

/// <summary>异常、存活及生殖限制独立配置；空集合表示无额外限制。</summary>
public sealed record DevelopmentRule(
    string SpeciesId, int MinViablePloidy, int MaxViablePloidy,
    int MinFertilePloidy, int MaxFertilePloidy,
    IReadOnlyList<string> RequiredLoci,
    IReadOnlyList<string> LethalAbnormalityTypes,
    IReadOnlyList<string> SterileAbnormalityTypes,
    int MaxMissingChromosomes = 0, int MaxExtraChromosomes = 0,
    double RandomDevelopmentFailureChance = 0);

/// <summary>遗传发育能力评估，不表示宿主个体当前实际存活状态；环境死亡不属于遗传异常。</summary>
public sealed record DevelopmentAssessment(bool Valid, bool Viable, bool Fertile,
    IReadOnlyList<GeneticAbnormality> Abnormalities, IReadOnlyList<string> Reasons);

public sealed class DevelopmentRules
{
    public bool IsFrozen {get;private set;}
    public void Freeze()=>IsFrozen=true;
    public IReadOnlyList<DevelopmentRule> Export()=>Array.AsReadOnly(rules.Values.OrderBy(x=>x.SpeciesId,StringComparer.Ordinal).ToArray());
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    private readonly StructureAssessment structure;
    private readonly Dictionary<string,DevelopmentRule> rules = new(StringComparer.Ordinal);
    public DevelopmentRules(DefinitionRegistry definitions)
    {
        this.definitions = definitions;
        validation = new MaterialValidation(definitions);
        structure = new StructureAssessment(definitions);
    }

    public bool Register(DevelopmentRule rule)
    {
        if(IsFrozen)return false;
        if (rule == null || string.IsNullOrWhiteSpace(rule.SpeciesId) ||
            !definitions.TryGetSpecies(rule.SpeciesId,out var species) ||
            !definitions.TryGetSchema(species!.Schema,out var schema) ||
            rule.MinViablePloidy < 1 || rule.MaxViablePloidy < rule.MinViablePloidy ||
            rule.MinFertilePloidy < 1 || rule.MaxFertilePloidy < rule.MinFertilePloidy ||
            rule.MaxMissingChromosomes < 0 || rule.MaxExtraChromosomes < 0 ||
            !double.IsFinite(rule.RandomDevelopmentFailureChance) ||
            rule.RandomDevelopmentFailureChance is < 0 or > 1 ||
            rule.RequiredLoci == null || rule.LethalAbnormalityTypes == null || rule.SterileAbnormalityTypes == null ||
            rule.RequiredLoci.Any(id => !schema!.Loci.Any(l => l.Id == id)) ||
            rule.LethalAbnormalityTypes.Concat(rule.SterileAbnormalityTypes).Any(string.IsNullOrWhiteSpace))
            return false;
        return rules.TryAdd(rule.SpeciesId,rule with {
            RequiredLoci = Array.AsReadOnly(rule.RequiredLoci.Distinct(StringComparer.Ordinal).ToArray()),
            LethalAbnormalityTypes = Array.AsReadOnly(rule.LethalAbnormalityTypes.Distinct(StringComparer.Ordinal).ToArray()),
            SterileAbnormalityTypes = Array.AsReadOnly(rule.SterileAbnormalityTypes.Distinct(StringComparer.Ordinal).ToArray())
        });
    }

    public DevelopmentAssessment Evaluate(GeneticRecord record)
    {
        if (validation.Validate(record).Count != 0 || record.Material.Kind != GeneticMaterialKind.Individual ||
            !rules.TryGetValue(record.Material.Identity.SpeciesId,out var rule) ||
            !definitions.TryGetSpecies(rule.SpeciesId,out var species) ||
            !definitions.TryGetSchema(species!.Schema,out var schema))
            return new(false,false,false,Array.Empty<GeneticAbnormality>(),new[] { "core.development.unresolved" });
        var m = record.Material;
        var abnormalities = record.Annotations.Abnormalities.Where(a=>a.Origin!="assessment").ToList();
        var reasons = new List<string>();
        void Mark(string type) => abnormalities.Add(new GeneticAbnormality("core.development."+type,type,"assessment"));
        if (m.Ploidy != species.InitialPloidy) Mark("nonreference_ploidy");
        long missing = 0, extra = 0;
        foreach (var c in schema!.Chromosomes)
        {
            long delta = (long)m.Chromosomes.GetValueOrDefault(c.Number,m.Ploidy)-m.Ploidy;
            if (delta < 0) missing -= delta; else extra += delta;
        }
        if (missing > 0) Mark("chromosome_loss");
        if (extra > 0) Mark("chromosome_gain");
        var structureReport=structure.EvaluateValidated(record,schema!,species!);
        foreach(var type in structureReport.Issues.Select(i=>i.Type).Distinct(StringComparer.Ordinal))
            if(type!="chromosome_loss" && type!="chromosome_gain") Mark(type);
        bool missingLocus = rule.RequiredLoci.Any(id => !m.Genes.ContainsKey(id));
        if (missingLocus) Mark("required_locus_missing");
        if (m.Ploidy < rule.MinViablePloidy || m.Ploidy > rule.MaxViablePloidy) reasons.Add("core.viability.ploidy");
        if (missing > rule.MaxMissingChromosomes || extra > rule.MaxExtraChromosomes) reasons.Add("core.viability.chromosomes");
        if (missingLocus) reasons.Add("core.viability.required_locus");
        if (abnormalities.Any(a => rule.LethalAbnormalityTypes.Contains(a.Type,StringComparer.Ordinal)))
            reasons.Add("core.viability.abnormality");
        if(abnormalities.Any(a=>a.RuleId=="core.development.parent_ploidy" && a.Type=="parent_ploidy_outside_window" && a.Origin=="birth"))
            reasons.Add("core.viability.parent_ploidy");
        bool viable = reasons.Count == 0;
        if (m.Ploidy < rule.MinFertilePloidy || m.Ploidy > rule.MaxFertilePloidy)
            reasons.Add("core.fertility.ploidy");
        if (abnormalities.Any(a => rule.SterileAbnormalityTypes.Contains(a.Type,StringComparer.Ordinal)))
            reasons.Add("core.fertility.abnormality");
        return new(true,viable,viable && reasons.Count == 0,
            Array.AsReadOnly(abnormalities.Distinct().ToArray()),reasons.AsReadOnly());
    }

    /// <summary>只在新生殖结果上调用；成功或失败的抽取均记录，重复调用不重抽。</summary>
    public GeneticRecord RecordBirthOutcome(GeneticRecord child, Random random)
    {
        if (!Evaluate(child).Valid) throw new ArgumentException("Unresolved offspring.",nameof(child));
        const string operation = "core.development.birth_evaluated";
        if (child.Annotations.Modifications.Any(m => m.OperationId == operation)) return child;
        var rule = rules[child.Material.Identity.SpeciesId];
        var abnormalities = child.Annotations.Abnormalities.ToList();
        if (rule.RandomDevelopmentFailureChance > 0 &&
            random.NextDouble() < rule.RandomDevelopmentFailureChance)
            abnormalities.Add(new("core.development.random_failure","development_failure","birth"));
        return child with { Annotations = child.Annotations with {
            Abnormalities = Array.AsReadOnly(abnormalities.ToArray()),
            Modifications = Array.AsReadOnly(child.Annotations.Modifications.Append(new GeneticModification(operation)).ToArray())
        }};
    }
}
