using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class SparseFusionTests
{
    [Fact]
    public void MissingCopyRemainsMissingAfterFusion()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)}),
                  new LocusSpec("M",1,20,new[]{new AlleleSpec("B",1)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"},["M"]=new[]{"B","B"}})));
        GeneticRecord Gamete(bool missing)=>new(1,new GeneticMaterial(new GeneticIdentity("Pack.Plant",id),
            GeneticMaterialKind.Gamete,1,new Dictionary<int,int>{[1]=1},
            missing?new Dictionary<string,IReadOnlyList<string>>{["M"]=new[]{"B"}}:
                new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A"},["M"]=new[]{"B"}}));
        var fusion=new GameteFusion(defs,new GametePermissions());
        Assert.Equal(FusionStatus.IncompatibleCopies,fusion.Combine(Gamete(true),Gamete(false)).Status);
        var result=fusion.Combine(Gamete(true),Gamete(false),policy:new(AllowSparseOffspring:true));
        Assert.Equal(FusionStatus.Formed,result.Status);
        var child=result.Offspring!;
        Assert.Equal(new[]{1},child.Material.CopyIndices["L"].ToArray());
        Assert.Equal(2,child.Material.Ploidy);
        Assert.Contains(new StructureAssessment(defs).Evaluate(child).Issues,i=>i.Type=="locus_copy_missing");
        Assert.Throws<ArgumentException>(()=>new ChromosomeSegregation(defs).Split(child,new(SegregationMode.SingleGamete),new Random(1)));
    }
}
