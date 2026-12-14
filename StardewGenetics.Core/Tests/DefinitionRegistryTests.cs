using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Tests;

public sealed class DefinitionRegistryTests
{
    private static readonly SchemaReference Id = new("Example.Genome", 1);
    private static GenomeSchema Schema() => new(Id, new[] { new ChromosomeSpec(1, 100) },
        new[] { new LocusSpec("Color", 1, 10, new[] { new AlleleSpec("A", 1), new AlleleSpec("a", 0) }) });
    private static SpeciesDefinition Species(string id) => new(id, Id, 2,
        new Dictionary<string,IReadOnlyList<string>> { ["Color"] = new[] { "A", "a" } });

    [Fact]
    public void MultipleSpeciesCanShareOneSchema()
    {
        var registry = new DefinitionRegistry();
        Assert.Empty(registry.RegisterSchema(Schema()));
        Assert.Empty(registry.RegisterSpecies(Species("Pack.One")));
        Assert.Empty(registry.RegisterSpecies(Species("Other.Two")));
        Assert.Contains(DefinitionError.DuplicateIdentity, registry.RegisterSpecies(Species("Pack.One")));
    }

    [Fact]
    public void InvalidReferencesDoNotRegister()
    {
        var registry = new DefinitionRegistry();
        Assert.Contains(DefinitionError.MissingSchema, registry.RegisterSpecies(Species("Pack.One")));
        Assert.Empty(registry.RegisterSchema(Schema()));
        Assert.Contains(DefinitionError.InvalidTemplate,
            registry.RegisterSpecies(Species("Pack.One") with { InitialPloidy = 3 }));
        Assert.False(registry.TryGetSpecies("Pack.One", out _));
    }

    [Fact]
    public void RegistrationSnapshotsMutableInputs()
    {
        var registry = new DefinitionRegistry();
        var alleles = new List<AlleleSpec> { new("A", 1), new("a", 0) };
        var schema = Schema() with { Loci = new[] { new LocusSpec("Color", 1, 10, alleles) } };
        Assert.Empty(registry.RegisterSchema(schema));
        alleles.Clear();
        Assert.True(registry.TryGetSchema(Id, out var stored));
        Assert.Equal(2, stored!.Loci[0].Alleles.Count);
        var copies = new List<string> { "A", "a" };
        Assert.Empty(registry.RegisterSpecies(Species("Pack.One") with
        { InitialGenes = new Dictionary<string,IReadOnlyList<string>> { ["Color"] = copies } }));
        copies.Clear();
        Assert.True(registry.TryGetSpecies("Pack.One", out var species));
        Assert.Equal(2, species!.InitialGenes["Color"].Count);
    }
}
