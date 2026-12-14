using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class ChromosomeEditingTests
{
    [Fact]
    public void CutPreservesPhaseAndInsertRestoresCopies()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L1",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                  new LocusSpec("L2",1,20,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)})})));
        var genes=new Dictionary<string,IReadOnlyList<string>>{["L1"]=new[]{"A","a"},["L2"]=new[]{"B","b"}};
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,genes)));
        var source=new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity("Pack.Plant",id),
            GeneticMaterialKind.Gamete,2,new Dictionary<int,int>{[1]=2},genes));
        var permissions=new GametePermissions();
        var ops=new OperationRegistry(defs);
        new ChromosomeEditing(defs,permissions).Register(ops);
        var p=new Dictionary<string,string>{["chromosome"]="1",["index"]="0"};
        var cut=ops.Execute(new(ChromosomeEditing.Cut,new[]{source},p));
        var deleted=ops.Execute(new(ChromosomeEditing.Delete,new[]{source},p));
        Assert.True(cut.Success); Assert.True(deleted.Success);
        var donor=Assert.Single(cut.Products);
        Assert.Equal("A",Assert.Single(donor.Material.Genes["L1"]));
        Assert.Equal("B",Assert.Single(donor.Material.Genes["L2"]));
        donor=permissions.Set(donor,GametePermissions.IgnoreSpeciesRestriction,true,"test");
        var merged=ops.Execute(new(ChromosomeEditing.Insert,new[]{Assert.Single(deleted.Products),donor}));
        Assert.True(merged.Success);
        Assert.Equal(new[]{"a","A"},Assert.Single(merged.Products).Material.Genes["L1"].ToArray());
        Assert.Equal(new[]{"b","B"},Assert.Single(merged.Products).Material.Genes["L2"].ToArray());
        Assert.Equal(2,source.Material.Ploidy);
    }
}
