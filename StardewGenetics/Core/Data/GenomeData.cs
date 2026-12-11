using System;
using System.Collections.Generic;
using System.Linq;

namespace StardewGenetics.Core.Data;

/// <summary>
/// 表示一株作物实际拥有的遗传信息
/// </summary>

public sealed class GenomeData
{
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

    public GenomeData Clone()
    {
        var clone = new GenomeData
        {
            SchemaId = SchemaId
        };

        foreach (var gene in Genes)
        {
            clone.Genes.Add(
                gene.Key,
                new Genotype{ LocusId = gene.Value.LocusId, Alleles = gene.Value.Alleles });
        }

        return clone;
    }

    public bool IsSameGenotype(GenomeData? other)
    {
        if (other == null ||
            SchemaId != other.SchemaId ||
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

            if (!gene.Value.Alleles.SequenceEqual(
                    otherLocus.Alleles))
            {
                return false;
            }
        }

        return true;
    }
}
