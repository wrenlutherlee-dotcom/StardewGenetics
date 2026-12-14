using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace StardewGenetics.Core.Data;

/// <summary>
/// 基因型
/// 一个作物在某个基因位点上实际拥有的等位基因组合
/// 记录一株作物在某一个基因位点上，实际携带了哪些等位基因
/// </summary>
/// 
public sealed class Genotype
{
    /// <summary>
    /// 属于哪个基因位点
    /// </summary>
    public string LocusId { get; set; } = string.Empty;
    /// <summary>
    /// 实际拥的等位基因
    /// </summary>
    public List<AlleleDefinition> Alleles { get; set; } = new();

}
