using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace StardewGenetics.Core.Data;

/// <summary>
/// 等位基因突变规则。
/// </summary>
public sealed class MutationRule
{
    /// <summary>
    /// 原始等位基因 ID。
    /// </summary>
    public string From { get; set; } = string.Empty;

    /// <summary>
    /// 目标等位基因 ID。
    /// </summary>
    public string To { get; set; } = string.Empty;

    /// <summary>
    /// 突变概率，范围 0.0 ~ 1.0。
    /// 例如 0.01 表示 1%。
    /// </summary>
    public double Chance { get; set; }
}
