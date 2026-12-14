namespace StardewGenetics.Core.Contracts;

/// <summary>仅记录已经发生的异常；可重新计算的结构异常由规则另行评估。</summary>
public sealed record GeneticAbnormality(string RuleId, string Type, string Origin);
public sealed record GeneticModification(string OperationId, string? SourceRecordId = null);
public sealed record GeneticOrigin(string OperationId, IReadOnlyList<string> ParentRecordIds);

public sealed record GeneticAnnotations
{
    public IReadOnlyList<GeneticAbnormality> Abnormalities { get; init; } = Array.Empty<GeneticAbnormality>();
    public IReadOnlyList<string> Permissions { get; init; } = Array.Empty<string>();
    public IReadOnlyList<GeneticModification> Modifications { get; init; } = Array.Empty<GeneticModification>();
    public GeneticOrigin? Origin { get; init; }

    internal static bool IsValid(GeneticAnnotations? a, GeneticMaterialKind? kind) =>
        a != null && a.Abnormalities != null && a.Permissions != null && a.Modifications != null &&
        a.Abnormalities.All(x => x != null && !string.IsNullOrWhiteSpace(x.RuleId) &&
            !string.IsNullOrWhiteSpace(x.Type) && !string.IsNullOrWhiteSpace(x.Origin)) &&
        a.Permissions.All(x => !string.IsNullOrWhiteSpace(x)) &&
        a.Permissions.Distinct(StringComparer.Ordinal).Count() == a.Permissions.Count &&
        (kind == GeneticMaterialKind.Gamete || a.Permissions.Count == 0) &&
        a.Modifications.All(x => x != null && !string.IsNullOrWhiteSpace(x.OperationId)) &&
        (a.Origin == null || !string.IsNullOrWhiteSpace(a.Origin.OperationId) &&
            a.Origin.ParentRecordIds != null && a.Origin.ParentRecordIds.All(x => !string.IsNullOrWhiteSpace(x)));
}
