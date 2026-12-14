using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class SparseLocusEditingTests
{
    [Fact]
    public void DeleteAndFillPreserveHomologPositions()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                  new LocusSpec("M",1,20,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)})})));
        var genes=new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","a"},["M"]=new[]{"B","b"}};
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,genes)));
        var source=new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity("Pack.Plant",id),
            GeneticMaterialKind.Gamete,2,new Dictionary<int,int>{[1]=2},genes));
        var permissions=new GametePermissions();
        var ops=new OperationRegistry(defs);
        new SparseLocusEditing(defs,permissions).Register(ops);
        var p=new Dictionary<string,string>{["locus"]="L",["index"]="0"};
        var deletion=ops.Execute(new(SparseLocusEditing.Delete,new[]{source},p));
        Assert.True(deletion.Success);
        var remaining=Assert.Single(deletion.Products);
        Assert.Equal(1,Assert.Single(remaining.Material.CopyIndices["L"]));
        Assert.Equal("a",Assert.Single(remaining.Material.Genes["L"]));
        Assert.Equal(new[]{"B","b"},remaining.Material.Genes["M"].ToArray());
        var cut=ops.Execute(new(SparseLocusEditing.Cut,new[]{source},p));
        Assert.True(cut.Success);
        var donor=permissions.Set(Assert.Single(cut.Products),GametePermissions.IgnoreSpeciesRestriction,true,"test");
        p["donorIndex"]="0";
        var filled=ops.Execute(new(SparseLocusEditing.Insert,new[]{remaining,donor},p));
        Assert.True(filled.Success);
        var restored=Assert.Single(filled.Products);
        Assert.Equal(new[]{"A","a"},restored.Material.Genes["L"].ToArray());
        Assert.Empty(restored.Material.CopyIndices);
        Assert.False(ops.Execute(new(SparseLocusEditing.Insert,new[]{restored,donor},p)).Success);
        Assert.Equal(new[]{"A","a"},source.Material.Genes["L"].ToArray());
    }
}
