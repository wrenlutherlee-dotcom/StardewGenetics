using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Materials;

namespace StardewGenetics.Tests;

public sealed class MaterialMergeTests
{
    [Fact]
    public void WholeHomologPermutationIsEquivalentButPhaseChangeIsNot()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        var alleles=new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)};
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,alleles),new LocusSpec("M",1,20,alleles)})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","a"},["M"]=new[]{"A","a"}})));
        var a=new InitialMaterialFactory(defs).Create("Pack.Plant") with {MaterialId="a",Lineage=new("f1",null,null,LineageStatus.Unknown)};
        var b=a with {MaterialId="b",Lineage=new("f2",null,null,LineageStatus.Unknown),
            Material=a.Material with {Genes=new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"a","A"},["M"]=new[]{"a","A"}}}};
        var c=b with {Material=b.Material with {Genes=new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"a","A"},["M"]=new[]{"A","a"}}}};
        var eq=new GeneticEquivalence(defs);
        Assert.True(eq.Equivalent(a,b));
        Assert.False(eq.Equivalent(a,c));
        var merge=new MaterialMergeService(defs);
        Assert.False(merge.Prepare(a,b,MergePolicy.SameLineage).Allowed);
        var result=merge.Prepare(a,b,MergePolicy.SameGenotype,"mixed");
        Assert.True(result.Allowed);
        Assert.Equal(LineageStatus.Mixed,result.Material!.Lineage!.Status);
        Assert.Null(result.Material.Lineage.Generation);
        Assert.Null(result.Material.MaterialId);
    }
}
