using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;

namespace StardewGenetics.Tests;

public sealed class ExpressionTests
{
    [Fact]
    public void MutationUsesOriginalCopiesAndChangesDiscreteExpression()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("Color",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}})));
        var parent=new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity("Pack.Plant",id),
            GeneticMaterialKind.Individual,2,new Dictionary<int,int>{[1]=2},
            new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}}));
        var traits=new TraitExpression(defs);
        Assert.True(traits.Register(new("Pack.Red",id,"Pack.Color",new[]{new AlleleCondition("Color","A")},1,DiscreteValue:"red")));
        Assert.True(traits.Register(new("Pack.White",id,"Pack.Color",new[]{new AlleleCondition("Color","A",0,0)},1,DiscreteValue:"white")));
        var mutation=new MutationService(defs);
        Assert.True(mutation.Register(new("Pack.Mutation",id,"maturity","Color","A","a",1,Array.Empty<AlleleCondition>())));
        Assert.Equal("red",Assert.Single(traits.Evaluate(parent)).DiscreteValue);
        var changed=mutation.Apply(parent,"maturity",new Random(1));
        Assert.Single(changed.Events);
        Assert.Equal("white",Assert.Single(traits.Evaluate(changed.Record)).DiscreteValue);
        Assert.Equal("A",parent.Material.Genes["Color"][0]);
    }
}
