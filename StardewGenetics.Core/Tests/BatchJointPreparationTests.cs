using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
namespace StardewGenetics.Tests;
public sealed class BatchJointPreparationTests
{
    [Fact]
    public void SplitCandidateMatchesInventoryWithoutCommitting()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"batch",10,new GeneticTime("game",1),"created");
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var a=new InventoryAddress("game","player","0");
        var b=new InventoryAddress("game","player","1");
        var inventory=new GeneticInventorySnapshot("game",2,new[]{new GeneticInventorySlot(a,"batch",10)});
        var service=new BatchJointPreparation(store,Restore,core.Merge);
        var intent=service.Prepare("tx","rules",0,inventory,a,b,"new",new GeneticTime("game",2),3,999);
        Assert.NotNull(intent);
        Assert.True(InventoryTransactionValidation.TryValidate(store.Read(),intent!.Core,inventory,intent.Inventory,Restore,out var projected));
        Assert.Equal(10,projected!.Slots.Sum(x=>x.Quantity));
        Assert.Equal(0L,store.Read().Revision);
        Assert.Null(store.Find("tx"));
        Assert.Null(service.Prepare("bad","rules",0,inventory,a,b,"new",new GeneticTime("game",2),3,5));
        Assert.Null(service.Prepare("stale","rules",1,inventory,a,b,"new",new GeneticTime("game",2),3,999));
    }
    [Theory]
    [InlineData(3)]
    [InlineData(10)]
    public void ConsumptionCandidateKeepsExactRemainingQuantityAndHistory(int quantity)
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var save=core.CreateSave("save");
        var time=new GeneticTime("game",1);
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"batch",10,time,"created");
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot value)=>core.TryRestoreSave("save",value,out var state)?state:null;
        var a=new InventoryAddress("game","player","0");
        var inventory=new GeneticInventorySnapshot("game",0,new[]{new GeneticInventorySlot(a,"batch",10)});
        var service=new BatchJointPreparation(store,Restore,core.Merge);
        Assert.Null(service.PrepareConsumption("invalid","rules",0,inventory,a,11,"food",time));
        Assert.Null(service.PrepareConsumption("zero","rules",0,inventory,a,0,"food",time));
        var intent=service.PrepareConsumption("use","rules",0,inventory,a,quantity,"food",time);
        Assert.NotNull(intent);
        Assert.True(InventoryTransactionValidation.TryValidate(store.Read(),intent!.Core,inventory,intent.Inventory,Restore,out var projected));
        Assert.Equal(10-quantity,projected!.Slots.Sum(s=>s.Quantity));
        Assert.True(CoreSaveCodec.TryDecode(intent.Core.CandidateJson,out var candidate));
        var material=Restore(candidate!)!.Lifecycle.Find("batch")!;
        Assert.Equal(quantity==10?"core.consumed":"core.active",material.State);
        Assert.Equal(quantity==10?10:10-quantity,material.Quantity);
        Assert.Equal(0,store.Read().Revision);
    }

    [Fact]
    public void PartialMergeCandidateMatchesBothPhysicalSlotsWithoutCommitting()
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
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var a=new InventoryAddress("game","player","0");
        var b=new InventoryAddress("game","player","1");
        var inventory=new GeneticInventorySnapshot("game",2,new[]{
            new GeneticInventorySlot(a,"source",10),new GeneticInventorySlot(b,"target",8)});
        var service=new BatchJointPreparation(store,Restore,core.Merge);
        Assert.Null(service.Prepare("invalid","rules",0,inventory,a,b,"new",time,1,10,mergeQuantity:2));
        Assert.Null(service.Prepare("over","rules",0,inventory,a,b,"new",time,null,10,mergeQuantity:3));
        var intent=service.Prepare("tx","rules",0,inventory,a,b,"new",time,null,10,mergeQuantity:2);
        Assert.NotNull(intent);
        Assert.True(InventoryTransactionValidation.TryValidate(store.Read(),intent!.Core,inventory,intent.Inventory,Restore,out var projected));
        Assert.Equal(new GeneticInventorySlot(a,"source",8),projected!.Slots.Single(x=>x.Address==a));
        Assert.Equal(new GeneticInventorySlot(b,"new",10),projected.Slots.Single(x=>x.Address==b));
        Assert.Equal(0L,store.Read().Revision);
        Assert.Null(store.Find("tx"));
    }
}
