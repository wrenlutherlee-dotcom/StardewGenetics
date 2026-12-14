namespace StardewGenetics.Persistence;

/// <summary>稳定操作标识与旧存档别名；不参与历史节点重新编号。</summary>
public static class LineageOperations
{
    private static readonly Dictionary<string,string> Legacy = new(StringComparer.Ordinal)
    {
        ["初始品系"] = "core.lineage.initial",
        ["组合"] = "core.reproduction.combine",
        ["自交"] = "core.reproduction.self",
        ["杂交"] = "core.reproduction.cross",
        ["自然自交"] = "core.pollination.natural_self",
        ["自然异交"] = "core.pollination.natural_cross",
        ["人工授粉"] = "core.pollination.artificial",
        ["制种自交"] = "core.reproduction.seed_self",
        ["自然突变"] = "core.mutation.natural",
        ["掉落与奖励变异"] = "core.mutation.wild"
    };

    public static string CanonicalId(string operation) => Legacy.GetValueOrDefault(operation, operation);

    public static bool Advances(string operation) => CanonicalId(operation) is
        "core.reproduction.combine" or "core.reproduction.self" or "core.reproduction.cross"
        or "core.pollination.natural_self" or "core.pollination.natural_cross"
        or "core.pollination.artificial" or "core.reproduction.seed_self";
}
