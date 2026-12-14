using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Reproduction;

/// <summary>注册生殖资格规则；不负责游戏环境或随机遗传运算。</summary>
public sealed class ReproductionRegistry
{
    public bool IsFrozen {get;private set;}
    public void Freeze()=>IsFrozen=true;
    private readonly DefinitionRegistry definitions;
    private readonly Dictionary<string,ReproductionDefinition> rules = new(StringComparer.Ordinal);
    public ReproductionRegistry(DefinitionRegistry definitions) => this.definitions = definitions;

    public IReadOnlyList<ReproductionError> Register(ReproductionDefinition rule)
    {
        if(IsFrozen)return new[]{ReproductionError.InvalidDefinition};
        if (rule == null || string.IsNullOrWhiteSpace(rule.Id) || string.IsNullOrWhiteSpace(rule.SpeciesId) ||
            !Enum.IsDefined(typeof(ReproductionMode), rule.Mode) ||
            !Enum.IsDefined(typeof(TransferMode), rule.Transfer) || rule.CompatibleSpecies == null ||
            rule.CompatibleSpecies.Any(string.IsNullOrWhiteSpace) ||
            rule.Mode == ReproductionMode.Clonal && (rule.Transfer != TransferMode.Direct || rule.Fusion != null) ||
            rule.Fusion is { MaxOffspringPloidy: < 1 } || rule.ParentPloidy is { IsValid: false } ||
            rule.Mode != ReproductionMode.CrossFertilization && rule.CompatibleSpecies.Count != 0)
            return new[] { ReproductionError.InvalidDefinition };
        if (rules.ContainsKey(rule.Id)) return new[] { ReproductionError.DuplicateRule };
        if (!definitions.TryGetSpecies(rule.SpeciesId, out _) ||
            rule.CompatibleSpecies.Any(id => !definitions.TryGetSpecies(id, out _)))
            return new[] { ReproductionError.UnknownSpecies };
        rules.Add(rule.Id, rule with { CompatibleSpecies = Array.AsReadOnly(rule.CompatibleSpecies.Distinct(StringComparer.Ordinal).ToArray()) });
        return Array.Empty<ReproductionError>();
    }

    public IReadOnlyList<ReproductionDefinition> Export()=>Array.AsReadOnly(rules.Values.OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray());
    public bool TryGet(string id, out ReproductionDefinition? rule) => rules.TryGetValue(id, out rule);
    public IReadOnlyList<ReproductionDefinition> ForSpecies(string id) =>
        Array.AsReadOnly(rules.Values.Where(r => r.SpeciesId == id).OrderBy(r => r.Id, StringComparer.Ordinal).ToArray());
}

/// <summary>个体身份由宿主提供，不能用基因型或家系 ID 推断是否为同一个体。</summary>
public sealed record ReproductionParent(string IndividualId, GeneticRecord Record);

public sealed class ReproductionEligibility
{
    private readonly ReproductionRegistry rules;
    private readonly MaterialValidation validation;
    private readonly Func<GeneticRecord,bool> isViable;

    public ReproductionEligibility(ReproductionRegistry rules, MaterialValidation validation,
        Func<GeneticRecord,bool> isViable)
    {
        this.rules = rules;
        this.validation = validation;
        this.isViable = isViable ?? throw new ArgumentNullException(nameof(isViable));
    }

    public IReadOnlyList<ReproductionError> Check(string ruleId, ReproductionParent first, ReproductionParent? second = null)
    {
        if (!rules.TryGet(ruleId, out var rule)) return new[] { ReproductionError.UnknownRule };
        bool clonal = rule!.Mode == ReproductionMode.Clonal;
        if (clonal != (second == null)) return new[] { ReproductionError.WrongParentCount };
        bool Valid(ReproductionParent? p) => p != null && !string.IsNullOrWhiteSpace(p.IndividualId) &&
            validation.Validate(p.Record).Count == 0 && p.Record.Material.Kind == GeneticMaterialKind.Individual;
        if (!Valid(first) || second != null && !Valid(second)) return new[] { ReproductionError.InvalidParent };
        var a = first.Record.Material.Identity;
        if (a.SpeciesId != rule.SpeciesId) return new[] { ReproductionError.WrongSpecies };
        if (second != null)
        {
            var b = second.Record.Material.Identity;
            bool same = first.IndividualId == second.IndividualId;
            if (same != (rule.Mode == ReproductionMode.SelfFertilization))
                return new[] { ReproductionError.WrongIndividualRelation };
            if (same && a != b) return new[] { ReproductionError.InvalidParent };
            if (b.SpeciesId != a.SpeciesId && !rule.CompatibleSpecies.Contains(b.SpeciesId, StringComparer.Ordinal))
                return new[] { ReproductionError.IncompatibleSpecies };
            if (a.Schema != b.Schema) return new[] { ReproductionError.IncompatibleSchema };
        }
        if (!isViable(first.Record) || second != null && !isViable(second.Record))
            return new[] { ReproductionError.ParentNotViable };
        return Array.Empty<ReproductionError>();
    }
}
