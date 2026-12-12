using System;
using System.Collections.Generic;
using System.Linq;

namespace StardewGenetics.Core.Data;

/// <summary>
/// 基因位点定义
/// 负责定义一个基因位点及其允许的等位基因集合
/// </summary>
/// 
public sealed class GeneLocus
{
    /// <summary>通过整体稳定性判定后，该位点发生自然突变的条件概率。</summary>
    public double MutationChance { get; set; }

    public string Id { get; set; } = string.Empty;
    /// <summary>
    /// 这个基因位点允许出现的所有等位基因。
    /// </summary>
    public List<AlleleDefinition> Alleles { get; set; } = new();
    /// <summary>
    /// 所有等位基因突变规则。
    /// </summary>
    public List<MutationRule> Mutations { get; set; } = new();
}
