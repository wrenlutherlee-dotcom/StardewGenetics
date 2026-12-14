using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
namespace StardewGenetics.Tests;
public sealed class CarrierTransferPlanTests
{
    [Fact]
    public void TransferPreservesIdentityAndRejectsOccupiedOrIncompatibleTarget()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Carriers.Register(new CarrierDefinition("pack.carrier",2,new[]{GeneticMaterialKind.Individual})));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"batch",1,new GeneticTime("game",1),"created");
        var source=new InventoryAddress("game","player","0");
        var target=new InventoryAddress("game","player","1");
        var snapshot=new GeneticInventorySnapshot("game",3,new[]{new GeneticInventorySlot(source,"batch",1)});
        var mapping=new SpeciesBinding("stardew","carrier","item",""){CarrierDefinitionId="pack.carrier"};
        Assert.True(CarrierTransferPlan.TryPrepare("tx",snapshot,source,target,mapping,core.Carriers,save.Lifecycle.Find,out var plan));
        Assert.True(GeneticInventoryValidation.TryProject(snapshot,plan!,out var next));
        Assert.Equal(new GeneticInventorySlot(target,"batch",1),Assert.Single(next!.Slots));
        Assert.Equal(1,save.Lifecycle.Find("batch")!.Quantity);
        Assert.False(CarrierTransferPlan.TryPrepare("tx",snapshot,source,source,mapping,core.Carriers,save.Lifecycle.Find,out _));
        Assert.False(CarrierTransferPlan.TryPrepare("tx",snapshot,source,target,mapping with {CarrierDefinitionId="missing"},core.Carriers,save.Lifecycle.Find,out _));
        var occupied=snapshot with {Slots=new[]{new GeneticInventorySlot(source,"batch",1),new GeneticInventorySlot(target,"other",1)}};
        Assert.False(CarrierTransferPlan.TryPrepare("tx",occupied,source,target,mapping,core.Carriers,save.Lifecycle.Find,out _));
    }
}
