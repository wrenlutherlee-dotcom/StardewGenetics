using System;
using System.Collections.Generic;
using System.Linq;

namespace StardewGenetics.Core.Data;

/// <summary>
/// 表示一株作物实际拥有的遗传信息
/// </summary>

public sealed class GenomeData
{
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

    /// <summary>逐位点比较等位基因 ID 及副本数，忽略排列顺序。</summary>
    public bool IsSameGenotype(GenomeData? other)
    {
        if (other == null ||
            SchemaId != other.SchemaId ||
            Ploidy != other.Ploidy ||
            Genes.Count != other.Genes.Count)
        {
            return false;
        }

        foreach (var gene in Genes)
        {
            if (!other.Genes.TryGetValue(
                    gene.Key, out Genotype? otherLocus))
            {
                return false;
            }

            if (!gene.Value.Alleles.Select(a => a.Id).OrderBy(id => id, StringComparer.Ordinal).SequenceEqual(
                    otherLocus.Alleles.Select(a => a.Id).OrderBy(id => id, StringComparer.Ordinal)))
            {
                return false;
            }
        }

        return true;
    }
}
