using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
namespace StardewGenetics.Tests;
public sealed class PlantingPreparationTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    public void PlantingPreservesGeneticsAndQuantity(int quantity)
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Development.Register(new("pack.plant",2,2,2,2,Array.Empty<string>(),
            Array.Empty<string>(),Array.Empty<string>())));
        Assert.True(core.Bindings.Register(new("game","seed",MaterialRoles.Seed,"pack.plant")));
        Assert.True(core.Bindings.Register(new("game","plant",MaterialRoles.Plant,"pack.plant")));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"batch",quantity,new GeneticTime("game",1),"created");
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var a=new InventoryAddress("game","player","0");
        var b=new InventoryAddress("game","field","0");
        var inventory=new GeneticInventorySnapshot("game",2,new[]{new GeneticInventorySlot(a,"batch",quantity)});
        var service=new PlantingPreparation(store,Restore,core.Bindings,core.Development);
        var plantId=quantity==1?"batch":"plant";
        var intent=service.Prepare("tx","rules",0,inventory,a,b,"seed","plant","game",plantId,new GeneticTime("game",2));
        Assert.NotNull(intent);
        Assert.True(InventoryTransactionValidation.TryValidate(store.Read(),intent!.Core,inventory,intent.Inventory,Restore,out var projected));
        Assert.Equal(quantity,projected!.Slots.Sum(x=>x.Quantity));
        Assert.Equal(plantId,projected.Slots.Single(x=>x.Address==b).MaterialId);
        Assert.True(CoreSaveCodec.TryDecode(intent.Core.CandidateJson,out var next));
        var planted=Restore(next!)!.Lifecycle.Find(plantId)!;
        Assert.Equal("pack.plant",planted.Record.Material.Identity.SpeciesId);
        Assert.Equal(1,planted.Quantity);
        Assert.Equal(0L,store.Read().Revision);
        Assert.Null(service.Prepare("bad","rules",0,inventory,a,b,"seed","unknown","game",plantId,new GeneticTime("game",2)));
    }

    private static (GeneticsCore Core, CoreSaveState Save, InMemoryCoreTransactionStore Store,
        Func<CoreSaveSnapshot,CoreSaveState?> Restore, InventoryAddress Seed, InventoryAddress Plant) Fixture(
        bool fertile)
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,
            new[]{new ChromosomeSpec(1,100)},new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Development.Register(new("pack.plant",2,fertile?4:2,2,2,
            Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>())));
        Assert.True(core.Bindings.Register(new("game","seed",MaterialRoles.Seed,"pack.plant")));
        Assert.True(core.Bindings.Register(new("game","plant",MaterialRoles.Plant,"pack.plant")));
        var save=core.CreateSave("save");
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        return(core,save,store,Restore,new("game","player","0"),new("game","field","0"));
    }

    private static GeneticRecord TriploidRecord(GeneticsCore core)
    {
        var record=core.InitialMaterials.Create("pack.plant");
        return record with
        {
            Material=record.Material with
            {
                Ploidy=3,
                Chromosomes=new Dictionary<int,int>{[1]=3},
                Genes=new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a","a"}}
            }
        };
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void NonViableSeedIsRejectedWithoutChangingStoreOrQuantity(int quantity)
    {
        var (core,_,store,restore,seed,plant)=Fixture(fertile:false);
        var save=core.CreateSave("save");
        save.Lifecycle.Track(TriploidRecord(core),"bad",quantity,new GeneticTime("game",1),"created");
        var timed=new InMemoryCoreTransactionStore(save.Export(0));
        var inventory=new GeneticInventorySnapshot("game",2,new[]{new GeneticInventorySlot(seed,"bad",quantity)});
        var service=new PlantingPreparation(timed,restore,core.Bindings,core.Development);
        var plantId=quantity==1?"bad":"plant";
        Assert.Null(service.Prepare("tx","rules",0,inventory,seed,plant,"seed","plant","game",plantId,
            new GeneticTime("game",2)));
        Assert.Equal(0L,timed.Read().Revision);
        Assert.Null(timed.Find("tx"));
        Assert.False(service.Prepare("tx2","rules",0,inventory,seed,plant,"seed","plant","game",plantId,
            new GeneticTime("game",3))!=null);
        Assert.Equal(quantity,inventory.Slots.Single().Quantity);
    }

    [Fact]
    public void ViableButInfertileSeedRemainsPlantableWithQuantityConservation()
    {
        var (core,_,store,restore,seed,plant)=Fixture(fertile:true);
        var save=core.CreateSave("save");
        save.Lifecycle.Track(TriploidRecord(core),"batch",2,new GeneticTime("game",1),"created");
        var timed=new InMemoryCoreTransactionStore(save.Export(0));
        var inventory=new GeneticInventorySnapshot("game",2,new[]{new GeneticInventorySlot(seed,"batch",2)});
        var service=new PlantingPreparation(timed,restore,core.Bindings,core.Development);
        var before=timed.Read();
        var intent=service.Prepare("tx","rules",0,inventory,seed,plant,"seed","plant","game","plant",
            new GeneticTime("game",2));
        Assert.NotNull(intent);
        Assert.True(InventoryTransactionValidation.TryValidate(before,intent!.Core,inventory,intent.Inventory,
            restore,out var projected));
        Assert.Equal(TransactionStatus.Committed,new CoreTransactions(timed,restore).Commit(intent.Core).Status);
        Assert.Equal(2,projected!.Slots.Sum(slot=>slot.Quantity));
        Assert.Equal("plant",projected.Slots.Single(slot=>slot.Address==plant).MaterialId);
        var restored=restore(timed.Read())!;
        var plantMaterial=restored.Lifecycle.Find("plant")!;
        Assert.Equal(3,plantMaterial.Record.Material.Ploidy);
        Assert.True(core.Query.AssessDevelopment(plantMaterial.Record).Viable);
        Assert.False(core.Query.AssessDevelopment(plantMaterial.Record).Fertile);
    }
}
