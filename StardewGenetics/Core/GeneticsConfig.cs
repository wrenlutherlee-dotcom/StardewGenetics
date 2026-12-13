using System;
using System.Collections.Generic;

namespace StardewGenetics.Core.Data;

/// <summary>作物初始模板及生存条件。</summary>
public sealed class GenomeDefinition
{
    /// <summary>每套染色体的条数。</summary>
    public int ChromosomeCount { get; set; } = 2;
    /// <summary>按作物覆盖全局固定位点坐标。</summary>
    public Dictionary<string, LocusAddress> Positions { get; set; } = new();

    /// <summary>
    /// 作物名称。
    /// </summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>
    /// 染色体组数。
    /// </summary>
    public int Ploidy { get; set; }

    /// <summary>缺省时继承全局生存位点，空列表表示无必需位点。</summary>
    public List<string>? RequiredLoci { get; set; }

    /// <summary>
    /// 基因位点 ID -> 初始等位基因。
    /// </summary>
    public Dictionary<string, List<string>> Genes { get; set; }
        = new(StringComparer.Ordinal);
}

/// <summary>
/// 遗传系统配置。
/// 定义全局基因位点及其遗传规则。
/// </summary>
public sealed class GeneticsConfig
{
    /// <summary>按稳定规则 ID 配置的双因子互作。</summary>
    public Dictionary<string, InteractionRule> Interactions { get; set; } = new();
    internal EffectiveSettings Rules { get; set; } = new();
    /// <summary>位点 ID 到染色体及固定坐标的映射。</summary>
    public Dictionary<string, LocusAddress> Positions { get; set; } = new();
    /// <summary>只按位点身份匹配供体，允许映射到不同坐标。</summary>
    public bool IgnoreCoordinates { get; set; }
    /// <summary>允许缺失的整条染色体副本数。</summary>
    public int MaxMissingChromosomes { get; set; }
    /// <summary>每百坐标单位的重组率，单段不超过一半。</summary>
    public double RecombinationPer100 { get; set; } = .1;
    /// <summary>速生协同是否要求同一染色体副本。</summary>
    public bool RequireSameCopy { get; set; }

    /// <summary>无性作物的种子来源 ID。</summary>
    public HashSet<string> AsexualSources { get; set; } = new();
    /// <summary>没有种子记录、以产物自身 ID 作为来源的无性材料。</summary>
    public HashSet<string> AsexualProducts { get; set; } = new();
    /// <summary>无性扩繁每批尝试一次单副本变异的概率。</summary>
    public double CloneMutationChance { get; set; } = .001;
    /// <summary>反季生长需要超过的抗性。</summary>
    public double SurvivalThreshold { get; set; } = .5;
    /// <summary>反季播种需要超过的抗性。</summary>
    public double PlantingThreshold { get; set; } = .75;
    /// <summary>抗旱与速生共表达时的相对加成。</summary>
    public double DroughtGrowthBonus { get; set; } = .1;

    /// <summary>独立提取时偏离正常中间倍性的总概率。</summary>
    public double AbnormalSegregationChance { get; set; }

    /// <summary>普通配子组合时直接生成异常种子的概率。</summary>
    public double AbnormalSeedChance { get; set; }

    /// <summary>混合稳定性基因型中每个 s 对整体突变概率的贡献。</summary>
    public double BaseMutationChance { get; set; }

    /// <summary>
    /// 全局默认遗传配置。
    /// </summary>
    public GenomeDefinition Global { get; set; } = new();

    /// <summary>
    /// 作物专属遗传配置。
    /// Key 为作物 ID。
    /// </summary>
    public Dictionary<string, GenomeDefinition> Crops { get; set; }
        = new(StringComparer.Ordinal);

    /// <summary>
    /// 基因位点定义。
    /// </summary>
    public Dictionary<string, GeneLocus> Loci { get; set; }
        = new(StringComparer.Ordinal);

    // 等位基因与突变规则不可变，复制所有可变容器以隔离调用方的后续编辑。
    internal GeneticsConfig Snapshot()
    {
        static GenomeDefinition CopyTemplate(GenomeDefinition source) => new()
        {
            ChromosomeCount = source.ChromosomeCount,
            Positions = new(source.Positions),
            Name = source.Name,
            Ploidy = source.Ploidy,
            RequiredLoci = source.RequiredLoci?.ToList(),
            Genes = source.Genes.ToDictionary(p => p.Key, p => p.Value.ToList(), StringComparer.Ordinal)
        };

        return new GeneticsConfig
        {
            Rules = Rules,
            Interactions = new(Interactions),
            Positions = new(Positions),
            IgnoreCoordinates = IgnoreCoordinates,
            MaxMissingChromosomes = MaxMissingChromosomes,
            RecombinationPer100 = RecombinationPer100,
            RequireSameCopy = RequireSameCopy,
            AsexualSources = new(AsexualSources, StringComparer.Ordinal),
            AsexualProducts = new(AsexualProducts, StringComparer.Ordinal),
            CloneMutationChance = CloneMutationChance,
            SurvivalThreshold = SurvivalThreshold,
            PlantingThreshold = PlantingThreshold,
            DroughtGrowthBonus = DroughtGrowthBonus,
            AbnormalSegregationChance = AbnormalSegregationChance,
            AbnormalSeedChance = AbnormalSeedChance,
            BaseMutationChance = BaseMutationChance,
            Global = CopyTemplate(Global),
            Crops = Crops.ToDictionary(p => p.Key, p => CopyTemplate(p.Value), StringComparer.Ordinal),
            Loci = Loci.ToDictionary(p => p.Key, p => new GeneLocus
            {
                Id = p.Value.Id,
                Effect = p.Value.Effect,
                ExtraDominantBonus = p.Value.ExtraDominantBonus,
                MutationChance = p.Value.MutationChance,
                Alleles = p.Value.Alleles.ToList(),
                Mutations = p.Value.Mutations.ToList()
            }, StringComparer.Ordinal)
        };
    }
}
