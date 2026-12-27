using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.CropDocs;

internal enum OutputLanguage
{
    English,
    Chinese
}

internal enum TargetTraitKind
{
    ColdTolerance,
    HeatTolerance,
    DroughtTolerance,
    ContinuousHarvest,
    BirdResistance,
    RegrowthRate
}

internal sealed record TargetTraitSpec(
    string ReferenceId,
    string LocusId,
    string EffectSuffix,
    string FallbackFavorableAllele,
    TargetTraitKind Kind);

internal enum EngineeringAvailability
{
    Unavailable,
    Present,
    CanIntroduce
}

internal sealed class VanillaCropFile
{
    public int FormatVersion { get; set; }
    public string GameVersion { get; set; } = "";
    public string Source { get; set; } = "";
    public string SourceSha256 { get; set; } = "";
    public Dictionary<string, VanillaCropEntry> Crops { get; set; } = new(StringComparer.Ordinal);
}

internal sealed class VanillaCropEntry
{
    public string Species { get; set; } = "";
    public List<string> Seasons { get; set; } = new();
    public List<int> DaysInPhase { get; set; } = new();
    public int RegrowDays { get; set; }
    public string HarvestMethod { get; set; } = "";
}

internal sealed class FounderSourceFile
{
    public int FormatVersion { get; set; }
    public string OwnerId { get; set; } = "";
    public string Version { get; set; } = "";
    public List<FounderSourceMapping> FounderSourceMappings { get; set; } = new();
}

internal sealed class FounderSourceMapping
{
    public string Species { get; set; } = "";
    public string SourceType { get; set; } = "";
    public string? SourceId { get; set; }
    public string Population { get; set; } = "";
}

[Flags]
internal enum SeasonFlags
{
    None = 0,
    Spring = 1,
    Summer = 2,
    Fall = 4,
    Winter = 8
}

[Flags]
internal enum ToleranceFlags
{
    None = 0,
    Cold = 1,
    Heat = 2
}

internal sealed record SeasonRule(
    SeasonFlags Native,
    SeasonFlags Target,
    ToleranceFlags Required,
    double GrowthThreshold,
    double PlantThreshold);

internal sealed record DroughtRule(double Threshold, int ProtectedDays);

internal sealed class GameplayPolicy
{
    public List<SeasonRule> SeasonRules { get; } = new();
    public List<DroughtRule> DroughtRules { get; } = new();
}

internal sealed class FounderPoolInfo
{
    public string Name { get; init; } = "";
    public bool IsDefault { get; init; }
    public string Basis { get; init; } = "";
    public int EntryCount { get; init; }
    public int DistributionLocusCount { get; init; }
    public long WeightTotal { get; init; }
    public SortedDictionary<string, SortedDictionary<string, double>> AlleleFrequencies { get; } =
        new(StringComparer.Ordinal);
    public SortedDictionary<string, double[]> FavorableCopyDistributions { get; } =
        new(StringComparer.Ordinal);
    public SortedDictionary<string, double> FavorableFrequencies { get; } =
        new(StringComparer.Ordinal);
}

internal sealed class LocusRuleRow
{
    public LocusSpec Locus { get; init; } = default!;
    public List<TraitRule> TraitRules { get; } = new();
    public List<DosageTraitRule> DosageRules { get; } = new();
}

internal sealed class TraitFacts
{
    public TargetTraitSpec Spec { get; init; } = default!;
    public string FavorableAllele { get; init; } = "";
    public string EffectId { get; init; } = "";
    public bool SchemaRegistered { get; init; }
    public bool TemplatePresent { get; init; }
    public bool DefaultFounderFavorable { get; init; }
    public bool SpecialFounderFavorable { get; init; }
    public bool TraditionalReachable { get; init; }
    public bool MutationReachable { get; init; }
    public EngineeringAvailability Lv5 { get; init; }
    public EngineeringAvailability Lv8 { get; init; }
    public string? DonorSpeciesId { get; init; }
    public bool DonorSameSpecies { get; init; }
    public double[]? Dose { get; init; }
    public double CeilingValue { get; init; }
    public List<MutationDefinition> FavorableMutations { get; } = new();
    public List<SeasonThresholdTarget> SeasonTargets { get; } = new();
}

internal sealed record SeasonThresholdTarget(
    SeasonFlags TargetSeason,
    double GrowthThreshold,
    double PlantThreshold);

internal sealed class CropModel
{
    public string Slug { get; init; } = "";
    public string EnglishName { get; init; } = "";
    public string ChineseName { get; init; } = "";
    public SpeciesDefinition Species { get; init; } = default!;
    public GenomeSchema Schema { get; init; } = default!;
    public DevelopmentRule Development { get; init; } = default!;
    public VanillaCropEntry Vanilla { get; init; } = default!;
    public string SeedKey { get; init; } = "";
    public List<string> SeedRoleIds { get; init; } = new();
    public List<string> HarvestIds { get; init; } = new();
    public List<string> GameteIds { get; init; } = new();
    public List<string> PlantIds { get; init; } = new();
    public List<string> TemplateLoci { get; init; } = new();
    public SortedDictionary<string, IReadOnlyList<string>> TemplateGenotype { get; init; } = new(StringComparer.Ordinal);
    public List<string> SchemaLociAbsentFromTemplate { get; init; } = new();
    public List<FounderPoolInfo> FounderPools { get; init; } = new();
    public List<FounderSourceMapping> Sources { get; init; } = new();
    public List<LocusRuleRow> LocusRules { get; init; } = new();
    public List<GeneInteractionRule> Interactions { get; init; } = new();
    public SortedDictionary<string, TraitFacts> Traits { get; init; } = new(StringComparer.Ordinal);
    public List<string> DirectEffects { get; init; } = new();
    public List<string> PartialEffects { get; init; } = new();
    public List<string> NonDirectEffects { get; init; } = new();
}

internal sealed class CropAnalysis
{
    public List<TargetTraitSpec> TargetTraits { get; init; } = new();
    public List<CropModel> Crops { get; init; } = new();
    public GameplayPolicy Policy { get; init; } = new();
    public string GeneticsVersion { get; init; } = "";
    public string GeneticsOwner { get; init; } = "";
    public string GeneticsSourceSha256 { get; init; } = "";
    public string GeneticsFileVersion { get; init; } = "";
    public string BaseManifestVersion { get; init; } = "";
    public string GeneticsRiskFingerprint { get; init; } = "";
    public string FounderSourcesVersion { get; init; } = "";
    public VanillaCropFile Vanilla { get; init; } = new();
    public Dictionary<string, double[]> SchemaTraitDoses { get; init; } = new(StringComparer.Ordinal);
    public List<GenomeSchema> Schemas { get; init; } = new();
    public List<SpeciesDefinition> OfficialSpecies { get; init; } = new();
    public int WildTemplateCount { get; init; }
    public Dictionary<string, string> EnglishStrings { get; init; } = new();
    public Dictionary<string, string> ChineseStrings { get; init; } = new();
    public Dictionary<string, string> EffectStatus { get; init; } = new();
}

internal sealed class CropDocsException : Exception
{
    public CropDocsException(string message) : base(message) { }
    public CropDocsException(string message, Exception inner) : base(message, inner) { }
}
