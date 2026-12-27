using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.CropDocs;

internal static class EffectImplementationCatalog
{
    internal const string Direct = "direct";
    internal const string Partial = "partial";
    internal const string NonDirect = "non-direct";

    private static readonly HashSet<string> DirectEffects = new(StringComparer.Ordinal)
    {
        "growth_speed", "regrowth_speed", "yield_bonus", "market_value_multiplier",
        "flower_color", "cold_resistance", "heat_resistance", "drought_resistance",
        "continuous_harvest", "bird_resistance", "genetic_stability", "recombination_tendency"
    };

    private static readonly HashSet<string> PartialEffects = new(StringComparer.Ordinal)
    {
        "sweetness", "acidity", "aroma", "spiciness"
    };

    internal static string Categorize(string suffix)
    {
        if (DirectEffects.Contains(suffix)) return Direct;
        if (PartialEffects.Contains(suffix)) return Partial;
        return NonDirect;
    }

    internal static string Suffix(string effectId)
    {
        const string marker = ".effect.";
        int index = effectId.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0 || index + marker.Length >= effectId.Length)
            throw new CropDocsException($"Cannot derive an effect suffix from '{effectId}'.");
        return effectId[(index + marker.Length)..];
    }
}

internal static class OfficialDataLoader
{
    internal const string BaseOwner = "StardewGenetics.Base";
    internal const string OfficialCropPrefix = "StardewGenetics.Base.species.crop.";
    internal const string OfficialWildPrefix = "StardewGenetics.Base.species.wild.";
    internal const string HostGrowthEffectId = "StardewGenetics.Host.effect.growth_speed";
    internal const string HostFlowerEffectId = "StardewGenetics.Host.effect.flower_color";

    internal static readonly TargetTraitSpec[] TargetTraits =
    {
        new("ColdTolerance", "Cold", "cold_resistance", "C", TargetTraitKind.ColdTolerance),
        new("HeatTolerance", "Heat", "heat_resistance", "T", TargetTraitKind.HeatTolerance),
        new("DroughtTolerance", "Drought", "drought_resistance", "D", TargetTraitKind.DroughtTolerance),
        new("ContinuousHarvest", "ContinuousHarvest", "continuous_harvest", "Ch", TargetTraitKind.ContinuousHarvest),
        new("BirdResistance", "BirdResistance", "bird_resistance", "Br", TargetTraitKind.BirdResistance),
        new("RegrowthRate", "RegrowthRate", "regrowth_speed", "R", TargetTraitKind.RegrowthRate)
    };

    internal static CropAnalysis Load(string repoRoot)
    {
        string baseRoot = Path.Combine(repoRoot, "StardewGenetics.Base");
        string geneticsPath = Path.Combine(baseRoot, "assets", "genetics.json");
        string founderSourcesPath = Path.Combine(baseRoot, "assets", "founder_sources.json");
        string policyPath = Path.Combine(baseRoot, "Gameplay", "CropResistanceRules.cs");
        string englishPath = Path.Combine(baseRoot, "i18n", "default.json");
        string chinesePath = Path.Combine(baseRoot, "i18n", "zh.json");
        string vanillaPath = Path.Combine(repoRoot, "tools", "CropDocs", "data", "vanilla_crops.json");
        string manifestPath = Path.Combine(baseRoot, "manifest.json");

        RequireFile(geneticsPath, "formal genetics asset");
        RequireFile(founderSourcesPath, "founder source asset");
        RequireFile(policyPath, "official crop environment policy source");
        RequireFile(englishPath, "English Base localization");
        RequireFile(chinesePath, "Chinese Base localization");
        RequireFile(vanillaPath, "vanilla crop metadata snapshot");
        RequireFile(manifestPath, "Base manifest");

        string geneticsJson = File.ReadAllText(geneticsPath);
        var english = LoadStringMap(englishPath);
        var chinese = LoadStringMap(chinesePath);
        var founderSources = LoadFounderSources(founderSourcesPath);
        var vanilla = LoadVanilla(vanillaPath);
        var policy = ParsePolicy(File.ReadAllText(policyPath));
        string baseManifestVersion = ReadManifestVersion(manifestPath);
        var core = LoadCore(geneticsJson);
        var catalog = core.Query.GetCatalog();
        if (!catalog.RulesFrozen)
            throw new CropDocsException("The official Core catalog did not freeze.");
        string effectiveFingerprint = core.Query.Capabilities.EffectiveRuleFingerprint
            ?? throw new CropDocsException("The official Core catalog did not expose a rule fingerprint.");

        var (geneticsVersion, owner, fileVersion, officialSpeciesOrder) = ReadGeneticsManifest(geneticsJson);
        if (!string.Equals(owner, BaseOwner, StringComparison.Ordinal))
            throw new CropDocsException($"Unexpected genetics owner '{owner}'; expected '{BaseOwner}'.");
        if (officialSpeciesOrder.Count != 46)
            throw new CropDocsException(
                $"Expected 46 official crop species under '{OfficialCropPrefix}', found {officialSpeciesOrder.Count}.");
        if (officialSpeciesOrder.Distinct(StringComparer.Ordinal).Count() != officialSpeciesOrder.Count)
            throw new CropDocsException("The official crop species list contains duplicates.");

        var catalogSpecies = catalog.Species.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var officialSpecies = new List<SpeciesDefinition>();
        foreach (string id in officialSpeciesOrder)
        {
            if (!catalogSpecies.TryGetValue(id, out var species))
                throw new CropDocsException($"Official crop species '{id}' is present in the asset but absent from Core.");
            officialSpecies.Add(species);
        }

        int wildCount = catalog.Species.Count(species =>
            species.Id.StartsWith(OfficialWildPrefix, StringComparison.Ordinal));
        if (wildCount != 14)
            throw new CropDocsException($"Expected 14 reserved wild templates, found {wildCount}.");

        var targetTraits = TargetTraits.ToList();
        var officialCrops = new List<CropModel>();

        foreach (var species in officialSpecies)
        {
            var schema = catalog.Schemas.FirstOrDefault(item => item.Identity == species.Schema)
                ?? throw new CropDocsException(
                    $"Species '{species.Id}' references an unknown Schema '{species.Schema.Id}'.");
            if (!catalogSpecies.ContainsKey(species.Id))
                throw new CropDocsException($"Species '{species.Id}' is missing from the Core catalog.");
            var development = catalog.DevelopmentRules.SingleOrDefault(rule =>
                string.Equals(rule.SpeciesId, species.Id, StringComparison.Ordinal))
                ?? throw new CropDocsException($"Species '{species.Id}' has no development rule.");
            string slug = species.Id.StartsWith(OfficialCropPrefix, StringComparison.Ordinal)
                ? species.Id[OfficialCropPrefix.Length..]
                : throw new CropDocsException($"Unexpected official crop ID '{species.Id}'.");
            if (slug.Length == 0 || slug.Contains('.'))
                throw new CropDocsException($"Unexpected official crop slug in '{species.Id}'.");

            string englishName = RequiredLocalized(english, "species." + species.Id, species.Id);
            string chineseName = RequiredLocalized(chinese, "species." + species.Id, species.Id);

            var bindings = catalog.Bindings.Where(binding =>
                string.Equals(binding.AdapterId, "stardew", StringComparison.Ordinal) &&
                string.Equals(binding.SpeciesId, species.Id, StringComparison.Ordinal)).ToList();
            var seedRoles = StableIds(bindings.Where(binding => binding.Role == "seed").Select(binding => binding.ObjectId));
            var harvestIds = StableIds(bindings.Where(binding => binding.Role == "harvest").Select(binding => binding.ObjectId));
            var gameteIds = StableIds(bindings.Where(binding => binding.Role == "gamete").Select(binding => binding.ObjectId));
            var plantIds = StableIds(bindings.Where(binding => binding.Role == "plant").Select(binding => binding.ObjectId));
            if (seedRoles.Count == 0)
                throw new CropDocsException($"Species '{species.Id}' has no mapped seed role.");
            if (harvestIds.Count == 0)
                throw new CropDocsException($"Species '{species.Id}' has no mapped harvest role.");
            if (gameteIds.Count == 0)
                throw new CropDocsException($"Species '{species.Id}' has no mapped complete-gamete role.");

            var normalSeeds = seedRoles.Where(id =>
                id.StartsWith("(O)", StringComparison.Ordinal) &&
                !id.Contains("StardewGenetics", StringComparison.Ordinal)).ToList();
            if (normalSeeds.Count != 1)
                throw new CropDocsException(
                    $"Species '{species.Id}' must map exactly one ordinary seed item, found {normalSeeds.Count}.");
            string seedKey = normalSeeds[0][3..];
            if (!vanilla.Crops.TryGetValue(seedKey, out var vanillaCrop))
                throw new CropDocsException(
                    $"Vanilla crop snapshot has no entry for seed '{seedKey}' (species '{species.Id}').");
            if (!string.Equals(vanillaCrop.Species, species.Id, StringComparison.Ordinal))
                throw new CropDocsException(
                    $"Vanilla crop snapshot entry '{seedKey}' belongs to '{vanillaCrop.Species}', not '{species.Id}'.");
            ValidateVanilla(vanillaCrop, species.Id, seedKey);

            var templateLoci = species.InitialGenes.Keys
                .OrderBy(id => id, StringComparer.Ordinal).ToList();
            var templateGenes = new SortedDictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            foreach (var pair in species.InitialGenes.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                templateGenes[pair.Key] = Array.AsReadOnly(pair.Value.ToArray());
            var absentSchemaLoci = schema.Loci.Select(locus => locus.Id)
                .Where(id => !species.InitialGenes.ContainsKey(id)).ToList();

            var founderPools = BuildFounderPools(species, schema, targetTraits);
            var sources = founderSources.FounderSourceMappings
                .Where(mapping => string.Equals(mapping.Species, species.Id, StringComparison.Ordinal))
                .OrderBy(mapping => mapping.SourceType, StringComparer.Ordinal)
                .ThenBy(mapping => mapping.SourceId ?? "", StringComparer.Ordinal)
                .ThenBy(mapping => mapping.Population, StringComparer.Ordinal)
                .ToList();
            var locusRules = BuildLocusRules(species, schema, catalog);
            var interactions = catalog.Interactions
                .Where(rule => rule.Schema == schema.Identity &&
                    (rule.SpeciesId == null || string.Equals(rule.SpeciesId, species.Id, StringComparison.Ordinal)))
                .OrderBy(rule => rule.Id, StringComparer.Ordinal).ToList();
            var effects = ClassifyTemplateEffects(species, schema, catalog);

            var traits = new SortedDictionary<string, TraitFacts>(StringComparer.Ordinal);
            foreach (var target in targetTraits)
            {
                traits.Add(target.ReferenceId, BuildTraitFacts(
                    core, catalog, species, schema, target, officialSpecies, founderPools, policy,
                    vanillaCrop));
            }

            var model = new CropModel
            {
                Slug = slug,
                EnglishName = englishName,
                ChineseName = chineseName,
                Species = species,
                Schema = schema,
                Development = development,
                Vanilla = vanillaCrop,
                SeedKey = seedKey,
                SeedRoleIds = seedRoles,
                HarvestIds = harvestIds,
                GameteIds = gameteIds,
                PlantIds = plantIds,
                TemplateLoci = templateLoci,
                TemplateGenotype = templateGenes,
                SchemaLociAbsentFromTemplate = absentSchemaLoci,
                FounderPools = founderPools,
                Sources = sources,
                LocusRules = locusRules,
                Interactions = interactions,
                Traits = traits,
                DirectEffects = effects.direct,
                PartialEffects = effects.partial,
                NonDirectEffects = effects.nonDirect
            };
            officialCrops.Add(model);
        }

        var schemaDoses = new Dictionary<string, double[]>(StringComparer.Ordinal);
        foreach (var schema in catalog.Schemas)
        {
            var crop = officialCrops.FirstOrDefault(item => item.Schema == schema);
            if (crop == null) continue;
            foreach (var target in targetTraits)
            {
                var dose = crop.Traits[target.ReferenceId].Dose;
                if (dose != null)
                    schemaDoses[SchemaTraitKey(schema, target)] = dose;
            }
        }

        return new CropAnalysis
        {
            TargetTraits = targetTraits,
            Crops = officialCrops,
            Policy = policy,
            GeneticsVersion = geneticsVersion,
            GeneticsOwner = owner,
            GeneticsSourceSha256 = Sha256File(geneticsPath),
            GeneticsFileVersion = fileVersion,
            BaseManifestVersion = baseManifestVersion,
            GeneticsRiskFingerprint = effectiveFingerprint,
            FounderSourcesVersion = founderSources.Version,
            Vanilla = vanilla,
            SchemaTraitDoses = schemaDoses,
            Schemas = catalog.Schemas.ToList(),
            OfficialSpecies = officialSpecies,
            WildTemplateCount = wildCount,
            EnglishStrings = english,
            ChineseStrings = chinese,
            EffectStatus = catalog.Effects.ToDictionary(
                effect => EffectImplementationCatalog.Suffix(effect.Id),
                effect => EffectImplementationCatalog.Categorize(EffectImplementationCatalog.Suffix(effect.Id)),
                StringComparer.Ordinal)
        };
    }

    internal static string SchemaTraitKey(GenomeSchema schema, TargetTraitSpec trait) =>
        schema.Identity.Id + "|" + schema.Identity.Version.ToString(CultureInfo.InvariantCulture) + "|" +
        trait.ReferenceId;

    private static GeneticsCore LoadCore(string geneticsJson)
    {
        var loaded = ContentPackLoader.Load(new[]
        {
            new ContentPackSource(BaseOwner, geneticsJson)
        });
        if (loaded.Errors.Count != 0)
        {
            throw new CropDocsException("Official content failed to load: " + string.Join("; ",
                loaded.Errors.Select(error => $"{error.Stage}[{error.Index}]:{error.Code}:{error.ResourceId}")));
        }

        var core = loaded.Core ?? throw new CropDocsException("Official content did not create a Core instance.");
        // These are the same two Host-owned effect contracts registered by production HostEffectContracts.
        if (!core.Phenotypes.Register(new EffectDefinition(
                HostGrowthEffectId, EffectAggregation.Priority, 0.5, 2.0)))
            throw new CropDocsException("Could not register the Host growth-speed effect contract.");
        if (!core.Phenotypes.Register(new EffectDefinition(HostFlowerEffectId, EffectAggregation.DiscreteSet)))
            throw new CropDocsException("Could not register the Host flower-color effect contract.");
        core.FreezeRules();
        return core;
    }

    private static (string Version, string Owner, string FileVersion, List<string> CropIds) ReadGeneticsManifest(
        string geneticsJson)
    {
        using var document = JsonDocument.Parse(geneticsJson);
        var root = document.RootElement;
        string version = root.TryGetProperty("Version", out var versionElement) ? versionElement.GetString() ?? "" : "";
        string owner = root.TryGetProperty("OwnerId", out var ownerElement) ? ownerElement.GetString() ?? "" : "";
        string fileVersion = root.TryGetProperty("FormatVersion", out var formatElement)
            ? formatElement.GetRawText() : "";
        var cropIds = new List<string>();
        if (!root.TryGetProperty("Species", out var speciesElement) || speciesElement.ValueKind != JsonValueKind.Array)
            throw new CropDocsException("Official genetics asset has no Species array.");
        foreach (var species in speciesElement.EnumerateArray())
        {
            string? id = species.TryGetProperty("Id", out var idElement) ? idElement.GetString() : null;
            if (id != null && id.StartsWith(OfficialCropPrefix, StringComparison.Ordinal))
                cropIds.Add(id);
        }
        return (version, owner, fileVersion, cropIds);
    }

    private static void ValidateVanilla(VanillaCropEntry crop, string speciesId, string seedKey)
    {
        if (crop.Seasons == null || crop.Seasons.Count == 0)
            throw new CropDocsException($"Vanilla crop '{seedKey}' ({speciesId}) has no seasons.");
        foreach (string season in crop.Seasons)
        {
            if (season is not ("Spring" or "Summer" or "Fall" or "Winter"))
                throw new CropDocsException($"Vanilla crop '{seedKey}' ({speciesId}) has unknown season '{season}'.");
        }
        if (crop.DaysInPhase == null || crop.DaysInPhase.Count == 0 ||
            crop.DaysInPhase.Any(day => day < 0) || crop.DaysInPhase.Sum(day => (long)day) <= 0)
            throw new CropDocsException($"Vanilla crop '{seedKey}' ({speciesId}) has unreliable DaysInPhase.");
        if (crop.RegrowDays == 0 || crop.RegrowDays < -1)
            throw new CropDocsException($"Vanilla crop '{seedKey}' ({speciesId}) has unsupported RegrowDays {crop.RegrowDays}.");
        if (crop.HarvestMethod is not ("Grab" or "Scythe"))
            throw new CropDocsException($"Vanilla crop '{seedKey}' ({speciesId}) has unknown harvest method '{crop.HarvestMethod}'.");
    }

    private static FounderPoolInfo BuildWeightedPool(
        string name, bool isDefault, SpeciesDefinition species, GenomeSchema schema,
        IReadOnlyList<InitialPopulationEntry> entries, IReadOnlyList<TargetTraitSpec> targetTraits)
    {
        if (entries == null || entries.Count == 0)
            throw new CropDocsException($"Weighted founder pool '{name}' for '{species.Id}' is empty.");
        long total = 0;
        foreach (var entry in entries)
        {
            if (entry.Weight <= 0)
                throw new CropDocsException($"Weighted founder pool '{name}' for '{species.Id}' has non-positive weight.");
            if (total > long.MaxValue - entry.Weight)
                throw new CropDocsException($"Weighted founder pool '{name}' for '{species.Id}' overflows weight.");
            total += entry.Weight;
        }
        var result = new FounderPoolInfo
        {
            Name = name,
            IsDefault = isDefault,
            Basis = "weighted",
            EntryCount = entries.Count,
            WeightTotal = total
        };
        var lociById = schema.Loci.ToDictionary(locus => locus.Id, StringComparer.Ordinal);
        foreach (string locusId in species.InitialGenes.Keys.OrderBy(id => id, StringComparer.Ordinal))
        {
            if (!lociById.TryGetValue(locusId, out var locus))
                throw new CropDocsException($"Template locus '{locusId}' of '{species.Id}' is absent from its Schema.");
            var counts = locus.Alleles.ToDictionary(allele => allele.Id, _ => 0d, StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                if (!entry.Genes.TryGetValue(locusId, out var copies) || copies.Count != species.InitialPloidy)
                    throw new CropDocsException(
                        $"Founder pool '{name}' for '{species.Id}' has invalid copies at locus '{locusId}'.");
                foreach (string allele in copies)
                {
                    if (!counts.ContainsKey(allele))
                        throw new CropDocsException(
                            $"Founder pool '{name}' for '{species.Id}' uses unknown allele '{allele}' at '{locusId}'.");
                    counts[allele] += entry.Weight;
                }
            }
            var frequencies = new SortedDictionary<string, double>(StringComparer.Ordinal);
            foreach (var pair in counts)
                frequencies[pair.Key] = pair.Value / ((double)total * species.InitialPloidy);
            result.AlleleFrequencies[locusId] = frequencies;

            foreach (var target in targetTraits)
            {
                if (!string.Equals(target.LocusId, locusId, StringComparison.Ordinal)) continue;
                string favorable = FavorableAllele(schema, target);
                var copiesDistribution = new double[species.InitialPloidy + 1];
                foreach (var entry in entries)
                {
                    int count = entry.Genes[locusId].Count(allele =>
                        string.Equals(allele, favorable, StringComparison.Ordinal));
                    copiesDistribution[count] += entry.Weight;
                }
                for (int index = 0; index < copiesDistribution.Length; index++)
                    copiesDistribution[index] /= total;
                result.FavorableCopyDistributions[target.ReferenceId] = copiesDistribution;
                result.FavorableFrequencies[target.ReferenceId] =
                    copiesDistribution.Select((value, copies) => value * copies).Sum();
            }
        }
        return result;
    }

    private static FounderPoolInfo BuildDistributionPool(
        string name, SpeciesDefinition species, GenomeSchema schema,
        IReadOnlyDictionary<string, IReadOnlyList<AlleleWeightEntry>> distribution,
        IReadOnlyList<TargetTraitSpec> targetTraits)
    {
        var lociById = schema.Loci.ToDictionary(locus => locus.Id, StringComparer.Ordinal);
        var result = new FounderPoolInfo
        {
            Name = name,
            IsDefault = false,
            Basis = "distribution",
            DistributionLocusCount = distribution.Count
        };
        foreach (string locusId in species.InitialGenes.Keys.OrderBy(id => id, StringComparer.Ordinal))
        {
            if (!lociById.TryGetValue(locusId, out var locus))
                throw new CropDocsException($"Template locus '{locusId}' of '{species.Id}' is absent from its Schema.");
            var frequencies = new SortedDictionary<string, double>(StringComparer.Ordinal);
            double[]? favorableDistribution = null;
            TargetTraitSpec? target = targetTraits.FirstOrDefault(item =>
                string.Equals(item.LocusId, locusId, StringComparison.Ordinal));
            string? favorable = target == null ? null : FavorableAllele(schema, target);
            if (distribution.TryGetValue(locusId, out var entries) && entries != null)
            {
                long total = ValidateAlleleDistribution(name, species.Id, locusId, entries, locus);
                var alleleFrequency = new Dictionary<string, double>(StringComparer.Ordinal);
                foreach (var entry in entries)
                {
                    if (!alleleFrequency.ContainsKey(entry.Allele))
                        alleleFrequency[entry.Allele] = 0;
                    alleleFrequency[entry.Allele] += entry.Weight / (double)total;
                }
                foreach (var allele in locus.Alleles.OrderBy(item => item.Id, StringComparer.Ordinal))
                    frequencies[allele.Id] = alleleFrequency.GetValueOrDefault(allele.Id, 0d);
                if (favorable != null)
                {
                    favorableDistribution = new double[species.InitialPloidy + 1];
                    double p = alleleFrequency.GetValueOrDefault(favorable, 0d);
                    for (int copies = 0; copies <= species.InitialPloidy; copies++)
                    {
                        double combinations = 1;
                        for (int i = 0; i < copies; i++)
                            combinations = combinations * (species.InitialPloidy - i) / (i + 1);
                        favorableDistribution[copies] = combinations *
                            Math.Pow(p, copies) * Math.Pow(1d - p, species.InitialPloidy - copies);
                    }
                }
            }
            else
            {
                var template = species.InitialGenes[locusId];
                foreach (string allele in template)
                    frequencies[allele] = frequencies.GetValueOrDefault(allele, 0d) + 1d / template.Count;
                if (favorable != null)
                {
                    favorableDistribution = new double[species.InitialPloidy + 1];
                    favorableDistribution[template.Count(allele => allele == favorable)] = 1d;
                }
            }
            result.AlleleFrequencies[locusId] = frequencies;
            if (target != null && favorableDistribution != null)
            {
                result.FavorableCopyDistributions[target.ReferenceId] = favorableDistribution;
                result.FavorableFrequencies[target.ReferenceId] =
                    favorableDistribution.Select((value, copies) => value * copies).Sum();
            }
        }
        return result;
    }

    private static long ValidateAlleleDistribution(
        string poolName, string speciesId, string locusId,
        IReadOnlyList<AlleleWeightEntry> entries, LocusSpec locus)
    {
        if (entries.Count == 0)
            throw new CropDocsException($"Pool '{poolName}' for '{speciesId}' has empty distribution at '{locusId}'.");
        long total = 0;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (!seen.Add(entry.Allele) || !locus.Alleles.Any(allele => allele.Id == entry.Allele))
                throw new CropDocsException(
                    $"Pool '{poolName}' for '{speciesId}' has an invalid allele '{entry.Allele}' at '{locusId}'.");
            if (entry.Weight <= 0 || total > long.MaxValue - entry.Weight)
                throw new CropDocsException(
                    $"Pool '{poolName}' for '{speciesId}' has an invalid weight at '{locusId}'.");
            total += entry.Weight;
        }
        return total;
    }

    private static List<FounderPoolInfo> BuildFounderPools(
        SpeciesDefinition species, GenomeSchema schema, IReadOnlyList<TargetTraitSpec> targetTraits)
    {
        var pools = new List<FounderPoolInfo>
        {
            BuildWeightedPool("default", true, species, schema, species.InitialPopulation, targetTraits)
        };
        foreach (var population in species.FounderPopulations ?? Array.Empty<FounderPopulationDefinition>())
        {
            string name = ShortPopulationName(population.Name, species.Id);
            if (population.WeightedGenotypes != null)
                pools.Add(BuildWeightedPool(name, false, species, schema, population.WeightedGenotypes, targetTraits));
            else if (population.AlleleDistribution != null)
                pools.Add(BuildDistributionPool(name, species, schema, population.AlleleDistribution, targetTraits));
            else
                throw new CropDocsException($"Named founder population '{population.Name}' has no usable distribution.");
        }
        return pools;
    }

    private static string ShortPopulationName(string fullName, string speciesId)
    {
        int lastDot = fullName.LastIndexOf('.');
        return lastDot >= 0 && lastDot + 1 < fullName.Length ? fullName[(lastDot + 1)..] : fullName;
    }

    internal static string FavorableAllele(GenomeSchema schema, TargetTraitSpec trait)
    {
        var locus = schema.Loci.FirstOrDefault(item =>
            string.Equals(item.Id, trait.LocusId, StringComparison.Ordinal));
        if (locus == null) return trait.FallbackFavorableAllele;
        int maximum = locus.Alleles.Max(allele => allele.Dominance);
        var favorable = locus.Alleles.Where(allele => allele.Dominance == maximum).ToList();
        if (favorable.Count != 1)
            throw new CropDocsException(
                $"Locus '{trait.LocusId}' in Schema '{schema.Identity.Id}' has no unique highest-dominance allele.");
        if (!string.Equals(favorable[0].Id, trait.FallbackFavorableAllele, StringComparison.Ordinal))
            throw new CropDocsException(
                $"Locus '{trait.LocusId}' in Schema '{schema.Identity.Id}' has favorable allele " +
                $"'{favorable[0].Id}', expected '{trait.FallbackFavorableAllele}'.");
        return favorable[0].Id;
    }

    private static List<LocusRuleRow> BuildLocusRules(
        SpeciesDefinition species, GenomeSchema schema, GeneticsCatalog catalog)
    {
        var rows = new List<LocusRuleRow>();
        foreach (var locus in schema.Loci)
        {
            var row = new LocusRuleRow { Locus = locus };
            row.TraitRules.AddRange(catalog.Traits
                .Where(rule => rule.Schema == schema.Identity &&
                    (rule.SpeciesId == null || string.Equals(rule.SpeciesId, species.Id, StringComparison.Ordinal)) &&
                    rule.Conditions.Any(condition => condition.LocusId == locus.Id))
                .OrderBy(rule => rule.Priority).ThenBy(rule => rule.Id, StringComparer.Ordinal));
            row.DosageRules.AddRange(catalog.DosageTraits
                .Where(rule => rule.Schema == schema.Identity &&
                    (rule.SpeciesId == null || string.Equals(rule.SpeciesId, species.Id, StringComparison.Ordinal)) &&
                    string.Equals(rule.LocusId, locus.Id, StringComparison.Ordinal))
                .OrderBy(rule => rule.Priority).ThenBy(rule => rule.Id, StringComparer.Ordinal));
            rows.Add(row);
        }
        return rows;
    }

    private static (List<string> direct, List<string> partial, List<string> nonDirect) ClassifyTemplateEffects(
        SpeciesDefinition species, GenomeSchema schema, GeneticsCatalog catalog)
    {
        var effectIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var locusId in species.InitialGenes.Keys)
        {
            foreach (var rule in catalog.Traits.Where(rule => rule.Schema == schema.Identity &&
                (rule.SpeciesId == null || rule.SpeciesId == species.Id) &&
                rule.Conditions.Any(condition => condition.LocusId == locusId)))
                effectIds.Add(rule.EffectId);
            foreach (var rule in catalog.DosageTraits.Where(rule => rule.Schema == schema.Identity &&
                (rule.SpeciesId == null || rule.SpeciesId == species.Id) &&
                rule.LocusId == locusId))
                effectIds.Add(rule.EffectId);
        }
        var direct = new List<string>();
        var partial = new List<string>();
        var nonDirect = new List<string>();
        foreach (string effectId in effectIds)
        {
            string suffix = EffectImplementationCatalog.Suffix(effectId);
            switch (EffectImplementationCatalog.Categorize(suffix))
            {
                case EffectImplementationCatalog.Direct:
                    direct.Add(suffix);
                    break;
                case EffectImplementationCatalog.Partial:
                    partial.Add(suffix);
                    break;
                default:
                    nonDirect.Add(suffix);
                    break;
            }
        }
        direct.Sort(StringComparer.Ordinal);
        partial.Sort(StringComparer.Ordinal);
        nonDirect.Sort(StringComparer.Ordinal);
        return (direct, partial, nonDirect);
    }

    private static TraitFacts BuildTraitFacts(
        GeneticsCore core, GeneticsCatalog catalog, SpeciesDefinition species, GenomeSchema schema, TargetTraitSpec target,
        IReadOnlyList<SpeciesDefinition> officialSpecies,
        IReadOnlyList<FounderPoolInfo> founderPools, GameplayPolicy policy, VanillaCropEntry vanilla)
    {
        var locus = schema.Loci.FirstOrDefault(item =>
            string.Equals(item.Id, target.LocusId, StringComparison.Ordinal));
        bool schemaRegistered = locus != null;
        string favorable = FavorableAllele(schema, target);
        string effectId = BaseOwner + ".effect." + target.EffectSuffix;
        bool templatePresent = schemaRegistered && species.InitialGenes.ContainsKey(target.LocusId);
        bool defaultFavorable = templatePresent && founderPools
            .First(pool => pool.IsDefault).FavorableFrequencies.GetValueOrDefault(target.ReferenceId) > 0d;
        bool specialFavorable = templatePresent && founderPools.Any(pool =>
            !pool.IsDefault && pool.FavorableFrequencies.GetValueOrDefault(target.ReferenceId) > 0d);
        var migrations = FindFavorableMutations(catalog, schema, species, target, favorable, templatePresent);
        bool mutationReachable = templatePresent && migrations.Count > 0;
        bool traditional = templatePresent && defaultFavorable;

        string? donorId = null;
        bool donorSameSpecies = false;
        if (schemaRegistered)
        {
            var candidates = officialSpecies.Where(candidate =>
                candidate.Schema == schema.Identity &&
                candidate.InitialGenes.ContainsKey(target.LocusId) &&
                HasDefaultFounderFavorable(candidate, target.LocusId, favorable)).ToList();
            if (candidates.Count > 0)
            {
                var chosen = candidates.FirstOrDefault(candidate => candidate.Id != species.Id) ?? candidates[0];
                donorId = chosen.Id;
                donorSameSpecies = chosen.Id == species.Id;
            }
        }
        var availability = !schemaRegistered || donorId == null
            ? EngineeringAvailability.Unavailable
            : templatePresent ? EngineeringAvailability.Present : EngineeringAvailability.CanIntroduce;
        var dose = schemaRegistered ? ComputeDose(core, species, schema, target, locus!, favorable, effectId) : null;
        double ceiling = dose?[^1] ?? Baseline(target.Kind);
        var facts = new TraitFacts
        {
            Spec = target,
            FavorableAllele = favorable,
            EffectId = effectId,
            SchemaRegistered = schemaRegistered,
            TemplatePresent = templatePresent,
            DefaultFounderFavorable = defaultFavorable,
            SpecialFounderFavorable = specialFavorable,
            TraditionalReachable = traditional,
            MutationReachable = mutationReachable,
            Lv5 = availability,
            Lv8 = availability,
            DonorSpeciesId = donorId,
            DonorSameSpecies = donorSameSpecies,
            Dose = dose,
            CeilingValue = ceiling
        };
        facts.FavorableMutations.AddRange(migrations);
        if (schemaRegistered && (target.Kind == TargetTraitKind.ColdTolerance ||
            target.Kind == TargetTraitKind.HeatTolerance))
            facts.SeasonTargets.AddRange(ComputeSeasonTargets(policy, vanilla, target, ceiling));
        return facts;
    }

    private static List<MutationDefinition> FindFavorableMutations(
        GeneticsCatalog catalog, GenomeSchema schema, SpeciesDefinition species, TargetTraitSpec target,
        string favorable, bool templatePresent)
    {
        var result = new List<MutationDefinition>();
        if (!templatePresent) return result;
        var locus = schema.Loci.First(item => item.Id == target.LocusId);
        foreach (var mutation in catalog.Mutations)
        {
            if (mutation.Schema != schema.Identity || mutation.TriggerId != "stardew.maturity" ||
                mutation.LocusId != target.LocusId ||
                (mutation.SpeciesId != null && mutation.SpeciesId != species.Id) ||
                !string.Equals(mutation.To, favorable, StringComparison.Ordinal) ||
                string.Equals(mutation.From, favorable, StringComparison.Ordinal)) continue;
            if (!locus.Alleles.Any(allele => allele.Id == mutation.From)) continue;
            if (!result.Any(existing => existing.Id == mutation.Id)) result.Add(mutation);
        }
        return result.OrderBy(mutation => mutation.Id, StringComparer.Ordinal).ToList();
    }

    private static bool HasDefaultFounderFavorable(
        SpeciesDefinition species, string locusId, string favorable)
    {
        if (!species.InitialGenes.ContainsKey(locusId) || species.InitialPopulation.Count == 0) return false;
        foreach (var entry in species.InitialPopulation)
        {
            if (entry.Genes.TryGetValue(locusId, out var copies) &&
                copies.Any(allele => string.Equals(allele, favorable, StringComparison.Ordinal)))
                return true;
        }
        return false;
    }

    private static double[] ComputeDose(
        GeneticsCore core, SpeciesDefinition species, GenomeSchema schema, TargetTraitSpec target,
        LocusSpec locus, string favorable, string effectId)
    {
        var other = locus.Alleles
            .Where(allele => !string.Equals(allele.Id, favorable, StringComparison.Ordinal))
            .OrderBy(allele => allele.Id, StringComparer.Ordinal).FirstOrDefault()
            ?? throw new CropDocsException($"Locus '{locus.Id}' for '{species.Id}' has only one allele.");
        var template = core.InitialMaterials.Create(species.Id);
        var result = new double[species.InitialPloidy + 1];
        for (int copies = 0; copies <= species.InitialPloidy; copies++)
        {
            var alleles = Enumerable.Range(0, species.InitialPloidy)
                .Select(index => index < copies ? favorable : other.Id).ToArray();
            var record = WithLocus(schema, template, locus, alleles);
            var errors = core.Query.Validate(record);
            if (errors.Count != 0)
                throw new CropDocsException(
                    $"Representative genotype for '{species.Id}' at '{locus.Id}' ({copies} favorable copies) " +
                    $"is invalid: {string.Join("; ", errors.Select(error => error.ToString()))}");
            result[copies] = EvaluateEffect(core, record, effectId,
                target.Kind == TargetTraitKind.RegrowthRate ? 1d : 0d);
        }
        return result;
    }

    internal static GeneticRecord WithLocus(
        GenomeSchema schema, GeneticRecord record, LocusSpec locus, IReadOnlyList<string> alleles)
    {
        int copies = record.Material.Chromosomes.TryGetValue(locus.Chromosome, out int explicitCopies)
            ? explicitCopies : record.Material.Ploidy;
        if (copies != alleles.Count)
            throw new CropDocsException(
                $"Cannot place {alleles.Count} alleles at '{locus.Id}' on a chromosome with {copies} copies.");
        var genes = record.Material.Genes.ToDictionary(pair => pair.Key,
            pair => (IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()), StringComparer.Ordinal);
        var indices = record.Material.CopyIndices.ToDictionary(pair => pair.Key,
            pair => (IReadOnlyList<int>)Array.AsReadOnly(pair.Value.ToArray()), StringComparer.Ordinal);
        genes[locus.Id] = Array.AsReadOnly(alleles.ToArray());
        indices[locus.Id] = Array.AsReadOnly(Enumerable.Range(0, copies).ToArray());
        return record with
        {
            Material = record.Material with
            {
                Genes = new ReadOnlyDictionary<string, IReadOnlyList<string>>(genes),
                CopyIndices = new ReadOnlyDictionary<string, IReadOnlyList<int>>(indices)
            }
        };
    }

    private static double EvaluateEffect(GeneticsCore core, GeneticRecord record, string effectId, double baseline)
    {
        var matches = core.Query.EvaluatePhenotype(record)
            .Where(effect => effect.EffectId == effectId).ToList();
        if (matches.Count == 0) return baseline;
        if (matches.Count > 1)
            throw new CropDocsException($"Phenotype for '{record.Material.Identity.SpeciesId}' returned duplicate '{effectId}'.");
        var effect = matches[0];
        if (effect.Blocked)
            throw new CropDocsException($"Phenotype '{effectId}' is blocked for '{record.Material.Identity.SpeciesId}'.");
        return effect.NumericValue is double value && double.IsFinite(value) ? value : baseline;
    }

    private static double Baseline(TargetTraitKind kind) =>
        kind == TargetTraitKind.RegrowthRate ? 1d : 0d;

    private static List<SeasonThresholdTarget> ComputeSeasonTargets(
        GameplayPolicy policy, VanillaCropEntry vanilla, TargetTraitSpec target, double ceiling)
    {
        var native = MaskFor(vanilla);
        var required = target.Kind == TargetTraitKind.ColdTolerance ? ToleranceFlags.Cold : ToleranceFlags.Heat;
        var result = new List<SeasonThresholdTarget>();
        foreach (var season in new[] { SeasonFlags.Spring, SeasonFlags.Summer, SeasonFlags.Fall, SeasonFlags.Winter })
        {
            if ((native & season) != 0) continue;
            var candidates = policy.SeasonRules.Where(rule =>
                (rule.Native & native) != 0 &&
                (rule.Target & season) != 0 &&
                (rule.Required & required) != 0 &&
                rule.GrowthThreshold <= ceiling + 1e-9 &&
                rule.PlantThreshold <= ceiling + 1e-9)
                .OrderBy(rule => rule.PlantThreshold).ThenBy(rule => rule.GrowthThreshold)
                .FirstOrDefault();
            if (candidates != null)
                result.Add(new SeasonThresholdTarget(season, candidates.GrowthThreshold, candidates.PlantThreshold));
        }
        return result;
    }

    internal static SeasonFlags MaskFor(VanillaCropEntry crop)
    {
        SeasonFlags mask = SeasonFlags.None;
        foreach (string season in crop.Seasons)
            mask |= SeasonFromName(season);
        return mask;
    }

    private static SeasonFlags SeasonFromName(string season) => season switch
    {
        "Spring" => SeasonFlags.Spring,
        "Summer" => SeasonFlags.Summer,
        "Fall" => SeasonFlags.Fall,
        "Winter" => SeasonFlags.Winter,
        _ => throw new CropDocsException($"Unknown season '{season}'.")
    };

    internal static GameplayPolicy ParsePolicy(string source)
    {
        var policy = new GameplayPolicy();
        var seasonMatches = Regex.Matches(source,
            @"new\s+HostCropSeasonExtensionRule\s*\(([^)]*)\)", RegexOptions.Singleline);
        foreach (Match match in seasonMatches)
        {
            var parts = match.Groups[1].Value.Split(',');
            if (parts.Length != 5)
                throw new CropDocsException(
                    $"Could not parse HostCropSeasonExtensionRule arguments: '{match.Groups[1].Value}'.");
            var native = ParseSeasonMask(parts[0]);
            var target = ParseSeasonMask(parts[1]);
            var required = ParseToleranceMask(parts[2]);
            double growth = ParseDouble(parts[3].Trim().TrimEnd('d', 'D'));
            double plant = ParseDouble(parts[4].Trim().TrimEnd('d', 'D'));
            if (growth is < 0 or > 1 || plant is < 0 or > 1 || plant + 1e-12 < growth)
                throw new CropDocsException(
                    $"Invalid season thresholds in HostCropSeasonExtensionRule: {growth.ToString(CultureInfo.InvariantCulture)} / {plant.ToString(CultureInfo.InvariantCulture)}.");
            policy.SeasonRules.Add(new SeasonRule(native, target, required, growth, plant));
        }
        var droughtMatches = Regex.Matches(source,
            @"new\s+HostCropDroughtProtectionRule\s*\(([^)]*)\)", RegexOptions.Singleline);
        foreach (Match match in droughtMatches)
        {
            var parts = match.Groups[1].Value.Split(',');
            if (parts.Length != 2)
                throw new CropDocsException(
                    $"Could not parse HostCropDroughtProtectionRule arguments: '{match.Groups[1].Value}'.");
            double threshold = ParseDouble(parts[0].Trim().TrimEnd('d', 'D'));
            if (!int.TryParse(parts[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int days) ||
                days <= 0 || threshold is < 0 or > 1)
                throw new CropDocsException(
                    $"Invalid drought threshold in HostCropDroughtProtectionRule: '{match.Groups[1].Value}'.");
            policy.DroughtRules.Add(new DroughtRule(threshold, days));
        }
        if (policy.SeasonRules.Count != 8)
            throw new CropDocsException(
                $"Expected 8 official season-extension rules, parsed {policy.SeasonRules.Count}.");
        if (policy.DroughtRules.Count != 2 || policy.DroughtRules[0].ProtectedDays >= policy.DroughtRules[1].ProtectedDays)
            throw new CropDocsException(
                $"Expected 2 ascending official drought-protection rules, parsed {policy.DroughtRules.Count}.");
        return policy;
    }

    private static SeasonFlags ParseSeasonMask(string text)
    {
        SeasonFlags mask = SeasonFlags.None;
        foreach (Match match in Regex.Matches(text, @"HostCropSeasonMask\.(Spring|Summer|Fall|Winter)"))
            mask |= SeasonFromName(match.Groups[1].Value);
        if (mask == SeasonFlags.None)
            throw new CropDocsException($"Season mask has no recognized flags: '{text.Trim()}'.");
        return mask;
    }

    private static ToleranceFlags ParseToleranceMask(string text)
    {
        ToleranceFlags mask = ToleranceFlags.None;
        foreach (Match match in Regex.Matches(text, @"HostCropToleranceKind\.(Cold|Heat|None)"))
        {
            mask |= match.Groups[1].Value switch
            {
                "Cold" => ToleranceFlags.Cold,
                "Heat" => ToleranceFlags.Heat,
                _ => ToleranceFlags.None
            };
        }
        if (mask == ToleranceFlags.None)
            throw new CropDocsException($"Tolerance mask has no Cold/Heat flags: '{text.Trim()}'.");
        return mask;
    }

    private static double ParseDouble(string text)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ||
            !double.IsFinite(value))
            throw new CropDocsException($"Invalid numeric literal '{text}' in official policy source.");
        return value;
    }

    internal static SeasonFlags NativeMaskFor(CropModel crop) => MaskFor(crop.Vanilla);

    private static string RequiredLocalized(Dictionary<string, string> strings, string key, string speciesId)
    {
        if (!strings.TryGetValue(key, out string? value) || string.IsNullOrWhiteSpace(value))
            throw new CropDocsException($"Missing localization key '{key}' for species '{speciesId}'.");
        return value;
    }

    private static List<string> StableIds(IEnumerable<string> ids) =>
        ids.Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal).ToList();

    private static void RequireFile(string path, string description)
    {
        if (!File.Exists(path)) throw new CropDocsException($"Missing {description}: {Relative(path)}");
    }

    private static string Relative(string path) => path.Replace('\\', '/');

    private static Dictionary<string, string> LoadStringMap(string path)
    {
        var result = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))
            ?? throw new CropDocsException($"Localization file '{Relative(path)}' did not parse.");
        return new Dictionary<string, string>(result, StringComparer.Ordinal);
    }

    private static FounderSourceFile LoadFounderSources(string path)
    {
        var file = JsonSerializer.Deserialize<FounderSourceFile>(File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new CropDocsException($"Founder source file '{Relative(path)}' did not parse.");
        if (file.FounderSourceMappings == null)
            throw new CropDocsException($"Founder source file '{Relative(path)}' has no FounderSourceMappings.");
        return file;
    }

    private static VanillaCropFile LoadVanilla(string path)
    {
        var file = JsonSerializer.Deserialize<VanillaCropFile>(File.ReadAllText(path),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new CropDocsException($"Vanilla crop snapshot '{Relative(path)}' did not parse.");
        if (file.Crops == null)
            throw new CropDocsException($"Vanilla crop snapshot '{Relative(path)}' has no Crops object.");
        return file;
    }

    private static string ReadManifestVersion(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (!document.RootElement.TryGetProperty("Version", out var versionElement))
            throw new CropDocsException($"Base manifest '{Relative(path)}' has no Version.");
        string version = versionElement.GetString() ?? "";
        if (string.IsNullOrWhiteSpace(version))
            throw new CropDocsException($"Base manifest '{Relative(path)}' has an empty Version.");
        return version;
    }

    private static string Sha256File(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
}
