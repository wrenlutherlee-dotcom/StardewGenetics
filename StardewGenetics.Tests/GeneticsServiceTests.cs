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
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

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
        Assert.Equal(1, clone.Genes["GrowthRate"].Alleles.Count);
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
        universal.Type = GameteType.Universal;
        universal.SourceId = string.Empty;

        GameteData normal = service.ExtractGamete(service.CreateInitialGenome("O124"));

        bool combined = service.TryCombineGametes(universal, normal, out GenomeData offspring);

        Assert.True(combined);
        Assert.Equal(string.Empty, offspring.SourceId);
        Assert.Equal(2, offspring.Ploidy);
        Assert.False(service.CanSeedGerminate(offspring));
    }

    [Fact]
    public void TryCombineGametes_AllowsTwoUniversalGametes()
    {
        var service = CreateService();
        GameteData first = service.ExtractGamete(service.CreateInitialGenome("O123"));
        GameteData second = service.ExtractGamete(service.CreateInitialGenome("O124"));
        first.Type = GameteType.Universal;
        second.Type = GameteType.Universal;
        first.SourceId = string.Empty;
        second.SourceId = string.Empty;

        bool combined = service.TryCombineGametes(first, second, out GenomeData offspring);

        Assert.True(combined);
        Assert.Equal(string.Empty, offspring.SourceId);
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
        changedConfig.Loci["GrowthRate"].Alleles[0].Dominance++;

        string firstId = new GeneticsService(firstConfig).SchemaId;
        string equivalentId = new GeneticsService(equivalentConfig).SchemaId;
        string changedId = new GeneticsService(changedConfig).SchemaId;

        Assert.Equal(firstId, equivalentId);
        Assert.NotEqual(firstId, changedId);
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
