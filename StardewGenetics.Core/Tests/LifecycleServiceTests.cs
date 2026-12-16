using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Lineage;

namespace StardewGenetics.Tests;

public sealed class LifecycleServiceTests
{
    [Fact]
    public void DisposalPreservesAncestryAndSameTickOrder()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        var lineage=new LineageService(defs);
        var founder=new InitialMaterialFactory(defs).CreateFounder("Pack.Plant",lineage,"node","family");
        var service=new LifecycleService(defs);
        var time=new GeneticTime("game",100);
        var material=service.Track(founder,"material",1,time,"e1",HistoryLevel.Standard);
        Assert.True(service.ChangeState("material","core.stored",time,"e2","store"));
        Assert.True(service.ChangeState("material","core.sold",time,"e3","sell"));
        Assert.True(service.ChangeState("material","core.active",time,"e4","buyback"));
        Assert.True(service.ChangeState("material","core.destroyed",time,"e5","trash"));
        Assert.False(service.ChangeState("material","core.active",time,"e6","restore"));
        Assert.Equal(new long[]{1,2,3,4,5},service.History("material").Select(e=>e.Sequence).ToArray());
        Assert.Equal(founder.Lineage,service.Find("material")!.Record.Lineage);
        Assert.Equal("material",material.MaterialId);
        Assert.Single(lineage.Export().Nodes);
        service.Track(founder,"living",1,time,"e7");
        Assert.True(service.RecordDeath("living",time,"e8","season"));
        Assert.False(service.RecordDeath("living",time,"e9","season"));
        var dead=service.Find("living")!;
        Assert.Equal(BiologicalStatus.Dead,dead.BiologicalStatus);
        Assert.Equal("core.active",dead.State);
        Assert.Equal(1,dead.Quantity);
        Assert.Equal("living",dead.Record.MaterialId);
        Assert.Null(service.SplitBatch("living","split",1,time,"e10","e11"));
        var restored=new LifecycleService(defs);
        Assert.True(restored.Restore(service.Export()));
        Assert.Equal(BiologicalStatus.Dead,restored.Find("living")!.BiologicalStatus);
        Assert.True(restored.ChangeState("living","core.dead",time,"e12","remove"));
        Assert.Equal(BiologicalStatus.Dead,restored.Find("living")!.BiologicalStatus);
    }
}
