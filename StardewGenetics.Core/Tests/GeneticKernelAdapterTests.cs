using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class GeneticKernelAdapterTests
{
    [Fact]
    public void RegisteredDiploidProducesGameteAndIndependentClone()
    {
        var registry = new DefinitionRegistry();
        var id = new SchemaReference("Pack.Schema", 1);
        Assert.Empty(registry.RegisterSchema(new GenomeSchema(id, new[] { new ChromosomeSpec(1, 100) },
            new[] { new LocusSpec("Color", 1, 10, new[] { new AlleleSpec("A", 1), new AlleleSpec("a", 0) }) })));
        Assert.Empty(registry.RegisterSpecies(new SpeciesDefinition("Pack.Plant", id, 2,
            new Dictionary<string,IReadOnlyList<string>> { ["Color"] = new[] { "A", "a" } })));
        var kernel = new GeneticKernelAdapter(registry, "Pack.Plant", new Random(42));
        var parent = kernel.CreateInitial();
        var gamete = kernel.Extract(parent);
        Assert.Equal(GeneticMaterialKind.Gamete, gamete.Material.Kind);
        Assert.Equal(1, gamete.Material.Ploidy);
        Assert.Contains(Assert.Single(gamete.Material.Genes["Color"]), new[] { "A", "a" });
        Assert.Empty(new MaterialValidation(registry).Validate(gamete));
        var clone = kernel.CloneGeneticContent(parent);
        Assert.Equal(parent.Material.Genes["Color"].ToArray(), clone.Material.Genes["Color"].ToArray());
        Assert.NotSame(parent.Material.Genes, clone.Material.Genes);
    }
}
