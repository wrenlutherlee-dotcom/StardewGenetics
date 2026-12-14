using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;

namespace StardewGenetics.Tests;

public sealed class LifecyclePersistenceTests
{
    [Fact]
    public void RestorePreservesHistoryAndRejectsDuplicateEvents()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        var source=new LifecycleService(defs);
        var time=new GeneticTime("game",1);
        source.Track(new InitialMaterialFactory(defs).Create("Pack.Plant"),"m",1,time,"e1");
        Assert.True(source.ChangeState("m","core.sold",time,"e2","sale"));
        var snapshot=source.Export();
        var target=new LifecycleService(defs);
        Assert.False(target.Restore(snapshot with {Sequence=99}));
        Assert.Null(target.Find("m"));
        Assert.True(target.Restore(snapshot));
        Assert.Equal("core.sold",target.Find("m")!.State);
        Assert.False(target.ChangeState("m","core.active",time,"e2","return"));
        Assert.True(target.ChangeState("m","core.destroyed",time,"e3","trash"));
        Assert.Equal(3L,target.History("m").Last().Sequence);
        Assert.False(target.Restore(snapshot));
    }
}
