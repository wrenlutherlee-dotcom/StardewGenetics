using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class CarrierRecipeTests
{
    [Fact]
    public void EmptyCarrierAndCopyRecipeKeepSourceAndDeclareCost()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("Color",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","A"}})));
        var record=new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity("Pack.Plant",id),
            GeneticMaterialKind.Gamete,1,new Dictionary<int,int>{[1]=1},
            new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A"}}));
        var carriers=new CarrierService(defs);
        Assert.True(carriers.Register(new("Pack.Carrier",2,new[]{GeneticMaterialKind.Gamete})));
        var empty=new GeneticCarrier("c1","Pack.Carrier");
        Assert.True(carriers.IsValid(empty));
        Assert.True(carriers.TryLoad(empty,record,out var loaded));
        Assert.Null(empty.Content);
        Assert.True(carriers.TryTransfer(loaded,new("c2","Pack.Carrier"),out var cleared,out var target));
        Assert.Null(cleared.Content);
        Assert.NotNull(target.Content);
        var ops=new OperationRegistry(defs);
        BasicOperations.Register(ops,new GametePermissions());
        var recipes=new OperationRecipes(ops);
        Assert.True(recipes.Register(new("Pack.Copy",BasicOperations.Copy,
            new[]{new GeneticInputRequirement(GeneticMaterialKind.Gamete,false)},
            new[]{new ResourceRequirement("Pack.EmptyCarrier",1)},1)));
        Assert.False(recipes.Prepare("Pack.Copy",new[]{record},new Dictionary<string,int>()).Success);
        var stock=new Dictionary<string,int>{["Pack.EmptyCarrier"]=1};
        var result=recipes.Prepare("Pack.Copy",new[]{record},stock);
        Assert.True(result.Success);
        Assert.Empty(result.ConsumedInputs!);
        Assert.Single(result.ConsumedResources!);
        Assert.Equal(1,stock["Pack.EmptyCarrier"]);
    }
}
