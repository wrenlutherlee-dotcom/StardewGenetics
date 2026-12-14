using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Tests;

public sealed class InitialPopulationTests
{
    private static Dictionary<string,IReadOnlyList<string>> Genes(params string[] copies)
        => new() { ["A"] = copies };

    private static (DefinitionRegistry Registry, SpeciesDefinition Species) Setup()
    {
        var registry = new DefinitionRegistry();
        var schema = new SchemaReference("pack.schema",1);
        Assert.Empty(registry.RegisterSchema(new GenomeSchema(schema,
            new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0),new AlleleSpec("A",1)})})));
        return (registry,new SpeciesDefinition("pack.crop",schema,2,Genes("a","a")));
    }

    [Fact]
    public void DefaultTemplateAndConditionalSelectionRemainCompatible()
    {
        var (registry,species)=Setup();
        Assert.Empty(registry.RegisterSpecies(species));
        var factory=new InitialMaterialFactory(registry);
        Assert.Equal(new[]{"a","a"},factory.Select(species.Id,new Random(1))!.Material.Genes["A"].ToArray());
        Assert.Null(factory.Select(species.Id,new Random(1),_=>false));
    }

    [Fact]
    public void PopulationIsSnapshottedAndSelectionIsRepeatable()
    {
        var (registry,species)=Setup();
        var genes=Genes("A","a");
        var population=new[]{new InitialPopulationEntry(1,genes),new InitialPopulationEntry(9,Genes("A","A"))};
        Assert.Empty(registry.RegisterSpecies(species with {InitialPopulation=population}));
        genes["A"]=new[]{"a","a"};
        population[0]=new(100,Genes("a","a"));
        var factory=new InitialMaterialFactory(registry);
        var selected=factory.Select(species.Id,new Random(1),r=>r.Material.Genes["A"].Contains("a"));
        Assert.NotNull(selected);
        Assert.Equal(new[]{"A","a"},selected!.Material.Genes["A"].ToArray());
        Assert.Null(selected.Lineage);
        Assert.Null(selected.MaterialId);
        var first=new Random(42);
        var second=new Random(42);
        for(int i=0;i<100;i++)
            Assert.Equal(factory.Select(species.Id,first)!.Material.Genes["A"].ToArray(),
                factory.Select(species.Id,second)!.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"a","a"},factory.Create(species.Id).Material.Genes["A"].ToArray());
    }

    [Theory]
    [InlineData(0,"A","a")]
    [InlineData(-1,"A","a")]
    [InlineData(1,"X","a")]
    public void InvalidPopulationIsRejected(int weight,string first,string second)
    {
        var (registry,species)=Setup();
        Assert.Contains(DefinitionError.InvalidTemplate,registry.RegisterSpecies(species with {
            InitialPopulation=new[]{new InitialPopulationEntry(weight,Genes(first,second))}
        }));
        Assert.False(registry.TryGetSpecies(species.Id,out _));
    }

    [Fact]
    public void PopulationWeightsDoNotChangeMaterialFingerprint()
    {
        var (registry,species)=Setup();
        Assert.True(registry.TryGetSchema(species.Schema,out var schema));
        Assert.Equal(DefinitionFingerprint.Compute(schema!,species),
            DefinitionFingerprint.Compute(schema!,species with {
                InitialPopulation=new[]{new InitialPopulationEntry(5,Genes("A","A"))}
            }));
    }
}
