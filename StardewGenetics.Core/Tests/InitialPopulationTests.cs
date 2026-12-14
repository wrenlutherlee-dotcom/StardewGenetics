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

    private sealed class TicketRandom : Random
    {
        private readonly long ticket;
        public TicketRandom(long ticket) => this.ticket=ticket;
        public override long NextInt64(long maxValue)
        {
            Assert.Equal(3L*(long)int.MaxValue,maxValue);
            Assert.InRange(ticket,0L,maxValue-1);
            return ticket;
        }
    }

    [Fact]
    public void WeightedBoundariesUseLongTotals()
    {
        var (registry,species)=Setup();
        Assert.Empty(registry.RegisterSpecies(species with {
            InitialPopulation=new[]{
                new InitialPopulationEntry(int.MaxValue,Genes("A","A")),
                new InitialPopulationEntry(int.MaxValue,Genes("A","a")),
                new InitialPopulationEntry(int.MaxValue,Genes("a","a"))
            }
        }));
        var factory=new InitialMaterialFactory(registry);
        Assert.Equal(new[]{"A","A"},factory.Select(species.Id,new TicketRandom(int.MaxValue-1L))!.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"A","a"},factory.Select(species.Id,new TicketRandom(int.MaxValue))!.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"a","a"},factory.Select(species.Id,new TicketRandom(3L*int.MaxValue-1))!.Material.Genes["A"].ToArray());
    }

    [Fact]
    public void PopulationWeightsChangeEffectiveRuleRevision()
    {
        string Build(int weight)
        {
            var (registry,species)=Setup();
            var core=new StardewGenetics.Core.Runtime.GeneticsCore();
            Assert.True(registry.TryGetSchema(species.Schema,out var schema));
            Assert.Empty(core.Definitions.RegisterSchema(schema));
            Assert.Empty(core.Definitions.RegisterSpecies(species with {
                InitialPopulation=new[]{new InitialPopulationEntry(weight,Genes("A","A"))}
            }));
            core.FreezeRules();
            return core.EffectiveRuleFingerprint!;
        }
        Assert.NotEqual(Build(1),Build(2));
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
