using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Lineage;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Runtime;
namespace StardewGenetics.Tests;
public sealed class ResourceLineageAuthorizationTests
{
    [Fact]
    public void RelatedLineageIdsRequireAuthorization()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var save=core.CreateSave("save");
        var template=core.InitialMaterials.Create("pack.plant");
        var parent=save.Lineage.Found(template,"parent","family");
        var child=save.Lineage.Descend(template,"child","clone",LineageOperation.Clonal,new[]{parent});
        save.Lifecycle.Track(child,"plant",1,new GeneticTime("game",1),"created");
        var api=new ResourceSession(save,(owner,kind,id)=>kind!="lineage"||owner=="all"||id!="parent"&&owner!="none");
        Assert.Throws<UnauthorizedAccessException>(()=>api.ForOwner("limited").FindLineage("child"));
        Assert.Throws<UnauthorizedAccessException>(()=>api.ForOwner("limited").GetAncestors("child"));
        Assert.Throws<UnauthorizedAccessException>(()=>api.ForOwner("none").FindMaterial("plant"));
        Assert.Equal("parent",Assert.Single(api.ForOwner("all").FindLineage("child")!.Parents));
        Assert.NotNull(api.ForOwner("all").FindMaterial("plant"));
    }
}
