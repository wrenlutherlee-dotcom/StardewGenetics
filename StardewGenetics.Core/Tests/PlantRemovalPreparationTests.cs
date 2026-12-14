using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
namespace StardewGenetics.Tests;
public sealed class PlantRemovalPreparationTests
{
    [Theory]
    [InlineData(PlantRemovalReason.Death,"core.dead")]
    [InlineData(PlantRemovalReason.Destruction,"core.destroyed")]
    [InlineData(PlantRemovalReason.ConfirmedMissing,"core.unknown")]
    public void RemovalRetainsGeneticHistory(PlantRemovalReason reason,string expected)
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Bindings.Register(new("game","plant",MaterialRoles.Plant,"pack.plant")));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"plant",1,new GeneticTime("game",1),"created");
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var address=new InventoryAddress("game","field","0");
        var inventory=new GeneticInventorySnapshot("game",2,new[]{new GeneticInventorySlot(address,"plant",1)});
        var service=new PlantRemovalPreparation(store,Restore,core.Bindings);
        var intent=service.Prepare("event","rules",0,inventory,address,"game","plant",reason,new GeneticTime("game",2));
        Assert.NotNull(intent);
        Assert.True(InventoryTransactionValidation.TryValidate(store.Read(),intent!.Core,inventory,intent.Inventory,Restore,out var projected));
        Assert.Empty(projected!.Slots);
        Assert.True(CoreSaveCodec.TryDecode(intent.Core.CandidateJson,out var next));
        var material=Restore(next!)!.Lifecycle.Find("plant")!;
        Assert.Equal(expected,material.State);
        Assert.Equal(new[]{"a","a"},material.Record.Material.Genes["A"]);
        Assert.Equal("core.active",Restore(store.Read())!.Lifecycle.Find("plant")!.State);
        Assert.Null(service.Prepare("event","rules",0,inventory with {Slots=Array.Empty<GeneticInventorySlot>()},address,"game","plant",reason,new GeneticTime("game",2)));
    }
}
