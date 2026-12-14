using System;
using System.Collections.Generic;
using System.Linq;

namespace StardewGenetics.Core.Data;

/// <summary>
/// 表示一株作物实际拥有的遗传信息
/// </summary>

public sealed class GenomeData
{
    /// <summary>按染色体编号记录实际份数，空表按来源与倍性推导。</summary>
    public Dictionary<int, int> Chromosomes { get; set; } = new();
    // 仅保留与历史 ±1 规则不同的成种判定，不记录难度名。
    internal int BirthWindow { get; set; } = 1;

    /// <summary>组合时一次性判定的异常结果，复制和读档时保留。</summary>
    public bool IsAbnormalSeed { get; set; }

    public string SchemaId { get; set; } = string.Empty;

    /// <summary>   
    /// 来源作物的 ID
    /// </summary>
    public string SourceId { get; set; } = string.Empty;

    /// <summary>   
    /// 几倍体
    /// </summary>
    public int Ploidy { get; set; }

    /// <summary>
    /// 基因位点 ID -> 该作物在对应位点上的实际基因型。
    /// GeneLocus.Id -> Genotype
    /// </summary>
    public Dictionary<string, Genotype> Genes { get; set; }
        = new(StringComparer.Ordinal);

    /// <summary>
    /// 设置作物对应位点上的实际基因型。
    /// </summary>
    public void SetGene(Genotype genotype)
    {
        Genes[genotype.LocusId] = genotype;
    }
    /// <summary>
    /// 添加作物对应位点上的实际基因型。
    /// </summary>
    public void AddGene(Genotype genotype)
    {
        Genes.Add(genotype.LocusId, genotype);
    }

    public bool TryGetGene(string locusId, out Genotype? genotype)
    {
        return Genes.TryGetValue(locusId, out genotype);
    }

    public bool HasGene(string locusId)
    {
        return Genes.ContainsKey(locusId);
    }

    public bool RemoveGene(string locusId)
    {
        return Genes.Remove(locusId);
    }

    /// <summary>复制个体元数据和各位点的副本列表。</summary>
    public GenomeData Clone()
    {
        var clone = new GenomeData
        {
            Chromosomes = new(Chromosomes),
            BirthWindow = BirthWindow,
            Layout = Layout,
            SchemaId = SchemaId,
            IsAbnormalSeed = IsAbnormalSeed,
            SourceId = SourceId,
            Ploidy = Ploidy
        };

        foreach (var gene in Genes)
        {
            clone.Genes.Add(
                gene.Key,
                new Genotype
                {
                    LocusId = gene.Value.LocusId,
                    Alleles = gene.Value.Alleles.ToList()
                });
        }

        return clone;
    }

    internal IReadOnlyDictionary<string, LocusAddress>? Layout { get; set; }

    /// <summary>整条同源副本可以交换，连锁排列不同则不可互换。</summary>
    public bool IsSameGenotype(GenomeData? other)
    {
        if (other == null ||
            SchemaId != other.SchemaId ||
            Ploidy != other.Ploidy ||
            Genes.Count != other.Genes.Count ||
            !Chromosomes.OrderBy(p => p.Key).SequenceEqual(other.Chromosomes.OrderBy(p => p.Key)))
        {
            return false;
        }

        var layout = Layout ?? other.Layout;
        var a = ChromosomeOrder.Sort(Genes.ToDictionary(p => p.Key, p => p.Value.Alleles), layout);
        var b = ChromosomeOrder.Sort(other.Genes.ToDictionary(p => p.Key, p => p.Value.Alleles), layout);
        return a.All(p => b.TryGetValue(p.Key, out var ids) && p.Value.SequenceEqual(ids));
    }
}
