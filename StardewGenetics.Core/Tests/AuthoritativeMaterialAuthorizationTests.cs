using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Runtime;
namespace StardewGenetics.Tests;
public sealed class AuthoritativeMaterialAuthorizationTests
{
    [Fact]
    public void RequiresCurrentExactRecordAndOwnership()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0),new AlleleSpec("A",1)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var save=core.CreateSave("save");
        var source=core.InitialMaterials.Create("pack.plant");
        var tracked=save.Lifecycle.Track(source,"plant",1,new GeneticTime("game",1),"create");
        var auth=new AuthoritativeMaterialAuthorization(()=>save,(owner,_)=>owner=="alice");
        Assert.True(auth.Authorize("alice",tracked));
        Assert.False(auth.Authorize("bob",tracked));
        Assert.False(auth.Authorize("alice",source));
        Assert.False(auth.Authorize("alice",tracked with {MaterialId="missing"}));
        Assert.False(auth.Authorize("alice",tracked with {Material=tracked.Material with {
            Genes=new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"A","A"}}}}));
        Assert.True(save.Lifecycle.ChangeState("plant","core.sold",new GeneticTime("game",2),"sale","sell"));
        Assert.False(auth.Authorize("alice",tracked));
    }
}
