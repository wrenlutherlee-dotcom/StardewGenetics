using System;
using System.Collections.Generic;

namespace StardewGenetics.Core.Data;

/// <summary>
/// 配子数据。
/// 配子是从一个作物个体中提取出来的遗传信息
/// </summary>
public sealed class GameteData
{
    /// <summary>  
    /// 获取或设置配子所属的基因组定义 ID。
    /// </summary>
    public string SchemaId { get; set; } = string.Empty;

    /// <summary>   
    /// 来源作物的 ID
    /// </summary>
    public string SourceId { get; set; } = string.Empty;

    /// <summary>   
    /// 配子类型
    /// </summary>
    public GameteType Type { get; set; } = GameteType.Normal;


    /// <summary>   
    /// 配子权限
    /// </summary>
    public GameteModification Modifications { get; set; } = GameteModification.None;

    /// <summary>
    /// 倍性
    /// 配子携带的染色体组数。
    /// 简化模型中，各基因位点的等位基因数量相同。
    /// </summary>
    public int Ploidy { get; set; }

    /// <summary>
    /// 基因位点 ID -> 该配子携带的等位基因。
    /// 配子实际携带的等位基因数据
    /// </summary>
    public Dictionary<string, List<AlleleDefinition>> Genes { get; set; }
        = new(StringComparer.Ordinal);
}
