using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
namespace StardewGenetics.Tests;
public sealed class CarrierInventoryScanTests
{
    [Fact]
    public void EmptyAndLoadedCarriersUseDefinitionNotSpecies()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Carriers.Register(new CarrierDefinition("pack.good",2,new[]{GeneticMaterialKind.Individual})));
        Assert.True(core.Carriers.Register(new CarrierDefinition("pack.small",1,new[]{GeneticMaterialKind.Individual})));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"batch",1,new GeneticTime("game",1),"created");
        var slot=new ObservedInventorySlot(new("game","player","0"),null,1,RequireSpeciesMapping:true,CarrierDefinitionId:"pack.good");
        InventoryScanResult Scan(ObservedInventorySlot value)=>InventoryScan.Scan("game",0,"save",new[]{value},save.Lifecycle.Find,core.Carriers);
        Assert.Empty(Scan(slot).Snapshot!.Slots);
        var loaded=slot with {Binding=MaterialBindingCodec.Encode(new(1,"save","batch"))};
        Assert.Single(Scan(loaded).Snapshot!.Slots);
        Assert.Equal("invalid-carrier-content",Assert.Single(Scan(loaded with {CarrierDefinitionId="pack.small"}).Issues).Code);
        Assert.Equal("invalid-carrier-definition",Assert.Single(Scan(slot with {CarrierDefinitionId="missing"}).Issues).Code);
    }
}
