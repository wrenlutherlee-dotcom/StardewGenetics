using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class SegregationOperationTests
{
    [Fact]
    public void CompleteRecipeConsumesIndividualAndTwoCarriers()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        var genes=new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}};
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,genes)));
        var parent=new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity("Pack.Plant",id),
            GeneticMaterialKind.Individual,2,new Dictionary<int,int>{[1]=2},genes));
        var ops=new OperationRegistry(defs);
        Assert.True(SegregationOperations.Register(ops,new ChromosomeSegregation(defs),new Random(1)));
        var recipes=new OperationRecipes(ops);
        Assert.True(recipes.Register(new("Pack.Separate",SegregationOperations.Complete,
            new[]{new GeneticInputRequirement(GeneticMaterialKind.Individual,true)},
            new[]{new ResourceRequirement("Pack.Carrier",2)},2)));
        var result=recipes.Prepare("Pack.Separate",new[]{parent},new Dictionary<string,int>{["Pack.Carrier"]=2});
        Assert.True(result.Success);
        Assert.Equal(2,result.Operation!.Products.Count);
        Assert.Equal(2,result.Operation.Products.Sum(p=>p.Material.Ploidy));
        Assert.Equal(0,Assert.Single(result.ConsumedInputs!));
        Assert.Equal(2,Assert.Single(result.ConsumedResources!).Quantity);
    }
}
