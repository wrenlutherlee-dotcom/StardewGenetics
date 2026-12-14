using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class GameteFusionTests
{
    [Fact]
    public void SourceExemptionDoesNotTransferToChild()
    {
        var registry = new DefinitionRegistry();
        var id = new SchemaReference("Pack.Schema",1);
        Assert.Empty(registry.RegisterSchema(new GenomeSchema(id,new[] { new ChromosomeSpec(1,100) },
            new[] { new LocusSpec("Color",1,10,new[] { new AlleleSpec("A",1),new AlleleSpec("a",0) }) })));
        foreach (string species in new[] { "Pack.First","Pack.Second" })
            Assert.Empty(registry.RegisterSpecies(new SpeciesDefinition(species,id,2,
                new Dictionary<string,IReadOnlyList<string>> { ["Color"] = new[] { "A","a" } })));
        GeneticRecord Make(string species,string allele) => new(1,new GeneticMaterial(
            new GeneticIdentity(species,id),GeneticMaterialKind.Gamete,1,
            new Dictionary<int,int> { [1] = 1 },
            new Dictionary<string,IReadOnlyList<string>> { ["Color"] = new[] { allele } }));
        var permissions = new GametePermissions();
        var fusion = new GameteFusion(registry,permissions);
        var a = Make("Pack.First","A");
        var b = Make("Pack.Second","a");
        Assert.Equal(FusionStatus.IncompatibleSpecies,fusion.Combine(a,b).Status);
        b = permissions.Set(b,GametePermissions.IgnoreSpeciesRestriction,true,"Pack.Unrestrict");
        var result = fusion.Combine(a,b);
        Assert.Equal(FusionStatus.Formed,result.Status);
        Assert.Equal("Pack.First",result.Offspring!.Material.Identity.SpeciesId);
        Assert.Equal(new[] { "A","a" },result.Offspring.Material.Genes["Color"].ToArray());
        Assert.Empty(result.Offspring.Annotations.Permissions);
        a = permissions.Set(a,GametePermissions.IgnoreSpeciesRestriction,true,"Pack.Unrestrict");
        Assert.Equal(FusionStatus.UnresolvedOffspring,fusion.Combine(a,b).Status);
        Assert.Equal(FusionStatus.Formed,fusion.Combine(a,b,(_,_) => "Pack.Second").Status);
        var bad = b with { Material = b.Material with { Genes = new Dictionary<string,IReadOnlyList<string>> { ["Color"] = new[] { "a","a" } } } };
        Assert.Equal(FusionStatus.IncompatibleCopies,fusion.Combine(a,bad,(_,_) => "Pack.Second").Status);
    }
}
