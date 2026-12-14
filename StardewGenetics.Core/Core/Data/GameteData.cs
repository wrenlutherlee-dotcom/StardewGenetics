using System;
using System.Collections.Generic;

namespace StardewGenetics.Core.Data;

/// <summary>
/// 配子数据。
/// 配子是从一个作物个体中提取出来的遗传信息
/// </summary>
public sealed class GameteData
{
    /// <summary>按染色体编号记录实际份数，空表按来源与倍性推导。</summary>
    public Dictionary<int, int> Chromosomes { get; set; } = new();

    /// <summary>  
    /// 获取或设置配子所属的基因组定义 ID。
    /// </summary>
    public string SchemaId { get; set; } = string.Empty;

    /// <summary>   
    /// 来源作物的 ID
    /// </summary>
    public string SourceId { get; set; } = string.Empty;

    /// <summary>   
    /// 是否已通过基因工程解除来源限制，原始来源仍用于倍性判定。
    /// </summary>
    public bool IsSourceUnrestricted => Modifications.HasFlag(GameteModification.IgnoreSourceRestriction);

    /// <summary>
    /// 特殊处理记录，不豁免遗传数据校验。
    /// </summary>
    public GameteModification Modifications { get; internal set; } = GameteModification.None;

    /// <summary>
    /// 记录倍性。均衡时按副本数，不均衡时继承亲代。
    /// </summary>
    public int Ploidy { get; set; }

    /// <summary>没有任何位点副本。</summary>
    public bool IsEmpty => Genes.Count == 0;

    /// <summary>所有非空位点具有相同副本数。</summary>
    public bool IsBalanced => !IsEmpty && Genes.Values.All(c => c.Count == Genes.First().Value.Count);

    internal int ResolvePloidy(int inherited) =>
        IsEmpty ? 0 : IsBalanced ? Genes.First().Value.Count : inherited;

    /// <summary>
    /// 基因位点 ID -> 该配子携带的等位基因。
    /// 配子实际携带的等位基因数据
    /// </summary>
    public Dictionary<string, List<AlleleDefinition>> Genes { get; set; }
        = new(StringComparer.Ordinal);
}
