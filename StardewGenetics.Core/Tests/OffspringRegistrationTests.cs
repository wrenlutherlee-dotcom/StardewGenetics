using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Lineage;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class OffspringRegistrationTests
{
    [Fact]
    public void FusionAndCloningUseSameLineageRules()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        var factory=new InitialMaterialFactory(defs);
        var lineage=new LineageService(defs);
        var a=factory.CreateFounder("Pack.Plant",lineage,"a","family");
        var gametes=new ChromosomeSegregation(defs).Split(a,new(SegregationMode.Complete),new Random(1)).Products;
        var fusion=new GameteFusion(defs,new GametePermissions()).Combine(gametes[0],gametes[1]);
        var register=new OffspringRegistration(lineage);
        var child=register.RegisterFusion(fusion,"b","fusion",gametes[0],gametes[1]);
        Assert.Equal(1,child.Lineage!.Generation);
        var clone=register.Register(new(ReproductionStatus.Formed,factory.Create("Pack.Plant")),
            "c","clone",ReproductionMode.Clonal,child);
        Assert.Equal(child.Lineage.Generation,clone.Lineage!.Generation);
        Assert.Equal("family",clone.Lineage.FamilyId);
        Assert.Throws<ArgumentException>(()=>register.RegisterFusion(fusion,"b","fusion",gametes[0],gametes[1]));
        Assert.Equal(3,lineage.Export().Nodes.Count);
    }
}
