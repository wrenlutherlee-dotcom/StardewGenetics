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
}
