using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;

namespace StardewGenetics.Tests;

public sealed class GeneticHistoryTests
{
    [Fact]
    public void GeneticChangeRetainsIdentityAndSnapshots()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        var service=new LifecycleService(defs);
        var time=new GeneticTime("game",1);
        var original=service.Track(new InitialMaterialFactory(defs).Create("Pack.Plant"),"m",1,time,"e1");
        var genes=new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","a"}};
        var changed=original with {Material=original.Material with {Genes=genes}};
        Assert.True(service.ChangeGenetics("m",changed,time,"e2","mutation"));
        genes["L"]=new[]{"a","a"};
        var entry=Assert.Single(service.GeneticHistory("m"));
        Assert.Equal(new[]{"A","A"},entry.Before.Material.Genes["L"]);
        Assert.Equal(new[]{"A","a"},entry.After.Material.Genes["L"]);
        Assert.Equal("m",entry.After.MaterialId);
        Assert.Equal(2L,entry.Sequence);
        Assert.False(service.ChangeGenetics("m",entry.After,time,"e3","noop"));
        Assert.True(service.ChangeState("m","core.destroyed",time,"e4","trash"));
        Assert.False(service.ChangeGenetics("m",original,time,"e5","mutation"));
        Assert.Single(service.GeneticHistory("m"));
    }
}
