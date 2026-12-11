using System;
using System.Collections.Generic;

namespace StardewGenetics.Core.Data;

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
}