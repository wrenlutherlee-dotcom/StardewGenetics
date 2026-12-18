using System.Collections.ObjectModel;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Inheritance;

/// <summary>遗传承载物定义；空白承载物资源为普通耗材，已装载载体使用独立资源与受管身份。</summary>
public sealed record InheritanceCarrierDefinition(string Id, string ResourceId, string BlankResourceId);

/// <summary>物种级工程能力契约：显式声明可提取来源角色与可编辑目标角色。</summary>
public sealed record SpeciesInheritanceCapability(
    string SpeciesId,
    IReadOnlyList<string> ExtractionSourceRoles,
    IReadOnlyList<string> EditableRoles);

/// <summary>跨物种单等位基因兼容规则；仅显式注册并映射到目标位点真实等位基因时合法。</summary>
public sealed record CrossSpeciesInheritanceRule(
    string Id,
    string DonorSpeciesId,
    string DonorLocusId,
    string RecipientSpeciesId,
    string RecipientLocusId,
    IReadOnlyDictionary<string, string>? AlleleMapping = null);

/// <summary>遗传承载物定义、物种能力与跨物种兼容规则的冻结注册面。</summary>
public sealed class InheritanceDefinitionRegistry
{
    private readonly DefinitionRegistry definitions;
    private readonly Dictionary<string, InheritanceCarrierDefinition> carriers = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SpeciesInheritanceCapability> capabilities = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CrossSpeciesInheritanceRule> compatibility = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Donor, string DonorLocus, string Recipient, string RecipientLocus), string> compatibilityKeys = new();

    public InheritanceDefinitionRegistry(DefinitionRegistry definitions) =>
        this.definitions = definitions ?? throw new ArgumentNullException(nameof(definitions));

    public bool IsFrozen { get; private set; }
    public bool AnyRegistered => carriers.Count != 0 || capabilities.Count != 0 || compatibility.Count != 0;
    public void Freeze() => IsFrozen = true;

    public bool RegisterCarrier(InheritanceCarrierDefinition? definition)
    {
        if (IsFrozen || definition == null || string.IsNullOrWhiteSpace(definition.Id) ||
            string.IsNullOrWhiteSpace(definition.ResourceId) || string.IsNullOrWhiteSpace(definition.BlankResourceId) ||
            definition.Id.Length != definition.Id.Trim().Length ||
            definition.ResourceId.Length != definition.ResourceId.Trim().Length ||
            definition.BlankResourceId.Length != definition.BlankResourceId.Trim().Length)
            return false;
        return carriers.TryAdd(definition.Id, definition);
    }

    public bool RegisterCapability(SpeciesInheritanceCapability? capability)
    {
        if (IsFrozen || capability == null || string.IsNullOrWhiteSpace(capability.SpeciesId) ||
            !definitions.TryGetSpecies(capability.SpeciesId, out _) ||
            capabilities.ContainsKey(capability.SpeciesId) ||
            !ValidRoles(capability.ExtractionSourceRoles) || !ValidRoles(capability.EditableRoles))
            return false;
        var snapshot = capability with
        {
            ExtractionSourceRoles = Array.AsReadOnly(capability.ExtractionSourceRoles
                .Distinct(StringComparer.Ordinal).OrderBy(r => r, StringComparer.Ordinal).ToArray()),
            EditableRoles = Array.AsReadOnly(capability.EditableRoles
                .Distinct(StringComparer.Ordinal).OrderBy(r => r, StringComparer.Ordinal).ToArray())
        };
        return capabilities.TryAdd(snapshot.SpeciesId, snapshot);
    }

    private static bool ValidRoles(IReadOnlyList<string>? roles) =>
        roles != null && roles.All(r => !string.IsNullOrWhiteSpace(r)) &&
        roles.Distinct(StringComparer.Ordinal).Count() == roles.Count;

    public bool RegisterCompatibility(CrossSpeciesInheritanceRule? rule)
    {
        if (IsFrozen || rule == null || string.IsNullOrWhiteSpace(rule.Id) ||
            string.IsNullOrWhiteSpace(rule.DonorSpeciesId) || string.IsNullOrWhiteSpace(rule.RecipientSpeciesId) ||
            string.IsNullOrWhiteSpace(rule.DonorLocusId) || string.IsNullOrWhiteSpace(rule.RecipientLocusId) ||
            rule.DonorSpeciesId == rule.RecipientSpeciesId ||
            !definitions.TryGetSpecies(rule.DonorSpeciesId, out var donor) ||
            !definitions.TryGetSpecies(rule.RecipientSpeciesId, out var recipient) ||
            !definitions.TryGetSchema(donor!.Schema, out var donorSchema) ||
            !definitions.TryGetSchema(recipient!.Schema, out var recipientSchema))
            return false;
        var donorLocus = donorSchema!.Loci.FirstOrDefault(l => l.Id == rule.DonorLocusId);
        var recipientLocus = recipientSchema!.Loci.FirstOrDefault(l => l.Id == rule.RecipientLocusId);
        if (donorLocus == null || recipientLocus == null) return false;
        var mapping = new Dictionary<string, string>(StringComparer.Ordinal);
        if (rule.AlleleMapping != null)
        {
            foreach (var pair in rule.AlleleMapping)
                if (string.IsNullOrWhiteSpace(pair.Key) || string.IsNullOrWhiteSpace(pair.Value) ||
                    !donorLocus.Alleles.Any(a => a.Id == pair.Key) ||
                    !recipientLocus.Alleles.Any(a => a.Id == pair.Value) ||
                    !mapping.TryAdd(pair.Key, pair.Value)) return false;
        }
        var key = (rule.DonorSpeciesId, rule.DonorLocusId, rule.RecipientSpeciesId, rule.RecipientLocusId);
        if (compatibilityKeys.ContainsKey(key) || compatibility.ContainsKey(rule.Id)) return false;
        var snapshot = rule with
        {
            AlleleMapping = mapping.Count == 0 ? null :
                new ReadOnlyDictionary<string, string>(mapping.OrderBy(p => p.Key, StringComparer.Ordinal)
                    .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal))
        };
        compatibility.Add(rule.Id, snapshot);
        compatibilityKeys.Add(key, rule.Id);
        return true;
    }

    public bool TryGetCarrier(string id, out InheritanceCarrierDefinition? definition) =>
        carriers.TryGetValue(id ?? string.Empty, out definition);

    public bool TryGetCapability(string speciesId, out SpeciesInheritanceCapability? capability) =>
        capabilities.TryGetValue(speciesId ?? string.Empty, out capability);

    public bool TryGetCompatibility(string donorSpeciesId, string donorLocusId, string recipientSpeciesId,
        string recipientLocusId, out CrossSpeciesInheritanceRule? rule)
    {
        rule = null;
        return compatibilityKeys.TryGetValue((donorSpeciesId ?? string.Empty, donorLocusId ?? string.Empty,
            recipientSpeciesId ?? string.Empty, recipientLocusId ?? string.Empty), out var id) &&
            compatibility.TryGetValue(id, out rule);
    }

    public IReadOnlyList<InheritanceCarrierDefinition> ExportCarriers() =>
        Array.AsReadOnly(carriers.Values.OrderBy(c => c.Id, StringComparer.Ordinal).ToArray());

    public IReadOnlyList<SpeciesInheritanceCapability> ExportCapabilities() =>
        Array.AsReadOnly(capabilities.Values.OrderBy(c => c.SpeciesId, StringComparer.Ordinal).ToArray());

    public IReadOnlyList<CrossSpeciesInheritanceRule> ExportCompatibility() =>
        Array.AsReadOnly(compatibility.Values.OrderBy(c => c.Id, StringComparer.Ordinal).ToArray());

    internal IReadOnlyList<InheritanceCarrierError> ValidateReferences(InheritanceCarrierPayload payload)
    {
        var errors = new List<InheritanceCarrierError>();
        if (!carriers.TryGetValue(payload.DefinitionId, out var definition))
            errors.Add(InheritanceCarrierError.UnknownDefinition);
        else if (!string.Equals(definition.ResourceId, payload.ResourceId, StringComparison.Ordinal))
            errors.Add(InheritanceCarrierError.ResourceMismatch);
        if (!definitions.TryGetSpecies(payload.SourceSpeciesId, out var species))
            errors.Add(InheritanceCarrierError.UnknownSpecies);
        else if (!definitions.TryGetSchema(payload.SourceSchema, out var schema))
            errors.Add(InheritanceCarrierError.UnknownSchema);
        else if (species!.Schema != payload.SourceSchema)
            errors.Add(InheritanceCarrierError.SpeciesSchemaMismatch);
        else
        {
            var locus = schema!.Loci.FirstOrDefault(l => l.Id == payload.LocusId);
            if (locus == null) errors.Add(InheritanceCarrierError.UnknownLocus);
            else if (!locus.Alleles.Any(a => a.Id == payload.AlleleId))
                errors.Add(InheritanceCarrierError.UnknownAllele);
        }
        return errors.AsReadOnly();
    }
}
