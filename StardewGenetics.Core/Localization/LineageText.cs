using StardewGenetics.Persistence;

namespace StardewGenetics.Localization;

/// <summary>家系展示适配；不修改原始记录。</summary>
public static class LineageText
{
    public static LocalizedText Source(FamilyNode node) =>
        new("StardewGenetics.Core", "operation." + node.OperationId, node.OperationId);

    public static string Describe(string id, string? raw, IGeneticTextResolver? resolver = null)
    {
        string T(string key, string fallback) => new LocalizedText("StardewGenetics.Core", key, fallback).Resolve(resolver);
        if (id == FamilyStack.Mixed) return T("lineage.mixed", "Mixed origins · Unknown generation");
        if (id == FamilyStack.Unknown) return T("lineage.unknown", "Unknown origin · Unknown generation");
        if (FamilyNode.Read(id, raw) is not { } node) return T("lineage.missing", "Missing record · Unknown generation");
        string generation = node.Generation is int n ? "F" + n.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : T("lineage.generation_unknown", "Unknown generation");
        return $"{id[..6]} · {generation} · {Source(node).Resolve(resolver)}";
    }

    // 仅用于现有调用和回归测试；新展示层使用显式解析器。
    internal static string LegacySource(FamilyNode node) => node.Operation == "掉落与奖励变异"
        ? L.T("ui.wild-variant") : L.Label(node.Operation);

    internal static string LegacyDescribe(string id, string? raw)
    {
        if (id == FamilyStack.Mixed) return L.T("ui.mixed-origins-generation-unknown");
        if (id == FamilyStack.Unknown) return L.T("ui.unknown-origin-generation-unknown");
        if (FamilyNode.Read(id, raw) is not { } node) return L.T("ui.record-missing-generation-unknown");
        string generation = node.Generation is int n ? $"F{n}" : L.T("ui.unknown-generation");
        return $"{id[..6]} · {generation} · {LegacySource(node)}";
    }
}
