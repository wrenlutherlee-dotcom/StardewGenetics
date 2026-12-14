using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Core.Reproduction;

/// <summary>权限是显式能力，不改变遗传数据。调用者须先验证操作授权。</summary>
public sealed class GametePermissions
{
    public bool IsFrozen {get;private set;}
    public void Freeze()=>IsFrozen=true;
    public const string IgnoreSpeciesRestriction = "core.ignore_species_restriction";
    private readonly HashSet<string> registered = new(StringComparer.Ordinal) { IgnoreSpeciesRestriction };

    public IReadOnlyList<string> Export()=>Array.AsReadOnly(registered.OrderBy(x=>x,StringComparer.Ordinal).ToArray());
    public bool Register(string id) => !IsFrozen && !string.IsNullOrWhiteSpace(id) && registered.Add(id);

    public bool Has(GeneticRecord record, string id) =>
        ContractValidation.Validate(record).Count == 0 &&
        record.Material.Kind == GeneticMaterialKind.Gamete && registered.Contains(id) &&
        record.Annotations.Permissions.Contains(id, StringComparer.Ordinal);

    public GeneticRecord Set(GeneticRecord record, string id, bool enabled, string operationId)
    {
        if (ContractValidation.Validate(record).Count != 0 || record.Material.Kind != GeneticMaterialKind.Gamete ||
            !registered.Contains(id) || string.IsNullOrWhiteSpace(operationId))
            throw new ArgumentException("Invalid permission operation.");
        var permissions = record.Annotations.Permissions.ToHashSet(StringComparer.Ordinal);
        bool changed = enabled ? permissions.Add(id) : permissions.Remove(id);
        if (!changed) return record;
        return record with { Annotations = record.Annotations with
        {
            Permissions = Array.AsReadOnly(permissions.OrderBy(x => x, StringComparer.Ordinal).ToArray()),
            Modifications = Array.AsReadOnly(record.Annotations.Modifications.Append(new GeneticModification(operationId)).ToArray())
        }};
    }
}
