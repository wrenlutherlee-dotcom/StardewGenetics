using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;

namespace StardewGenetics.Core.Inheritance;

/// <summary>已装载单等位基因遗传承载物的不可变载荷与来源快照；空白承载物不分配受管身份。</summary>
public sealed record InheritanceCarrierPayload(
    string DefinitionId,
    string ResourceId,
    string SourceSpeciesId,
    SchemaReference SourceSchema,
    string LocusId,
    int SourceCopyPosition,
    string AlleleId,
    string SourceMaterialId,
    GeneticTime ExtractedAt,
    string TraceId);

/// <summary>已装载承载物的独立 Core 领域快照；不嵌入整份 GeneticRecord 或宿主 ModData。</summary>
public sealed record InheritanceCarrier(int DataVersion, InheritanceCarrierPayload? Payload = null)
{
    /// <summary>受管承载物材料身份；由生命周期登记分配或核验。</summary>
    public string? MaterialId { get; init; }
}

/// <summary>承载物结构/定义校验错误；与整份遗传材料校验分离。</summary>
public enum InheritanceCarrierError
{
    InvalidVersion, InvalidPayload, InvalidMaterialId, InvalidDefinition,
    InvalidResource, InvalidSpecies, InvalidSchema, InvalidLocus, InvalidAllele,
    InvalidSourceMaterial, InvalidTime, InvalidTrace, InvalidCopyPosition,
    UnknownDefinition, ResourceMismatch, UnknownSpecies, UnknownSchema,
    SpeciesSchemaMismatch, UnknownLocus, UnknownAllele
}

/// <summary>单等位基因承载物的结构校验与定义引用校验；不创建、登记或使用承载物。</summary>
public static class InheritanceCarrierValidation
{
    public const int CurrentVersion = 1;

    /// <summary>校验不可变快照；提供注册表时同时核验定义、物种、schema、位点与等位基因。</summary>
    public static IReadOnlyList<InheritanceCarrierError> Validate(InheritanceCarrier? carrier,
        InheritanceDefinitionRegistry? registry = null, bool requireMaterialId = true)
    {
        var errors = new List<InheritanceCarrierError>();
        if (carrier == null)
        {
            errors.Add(InheritanceCarrierError.InvalidPayload);
            return errors.AsReadOnly();
        }
        if (carrier.DataVersion != CurrentVersion) errors.Add(InheritanceCarrierError.InvalidVersion);
        if (requireMaterialId && string.IsNullOrWhiteSpace(carrier.MaterialId))
            errors.Add(InheritanceCarrierError.InvalidMaterialId);
        if (carrier.MaterialId != null && string.IsNullOrWhiteSpace(carrier.MaterialId))
            errors.Add(InheritanceCarrierError.InvalidMaterialId);
        var payload = carrier.Payload;
        if (payload == null)
        {
            errors.Add(InheritanceCarrierError.InvalidPayload);
            return errors.AsReadOnly();
        }
        if (string.IsNullOrWhiteSpace(payload.DefinitionId)) errors.Add(InheritanceCarrierError.InvalidDefinition);
        if (string.IsNullOrWhiteSpace(payload.ResourceId)) errors.Add(InheritanceCarrierError.InvalidResource);
        if (string.IsNullOrWhiteSpace(payload.SourceSpeciesId)) errors.Add(InheritanceCarrierError.InvalidSpecies);
        if (payload.SourceSchema is not { IsValid: true }) errors.Add(InheritanceCarrierError.InvalidSchema);
        if (string.IsNullOrWhiteSpace(payload.LocusId)) errors.Add(InheritanceCarrierError.InvalidLocus);
        if (string.IsNullOrWhiteSpace(payload.AlleleId)) errors.Add(InheritanceCarrierError.InvalidAllele);
        if (string.IsNullOrWhiteSpace(payload.SourceMaterialId)) errors.Add(InheritanceCarrierError.InvalidSourceMaterial);
        if (payload.ExtractedAt == null || string.IsNullOrWhiteSpace(payload.ExtractedAt.ClockId) ||
            payload.ExtractedAt.Tick < 0) errors.Add(InheritanceCarrierError.InvalidTime);
        if (string.IsNullOrWhiteSpace(payload.TraceId)) errors.Add(InheritanceCarrierError.InvalidTrace);
        if (payload.SourceCopyPosition < 0) errors.Add(InheritanceCarrierError.InvalidCopyPosition);
        if (registry != null && payload is { SourceSchema: { IsValid: true } } &&
            !string.IsNullOrWhiteSpace(payload.DefinitionId))
            errors.AddRange(registry.ValidateReferences(payload));
        return errors.Distinct().OrderBy(e => (int)e).ToArray();
    }
}

/// <summary>承载物堆叠等价规则：忽略材料身份，仅全部载荷/来源/溯源字段一致才可等价。</summary>
public static class InheritanceCarrierRules
{
    /// <summary>判断两份已装载承载物是否满足同一堆叠身份规则。</summary>
    public static bool Equivalent(InheritanceCarrier? first, InheritanceCarrier? second)
    {
        if (first == null || second == null || first.DataVersion != second.DataVersion) return false;
        return EquivalentPayload(first.Payload, second.Payload);
    }

    /// <summary>忽略承载物材料身份比较不可变载荷；空白承载物不适用。</summary>
    public static bool EquivalentPayload(InheritanceCarrierPayload? first, InheritanceCarrierPayload? second)
    {
        if (first == null || second == null) return false;
        return string.Equals(first.DefinitionId, second.DefinitionId, StringComparison.Ordinal) &&
            string.Equals(first.ResourceId, second.ResourceId, StringComparison.Ordinal) &&
            string.Equals(first.SourceSpeciesId, second.SourceSpeciesId, StringComparison.Ordinal) &&
            first.SourceSchema == second.SourceSchema &&
            string.Equals(first.LocusId, second.LocusId, StringComparison.Ordinal) &&
            first.SourceCopyPosition == second.SourceCopyPosition &&
            string.Equals(first.AlleleId, second.AlleleId, StringComparison.Ordinal) &&
            string.Equals(first.SourceMaterialId, second.SourceMaterialId, StringComparison.Ordinal) &&
            first.ExtractedAt == second.ExtractedAt &&
            string.Equals(first.TraceId, second.TraceId, StringComparison.Ordinal);
    }
}
