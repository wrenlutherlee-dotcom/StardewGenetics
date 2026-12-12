using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using Xunit;

namespace StardewGenetics.Tests;

public sealed class GeneticsServiceTests
{
    [Fact]
    public void GeneticsJson_LoadsAndPassesConfigurationValidation()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "genetics.json");
        string json = File.ReadAllText(path);
        GeneticsConfig? config = JsonSerializer.Deserialize<GeneticsConfig>(
            json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip });

        Assert.NotNull(config);
        var service = new GeneticsService(config!);
        Assert.True(service.ValidateConfiguration());
        Assert.NotEmpty(service.SchemaId);
        Assert.Equal(2, config!.Loci["GrowthRate"].Mutations.Count);
        Assert.Equal(2, config.Loci["Yield"].Mutations.Count);
    }

    [Fact]
    public void CreateInitialGenome_SetsSchemaSourceAndPloidy()
    {
        var service = CreateService();

        GenomeData genome = service.CreateInitialGenome("O123");

        Assert.Equal(service.SchemaId, genome.SchemaId);
        Assert.Equal("O123", genome.SourceId);
        Assert.Equal(2, genome.Ploidy);
        Assert.Equal(2, genome.Genes.Count);
        Assert.True(service.ValidateGenome(genome));
    }

    [Fact]
    public void CreateInitialGenome_UsesGlobalDefinitionForUnknownCrop()
    {
        var service = CreateService();

        GenomeData genome = service.CreateInitialGenome("unknown-crop");

        Assert.Equal("unknown-crop", genome.SourceId);
        Assert.Equal(2, genome.Ploidy);
        Assert.Equal(service.SchemaId, genome.SchemaId);
    }

    [Fact]
    public void GenomeClone_PreservesMetadataAndCopiesAlleleLists()
    {
        var service = CreateService();
        GenomeData original = service.CreateInitialGenome("O123");

        GenomeData clone = original.Clone();
        clone.Genes["GrowthRate"].Alleles.RemoveAt(0);

        Assert.Equal(original.SchemaId, clone.SchemaId);
        Assert.Equal(original.SourceId, clone.SourceId);
        Assert.Equal(original.Ploidy, clone.Ploidy);
        Assert.Equal(2, original.Genes["GrowthRate"].Alleles.Count);
        Assert.Single(clone.Genes["GrowthRate"].Alleles);
        Assert.True(service.ValidateGenome(original));
        Assert.False(service.ValidateGenome(clone));
    }

    [Fact]
    public void ExtractGamete_PreservesSchemaAndSource()
    {
        var service = CreateService();
        GenomeData genome = service.CreateInitialGenome("O123");

        GameteData gamete = service.ExtractGamete(genome);

        Assert.Equal(genome.SchemaId, gamete.SchemaId);
        Assert.Equal(genome.SourceId, gamete.SourceId);
        Assert.Equal(1, gamete.Ploidy);
        Assert.True(service.ValidateGamete(gamete));
        Assert.All(gamete.Genes.Values, alleles => Assert.Single(alleles));
    }

    [Fact]
    public void ExtractGametesSegregation_PreservesSourceAndDistributesAllAlleles()
    {
        var service = CreateService();
        GenomeData genome = service.CreateInitialGenome("O123");

        List<GameteData> gametes = service.ExtractGametesSegregation(genome);

        Assert.Equal(2, gametes.Count);
        Assert.All(gametes, gamete =>
        {
            Assert.Equal(genome.SchemaId, gamete.SchemaId);
            Assert.Equal(genome.SourceId, gamete.SourceId);
            Assert.True(service.ValidateGamete(gamete));
        });

        Assert.Equal(genome.Ploidy, gametes.Sum(gamete => gamete.Ploidy));
        foreach (string locusId in genome.Genes.Keys)
        {
            var inherited = gametes[0].Genes[locusId]
                .Concat(gametes[1].Genes[locusId])
                .Select(allele => allele.Id)
                .OrderBy(id => id)
                .ToArray();
            var original = genome.Genes[locusId].Alleles
                .Select(allele => allele.Id)
                .OrderBy(id => id)
                .ToArray();

            Assert.Equal(original, inherited);
        }
    }

    [Fact]
    public void TryCombineGametes_AllowsNormalGametesFromSameCrop()
    {
        var service = CreateService();
        GameteData first = service.ExtractGamete(service.CreateInitialGenome("O123"));
        GameteData second = service.ExtractGamete(service.CreateInitialGenome("O123"));

        bool combined = service.TryCombineGametes(first, second, out GenomeData offspring);

        Assert.True(combined);
        Assert.Equal("O123", offspring.SourceId);
        Assert.Equal(service.SchemaId, offspring.SchemaId);
        Assert.Equal(2, offspring.Ploidy);
        Assert.True(service.ValidateGenome(offspring));
    }

    [Fact]
    public void TryCombineGametes_RejectsNormalGametesFromDifferentCrops()
    {
        var service = CreateService();
        GameteData first = service.ExtractGamete(service.CreateInitialGenome("O123"));
        GameteData second = service.ExtractGamete(service.CreateInitialGenome("O124"));

        bool combined = service.TryCombineGametes(first, second, out _);

        Assert.False(combined);
    }

    [Fact]
    public void TryCombineGametes_AllowsUniversalGameteWithNormalGamete()
    {
        var service = CreateService();
        GameteData universal = service.ExtractGamete(service.CreateInitialGenome("O123"));
        Assert.True(new GeneEditingService(service).TryRemoveSourceRestriction(universal));
        Assert.Equal("O123", universal.SourceId);

        GameteData normal = service.ExtractGamete(service.CreateInitialGenome("O124"));

        bool combined = service.TryCombineGametes(universal, normal, out GenomeData offspring);

        Assert.True(combined);
        Assert.Equal("O124", offspring.SourceId);
        Assert.Equal(2, offspring.Ploidy);
        Assert.True(service.CanSeedGerminate(offspring));
        Assert.True(service.TryCombineGametes(normal, universal, out var reversed));
        Assert.Equal("O124", reversed.SourceId);
        universal.Genes.Remove("Yield");
        Assert.False(service.TryCombineGametes(normal, universal, out _));
    }

    [Fact]
    public void TryCombineGametes_AllowsTwoUniversalGametes()
    {
        var service = CreateService();
        GameteData first = service.ExtractGamete(service.CreateInitialGenome("O123"));
        GameteData second = service.ExtractGamete(service.CreateInitialGenome("O124"));
        var editor = new GeneEditingService(service);
        Assert.True(editor.TryRemoveSourceRestriction(first));
        Assert.True(editor.TryRemoveSourceRestriction(second));

        bool combined = service.TryCombineGametes(first, second, out GenomeData offspring);

        Assert.True(combined);
        Assert.Contains(offspring.SourceId, new[] { first.SourceId, second.SourceId });
        Assert.Equal(SeedStatus.Normal, service.GetSeedStatus(offspring));
        Assert.Equal(2, offspring.Ploidy);
    }

    [Fact]
    public void TryCombineGametes_RejectsDifferentSchemaIds()
    {
        var service = CreateService();
        GameteData first = service.ExtractGamete(service.CreateInitialGenome("O123"));
        GameteData second = service.ExtractGamete(service.CreateInitialGenome("O123"));
        second.SchemaId = "another-schema";

        Assert.False(service.TryCombineGametes(first, second, out _));
    }

    [Fact]
    public void TryCombineGametes_RejectsDifferentLocusSets()
    {
        var service = CreateService();
        GameteData first = service.ExtractGamete(service.CreateInitialGenome("O123"));
        GameteData second = service.ExtractGamete(service.CreateInitialGenome("O123"));
        second.Genes.Remove("Yield");

        Assert.False(service.TryCombineGametes(first, second, out _));
    }

    [Fact]
    public void ValidateGamete_RejectsAlleleCountDifferentFromPloidy()
    {
        var service = CreateService();
        GameteData gamete = service.ExtractGamete(service.CreateInitialGenome("O123"));
        gamete.Genes["GrowthRate"].Add(gamete.Genes["GrowthRate"][0]);

        Assert.False(service.ValidateGamete(gamete));
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(3, true)]
    [InlineData(4, false)]
    public void CanSeedGerminate_UsesOriginalPloidyWindow(int offspringPloidy, bool expected)
    {
        var service = CreateService();
        GenomeData offspring = CreateGenomeWithPloidy(service, "O123", offspringPloidy);

        Assert.Equal(expected, service.CanSeedGerminate(offspring));
    }

    [Fact]
    public void SchemaId_IsStableForSameRulesAndChangesWhenRulesChange()
    {
        GeneticsConfig firstConfig = CreateConfig();
        GeneticsConfig equivalentConfig = CreateConfig();
        GeneticsConfig changedConfig = CreateConfig();
        var alleles = changedConfig.Loci["GrowthRate"].Alleles;
        alleles[0] = alleles[0] with { Dominance = alleles[0].Dominance + 1 };

        string firstId = new GeneticsService(firstConfig).SchemaId;
        string equivalentId = new GeneticsService(equivalentConfig).SchemaId;
        string changedId = new GeneticsService(changedConfig).SchemaId;

        Assert.Equal(firstId, equivalentId);
        Assert.NotEqual(firstId, changedId);
    }

    [Fact]
    public void HaploidIndividual_CannotSurviveOrReproduce()
    {
        var service = CreateService();
        var genome = CreateGenomeWithPloidy(service, "O123", 1);
        Assert.False(service.ValidateGenome(genome));
        Assert.False(service.CanSeedGerminate(genome));
        Assert.Throws<ArgumentException>(() => service.ExtractGamete(genome));
        Assert.Throws<ArgumentException>(() => service.ExtractGametes(genome, 2));
        Assert.Throws<ArgumentException>(() => service.ExtractGametesSegregation(genome));
        Assert.Throws<ArgumentException>(() => service.ApplyMaturityMutation(genome));
    }

    [Fact]
    public void HaploidGametes_FromDiploidCanProduceViableOffspring()
    {
        var service = CreateService();
        var pair = service.ExtractGametesSegregation(service.CreateInitialGenome("O123"));
        Assert.All(pair, g =>
        {
            Assert.Equal(1, g.Ploidy);
            Assert.True(service.ValidateGamete(g));
        });
        Assert.True(service.TryCombineGametes(pair[0], pair[1], out var child));
        Assert.Equal(2, child.Ploidy);
        Assert.True(service.CanSeedGerminate(child));
    }

    [Fact]
    public void InvalidConfiguration_IsRejected()
    {
        var config = CreateConfig();
        config.Global.Ploidy = 1;
        foreach (var copies in config.Global.Genes.Values)
            copies.RemoveAt(1);
        Assert.Throws<ArgumentException>(() => new GeneticsService(config));

        config = CreateConfig();
        config.Loci["Yield"].Id = "";
        Assert.Throws<ArgumentException>(() => new GeneticsService(config));

        config = CreateConfig();
        config.Loci["Yield"].MutationChance = 1.01;
        Assert.Throws<ArgumentException>(() => new GeneticsService(config));
        config.Loci["Yield"].MutationChance = 1;
        config.Loci["Yield"].Mutations.Add(new() { From = "B", To = "b", Chance = -1 });
        Assert.Throws<ArgumentException>(() => new GeneticsService(config));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void OddPloidy_CanReachUpperBoundAndSegregatesAllCopies(int ploidy)
    {
        var config = ConfigWithPloidy(ploidy);
        config.AbnormalSegregationChance = 1;
        var service = new GeneticsService(config, new UpperBoundRandom());
        var parent = service.CreateInitialGenome("O123");
        Assert.Equal(ploidy, service.ExtractGamete(parent).Ploidy);
        var pair = service.ExtractGametesSegregation(parent);
        Assert.Equal(ploidy / 2 + 1, pair[0].Ploidy);
        Assert.Equal(ploidy / 2, pair[1].Ploidy);
        Assert.True(service.TryCombineGametes(pair[0], pair[1], out var child));
        Assert.Equal(ploidy, child.Ploidy);
        Assert.True(parent.IsSameGenotype(child));
    }

    private sealed class UpperBoundRandom : Random
    {
        public override double NextDouble() => 0.999;
        public override int Next(int maxValue) => maxValue - 1;
    }

    [Fact]
    public void Genome_RejectsForeignSchemaAndExtraCopies()
    {
        var service = CreateService();
        var genome = service.CreateInitialGenome("O123");
        genome.SchemaId = "old";
        Assert.False(service.ValidateGenome(genome));
        Assert.False(service.CanSeedGerminate(genome));
        genome.SchemaId = service.SchemaId;
        var copies = genome.Genes["Yield"].Alleles;
        copies.Add(copies[0]);
        Assert.False(service.ValidateGenome(genome));
    }

    [Fact]
    public void Mutation_UsesSnapshotAndOnlyMutatesOneCopyPerLocus()
    {
        var config = CreateConfig();
        var locus = config.Loci["GrowthRate"];
        locus.MutationChance = 1;
        locus.Mutations = new()
        {
            new() { From = "A", To = "a", Chance = 1 },
            new() { From = "a", To = "A", Chance = 1 }
        };
        config.Loci["Yield"].Mutations = new() { new() { From = "B", To = "b", Chance = 0 } };
        var service = new GeneticsService(config, new ScriptedRandom(0, 0));
        locus.MutationChance = 0;
        locus.Mutations.Clear();
        config.Crops.Clear();
        config.Global.Genes.Clear();
        var genome = service.CreateInitialGenome("O123");
        var clone = service.ApplyMaturityMutation(genome);
        Assert.Equal(new[] { "a", "a" }, clone.Genes["GrowthRate"].Alleles.Select(a => a.Id));
        Assert.Equal(new[] { "A", "a" }, genome.Genes["GrowthRate"].Alleles.Select(a => a.Id));
        Assert.All(clone.Genes["Yield"].Alleles, a => Assert.Equal("B", a.Id));
    }

    private static GeneticsConfig ConfigWithPloidy(int ploidy)
    {
        var config = CreateConfig();
        var template = config.Crops["O123"];
        template.Ploidy = ploidy;
        foreach (var copies in template.Genes.Values)
            while (copies.Count < ploidy)
                copies.Add(copies[0]);
        return config;
    }

    [Fact]
    public void CompleteSegregation_ConservesCopiesEvenWhenOneGameteIsAbnormal()
    {
        var config = ConfigWithPloidy(4);
        config.AbnormalSegregationChance = 1;
        var service = new GeneticsService(config, new UpperBoundRandom());
        var parent = CreateGenomeWithPloidy(service, "O123", 5);
        Assert.Equal(5, service.ExtractGamete(parent).Ploidy);
        var pair = service.ExtractGametesSegregation(parent);
        Assert.Equal(5, pair.Sum(g => g.Ploidy));
        Assert.All(pair, g => Assert.True(service.ValidateGameteStructure(g)));
        Assert.Contains(pair, g => !service.ValidateGamete(g));
        Assert.True(service.TryCombineGametes(pair[0], pair[1], out var restored));
        Assert.Equal(parent.Ploidy, restored.Ploidy);
        Assert.Equal(parent.SourceId, restored.SourceId);
        foreach (var gene in parent.Genes)
            Assert.Equal(gene.Value.Alleles.Select(a => a.Id).OrderBy(x => x),
                pair.SelectMany(g => g.Genes[gene.Key]).Select(a => a.Id).OrderBy(x => x));
    }

    [Fact]
    public void Editing_RepairsPloidyWithoutLosingOriginalSource()
    {
        var service = new GeneticsService(ConfigWithPloidy(7));
        var editor = new GeneEditingService(service);
        var parent = CreateGenomeWithPloidy(service, "O123", 8);
        var gamete = service.ExtractGamete(parent);
        Assert.Equal(4, gamete.Ploidy);
        Assert.True(service.ValidateGamete(gamete));
        var normal = service.ExtractGamete(service.CreateInitialGenome("O124"));
        gamete.Ploidy = 5;
        foreach (var copies in gamete.Genes.Values)
            copies.Add(copies[0]);
        Assert.True(editor.TryRemoveSourceRestriction(gamete));
        Assert.Equal("O123", gamete.SourceId);
        Assert.False(service.ValidateGamete(gamete));
        Assert.True(service.TryCombineGametes(gamete, normal, out var uncorrected));
        Assert.Equal(5 + normal.Ploidy, uncorrected.Ploidy);
        Assert.Equal("O124", uncorrected.SourceId);
        Assert.False(service.CanSeedGerminate(uncorrected));
        Assert.False(editor.TryApplyEdit(gamete, 3, gamete.Genes));
        Assert.Equal(5, gamete.Ploidy);
        var genes = gamete.Genes.ToDictionary(e => e.Key, e => e.Value.Take(3).ToList());
        Assert.True(editor.TryApplyEdit(gamete, 3, genes));
        Assert.True(service.ValidateGamete(gamete));
        Assert.True(service.TryCombineGametes(gamete, normal, out var child));
        Assert.Equal("O124", child.SourceId);
        Assert.Equal(SeedStatus.Abnormal, service.GetSeedStatus(child));
        Assert.Throws<InvalidOperationException>(() => service.ExtractGamete(child));
    }

    [Fact]
    public void RequiredLoci_InheritOverrideAndSurviveConfigEdits()
    {
        var config = CreateConfig();
        config.Global.RequiredLoci = new() { "Yield" };
        config.Crops["O124"].RequiredLoci = new() { "GrowthRate" };
        var service = new GeneticsService(config);
        config.Global.RequiredLoci.Clear();
        foreach (string source in new[] { "O123", "O124", "modded" })
        {
            var parent = service.CreateInitialGenome(source);
            parent.RemoveGene("Yield");
            Assert.Equal(source == "O124", service.CanSeedGerminate(parent));
        }
        config.Global.RequiredLoci.Add("missing");
        Assert.Throws<ArgumentException>(() => new GeneticsService(config));
    }

    [Fact]
    public void GenotypeEquality_IgnoresOrderButPreservesCounts()
    {
        var original = CreateGenomeWithPloidy(CreateService(), "O123", 3);
        var clone = original.Clone();
        var copies = clone.Genes["GrowthRate"].Alleles;
        (copies[0], copies[1]) = (copies[1], copies[0]);
        Assert.True(original.IsSameGenotype(clone));
        copies[1] = copies[0];
        Assert.False(original.IsSameGenotype(clone));
    }

    [Fact]
    public void AbnormalSegregation_IndependentOnlyAndProbabilityChecked()
    {
        var config = ConfigWithPloidy(4);
        config.AbnormalSegregationChance = 1;
        var service = new GeneticsService(config);
        var parent = service.CreateInitialGenome("O123");
        Assert.False(service.ValidateGamete(service.ExtractGamete(parent)));
        Assert.All(service.ExtractGametesSegregation(parent), g => Assert.Equal(2, g.Ploidy));
        config.AbnormalSegregationChance = 1.1;
        Assert.Throws<ArgumentException>(() => new GeneticsService(config));
    }

    [Theory]
    [InlineData(5, false)]
    [InlineData(6, true)]
    [InlineData(7, true)]
    [InlineData(8, true)]
    [InlineData(9, false)]
    public void OriginalSeven_UsesOriginalSurvivalWindow(int n, bool expected)
    {
        var service = new GeneticsService(ConfigWithPloidy(7));
        Assert.Equal(expected, service.CanSeedGerminate(CreateGenomeWithPloidy(service, "O123", n)));
    }

    [Fact]
    public void OddPloidy_WeightsOnlyAbnormalOutcomesByBinomialCoefficients()
    {
        var config = ConfigWithPloidy(5);
        config.AbnormalSegregationChance = 0.1;
        var service = new GeneticsService(config, new Random(71));
        var parent = service.CreateInitialGenome("O123");
        var counts = new int[6];
        for (int i = 0; i < 24000; i++)
            counts[service.ExtractGamete(parent).Ploidy]++;
        int[] expected = { 200, 1000, 10800, 10800, 1000, 200 };
        for (int k = 0; k < counts.Length; k++)
        {
            int tolerance = (int)(5 * Math.Sqrt(expected[k]));
            Assert.InRange(counts[k], expected[k] - tolerance, expected[k] + tolerance);
        }
    }

    private sealed class ScriptedRandom : Random
    {
        private readonly Queue<double> values;
        public ScriptedRandom(params double[] values) => this.values = new(values);
        public override double NextDouble() => values.Dequeue();
        public override int Next(int maxValue) => 0;
        public int Remaining => values.Count;
    }

    private static GeneticsConfig WithStability(string genotype)
    {
        var config = ConfigWithPloidy(genotype.Length);
        config.BaseMutationChance = 0.1;
        config.Crops["O123"].Genes["Stability"] = genotype.Select(c => c.ToString()).ToList();
        config.Loci["Stability"] = new GeneLocus
        {
            Id = "Stability",
            Alleles = new() { new() { Id = "S" }, new() { Id = "s" } },
            MutationChance = 1,
            Mutations = new() { new() { From = "s", To = "S", Chance = 2 } }
        };
        return config;
    }

    [Theory]
    [InlineData("SSSS", 0)]
    [InlineData("SSSs", 0.1)]
    [InlineData("SSss", 0.2)]
    [InlineData("Ssss", 0.3)]
    [InlineData("ssss", 0.5)]
    public void Stability_UsesRecessiveCopies(string genotype, double expected)
    {
        var service = new GeneticsService(WithStability(genotype));
        var mother = service.CreateInitialGenome("O123");
        Assert.Equal(expected, service.GetMaturityMutationChance(mother), 10);
        mother.RemoveGene("Stability");
        Assert.Equal(0.75, service.GetMaturityMutationChance(mother));
    }

    [Theory]
    [InlineData("SS")]
    [InlineData("Ss")]
    public void WholeHarvestGate_StopsAllLocusRolls(string genotype)
    {
        var config = WithStability(genotype);
        config.Loci["GrowthRate"].MutationChance = 0.5;
        var rng = genotype == "SS" ? new ScriptedRandom() : new ScriptedRandom(0.1);
        var service = new GeneticsService(config, rng, allowStabilityMutation: true);
        var mother = service.CreateInitialGenome("O123");
        Assert.True(mother.IsSameGenotype(service.ApplyMaturityMutation(mother)));
        Assert.Equal(0, rng.Remaining);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Harvest_OneChangePerLocusAndRound_MotherAndExtrasUnchanged(bool allow)
    {
        var config = WithStability("Ss");
        config.Loci["GrowthRate"].MutationChance = 1;
        config.Loci["Yield"].MutationChance = 1;
        var rng = new ScriptedRandom(allow ? new[] { 0d, 0d, 0d, 0d, 0.9 } : new[] { 0d, 0d, 0d, 0.9 });
        var service = new GeneticsService(config, rng, allow);
        var mother = service.CreateInitialGenome("O123");
        var original = mother.Clone();
        var harvest = service.CreateHarvest(mother, 2, 1);
        Assert.Equal(3, harvest.Count);
        Assert.True(harvest[0].IsSameGenotype(harvest[1]));
        Assert.NotSame(harvest[0].Genes["Yield"].Alleles, harvest[1].Genes["Yield"].Alleles);
        Assert.Equal("aa", string.Concat(harvest[0].Genes["GrowthRate"].Alleles.Select(a => a.Id)));
        Assert.Equal("bB", string.Concat(harvest[0].Genes["Yield"].Alleles.Select(a => a.Id)));
        Assert.Equal(allow ? "SS" : "Ss", string.Concat(harvest[0].Genes["Stability"].Alleles.Select(a => a.Id)));
        Assert.True(original.IsSameGenotype(harvest[2]));
        Assert.True(original.IsSameGenotype(mother));
        Assert.True(original.IsSameGenotype(service.CreateHarvest(mother, 1)[0]));
        Assert.Equal(0, rng.Remaining);
    }

    [Theory]
    [InlineData(0.14, "aaaa")]
    [InlineData(0.15, "AAaa")]
    public void LocusGateAndDirection_UseCopyCounts(double pick, string expected)
    {
        var config = WithStability("Ssss");
        config.Crops["O123"].Genes["GrowthRate"] = new() { "A", "a", "a", "a" };
        var locus = config.Loci["GrowthRate"];
        locus.MutationChance = 0.2;
        locus.Mutations = new()
        {
            new() { From = "A", To = "a", Chance = 1 },
            new() { From = "a", To = "A", Chance = 2 }
        };
        config.Loci["Yield"].MutationChance = 0.2;
        var rng = new ScriptedRandom(0.1, 0.19, pick, 0.2);
        var service = new GeneticsService(config, rng);
        var mother = service.CreateInitialGenome("O123");
        Assert.Equal(1.1, service.GetExpressionMultiplier(mother, "GrowthRate"), 10);
        var child = service.ApplyMaturityMutation(mother);
        Assert.Equal(expected, string.Concat(child.Genes["GrowthRate"].Alleles.Select(a => a.Id)));
        Assert.All(child.Genes["Yield"].Alleles, a => Assert.Equal("B", a.Id));
        Assert.Equal(0, rng.Remaining);
    }

    [Theory]
    [InlineData(false, false, true, 0.79, true)]
    [InlineData(true, false, false, 0.59, true)]
    [InlineData(false, true, false, 0.61, false)]
    [InlineData(true, true, true, 0.41, false)]
    [InlineData(true, true, true, 0.39, true)]
    [InlineData(true, true, false, 0.59, true)]
    [InlineData(true, true, false, 0.61, false)]
    public void SeedRisk_RolledOnceAndPreserved(bool a, bool b, bool same, double roll, bool abnormal)
    {
        var config = CreateConfig();
        config.AbnormalSeedChance = 0.8;
        var service = new GeneticsService(config, new ScriptedRandom(roll));
        var editor = new GeneEditingService(service);
        var first = service.ExtractGamete(service.CreateInitialGenome("O123"));
        var second = service.ExtractGamete(service.CreateInitialGenome(same ? "O123" : "O124"));
        if (a) Assert.True(editor.TryRemoveSourceRestriction(first));
        if (b) Assert.True(editor.TryRemoveSourceRestriction(second));
        Assert.True(service.TryCombineGametes(first, second, out var seed));
        Assert.Equal(abnormal, seed.IsAbnormalSeed);
        Assert.Equal(!abnormal, service.CanSeedGerminate(seed));
        Assert.Equal(!abnormal, service.CanSeedGerminate(seed.Clone()));
    }

    [Fact]
    public void ZeroPloidy_IsEmptyAndRepairable()
    {
        var config = CreateConfig();
        config.AbnormalSegregationChance = 1;
        var service = new GeneticsService(config, new ScriptedRandom(0));
        var mother = service.CreateInitialGenome("O123");
        var empty = service.ExtractGamete(mother);
        Assert.Equal(0, empty.Ploidy);
        Assert.Empty(empty.Genes);
        Assert.True(service.ValidateGameteStructure(empty));
        Assert.False(service.ValidateGamete(empty));
        var donor = service.ExtractGametesSegregation(mother)[0];
        Assert.True(new GeneEditingService(service).TryApplyEdit(empty, 1, donor.Genes));
        Assert.True(service.ValidateGamete(empty));
    }

    private static GeneticsService CreateService()
    {
        return new GeneticsService(CreateConfig(), new System.Random(12345));
    }

    private static GenomeData CreateGenomeWithPloidy(
        GeneticsService service,
        string cropId,
        int ploidy)
    {
        GenomeData original = service.CreateInitialGenome(cropId);
        var genome = new GenomeData
        {
            SchemaId = original.SchemaId,
            SourceId = original.SourceId,
            Ploidy = ploidy
        };

        foreach (var entry in original.Genes)
        {
            var alleles = Enumerable.Range(0, ploidy)
                .Select(index => entry.Value.Alleles[index % entry.Value.Alleles.Count])
                .ToList();

            genome.Genes.Add(entry.Key, new Genotype
            {
                LocusId = entry.Key,
                Alleles = alleles
            });
        }

        return genome;
    }

    private static GeneticsConfig CreateConfig()
    {
        var growthRate = new GeneLocus
        {
            Id = "GrowthRate",
            Alleles = new List<AlleleDefinition>
            {
                new() { Id = "A", Name = "Fast", Dominance = 10 },
                new() { Id = "a", Name = "Normal", Dominance = 0 }
            },
            Mutations = new List<MutationRule>
            {
                new() { From = "A", To = "a", Chance = 0.005 },
                new() { From = "a", To = "A", Chance = 0.0001 }
            }
        };

        var yield = new GeneLocus
        {
            Id = "Yield",
            Alleles = new List<AlleleDefinition>
            {
                new() { Id = "B", Name = "High", Dominance = 10 },
                new() { Id = "b", Name = "Normal", Dominance = 0 }
            },
            Mutations = new List<MutationRule>
            {
                new() { From = "B", To = "b", Chance = 0.005 },
                new() { From = "b", To = "B", Chance = 0.0001 }
            }
        };

        return new GeneticsConfig
        {
            Global = new GenomeDefinition
            {
                Ploidy = 2,
                Genes = new Dictionary<string, List<string>>
                {
                    ["GrowthRate"] = new() { "A", "a" },
                    ["Yield"] = new() { "B", "B" }
                }
            },
            Crops = new Dictionary<string, GenomeDefinition>
            {
                ["O123"] = new()
                {
                    Name = "Strawberry",
                    Ploidy = 2,
                    Genes = new Dictionary<string, List<string>>
                    {
                        ["GrowthRate"] = new() { "A", "a" },
                        ["Yield"] = new() { "B", "B" }
                    }
                },
                ["O124"] = new()
                {
                    Name = "Parsnip",
                    Ploidy = 2,
                    Genes = new Dictionary<string, List<string>>
                    {
                        ["GrowthRate"] = new() { "a", "a" },
                        ["Yield"] = new() { "B", "b" }
                    }
                }
            },
            Loci = new Dictionary<string, GeneLocus>
            {
                ["GrowthRate"] = growthRate,
                ["Yield"] = yield
            }
        };
    }
}
