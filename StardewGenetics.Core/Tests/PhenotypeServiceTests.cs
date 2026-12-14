using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;

namespace StardewGenetics.Tests;

public sealed class PhenotypeServiceTests
{
    [Fact]
    public void AggregatesBeforeInteractionAndFinalClamp()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        var conditions=new TraitExpression(defs);
        var dosage=new DosageTraits(defs);
        var interactions=new GeneInteractions(defs);
        Assert.True(conditions.Register(new("one",id,"effect",Array.Empty<AlleleCondition>(),0,2)));
        Assert.True(conditions.Register(new("two",id,"effect",Array.Empty<AlleleCondition>(),0,3)));
        Assert.True(dosage.Register(new("three",id,"L","effect",AlleleExpressionMode.Dosage,
            DosageBasis.ChromosomeCopies,new Dictionary<string,double>{["A"]=1})));
        Assert.True(interactions.Register(new("multiply",id,"phenotype","effect",Array.Empty<AlleleCondition>(),
            Array.Empty<PhaseCondition>(),InteractionAction.Multiply,2)));
        var service=new PhenotypeService(defs,conditions,dosage,interactions);
        Assert.True(service.Register(new("effect",EffectAggregation.Sum,Maximum:10)));
        var result=Assert.Single(service.Evaluate(new InitialMaterialFactory(defs).Create("Pack.Plant")));
        Assert.Equal(10d,result.NumericValue);
        Assert.Equal(3,result.Contributors.Count);
        Assert.Equal("multiply",Assert.Single(result.Interactions));
    }
}
