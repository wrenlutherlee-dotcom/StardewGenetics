using System.Text.Json;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
namespace StardewGenetics.Tests;
public sealed class HarvestPreparationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void HarvestPreservesGeneticsAndHandlesRegrowth(bool regrows)
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Bindings.Register(new("game","plant",MaterialRoles.Plant,"pack.plant")));
        Assert.True(core.Bindings.Register(new("game","fruit",MaterialRoles.Harvest,"pack.plant")));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"plant",1,new GeneticTime("game",1),"created");
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var a=new InventoryAddress("game","field","0");
        var b=new InventoryAddress("game","player","0");
        var inventory=new GeneticInventorySnapshot("game",2,new[]{new GeneticInventorySlot(a,"plant",1)});
        var service=new HarvestPreparation(store,Restore,core.Bindings);
        var intent=service.Prepare("rules",0,inventory,a,b,"game","plant","fruit","fruit",0,3,999,regrows,new GeneticTime("game",2),quality:2);
        Assert.NotNull(intent);
        Assert.Equal(2,intent!.Inventory.Changes.Single(change=>change.After!=null).OutputQuality);
        Assert.True(InventoryTransactionValidation.TryValidate(store.Read(),intent!.Core,inventory,intent.Inventory,Restore,out var projected));
        Assert.Equal(regrows,projected!.Slots.Any(x=>x.Address==a));
        Assert.True(CoreSaveCodec.TryDecode(intent.Core.CandidateJson,out var next));
        var state=Restore(next!)!;
        Assert.Equal(regrows?"core.active":"core.consumed",state.Lifecycle.Find("plant")!.State);
        var fruit=state.Lifecycle.Find("fruit")!;
        Assert.Equal(3,fruit.Quantity);
        Assert.Equal(new[]{"a","a"},fruit.Record.Material.Genes["A"]);
        Assert.Equal(0L,store.Read().Revision);
        Assert.Null(service.Prepare("rules",0,inventory,a,b,"game","plant","fruit","fruit",0,3,2,regrows,new GeneticTime("game",2)));
        Assert.False(HarvestPreparation.HasAnyReceipt(store,"plant",0));
        Assert.Equal(TransactionStatus.Committed,new CoreTransactions(store,Restore).Commit(intent.Core).Status);
        Assert.True(HarvestPreparation.HasAnyReceipt(store,"plant",0));
        Assert.Equal(regrows,HarvestPreparation.TryGetRegrowthReceiptRevision(store,"plant",0,out var revision));
        Assert.Equal(regrows?1L:0L,revision);
        Assert.False(HarvestPreparation.HasAnyReceipt(store,"plant",1));
        Assert.False(HarvestPreparation.HasRegrowthReceipt(store,"other",0));
        // 未提交的候选收获不能绕过后续生物死亡状态。
        var deadStore=new InMemoryCoreTransactionStore(save.Export(0));
        var death=new BiologicalDeathPreparation(deadStore,Restore);
        var time=new GeneticTime("game",2);
        Assert.Equal(TransactionStatus.Prepared,death.Prepare("plant",0,time,"season",out var dying).Status);
        Assert.Equal(TransactionStatus.Committed,death.Commit(dying!).Status);
        var deadHarvest=new HarvestPreparation(deadStore,Restore,core.Bindings);
        Assert.Null(deadHarvest.Prepare("rules",1,inventory,a,b,"game","plant","fruit","fruit",0,1,999,regrows,time));
        Assert.Null(deadHarvest.PrepareMany("rules",1,inventory,a,"game","plant","fruit",
            new[]{new HarvestOutputRequest(b,"fruit",1,999,0),
                new HarvestOutputRequest(new InventoryAddress("game","player","1"),"fruit2",1,999,0)},
            0,regrows,time));
        Assert.Equal(TransactionStatus.Conflict,new CoreTransactions(deadStore,Restore).Commit(intent.Core).Status);
        Assert.Equal(1,deadStore.Read().Revision);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IncompletePollinationRejectsHarvestWithoutConsumingPlant(bool regrows)
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Bindings.Register(new("game","plant",MaterialRoles.Plant,"pack.plant")));
        Assert.True(core.Bindings.Register(new("game","fruit",MaterialRoles.Harvest,"pack.plant")));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"plant",1,new GeneticTime("game",1),"created");
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var transactions=new CoreTransactions(store,Restore);
        var id=PollinationCycleIdentity.Create("plant",0);
        Assert.Equal(TransactionStatus.Prepared,transactions.Prepare(id,id,0,_=>true,out var transfer).Status);
        Assert.Equal(TransactionStatus.Committed,transactions.Commit(transfer!).Status);
        var a=new InventoryAddress("game","field","0");
        var b=new InventoryAddress("game","player","0");
        var c=new InventoryAddress("game","player","1");
        var inventory=new GeneticInventorySnapshot("game",2,new[]{new GeneticInventorySlot(a,"plant",1)});
        var service=new HarvestPreparation(store,Restore,core.Bindings);
        var time=new GeneticTime("game",2);
        Assert.Null(service.Prepare("rules",1,inventory,a,b,"game","plant","fruit","fruit",0,1,999,regrows,time));
        Assert.Null(service.PrepareMany("rules",1,inventory,a,"game","plant","fruit",
            new[]{new HarvestOutputRequest(b,"fruit",1,999,0),new HarvestOutputRequest(c,"fruit2",1,999,0)},
            0,regrows,time));
        Assert.Equal(1L,store.Read().Revision);
        Assert.Equal("core.active",Restore(store.Read())!.Lifecycle.Find("plant")!.State);
        Assert.Null(Restore(store.Read())!.Lifecycle.Find("fruit"));
    }
    [Theory]
    [InlineData(false, PollinationStatus.NoDonor)]
    [InlineData(true, PollinationStatus.NoDonor)]
    [InlineData(false, PollinationStatus.NoGamete)]
    [InlineData(true, PollinationStatus.NoGamete)]
    public void TerminalPollinationAllowsHarvest(bool regrows,PollinationStatus status)
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Bindings.Register(new("game","plant",MaterialRoles.Plant,"pack.plant")));
        Assert.True(core.Bindings.Register(new("game","fruit",MaterialRoles.Harvest,"pack.plant")));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"plant",1,new GeneticTime("game",1),"created");
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var transactions=new CoreTransactions(store,Restore);
        var id=PollinationCycleIdentity.Create("plant",0);
        Assert.Equal(TransactionStatus.Prepared,transactions.Prepare(id,id,0,_=>true,out var transfer,new[]{new GeneticEventDraft("core.pollination","plant",JsonSerializer.Serialize(new {cycle=0,ruleId="rule",status,transferId=(string?)null}))}).Status);
        Assert.Equal(TransactionStatus.Committed,transactions.Commit(transfer!).Status);
        var a=new InventoryAddress("game","field","0");
        var b=new InventoryAddress("game","player","0");
        var c=new InventoryAddress("game","player","1");
        var inventory=new GeneticInventorySnapshot("game",2,new[]{new GeneticInventorySlot(a,"plant",1)});
        var service=new HarvestPreparation(store,Restore,core.Bindings);
        var time=new GeneticTime("game",2);
        Assert.NotNull(service.Prepare("rules",1,inventory,a,b,"game","plant","fruit","fruit",0,1,999,regrows,time));
        Assert.NotNull(service.PrepareMany("rules",1,inventory,a,"game","plant","fruit",
            new[]{new HarvestOutputRequest(b,"fruit",1,999,0),new HarvestOutputRequest(c,"fruit2",1,999,0)},
            0,regrows,time));
        Assert.Equal(1L,store.Read().Revision);
        Assert.Equal("core.active",Restore(store.Read())!.Lifecycle.Find("plant")!.State);
        Assert.Null(Restore(store.Read())!.Lifecycle.Find("fruit"));
    }
}
