using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Materials;
namespace StardewGenetics.Tests;
public sealed class BatchLifecycleTests
{
    [Fact]
    public void SplitMergeConsumePreservesQuantityAndRestores()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var save=core.CreateSave("save");
        var time=new GeneticTime("game",1);
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"a",10,time,"e0",HistoryLevel.Off);
        Assert.NotNull(save.Lifecycle.SplitBatch("a","b",3,time,"e1","e2"));
        Assert.Equal(7,save.Lifecycle.Find("a")!.Quantity);
        Assert.Equal(3,save.Lifecycle.Find("b")!.Quantity);
        Assert.NotNull(save.Lifecycle.MergeBatches("a","b","c",core.Merge,MergePolicy.SameGenotype,time,"e3","e4","e5"));
        Assert.Equal("core.consumed",save.Lifecycle.Find("a")!.State);
        Assert.Equal(10,save.Lifecycle.Find("c")!.Quantity);
        Assert.True(save.Lifecycle.ConsumeBatch("c",4,time,"e6"));
        Assert.Equal(6,save.Lifecycle.Find("c")!.Quantity);
        Assert.True(core.TryRestoreSave("save",save.Export(1),out var restored));
        Assert.Equal(6,restored!.Lifecycle.Find("c")!.Quantity);
        Assert.Empty(restored.Lifecycle.History("c"));
        Assert.Equal(BatchOriginKind.Merge,restored.Lifecycle.FindBatchOrigin("c")!.Kind);
        Assert.Equal(3,restored.Lifecycle.FindBatchOrigin("b")!.Sources.Single().Quantity);
    }

    [Fact]
    public void PartialMergeRetainsSourceIdentityAndRecordsActualContribution()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var save=core.CreateSave("save");
        var time=new GeneticTime("game",1);
        var record=core.InitialMaterials.Create("pack.plant");
        save.Lifecycle.Track(record,"source",10,time,"e0");
        save.Lifecycle.Track(record,"target",8,time,"e1");
        var before=save.Lifecycle.Find("source")!;
        Assert.Null(save.Lifecycle.MergeBatches("source","target","merged",0,core.Merge,
            MergePolicy.SameGenotype,time,"e2","e3","e4"));
        Assert.Null(save.Lifecycle.MergeBatches("source","target","merged",11,core.Merge,
            MergePolicy.SameGenotype,time,"e2","e3","e4"));
        Assert.Equal(10,save.Lifecycle.Find("source")!.Quantity);
        Assert.Equal(8,save.Lifecycle.Find("target")!.Quantity);
        Assert.NotNull(save.Lifecycle.MergeBatches("source","target","merged",2,core.Merge,
            MergePolicy.SameGenotype,time,"e2","e3","e4"));
        var remaining=save.Lifecycle.Find("source")!;
        Assert.Equal("source",remaining.Record.MaterialId);
        Assert.Equal(before.Record.Lineage,remaining.Record.Lineage);
        Assert.Equal("core.active",remaining.State);
        Assert.Equal(8,remaining.Quantity);
        Assert.Equal("core.consumed",save.Lifecycle.Find("target")!.State);
        Assert.Equal(10,save.Lifecycle.Find("merged")!.Quantity);
        Assert.True(core.TryRestoreSave("save",save.Export(1),out var restored));
        Assert.Equal(8,restored!.Lifecycle.Find("source")!.Quantity);
        Assert.Equal(2,restored.Lifecycle.FindBatchOrigin("merged")!.Sources.Single(x=>x.MaterialId=="source").Quantity);
        Assert.Equal(8,restored.Lifecycle.FindBatchOrigin("merged")!.Sources.Single(x=>x.MaterialId=="target").Quantity);
        Assert.Equal(18,restored.Lifecycle.Find("source")!.Quantity+restored.Lifecycle.Find("merged")!.Quantity);
    }
}
