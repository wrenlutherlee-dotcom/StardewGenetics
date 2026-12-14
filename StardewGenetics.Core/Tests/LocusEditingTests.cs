using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class LocusEditingTests
{
    [Fact]
    public void InductionChangesOnlySelectedCopy()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})})));
        var genes=new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"a","a"}};
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,genes)));
        var source=new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity("Pack.Plant",id),
            GeneticMaterialKind.Gamete,2,new Dictionary<int,int>{[1]=2},genes));
        var mutations=new MutationService(defs);
        Assert.True(mutations.Register(new("Pack.Induce",id,"induction","L","a","A",1,Array.Empty<AlleleCondition>())));
        var ops=new OperationRegistry(defs);
        new LocusEditing(defs,mutations,new GametePermissions()).Register(ops,new Random(1));
        var result=ops.Execute(new(LocusEditing.Induce,new[]{source},
            new Dictionary<string,string>{["locus"]="L",["index"]="1",["trigger"]="induction"}));
        Assert.True(result.Success);
        Assert.Equal(new[]{"a","A"},Assert.Single(result.Products).Material.Genes["L"].ToArray());
        Assert.Equal(new[]{"a","a"},source.Material.Genes["L"].ToArray());
    }
}
