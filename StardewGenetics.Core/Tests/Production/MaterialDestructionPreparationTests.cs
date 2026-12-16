using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class MaterialDestructionPreparationTests
{
    [Fact]
    public void ExplicitDestructionPreservesGeneticsAndQuantityAndRejectsMissingSource()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Bindings.Register(new("stardew","(O)24",MaterialRoles.Item,"pack.plant")));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"material",3,new GeneticTime("game",1),"created");
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var address=HostGroundSlotAddress.Create("Farm","material");
        var inventory=new GeneticInventorySnapshot("stardew.inventory",0,new[]{new GeneticInventorySlot(address,"material",3)});
        var service=new MaterialDestructionPreparation(store,Restore,core.Bindings);
        JointInventoryIntent? Prepare(GeneticInventorySnapshot snapshot,string objectId)
            =>service.Prepare("rules",0,snapshot,address,"stardew",objectId,"ground-expired",new("game",2));
        Assert.Null(Prepare(inventory with {Slots=Array.Empty<GeneticInventorySlot>()},"(O)24"));
        Assert.Null(Prepare(inventory,"(O)999"));
        Assert.Null(Prepare(inventory with {Slots=new[]{new GeneticInventorySlot(address,"material",2)}},"(O)24"));
        var intent=Assert.IsType<JointInventoryIntent>(Prepare(inventory,"(O)24"));
        Assert.True(InventoryTransactionValidation.TryValidate(store.Read(),intent.Core,inventory,intent.Inventory,Restore,out var projected));
        Assert.Empty(projected!.Slots);
        Assert.True(CoreSaveCodec.TryDecode(intent.Core.CandidateJson,out var next));
        var material=Restore(next!)!.Lifecycle.Find("material")!;
        Assert.Equal("core.destroyed",material.State);
        Assert.Equal(3,material.Quantity);
        Assert.Equal(new[]{"a","a"},material.Record.Material.Genes["A"]);
        Assert.Equal("core.active",Restore(store.Read())!.Lifecycle.Find("material")!.State);
        Assert.True(new HostGroundRemovalHistoryEvidence(address,"material",3,"(O)24")
            .MatchesTerminalMaterial(core.Bindings,Restore(next!)!.Lifecycle.Find));
        Assert.Equal(TransactionStatus.Committed,new CoreTransactions(store,Restore).Commit(intent.Core).Status);
        Assert.Null(Prepare(inventory,"(O)24"));
    }
}
