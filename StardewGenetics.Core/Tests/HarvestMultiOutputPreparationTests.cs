using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using Xunit;

namespace StardewGenetics.Tests;

public sealed class HarvestMultiOutputPreparationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PrepareManyCreatesIndependentQualityBatchesAndPreservesPlantLifecycle(bool regrows)
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,
            new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Bindings.Register(new("game","plant",MaterialRoles.Plant,"pack.plant")));
        Assert.True(core.Bindings.Register(new("game","plant",MaterialRoles.Seed,"pack.plant")));
        Assert.True(core.Bindings.Register(new("game","fruit",MaterialRoles.Harvest,"pack.plant")));

        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"plant",1,
            new GeneticTime("game",1),"created");
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;

        var plant=new InventoryAddress("game","field","0");
        var gold=new InventoryAddress("game","player","3");
        var normal=new InventoryAddress("game","player","4");
        var inventory=new GeneticInventorySnapshot("game",2,
            new[]{new GeneticInventorySlot(plant,"plant",1)});
        var outputs=new[]
        {
            new HarvestOutputRequest(gold,"fruit-gold",1,999,2),
            new HarvestOutputRequest(normal,"fruit-normal",2,999,0)
        };

        var service=new HarvestPreparation(store,Restore,core.Bindings);
        var intent=service.PrepareMany("rules",0,inventory,plant,"game","plant","fruit",
            outputs,0,regrows,new GeneticTime("game",2));

        Assert.NotNull(intent);
        Assert.Equal(regrows?2:3,intent!.Inventory.Changes.Count);
        Assert.True(InventoryTransactionValidation.TryValidate(store.Read(),intent.Core,
            inventory,intent.Inventory,Restore,out var projected));
        Assert.Equal(regrows?3:2,projected!.Slots.Count);
        Assert.Equal(1,projected.Slots.Single(x=>x.Address==gold).Quantity);
        Assert.Equal(2,projected.Slots.Single(x=>x.Address==normal).Quantity);

        var goldChange=intent.Inventory.Changes.Single(x=>x.Address==gold);
        var normalChange=intent.Inventory.Changes.Single(x=>x.Address==normal);
        Assert.Equal(2,goldChange.OutputQuality);
        Assert.Equal(0,normalChange.OutputQuality);

        Assert.True(CoreSaveCodec.TryDecode(intent.Core.CandidateJson,out var next));
        var state=Restore(next!)!;
        Assert.Equal(regrows?"core.active":"core.consumed",state.Lifecycle.Find("plant")!.State);
        foreach(var output in outputs)
        {
            var material=state.Lifecycle.Find(output.MaterialId)!;
            Assert.Equal("core.active",material.State);
            Assert.Equal(output.Quantity,material.Quantity);
            Assert.Equal(new[]{"a","a"},material.Record.Material.Genes["A"]);
        }
        Assert.Equal(0L,store.Read().Revision);
    }

    [Fact]
    public void PrepareManyRejectsDuplicateAddressesIdsAndInvalidStackQuality()
    {
        var fixture=CreateFixture();
        var first=new HarvestOutputRequest(fixture.OutputA,"out-a",1,10,2);
        var second=new HarvestOutputRequest(fixture.OutputB,"out-b",1,10,0);

        Assert.Null(fixture.Service.PrepareMany("rules",0,fixture.Inventory,fixture.Plant,
            "game","plant","fruit",new[]{first,second with {Address=fixture.OutputA}},
            0,false,new GeneticTime("game",2)));
        Assert.Null(fixture.Service.PrepareMany("rules",0,fixture.Inventory,fixture.Plant,
            "game","plant","fruit",new[]{first,second with {MaterialId="out-a"}},
            0,false,new GeneticTime("game",2)));
        Assert.Null(fixture.Service.PrepareMany("rules",0,fixture.Inventory,fixture.Plant,
            "game","plant","fruit",new[]{first,second with {Quality=3}},
            0,false,new GeneticTime("game",2)));
        Assert.Null(fixture.Service.PrepareMany("rules",0,fixture.Inventory,fixture.Plant,
            "game","plant","fruit",new[]{first,second with {Quantity=11}},
            0,false,new GeneticTime("game",2)));
    }

    [Fact]
    public void OffspringOutputWithoutPersistedFertilizationIsRejected()
    {
        var fixture=CreateFixture();
        var fruit=new HarvestOutputRequest(fixture.OutputA,"fruit",1,999,0);
        Assert.Null(fixture.Service.PrepareMany("rules",0,fixture.Inventory,fixture.Plant,
            "game","plant","fruit",new[]{fruit},0,false,new GeneticTime("game",2),
            offspringOutput:fixture.OutputB));
    }

    private static (HarvestPreparation Service,GeneticInventorySnapshot Inventory,
        InventoryAddress Plant,InventoryAddress OutputA,InventoryAddress OutputB) CreateFixture()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,
            new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Bindings.Register(new("game","plant",MaterialRoles.Plant,"pack.plant")));
        Assert.True(core.Bindings.Register(new("game","plant",MaterialRoles.Seed,"pack.plant")));
        Assert.True(core.Bindings.Register(new("game","fruit",MaterialRoles.Harvest,"pack.plant")));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"plant",1,
            new GeneticTime("game",1),"created");
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var service=new HarvestPreparation(store,Restore,core.Bindings);
        return (service,new GeneticInventorySnapshot("game",2,
            new[]{new GeneticInventorySlot(new("game","field","0"),"plant",1)}),
            new("game","field","0"),new("game","player","3"),new("game","player","4"));
    }
}
