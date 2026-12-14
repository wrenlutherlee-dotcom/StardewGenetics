using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;

namespace StardewGenetics.Tests;

public sealed class GeneInteractionTests
{
    [Fact]
    public void LinkedPhaseDistinguishesCouplingAndRepulsion()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L1",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                  new LocusSpec("L2",1,20,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L1"]=new[]{"A","a"},["L2"]=new[]{"B","b"}})));
        GeneticRecord Record(string[] second)=>new(1,new GeneticMaterial(new GeneticIdentity("Pack.Plant",id),
            GeneticMaterialKind.Individual,2,new Dictionary<int,int>{[1]=2},
            new Dictionary<string,IReadOnlyList<string>>{["L1"]=new[]{"A","a"},["L2"]=second}));
        var interactions=new GeneInteractions(defs);
        Assert.True(interactions.Register(new("Pack.Linked",id,"mutation","chance",Array.Empty<AlleleCondition>(),
            new[]{new PhaseCondition(new[]{new PhaseAllele("L1","A"),new PhaseAllele("L2","B")})},
            InteractionAction.Multiply,0)));
        Assert.Equal(0d,interactions.Evaluate(Record(new[]{"B","b"}),"mutation","chance",0.5).Value);
        Assert.Equal(0.5,interactions.Evaluate(Record(new[]{"b","B"}),"mutation","chance",0.5).Value);
        var dense=Record(new[]{"B","b"});
        var sparse=dense with { Material=dense.Material with {
            Kind=GeneticMaterialKind.Gamete,
            Genes=new Dictionary<string,IReadOnlyList<string>>{["L1"]=new[]{"A"},["L2"]=new[]{"B","b"}},
            CopyIndices=new Dictionary<string,IReadOnlyList<int>>{["L1"]=new[]{1}}
        }};
        Assert.Equal(0.5,interactions.Evaluate(sparse,"mutation","chance",0.5).Value);
        sparse=sparse with { Material=sparse.Material with {
            CopyIndices=new Dictionary<string,IReadOnlyList<int>>{["L1"]=new[]{0}}
        }};
        Assert.Equal(0d,interactions.Evaluate(sparse,"mutation","chance",0.5).Value);
    }
}
