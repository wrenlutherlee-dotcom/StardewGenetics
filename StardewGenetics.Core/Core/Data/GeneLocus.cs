using System;
using System.Collections.Generic;
using System.Linq;

namespace StardewGenetics.Core.Data;

/// <summary>普通性状的基础效果与上限，时间使用比例，产量使用件数。</summary>
public sealed record TraitEffect(double BaseValue, double MaxValue);

/// <summary>
/// 基因位点定义
/// 负责定义一个基因位点及其允许的等位基因集合
/// </summary>
/// 
public sealed class GeneLocus
{
    /// <summary>通过整体稳定性判定后，该位点发生自然突变的条件概率。</summary>
    public double MutationChance { get; set; }

    /// <summary>未配置时不改变原版效果。</summary>
    public TraitEffect? Effect { get; set; }

    /// <summary>从第二个正显性副本起，每个副本额外增加的表达倍率。</summary>
    public double ExtraDominantBonus { get; set; }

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
