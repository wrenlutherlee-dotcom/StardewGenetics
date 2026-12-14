namespace StardewGenetics.Core.Contracts;

/// <summary>稳定结构身份与版本，不依赖规则内容或显示语言。</summary>
public sealed record SchemaReference(string Id, int Version)
{
    public bool IsValid => !string.IsNullOrWhiteSpace(Id) && Version > 0;
}

/// <summary>遗传材料的物种、结构与可选规则指纹。</summary>
public sealed record GeneticIdentity(string SpeciesId, SchemaReference Schema, string? RuleFingerprint = null)
{
    public bool IsValid => !string.IsNullOrWhiteSpace(SpeciesId) && Schema is { IsValid: true }
        && (RuleFingerprint == null || !string.IsNullOrWhiteSpace(RuleFingerprint));
}
