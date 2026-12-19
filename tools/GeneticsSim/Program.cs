using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Simulation;

internal static class Program
{
    private const string Owner = "StardewGenetics.Base";
    private const string GrowthSpeed = "StardewGenetics.Host.effect.growth_speed";
    private const string FlowerColor = "StardewGenetics.Host.effect.flower_color";
    private const string YieldBonus = "StardewGenetics.Base.effect.yield_bonus";
    private const string RegrowthSpeed = "StardewGenetics.Base.effect.regrowth_speed";
    private const string MarketValue = "StardewGenetics.Base.effect.market_value_multiplier";
    private const string Sweetness = "StardewGenetics.Base.effect.sweetness";
    private const string Acidity = "StardewGenetics.Base.effect.acidity";
    private const string Aroma = "StardewGenetics.Base.effect.aroma";
    private const string Spiciness = "StardewGenetics.Base.effect.spiciness";
    private const string ProcessingBonus = "StardewGenetics.Base.effect.processing_bonus";
    private const string Nutrition = "StardewGenetics.Base.effect.nutrition_multiplier";
    private const string Healing = "StardewGenetics.Base.effect.healing_multiplier";
    private const string StabilityEffect = "StardewGenetics.Base.effect.genetic_stability";
    private const string MaturityTrigger = "stardew.maturity";

    private static readonly string[] NumericEffects =
    {
        GrowthSpeed, RegrowthSpeed, YieldBonus, MarketValue, ProcessingBonus,
        Sweetness, Acidity, Aroma, Spiciness, Nutrition, Healing,
        StabilityEffect, "StardewGenetics.Base.effect.cold_resistance",
        "StardewGenetics.Base.effect.heat_resistance", "StardewGenetics.Base.effect.drought_resistance",
        "StardewGenetics.Base.effect.fruit_gloss", "StardewGenetics.Base.effect.recombination_tendency"
    };

    private static readonly EffectSpec[] EffectSpecs =
    {
        new(GrowthSpeed, 1.0), new(RegrowthSpeed, 1.0), new(YieldBonus, 0.0), new(MarketValue, 1.0),
        new(ProcessingBonus, 0.0), new(Sweetness, 0.0), new(Acidity, 0.0), new(Aroma, 0.0),
        new(Spiciness, 0.0), new(Nutrition, 1.0), new(Healing, 1.0), new(StabilityEffect, 0.0),
        new("StardewGenetics.Base.effect.cold_resistance", 0.0),
        new("StardewGenetics.Base.effect.heat_resistance", 0.0),
        new("StardewGenetics.Base.effect.drought_resistance", 0.0),
        new("StardewGenetics.Base.effect.fruit_gloss", 0.0),
        new("StardewGenetics.Base.effect.recombination_tendency", 0.0)
    };

    private sealed record EffectSpec(string Id, double Baseline);

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AGENTS.md"))) return dir.FullName;
            dir = dir.Parent;
        }
        throw new InvalidOperationException("Repository root not found.");
    }

    private static int Main(string[] args)
    {
        try
        {
            string mode = args.Length > 0 ? args[0] : "all";
            var options = ParseOptions(args.Skip(1).ToArray());
            string root = RepoRoot();
            string geneticsPath = Path.Combine(root, "StardewGenetics.Base", "assets", "genetics.json");
            string outDir = options.TryGetValue("out-dir", out var dir) ? dir :
                Path.Combine(Path.GetTempPath(), "opencode", "genetics-sim-output");
            Directory.CreateDirectory(outDir);
            if (mode is "all" or "founder")
                RunFounderSimulation(geneticsPath, outDir, options);
            if (mode is "all" or "breeding")
                RunBreedingSimulation(geneticsPath, outDir, options);
            if (mode is "all" or "economy")
                RunEconomySimulation(geneticsPath, outDir, options);
            Console.WriteLine("Output directory: " + outDir);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static Dictionary<string, string> ParseOptions(string[] args)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal)) continue;
            string key = args[i][2..];
            string value = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal)
                ? args[++i] : "true";
            result[key] = value;
        }
        return result;
    }

    private static int OptionInt(Dictionary<string, string> options, string key, int fallback) =>
        options.TryGetValue(key, out var raw) && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            ? value : fallback;

    private static long[] OptionSeeds(Dictionary<string, string> options, long[] fallback)
    {
        if (!options.TryGetValue("seeds", out var raw) || string.IsNullOrWhiteSpace(raw)) return fallback;
        var parsed = raw.Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(text => long.Parse(text.Trim(), CultureInfo.InvariantCulture)).ToArray();
        return parsed.Length == 0 ? fallback : parsed;
    }

    private static string GeneticsPath(string root) =>
        Path.Combine(root, "StardewGenetics.Base", "assets", "genetics.json");

    private static string SourcesPath(string root) =>
        Path.Combine(root, "StardewGenetics.Base", "assets", "founder_sources.json");

    private static GeneticsCore LoadOfficialCore(string geneticsPath)
    {
        var loaded = ContentPackLoader.Load(new[] { new ContentPackSource(Owner, File.ReadAllText(geneticsPath)) });
        if (loaded.Errors.Count != 0)
            throw new InvalidDataException("Official content failed to load: " +
                string.Join("; ", loaded.Errors.Select(e => $"{e.Stage}[{e.Index}]:{e.Code}:{e.ResourceId}")));
        var core = loaded.Core ?? throw new InvalidDataException("Core was not created.");
        // Register the two Host-owned effect contracts exactly as HostEffectContracts.Register does in production.
        if (!core.Phenotypes.Register(new EffectDefinition(GrowthSpeed, EffectAggregation.Priority, 0.5, 2.0)))
            throw new InvalidOperationException("Host growth effect registration failed.");
        if (!core.Phenotypes.Register(new EffectDefinition(FlowerColor, EffectAggregation.DiscreteSet)))
            throw new InvalidOperationException("Host flower color effect registration failed.");
        core.FreezeRules();
        return core;
    }

    // ---------------- founder statistics ----------------

    private static void RunFounderSimulation(string geneticsPath, string outDir, Dictionary<string, string> options)
    {
        var core = LoadOfficialCore(geneticsPath);
        var catalog = core.Query.GetCatalog();
        long[] seeds = OptionSeeds(options, new long[] { 20261219L, 20261220L });
        int baseSamples = OptionInt(options, "founder-samples", OptionInt(options, "samples", 10_000));
        int rareSamples = OptionInt(options, "rare-samples", Math.Max(baseSamples * 2, 20_000));
        var populations = new List<object>();
        foreach (var species in catalog.Species.OrderBy(s => s.Id, StringComparer.Ordinal))
        {
            // default population
            var defaultEntries = species.FounderPopulations ?? Array.Empty<FounderPopulationDefinition>();
            bool defaultRare = species.InitialPopulation.Any(entry => entry.Genes.Values
                .Any(copies => copies.Any(a => a is "Sx" or "Mu")));
            populations.Add(SimulateFounderPopulation(core, species.Id, null, "default", seeds,
                defaultRare ? rareSamples : baseSamples));
            foreach (var population in defaultEntries)
            {
                if (population == null) continue;
                bool rare = population.AlleleDistribution != null
                    ? population.AlleleDistribution.Values.Any(list =>
                    {
                        long total = list.Sum(entry => (long)entry.Weight);
                        return list.Any(a => a.Allele is "Sx" or "Mu" ||
                            (total > 0 && a.Weight / (double)total < 0.05 - 1e-9));
                    })
                    : population.WeightedGenotypes != null && population.WeightedGenotypes.Any(entry =>
                        entry.Genes.Values.Any(copies => copies.Any(a => a is "Sx" or "Mu")));
                populations.Add(SimulateFounderPopulation(core, species.Id, population.Name, "named", seeds,
                    rare ? rareSamples : baseSamples));
            }
        }
        var output = new
        {
            generatedAtUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            contentRuleFingerprint = catalog.EffectiveRuleFingerprint,
            seeds,
            baseSamplesPerPopulation = baseSamples,
            rareAlleleSamplesPerPopulation = rareSamples,
            sampleAllocation = "samples split evenly across the fixed seeds; rare populations (Sx/Mu or allele weight <5%) use rareAlleleSamplesPerPopulation",
            populationCount = populations.Count,
            populations
        };
        WriteJson(Path.Combine(outDir, "founder_simulation.json"), output);
    }

    private static object SimulateFounderPopulation(GeneticsCore core, string speciesId, string? populationName,
        string kind, long[] seeds, int totalSamples)
    {
        int perSeed = Math.Max(1, totalSamples / seeds.Length);
        var samples = new List<Sample>();
        foreach (long seed in seeds)
        {
            var rng = new Random(unchecked((int)(seed & 0x7fffffff) ^ speciesId.GetHashCode(StringComparison.Ordinal) ^
                (populationName ?? string.Empty).GetHashCode(StringComparison.Ordinal)));
            for (int i = 0; i < perSeed; i++)
            {
                var record = core.InitialMaterials.Select(speciesId, rng, null, populationName)
                    ?? throw new InvalidOperationException($"No founder selected for {speciesId} {populationName ?? "<default>"}");
                if (core.Query.Validate(record).Count != 0)
                    throw new InvalidOperationException($"Invalid founder for {speciesId} {populationName ?? "<default>"}");
                samples.Add(Capture(core, record));
            }
        }
        return SummarizePopulation(speciesId, populationName, kind, samples, seeds, perSeed);
    }

    private sealed record Sample(GeneticRecord Record, Dictionary<string, double> Effects,
        Dictionary<string, double> Discretes, string GenotypeKey);

    private static Sample Capture(GeneticsCore core, GeneticRecord record)
    {
        var effects = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var spec in EffectSpecs) effects[spec.Id] = spec.Baseline;
        var discretes = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var effect in core.Query.EvaluatePhenotype(record))
        {
            if (effect.NumericValue is double value) effects[effect.EffectId] = value;
            if (effect.DiscreteValues.Count > 0)
                discretes[effect.EffectId] = effect.DiscreteValues.Count;
        }
        string genotypeKey = string.Join("|", record.Material.Genes.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => pair.Key + ":" + string.Join(",", pair.Value)));
        return new Sample(record, effects, discretes, genotypeKey);
    }

    private static object SummarizePopulation(string speciesId, string? populationName, string kind,
        IReadOnlyList<Sample> samples, long[] seeds, int perSeed)
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal)
        {
            ["speciesId"] = speciesId,
            ["population"] = populationName!,
            ["kind"] = kind,
            ["seeds"] = seeds,
            ["samplesPerSeed"] = perSeed,
            ["sampleCount"] = samples.Count
        };
        // allele frequencies
        var alleleCounts = new SortedDictionary<string, SortedDictionary<string, long>>(StringComparer.Ordinal);
        long totalCopiesPerLocus = 0;
        foreach (var sample in samples)
        {
            foreach (var (locus, copies) in sample.Record.Material.Genes)
            {
                if (!alleleCounts.TryGetValue(locus, out var map))
                    alleleCounts[locus] = map = new SortedDictionary<string, long>(StringComparer.Ordinal);
                foreach (var allele in copies)
                {
                    map[allele] = map.GetValueOrDefault(allele) + 1;
                    totalCopiesPerLocus++;
                }
            }
        }
        var alleleFreq = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var (locus, map) in alleleCounts)
        {
            long total = map.Values.Sum();
            alleleFreq[locus] = map.ToDictionary(pair => pair.Key,
                pair => Math.Round((double)pair.Value / Math.Max(1, total), 6));
        }
        result["alleleFrequencies"] = alleleFreq;
        var genotypes = samples.Select(s => s.GenotypeKey).Distinct(StringComparer.Ordinal).Count();
        double heterozygosity = samples.Average(s => s.Record.Material.Genes.Values
            .Count(copies => copies.Distinct(StringComparer.Ordinal).Count() > 1));
        result["genotypeDistribution"] = new
        {
            distinctGenotypes = genotypes,
            meanHeterozygousLoci = Math.Round(heterozygosity, 4)
        };
        // effect stats
        var effectStats = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var spec in EffectSpecs)
        {
            var values = samples.Select(s => s.Effects[spec.Id]).OrderBy(v => v).ToArray();
            if (values.Length == 0) continue;
            double mean = values.Average();
            double variance = values.Select(v => (v - mean) * (v - mean)).Average();
            bool everPresent = values.Any(v => Math.Abs(v - spec.Baseline) > 1e-12);
            if (!everPresent && spec.Id != GrowthSpeed && spec.Id != MarketValue) continue;
            effectStats[spec.Id] = new
            {
                mean = Round(mean), variance = Round(variance), stdDev = Round(Math.Sqrt(variance)),
                min = Round(values[0]), p05 = Round(Quantile(values, 0.05)), p25 = Round(Quantile(values, 0.25)),
                p50 = Round(Quantile(values, 0.50)), p75 = Round(Quantile(values, 0.75)),
                p95 = Round(Quantile(values, 0.95)), max = Round(values[^1]),
                presentFraction = Round(values.Count(v => !NearlyEqual(v, spec.Baseline)) / (double)values.Length)
            };
        }
        result["effects"] = effectStats;
        // composite indices
        double[] production = samples.Select(s =>
        {
            double growth = s.Effects[GrowthSpeed];
            double yield = 1.0 + s.Effects[YieldBonus];
            double regrowth = s.Effects[RegrowthSpeed];
            return growth * yield * regrowth;
        }).ToArray();
        double[] value = samples.Select(s => s.Effects[MarketValue] * (1.0 + s.Effects[YieldBonus])).ToArray();
        double[] overall = samples.Select(s => Math.Sqrt(
            (s.Effects[GrowthSpeed] * (1 + s.Effects[YieldBonus]) * s.Effects[RegrowthSpeed]) *
            (s.Effects[MarketValue] * (1 + s.Effects[YieldBonus])))).ToArray();
        result["composites"] = new
        {
            productionIndex = Describe(production, 1.0),
            valueIndex = Describe(value, 1.0),
            overallIndex = Describe(overall, 1.0),
            distribution = DistributionBuckets(overall),
            productionDistribution = DistributionBuckets(production)
        };
        result["extremes"] = new
        {
            growthSpeedAtLeast120 = Round(production.Length == 0 ? 0 : samples.Count(s => s.Effects[GrowthSpeed] >= 1.20) / (double)samples.Count),
            growthSpeedAtLeast140 = Round(samples.Count(s => s.Effects[GrowthSpeed] >= 1.40) / (double)samples.Count),
            yieldBonusAtLeast020 = Round(samples.Count(s => s.Effects[YieldBonus] >= 0.20) / (double)samples.Count),
            yieldBonusAtLeast040 = Round(samples.Count(s => s.Effects[YieldBonus] >= 0.40) / (double)samples.Count),
            marketAtLeast130 = Round(samples.Count(s => s.Effects[MarketValue] >= 1.30) / (double)samples.Count),
            overallBelow090 = Round(overall.Count(v => v < 0.90) / (double)overall.Length),
            overallBelow098 = Round(overall.Count(v => v < 0.98) / (double)overall.Length),
            overallAtLeast125 = Round(overall.Count(v => v >= 1.25) / (double)overall.Length)
        };
        // discrete effect distribution (flower color)
        var discrete = new Dictionary<string, object>(StringComparer.Ordinal);
        foreach (var group in samples.Select(s => string.Join(",", s.Record.Material.Genes.GetValueOrDefault("FlowerColor") ?? Array.Empty<string>())))
        {
            // placeholder replaced below
        }
        if (samples.Any(s => s.Record.Material.Genes.ContainsKey("FlowerColor")))
        {
            var counts = samples.GroupBy(s => string.Join("/", s.Record.Material.Genes["FlowerColor"]))
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .ToDictionary(g => g.Key, g => Math.Round(g.Count() / (double)samples.Count, 6));
            discrete["flowerColorGenotypes"] = counts;
        }
        result["discrete"] = discrete;
        return result;
    }

    private static object Describe(double[] values, double baseline)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        double mean = sorted.Average();
        double variance = sorted.Select(v => (v - mean) * (v - mean)).Average();
        return new
        {
            mean = Round(mean), variance = Round(variance), stdDev = Round(Math.Sqrt(variance)),
            min = Round(sorted[0]), p05 = Round(Quantile(sorted, 0.05)), p25 = Round(Quantile(sorted, 0.25)),
            p50 = Round(Quantile(sorted, 0.50)), p75 = Round(Quantile(sorted, 0.75)),
            p95 = Round(Quantile(sorted, 0.95)), max = Round(sorted[^1]),
            baseline = baseline, ratioVsVanilla = Round(mean / baseline)
        };
    }

    private static object DistributionBuckets(double[] values)
    {
        int n = Math.Max(1, values.Length);
        return new
        {
            clearlyLowBelow090 = Round(values.Count(v => v < 0.90) / (double)n),
            slightlyLow090To098 = Round(values.Count(v => v >= 0.90 && v < 0.98) / (double)n),
            normal098To108 = Round(values.Count(v => v >= 0.98 && v < 1.08) / (double)n),
            slightlyHigh108To125 = Round(values.Count(v => v >= 1.08 && v < 1.25) / (double)n),
            clearlyHighAtLeast125 = Round(values.Count(v => v >= 1.25) / (double)n)
        };
    }

    // ---------------- multi-generation breeding simulation ----------------

    private sealed record BreedingSpecies(string Slug, string SpeciesId, string RulePrefix,
        string TargetEffect, string TargetLocus, string[] TargetAlleles, string? NamedPopulation, string[] ExtraLoci);

    private static readonly BreedingSpecies[] BreedingSpeciesList =
    {
        new("parsnip", $"{Owner}.species.crop.parsnip", $"{Owner}.reproduction.crop.parsnip",
            GrowthSpeed, "GrowthRate", new[] { "A" }, $"{Owner}.population.parsnip.heirloom", new[] { "GrowthRate", "Yield", "Stability" }),
        new("strawberry", $"{Owner}.species.crop.strawberry", $"{Owner}.reproduction.crop.strawberry",
            Sweetness, "Sweetness", new[] { "Sw", "Sx" }, $"{Owner}.population.strawberry.special", new[] { "GrowthRate", "Yield", "Sweetness", "Stability" }),
        new("wheat", $"{Owner}.species.crop.wheat", $"{Owner}.reproduction.crop.wheat",
            YieldBonus, "Yield", new[] { "B" }, $"{Owner}.population.wheat.commercial", new[] { "GrowthRate", "Yield", "Stability" }),
        new("tulip", $"{Owner}.species.crop.tulip", $"{Owner}.reproduction.crop.tulip",
            Aroma, "Aroma", new[] { "Ar" }, null, new[] { "GrowthRate", "Aroma", "Stability" }),
        new("starfruit", $"{Owner}.species.crop.starfruit", $"{Owner}.reproduction.crop.starfruit",
            MarketValue, "MarketValue", new[] { "V" }, $"{Owner}.population.starfruit.desert", new[] { "GrowthRate", "MarketValue", "Processing", "Stability" }),
        new("ancient_fruit", $"{Owner}.species.crop.ancient_fruit", $"{Owner}.reproduction.crop.ancient_fruit",
            RegrowthSpeed, "RegrowthRate", new[] { "R" }, null, new[] { "GrowthRate", "RegrowthRate", "Yield", "Stability" }),
        new("grape", $"{Owner}.species.crop.grape", $"{Owner}.reproduction.crop.grape",
            Aroma, "Aroma", new[] { "Ar", "Mu" }, $"{Owner}.population.grape.muscat", new[] { "Aroma", "Sweetness", "Yield", "Stability" })
    };

    private static void RunBreedingSimulation(string geneticsPath, string outDir, Dictionary<string, string> options)
    {
        var core = LoadOfficialCore(geneticsPath);
        long[] seeds = OptionSeeds(options, new long[] { 20261219L, 20261220L });
        int population = OptionInt(options, "population", 100);
        int generations = OptionInt(options, "generations", 10);
        double selectionFraction = OptionInt(options, "selection-percent", 20) / 100.0;
        var runs = new List<object>();
        foreach (var species in BreedingSpeciesList)
        {
            foreach (long seed in seeds)
            {
                foreach (string strategy in new[] { "random_control", "single_trait", "multi_trait", "stability_selection" })
                {
                    runs.Add(RunBreedingStrategy(core, species, strategy, seed, population, generations,
                        selectionFraction, null));
                }
                if (species.NamedPopulation != null)
                {
                    runs.Add(RunBreedingStrategy(core, species, "cross_population", seed, population, generations,
                        selectionFraction, species.NamedPopulation));
                }
            }
        }
        // clonal checks: parsnip (crop) and wild_plum (wild, clonal-only)
        var cloneChecks = new List<object>();
        for (int i = 0; i < seeds.Length; i++)
        {
            long seed = seeds[i];
            cloneChecks.Add(RunCloneCheck(core, $"{Owner}.species.crop.parsnip",
                $"{Owner}.reproduction.crop.parsnip.clone", seed + i));
            cloneChecks.Add(RunCloneCheck(core, $"{Owner}.species.wild.wild_plum",
                $"{Owner}.reproduction.wild.wild_plum.clone", seed + i));
        }
        var output = new
        {
            generatedAtUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            contentRuleFingerprint = core.Query.GetCatalog().EffectiveRuleFingerprint,
            seeds,
            populationSize = population,
            generations,
            selectionFraction,
            maturityMutationApplied = true,
            mutationTrigger = MaturityTrigger,
            runs,
            cloneChecks
        };
        WriteJson(Path.Combine(outDir, "breeding_simulation.json"), output);
    }

    private sealed class Individual
    {
        public required string Id { get; init; }
        public required GeneticRecord Record { get; init; }
    }

    private static object RunBreedingStrategy(GeneticsCore core, BreedingSpecies species, string strategy,
        long seed, int populationSize, int generations, double selectionFraction, string? mixPopulation)
    {
        var rng = new Random(unchecked((int)(seed & 0x7fffffff) ^ StableHash(species.Slug) ^ StableHash(strategy)));
        var current = new List<Individual>(populationSize);
        if (strategy == "cross_population" && mixPopulation != null)
        {
            for (int i = 0; i < populationSize; i++)
            {
                string? pop = i % 2 == 0 ? null : mixPopulation;
                var record = core.InitialMaterials.Select(species.SpeciesId, rng, null, pop)
                    ?? throw new InvalidOperationException("Initial founder failed.");
                current.Add(new Individual { Id = $"g0i{i}", Record = record });
            }
        }
        else
        {
            for (int i = 0; i < populationSize; i++)
            {
                var record = core.InitialMaterials.Select(species.SpeciesId, rng)
                    ?? throw new InvalidOperationException("Initial founder failed.");
                current.Add(new Individual { Id = $"g0i{i}", Record = record });
            }
        }
        var generationStats = new List<object>();
        generationStats.Add(SummarizeGeneration(core, species, current, 0, strategy, 0));
        int failures = 0;
        for (int gen = 1; gen <= generations; gen++)
        {
            var parents = SelectParents(core, species, current, strategy, selectionFraction, rng);
            var next = new List<Individual>(populationSize);
            int mutationEvents = 0;
            for (int i = 0; i < populationSize; i++)
            {
                var offspringRecord = ReproduceWithRetry(core, species, parents, rng, ref failures);
                if (offspringRecord == null) continue;
                // maturity mutation triggers use production Core MutationService
                var mutation = core.Mutations.Apply(offspringRecord, MaturityTrigger, rng);
                mutationEvents += mutation.Events.Count;
                if (mutation.Record != null && core.Query.Validate(mutation.Record).Count == 0)
                    offspringRecord = mutation.Record;
                next.Add(new Individual { Id = $"g{gen}i{i}", Record = offspringRecord });
            }
            if (next.Count < 2) break;
            current = next;
            generationStats.Add(SummarizeGeneration(core, species, current, gen, strategy, mutationEvents));
        }
        return new
        {
            species = species.Slug,
            speciesId = species.SpeciesId,
            strategy,
            seed,
            mixedNamedPopulation = mixPopulation,
            targetEffect = species.TargetEffect,
            targetLocus = species.TargetLocus,
            populationSize,
            selectionFraction,
            generationsCompleted = generationStats.Count - 1,
            reproductionFailures = failures,
            generations = generationStats
        };
    }

    private static List<Individual> SelectParents(GeneticsCore core, BreedingSpecies species,
        List<Individual> current, string strategy, double selectionFraction, Random rng)
    {
        if (strategy == "random_control" || strategy == "cross_population")
            return current;
        int keep = Math.Max(2, (int)Math.Ceiling(current.Count * selectionFraction));
        return current.Select(ind => (ind, score: ScoreIndividual(core, species, ind.Record, strategy)))
            .OrderByDescending(x => x.score)
            .ThenBy(x => x.ind.Record.Material.Genes.Count)
            .Take(keep).Select(x => x.ind).ToList();
    }

    private static double ScoreIndividual(GeneticsCore core, BreedingSpecies species, GeneticRecord record, string strategy)
    {
        var effects = Effects(core, record);
        double target = effects.GetValueOrDefault(species.TargetEffect, BaselineOf(species.TargetEffect));
        double yield = effects.GetValueOrDefault(YieldBonus, 0);
        double growth = effects.GetValueOrDefault(GrowthSpeed, 1);
        double market = effects.GetValueOrDefault(MarketValue, 1);
        double regrowth = effects.GetValueOrDefault(RegrowthSpeed, 1);
        double processing = effects.GetValueOrDefault(ProcessingBonus, 0);
        double stability = Stability(core, record);
        double sensory = new[] { Sweetness, Acidity, Aroma, Spiciness }
            .Average(id => effects.GetValueOrDefault(id, 0));
        return strategy switch
        {
            "single_trait" => target,
            "multi_trait" => 2.0 * yield + 1.5 * (growth - 1) + 1.5 * (market - 1) +
                0.5 * (regrowth - 1) + 1.0 * processing + 0.5 * sensory + 0.5 * stability,
            "stability_selection" => 100.0 * stability + target,
            _ => 0
        };
    }

    private static GeneticRecord? ReproduceWithRetry(GeneticsCore core, BreedingSpecies species,
        List<Individual> parents, Random rng, ref int failures)
    {
        if (parents.Count == 0) return null;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            var first = parents[rng.Next(parents.Count)];
            var second = parents[rng.Next(parents.Count)];
            if (parents.Count > 1)
            {
                int guard = 0;
                while (ReferenceEquals(first, second) && guard++ < 8) second = parents[rng.Next(parents.Count)];
            }
            string ruleId = second == first ? species.RulePrefix : species.RulePrefix + ".cross";
            var outcome = core.Query.SimulateReproduction(ruleId,
                new ReproductionParent(first.Id, first.Record),
                second == first ? null : new ReproductionParent(second.Id, second.Record), rng);
            if (outcome.Status == ReproductionStatus.Formed && outcome.Offspring != null)
                return outcome.Offspring;
            failures++;
        }
        return null;
    }

    private static object RunCloneCheck(GeneticsCore core, string speciesId, string cloneRuleId, long seed)
    {
        var rng = new Random(unchecked((int)(seed & 0x7fffffff)));
        var parent = core.InitialMaterials.Select(speciesId, rng)
            ?? throw new InvalidOperationException("Clone parent selection failed.");
        var parentPhenotype = Effects(core, parent);
        int formed = 0, equivalent = 0;
        for (int i = 0; i < 20; i++)
        {
            var outcome = core.Query.SimulateReproduction(cloneRuleId,
                new ReproductionParent("clone-parent", parent), null, rng);
            if (outcome.Status != ReproductionStatus.Formed || outcome.Offspring == null) continue;
            formed++;
            var child = outcome.Offspring;
            bool sameGenes = child.Material.Genes.Count == parent.Material.Genes.Count &&
                child.Material.Genes.All(pair => parent.Material.Genes.TryGetValue(pair.Key, out var other) &&
                    pair.Value.SequenceEqual(other));
            var childPhenotype = Effects(core, child);
            bool samePhenotype = parentPhenotype.Count == childPhenotype.Count &&
                parentPhenotype.All(pair => childPhenotype.TryGetValue(pair.Key, out double value) &&
                    Math.Abs(value - pair.Value) < 1e-9);
            if (sameGenes && samePhenotype && child.Material.Ploidy == parent.Material.Ploidy) equivalent++;
        }
        return new
        {
            speciesId, cloneRuleId, seed, attempted = 20, formed, equivalent,
            equivalenceRate = formed == 0 ? 0 : Math.Round(equivalent / (double)formed, 6)
        };
    }

    private static object SummarizeGeneration(GeneticsCore core, BreedingSpecies species,
        List<Individual> population, int generation, string strategy, int mutationEvents)
    {
        var targetValues = new List<double>();
        var production = new List<double>();
        var valueIndex = new List<double>();
        var stabilityValues = new List<double>();
        var gateChances = new List<double>();
        var genotypeKeys = new HashSet<string>(StringComparer.Ordinal);
        var alleleCounts = new Dictionary<string, long>(StringComparer.Ordinal);
        long alleleTotal = 0;
        var colorCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var ind in population)
        {
            var effects = Effects(core, ind.Record);
            double target = effects.GetValueOrDefault(species.TargetEffect, BaselineOf(species.TargetEffect));
            targetValues.Add(target);
            double growth = effects.GetValueOrDefault(GrowthSpeed, 1);
            double yield = 1 + effects.GetValueOrDefault(YieldBonus, 0);
            double regrowth = effects.GetValueOrDefault(RegrowthSpeed, 1);
            double market = effects.GetValueOrDefault(MarketValue, 1);
            production.Add(growth * yield * regrowth);
            valueIndex.Add(market * yield);
            stabilityValues.Add(Stability(core, ind.Record));
            gateChances.Add(core.Query.EvaluateStability(ind.Record, MaturityTrigger).StabilityGateChance);
            genotypeKeys.Add(string.Join("|", ind.Record.Material.Genes.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => p.Key + ":" + string.Join(",", p.Value))));
            if (ind.Record.Material.Genes.TryGetValue(species.TargetLocus, out var copies))
            {
                foreach (string allele in copies)
                {
                    if (species.TargetAlleles.Contains(allele, StringComparer.Ordinal))
                        alleleCounts[allele] = alleleCounts.GetValueOrDefault(allele) + 1;
                    alleleTotal++;
                }
            }
            if (ind.Record.Material.Genes.TryGetValue("FlowerColor", out var color))
            {
                string key = string.Join("/", color);
                colorCounts[key] = colorCounts.GetValueOrDefault(key) + 1;
            }
        }
        targetValues.Sort();
        double targetMean = targetValues.Average();
        double targetStd = Math.Sqrt(targetValues.Select(v => (v - targetMean) * (v - targetMean)).Average());
        return new
        {
            generation,
            populationCount = population.Count,
            targetMean = Round(targetMean),
            targetStdDev = Round(targetStd),
            targetBest = Round(targetValues[^1]),
            targetP90 = Round(Quantile(targetValues.ToArray(), 0.90)),
            productionIndexMean = Round(production.Average()),
            valueIndexMean = Round(valueIndex.Average()),
            stabilityMean = Round(stabilityValues.Average()),
            stabilityGateChanceMean = Round(gateChances.Average()),
            mutationEvents,
            distinctGenotypes = genotypeKeys.Count,
            targetAlleleFrequency = alleleTotal == 0 ? 0 : Round(alleleCounts.Values.Sum() / (double)alleleTotal),
            targetAlleles = alleleCounts.ToDictionary(p => p.Key, p => Round(p.Value / (double)Math.Max(1, alleleTotal))),
            flowerColorGenotypes = colorCounts.Count == 0 ? null :
                colorCounts.OrderBy(p => p.Key, StringComparer.Ordinal)
                    .ToDictionary(p => p.Key, p => Round(p.Value / (double)population.Count))
        };
    }

    private static Dictionary<string, double> Effects(GeneticsCore core, GeneticRecord record)
    {
        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var spec in EffectSpecs) result[spec.Id] = spec.Baseline;
        foreach (var effect in core.Query.EvaluatePhenotype(record))
            if (effect.NumericValue is double value) result[effect.EffectId] = value;
        return result;
    }

    private static double Stability(GeneticsCore core, GeneticRecord record)
    {
        foreach (var effect in core.Query.EvaluatePhenotype(record))
            if (effect.EffectId == StabilityEffect && effect.NumericValue is double value) return value;
        return 0;
    }

    private static double BaselineOf(string effectId) =>
        EffectSpecs.FirstOrDefault(spec => spec.Id == effectId)?.Baseline ?? 0;

    private static int StableHash(string text)
    {
        unchecked
        {
            int hash = 17;
            foreach (char c in text) hash = hash * 31 + c;
            return hash;
        }
    }

    // ---------------- economic simulation ----------------

    private sealed record VanillaCrop(string Slug, string SpeciesId, string SeedItemId, int SeedPrice,
        string HarvestItemId, int BasePrice, int[] DaysInPhase, int RegrowDays, int MinStack, int MaxStack,
        double ExtraHarvestChance, int Seasons);

    private static readonly VanillaCrop[] VanillaCrops =
    {
        new("parsnip", $"{Owner}.species.crop.parsnip", "472", 10, "24", 35,
            new[] { 1, 1, 1, 1 }, -1, 1, 1, 0, 1),
        new("potato", $"{Owner}.species.crop.potato", "475", 25, "192", 80,
            new[] { 1, 1, 1, 2, 1 }, -1, 1, 1, 0.2, 1),
        new("cauliflower", $"{Owner}.species.crop.cauliflower", "474", 40, "190", 175,
            new[] { 1, 2, 4, 4, 1 }, -1, 1, 1, 0, 1),
        new("strawberry", $"{Owner}.species.crop.strawberry", "745", 100, "400", 120,
            new[] { 1, 1, 2, 2, 2 }, 4, 1, 1, 0.02, 1),
        new("wheat", $"{Owner}.species.crop.wheat", "483", 5, "262", 25,
            new[] { 1, 1, 1, 1 }, -1, 1, 1, 0, 2),
        new("tomato", $"{Owner}.species.crop.tomato", "480", 25, "256", 60,
            new[] { 2, 2, 2, 2, 3 }, 4, 1, 1, 0.05, 1),
        new("blueberry", $"{Owner}.species.crop.blueberry", "481", 40, "258", 50,
            new[] { 1, 3, 3, 4, 2 }, 4, 3, 3, 0.02, 1),
        new("pumpkin", $"{Owner}.species.crop.pumpkin", "490", 50, "276", 320,
            new[] { 1, 2, 3, 4, 3 }, -1, 1, 1, 0, 1),
        new("cranberry", $"{Owner}.species.crop.cranberry", "493", 120, "282", 75,
            new[] { 1, 2, 1, 1, 2 }, 5, 2, 2, 0.1, 1),
        new("grape", $"{Owner}.species.crop.grape", "301", 30, "398", 80,
            new[] { 1, 1, 2, 3, 3 }, 3, 1, 1, 0, 1),
        new("starfruit", $"{Owner}.species.crop.starfruit", "486", 200, "268", 750,
            new[] { 2, 3, 2, 3, 3 }, -1, 1, 1, 0, 1),
        new("ancient_fruit", $"{Owner}.species.crop.ancient_fruit", "499", 30, "454", 550,
            new[] { 2, 7, 7, 7, 5 }, 7, 1, 1, 0, 3),
        new("hops", $"{Owner}.species.crop.hops", "302", 30, "304", 25,
            new[] { 1, 1, 2, 3, 4 }, 1, 1, 1, 0, 1),
        new("coffee_bean", $"{Owner}.species.crop.coffee_bean", "433", 15, "433", 15,
            new[] { 1, 2, 2, 3, 2 }, 2, 4, 4, 0.02, 2)
    };

    private static void RunEconomySimulation(string geneticsPath, string outDir, Dictionary<string, string> options)
    {
        var core = LoadOfficialCore(geneticsPath);
        var catalog = core.Query.GetCatalog();
        long[] seeds = OptionSeeds(options, new long[] { 20261219L, 20261220L });
        int samples = OptionInt(options, "economy-samples", OptionInt(options, "samples", 2_000));
        var speciesResults = new List<object>();
        foreach (var crop in VanillaCrops)
        {
            var species = catalog.Species.Single(s => s.Id == crop.SpeciesId);
            var baseline = EconomyOf(crop, new Dictionary<string, double>(), null);
            var profiles = new List<object>();
            profiles.Add(EvaluatePopulationProfile(core, crop, "default", null, seeds, samples, baseline));
            var defaultEntries = species.FounderPopulations ?? Array.Empty<FounderPopulationDefinition>();
            foreach (var population in defaultEntries)
            {
                if (population == null) continue;
                profiles.Add(EvaluatePopulationProfile(core, crop, "named", population.Name, seeds, samples, baseline));
            }
            // synthetic elite common-allele genotype
            var eliteRecord = BuildEliteRecord(core, species, rare: false);
            if (eliteRecord != null)
            {
                var effects = Effects(core, eliteRecord);
                profiles.Add(new
                {
                    population = "synthetic_elite_common",
                    kind = "elite",
                    sampleCount = 1,
                    phenotype = RoundEffects(effects),
                    economy = EconomyOf(crop, effects, null),
                    ratioNetVsVanilla = Round(SafeRatio(EconomyOf(crop, effects, null).NetRevenue, baseline.NetRevenue)),
                    ratioGrossVsVanilla = Round(SafeRatio(EconomyOf(crop, effects, null).GrossRevenue, baseline.GrossRevenue))
                });
            }
            if (species.Id is var s && (crop.Slug == "strawberry" || crop.Slug == "grape"))
            {
                var eliteRare = BuildEliteRecord(core, species, rare: true);
                if (eliteRare != null)
                {
                    var effects = Effects(core, eliteRare);
                    profiles.Add(new
                    {
                        population = "synthetic_elite_with_rare_allele",
                        kind = "elite",
                        sampleCount = 1,
                        phenotype = RoundEffects(effects),
                        economy = EconomyOf(crop, effects, null),
                        ratioNetVsVanilla = Round(SafeRatio(EconomyOf(crop, effects, null).NetRevenue, baseline.NetRevenue)),
                        ratioGrossVsVanilla = Round(SafeRatio(EconomyOf(crop, effects, null).GrossRevenue, baseline.GrossRevenue))
                    });
                }
            }
            speciesResults.Add(new
            {
                species = crop.Slug,
                vanilla = new
                {
                    growDays = crop.DaysInPhase.Sum(),
                    regrowDays = crop.RegrowDays,
                    harvestMinStack = crop.MinStack,
                    harvestMaxStack = crop.MaxStack,
                    extraHarvestChance = crop.ExtraHarvestChance,
                    seedPrice = crop.SeedPrice,
                    harvestPrice = crop.BasePrice,
                    seasonWindowDays = 28,
                    economy = baseline
                },
                profiles
            });
        }
        var output = new
        {
            generatedAtUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
            contentRuleFingerprint = catalog.EffectiveRuleFingerprint,
            seeds,
            samplesPerPopulationProfile = samples,
            assumptions = new[]
            {
                "28-day single-season window per tile; no fertilizer, farming profession or quality rolls; seed cost deducted once per planting cycle.",
                "Single-harvest crops are replanted whenever the integer effective grow days fit the remaining window; multi-harvest crops are planted once.",
                "Only growth_speed has an actual Host gameplay effect today; yield_bonus, regrowth_speed and market_value_multiplier figures are theoretical phenotype projections, not live in-game modifiers.",
                "Quality potential is not genetically configurable in the current contract and is excluded from the model."
            },
            species = speciesResults
        };
        WriteJson(Path.Combine(outDir, "economy_simulation.json"), output);
    }

    private sealed record EconomyResult(int EffectiveGrowDays, int Harvests, int Plantings, double GrossRevenue,
        double SeedCost, double NetRevenue);

    private static EconomyResult EconomyOf(VanillaCrop crop, Dictionary<string, double> effects,
        double[]? unused)
    {
        double growth = effects.TryGetValue(GrowthSpeed, out var g) ? g : 1.0;
        double yieldBonus = effects.TryGetValue(YieldBonus, out var y) ? y : 0.0;
        double market = effects.TryGetValue(MarketValue, out var m) ? m : 1.0;
        double regrowth = effects.TryGetValue(RegrowthSpeed, out var r) ? r : 1.0;
        var phases = GrowthPhaseProjection.Calculate(crop.DaysInPhase, growth);
        if (phases == null) throw new InvalidOperationException("Growth projection failed.");
        int growDays = Math.Max(1, phases.Sum());
        double vanillaYield = Math.Max(crop.MinStack, crop.MaxStack > crop.MinStack
            ? (crop.MinStack + crop.MaxStack) / 2.0 : crop.MinStack) + crop.ExtraHarvestChance;
        double yieldMultiplier = 1.0 + yieldBonus;
        double unitPrice = crop.BasePrice * market;
        int harvests, plantings;
        if (crop.RegrowDays < 0)
        {
            plantings = Math.Max(0, 28 / growDays);
            harvests = plantings;
        }
        else
        {
            plantings = growDays <= 28 ? 1 : 0;
            int regrowDays = Math.Max(1, (int)Math.Round(crop.RegrowDays / Math.Max(0.01, regrowth),
                MidpointRounding.AwayFromZero));
            harvests = plantings == 0 ? 0 : 1 + Math.Max(0, (28 - growDays) / regrowDays);
        }
        double gross = harvests * vanillaYield * yieldMultiplier * unitPrice;
        double seedCost = plantings * crop.SeedPrice;
        return new EconomyResult(growDays, harvests, plantings, Round(gross), Round(seedCost), Round(gross - seedCost));
    }

    private static object EvaluatePopulationProfile(GeneticsCore core, VanillaCrop crop, string kind,
        string? populationName, long[] seeds, int totalSamples, EconomyResult baseline)
    {
        int perSeed = Math.Max(1, totalSamples / seeds.Length);
        var phenotypeSums = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var spec in EffectSpecs) phenotypeSums[spec.Id] = 0;
        double gross = 0, net = 0, growDays = 0, harvests = 0;
        int count = 0;
        foreach (long seed in seeds)
        {
            var rng = new Random(unchecked((int)(seed & 0x7fffffff) ^ StableHash(crop.Slug) ^
                StableHash(populationName ?? "default")));
            for (int i = 0; i < perSeed; i++)
            {
                var record = core.InitialMaterials.Select(crop.SpeciesId, rng, null, populationName)
                    ?? throw new InvalidOperationException("Economy sample selection failed.");
                var effects = Effects(core, record);
                foreach (var pair in effects) phenotypeSums[pair.Key] += pair.Value;
                var economy = EconomyOf(crop, effects, null);
                gross += economy.GrossRevenue;
                net += economy.NetRevenue;
                growDays += economy.EffectiveGrowDays;
                harvests += economy.Harvests;
                count++;
            }
        }
        return new
        {
            population = populationName ?? "default",
            kind,
            sampleCount = count,
            phenotype = phenotypeSums.ToDictionary(p => p.Key, p => Round(p.Value / Math.Max(1, count))),
            meanEffectiveGrowDays = Round(growDays / Math.Max(1, count)),
            meanHarvests = Round(harvests / Math.Max(1, count)),
            meanGrossRevenue = Round(gross / Math.Max(1, count)),
            meanNetRevenue = Round(net / Math.Max(1, count)),
            ratioGrossVsVanilla = Round(SafeRatio(gross / Math.Max(1, count), baseline.GrossRevenue)),
            ratioNetVsVanilla = Round(SafeRatio(net / Math.Max(1, count), baseline.NetRevenue))
        };
    }

    private static Dictionary<string, double> RoundEffects(Dictionary<string, double> effects) =>
        effects.ToDictionary(p => p.Key, p => Round(p.Value));

    private static GeneticRecord? BuildEliteRecord(GeneticsCore core, SpeciesDefinition species, bool rare)
    {
        if (!core.Definitions.TryGetSchema(species.Schema, out var schema)) return null;
        var template = core.InitialMaterials.Create(species.Id);
        var genes = template.Material.Genes.ToDictionary(p => p.Key, p => p.Value.ToList(), StringComparer.Ordinal);
        foreach (var locus in schema!.Loci)
        {
            if (!genes.ContainsKey(locus.Id)) continue;
            var good = locus.Alleles.FirstOrDefault(a => a.Dominance == 1);
            if (good == null) continue;
            var copies = genes[locus.Id];
            for (int i = 0; i < copies.Count; i++) copies[i] = good.Id;
            if (rare && locus.Id == "Sweetness" && locus.Alleles.Any(a => a.Id == "Sx"))
            {
                copies[0] = "Sx";
            }
            if (rare && locus.Id == "Aroma" && locus.Alleles.Any(a => a.Id == "Mu"))
            {
                copies[0] = "Mu";
            }
        }
        var readonlyGenes = genes.ToDictionary(p => p.Key,
            p => (IReadOnlyList<string>)Array.AsReadOnly(p.Value.ToArray()), StringComparer.Ordinal);
        var record = template with { Material = template.Material with { Genes = readonlyGenes } };
        return core.Query.Validate(record).Count == 0 ? record : null;
    }

    // ---------------- helpers ----------------

    private static double Quantile(double[] sorted, double q)
    {
        if (sorted.Length == 0) return 0;
        double pos = q * (sorted.Length - 1);
        int lo = (int)Math.Floor(pos), hi = (int)Math.Ceiling(pos);
        if (lo == hi) return sorted[lo];
        return sorted[lo] + (sorted[hi] - sorted[lo]) * (pos - lo);
    }

    private static double SafeRatio(double value, double baseline) =>
        Math.Abs(baseline) < 1e-12 ? 0 : value / baseline;

    private static bool NearlyEqual(double a, double b) => Math.Abs(a - b) < 1e-12;
    private static double Round(double value) => Math.Round(value, 6, MidpointRounding.AwayFromZero);

    private static void WriteJson(string path, object value) =>
        File.WriteAllText(path, JsonSerializer.Serialize(value, Json) + "\n");
}
