using StardewGenetics.Core;
using StardewGenetics.Core.Data;

namespace StardewGenetics.Game;

/// <summary>根据实际提取与组合结果识别特殊现象，不进行随机抽取。</summary>
public static class GeneticDiscovery
{
    internal static readonly (string Id, string Name, string Hint)[] Catalog =
    {
        ("zero", "零倍配子", "独立提取未携带任何等位基因。"),
        ("full", "未减数配子", "配子倍性与实际亲本相同。"),
        ("offset", "异常分离", "非空配子偏离正常减半范围，但未达到亲本倍性。"),
        ("window", "倍性互补", "自然受精窗口外的配子成功组合。"),
        ("copies", "等位基因数量互补", "不均衡或位点不同的配子合并后各位点等位基因数量一致。"),
        ("empty", "空配子互补", "空万能配子与非空配子成功组合。")
    };

    /// <summary>仅用于独立提取，按本次亲本的实际倍性判定。</summary>
    public static string? Extraction(int parent, int copies)
    {
        if (parent < 2 || copies < 0 || copies > parent) return null;
        if (copies == 0) return "zero";
        if (copies == parent) return "full";
        return copies < parent / 2 || copies > parent / 2 + parent % 2 ? "offset" : null;
    }

    /// <summary>仅记录必须依赖互补规则的组合，不以萌发资格反推组合方式。</summary>
    public static string? Combination(GeneticsService genetics, GameteData first, GameteData second)
    {
        if (!genetics.TryGetCombinedPloidy(first, second, out _)) return null;
        if (first.IsEmpty || second.IsEmpty) return "empty";
        if (!first.IsBalanced || !second.IsBalanced || first.Genes.Count != second.Genes.Count
            || first.Genes.Keys.Any(id => !second.Genes.ContainsKey(id))) return "copies";
        return genetics.ValidateGamete(first) && genetics.ValidateGamete(second) ? null : "window";
    }
}
