using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class OperationRegistryTests
{
    [Fact]
    public void CopyAndPermissionOperationsKeepInputUnchanged()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("Color",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","A"}})));
        var source=new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity("Pack.Plant",id),
            GeneticMaterialKind.Gamete,1,new Dictionary<int,int>{[1]=1},
            new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A"}}));
        var registry=new OperationRegistry(defs);
        var permissions=new GametePermissions();
        BasicOperations.Register(registry,permissions);
        var copy=registry.Execute(new(BasicOperations.Copy,new[]{source}));
        Assert.True(copy.Success);
        Assert.NotSame(source.Material.Genes,Assert.Single(copy.Products).Material.Genes);
        Assert.Empty(source.Annotations.Modifications);
        var unrestricted=registry.Execute(new(BasicOperations.Unrestrict,new[]{source}));
        Assert.True(unrestricted.Success);
        Assert.True(permissions.Has(Assert.Single(unrestricted.Products),GametePermissions.IgnoreSpeciesRestriction));
        Assert.False(permissions.Has(source,GametePermissions.IgnoreSpeciesRestriction));
    }
}
