using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace StardewGenetics.Core.Data;

/// <summary>
/// 基因位点的等位基因定义
/// </summary>

public sealed record AlleleDefinition
{
    public string Id { get; init; } = string.Empty;

    /// <summary>
    /// 等位基因名称。
    /// </summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>
    /// 等位基因描述。
    /// </summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>
    /// 显性等级。
    /// 数值越大，显性程度越高。
    /// </summary>
    public int Dominance { get; init; }

}
