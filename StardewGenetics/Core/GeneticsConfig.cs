using System;
using System.Collections.Generic;

namespace StardewGenetics.Core.Data;

/// <summary>作物初始模板及生存条件。</summary>
public sealed class GenomeDefinition
{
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
            Name = source.Name,
            Ploidy = source.Ploidy,
            RequiredLoci = source.RequiredLoci?.ToList(),
            Genes = source.Genes.ToDictionary(p => p.Key, p => p.Value.ToList(), StringComparer.Ordinal)
        };

        return new GeneticsConfig
        {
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
