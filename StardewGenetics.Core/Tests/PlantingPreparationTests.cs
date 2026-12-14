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
        Assert.True(core.Bindings.Register(new("game","seed",MaterialRoles.Seed,"pack.plant")));
        Assert.True(core.Bindings.Register(new("game","plant",MaterialRoles.Plant,"pack.plant")));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"batch",quantity,new GeneticTime("game",1),"created");
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var a=new InventoryAddress("game","player","0");
        var b=new InventoryAddress("game","field","0");
        var inventory=new GeneticInventorySnapshot("game",2,new[]{new GeneticInventorySlot(a,"batch",quantity)});
        var service=new PlantingPreparation(store,Restore,core.Bindings);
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
}
