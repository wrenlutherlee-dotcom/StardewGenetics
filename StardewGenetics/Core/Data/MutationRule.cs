using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace StardewGenetics.Core.Data;

/// <summary>
/// 等位基因突变规则。
/// </summary>
public sealed record MutationRule
{
    /// <summary>
    /// 原始等位基因 ID。
    /// </summary>
    public string From { get; init; } = string.Empty;

    /// <summary>
    /// 目标等位基因 ID。
    /// </summary>
    public string To { get; init; } = string.Empty;

    /// <summary>
    /// 突变方向的非负相对权重，按来源副本数加权。
    /// </summary>
    public double Chance { get; init; }
}
