using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class A5GenomeValidationTests
{
    private static SchemaReference SchemaId => new("A5.Schema", 1);

    private static GenomeSchema Schema() => new(SchemaId,
        new[] { new ChromosomeSpec(1, 100), new ChromosomeSpec(2, 100) },
        new[]
        {
            new LocusSpec("LocusA", 1, 10, new[] { new AlleleSpec("A", 1), new AlleleSpec("a", 0) }),
            new LocusSpec("LocusB", 2, 10, new[] { new AlleleSpec("B", 1), new AlleleSpec("b", 0) })
        });

    private static DefinitionRegistry Registry()
    {
        var registry = new DefinitionRegistry();
        Assert.Empty(registry.RegisterSchema(Schema()));
        return registry;
    }

    [Fact]
    public void SchemaRejectsAddressConflictAndRegistryKeepsDefinitionsUnchanged()
    {
        var registry = new DefinitionRegistry();
        var conflicting = Schema() with
        {
            Loci = new[]
            {
                new LocusSpec("LocusA", 1, 10, new[] { new AlleleSpec("A", 1) }),
                new LocusSpec("LocusB", 1, 10, new[] { new AlleleSpec("B", 1) })
            }
        };
        Assert.Contains(DefinitionError.DuplicateLocusAddress, registry.RegisterSchema(conflicting));
        Assert.False(registry.TryGetSchema(SchemaId, out _));
        Assert.Empty(registry.RegisterSchema(Schema()));
        Assert.Equal(new[] { 1, 2 }, Assert.Single(registry.ExportSchemas()).Chromosomes.Select(c => c.Number));
    }

    [Fact]
    public void SpeciesTemplateRejectsWhitespaceKeysWithoutThrowing()
    {
        var registry = Registry();
        var invalidGenes = new Dictionary<string, IReadOnlyList<string>> { [" "] = new[] { "A", "A" } };
        Assert.Contains(DefinitionError.InvalidTemplate,
            registry.RegisterSpecies(new SpeciesDefinition("A5.Invalid", SchemaId, 2, invalidGenes)));
        var validGenes = new Dictionary<string, IReadOnlyList<string>>
        {
            ["LocusA"] = new[] { "A", "a" },
            ["LocusB"] = new[] { "B", "b" }
        };
        var invalidPopulation = new[]
        {
            new InitialPopulationEntry(1, new Dictionary<string, IReadOnlyList<string>>
            {
                [" "] = new[] { "A", "A" },
                ["LocusB"] = new[] { "B", "B" }
            })
        };
        Assert.Contains(DefinitionError.InvalidTemplate,
            registry.RegisterSpecies(new SpeciesDefinition("A5.Population", SchemaId, 2, validGenes)
            {
                InitialPopulation = invalidPopulation
            }));
        Assert.False(registry.TryGetSpecies("A5.Invalid", out _));
        Assert.False(registry.TryGetSpecies("A5.Population", out _));
    }

    [Fact]
    public void GametePloidyMustMatchGeneticContent()
    {
        var registry = Registry();
        Assert.Empty(registry.RegisterSpecies(new SpeciesDefinition("A5.Plant", SchemaId, 2,
            new Dictionary<string, IReadOnlyList<string>>
            {
                ["LocusA"] = new[] { "A", "a" },
                ["LocusB"] = new[] { "B", "b" }
            })));
        var identity = new GeneticIdentity("A5.Plant", SchemaId);
        var validation = new MaterialValidation(registry);

        var zeroWithGenes = new GeneticRecord(1, new GeneticMaterial(identity,
            GeneticMaterialKind.Gamete, 0, new Dictionary<int, int>(),
            new Dictionary<string, IReadOnlyList<string>> { ["LocusA"] = new[] { "A" } }));
        Assert.Contains(MaterialError.InvalidPloidy, validation.Validate(zeroWithGenes));

        var genesWithZero = new GeneticRecord(1, new GeneticMaterial(identity,
            GeneticMaterialKind.Gamete, 2, new Dictionary<int, int> { [1] = 2, [2] = 2 },
            new Dictionary<string, IReadOnlyList<string>>()));
        Assert.Contains(MaterialError.InvalidPloidy, validation.Validate(genesWithZero));

        var emptyGamete = new GeneticRecord(1, new GeneticMaterial(identity,
            GeneticMaterialKind.Gamete, 0, new Dictionary<int, int>(),
            new Dictionary<string, IReadOnlyList<string>>()));
        Assert.Empty(validation.Validate(emptyGamete));
    }

    [Fact]
    public void DeletingAllLociProducesValidZeroPloidyGamete()
    {
        var registry = Registry();
        Assert.Empty(registry.RegisterSpecies(new SpeciesDefinition("A5.Plant", SchemaId, 2,
            new Dictionary<string, IReadOnlyList<string>>
            {
                ["LocusA"] = new[] { "A", "a" },
                ["LocusB"] = new[] { "B", "b" }
            })));
        var identity = new GeneticIdentity("A5.Plant", SchemaId);
        var source = new GeneticRecord(1, new GeneticMaterial(identity,
            GeneticMaterialKind.Gamete, 2, new Dictionary<int, int> { [1] = 2, [2] = 2 },
            new Dictionary<string, IReadOnlyList<string>>
            {
                ["LocusA"] = new[] { "A", "a" },
                ["LocusB"] = new[] { "B", "b" }
            }));
        var permissions = new GametePermissions();
        var registryOps = new OperationRegistry(registry);
        new SparseLocusEditing(registry, permissions).Register(registryOps);
        var deleteA0 = RegistryOps(registryOps, source, "LocusA", "0");
        var deleteA1 = RegistryOps(registryOps, deleteA0, "LocusA", "1");
        var deleteB0 = RegistryOps(registryOps, deleteA1, "LocusB", "0");
        var final = RegistryOps(registryOps, deleteB0, "LocusB", "1");
        Assert.Equal(0, final.Material.Ploidy);
        Assert.Empty(final.Material.Genes);
        Assert.Empty(final.Material.Chromosomes);
        Assert.Empty(final.Material.CopyIndices);
        Assert.Empty(new MaterialValidation(registry).Validate(final));
    }

    private static GeneticRecord RegistryOps(OperationRegistry registry, GeneticRecord source,
        string locus, string index)
    {
        var result = registry.Execute(new(SparseLocusEditing.Delete, new[] { source },
            new Dictionary<string, string> { ["locus"] = locus, ["index"] = index }));
        Assert.True(result.Success, result.Error);
        return Assert.Single(result.Products);
    }

    [Fact]
    public void SnapshotSerializationIsStableAcrossDictionaryOrder()
    {
        var registry = Registry();
        Assert.Empty(registry.RegisterSpecies(new SpeciesDefinition("A5.Plant", SchemaId, 2,
            new Dictionary<string, IReadOnlyList<string>>
            {
                ["LocusA"] = new[] { "A", "a" },
                ["LocusB"] = new[] { "B", "b" }
            })));
        var identity = new GeneticIdentity("A5.Plant", SchemaId);
        GeneticRecord Make(bool reverse)
        {
            var genes = new Dictionary<string, IReadOnlyList<string>>
            {
                ["LocusA"] = new[] { "A", "a" },
                ["LocusB"] = new[] { "B", "b" }
            };
            var chromosomes = new Dictionary<int, int> { [1] = 2, [2] = 2 };
            if (reverse)
            {
                genes = genes.Reverse().ToDictionary(p => p.Key, p => p.Value);
                chromosomes = chromosomes.Reverse().ToDictionary(p => p.Key, p => p.Value);
            }
            return new GeneticRecord(1, new GeneticMaterial(identity,
                GeneticMaterialKind.Individual, 2, chromosomes, genes));
        }
        string Encode(bool reverse)
        {
            var state = CoreSaveState.Create(registry, "save");
            state.Lifecycle.Track(Make(reverse), "material", 1, new GeneticTime("game", 1), "created");
            return CoreSaveCodec.Encode(state.Export(1));
        }
        Assert.Equal(Encode(false), Encode(true));
    }
}
