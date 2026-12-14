namespace StardewGenetics.Core.Reproduction;

public enum ReproductionMode { SelfFertilization, CrossFertilization, Clonal }
public enum TransferMode { Direct, Pollination }

/// <summary>生殖规则独立于游戏触发器；授粉是有性生殖的传递方式。</summary>
public sealed record ReproductionDefinition(string Id, string SpeciesId, ReproductionMode Mode,
    TransferMode Transfer, IReadOnlyList<string> CompatibleSpecies, FusionPolicy? Fusion = null, ParentPloidyPolicy? ParentPloidy = null);

public enum ReproductionError
{
    InvalidDefinition, DuplicateRule, UnknownSpecies, UnknownRule, InvalidParent,
    WrongSpecies, WrongParentCount, WrongIndividualRelation, IncompatibleSpecies,
    IncompatibleSchema, ParentNotViable
}
