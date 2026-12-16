using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostGroundSlotAddressTests
{
    [Theory]
    [InlineData("Farm","material-1")]
    [InlineData("Modded/Greenhouse #2","material:a/b")]
    public void GroundAddressIsStableAndDisjointFromCropAddress(string location,string material)
    {
        var address=HostGroundSlotAddress.Create(location,material);
        Assert.True(HostGroundSlotAddress.TryParse(address,out var actualLocation,out var actualMaterial));
        Assert.Equal(location,actualLocation);
        Assert.Equal(material,actualMaterial);
        Assert.NotEqual(address,HostPlantSlotAddress.Create(location,0,0));
        Assert.False(HostPlantSlotAddress.TryParse(address,out _,out _,out _));
        Assert.NotEqual(address,HostGroundSlotAddress.Create(location,material+"-other"));
        var raw=MaterialBindingCodec.Encode(new(1,"save",material));
        Assert.True(HostGroundSlotAddress.TryCreate(location,raw,out var fromBinding));
        Assert.Equal(address,fromBinding);
        Assert.True(HostGroundSlotAddress.TryCreate(location,"  "+raw+"  ",out fromBinding));
        Assert.Equal(address,fromBinding);
    }

    [Theory]
    [InlineData("")]
    [InlineData("broken")]
    [InlineData("{\"Version\":2,\"SaveId\":\"save\",\"MaterialId\":\"material\"}")]
    [InlineData("{\"Version\":1,\"SaveId\":\"save\",\"MaterialId\":\"\"}")]
    public void GroundAddressRejectsInvalidBinding(string raw)
        =>Assert.False(HostGroundSlotAddress.TryCreate("Farm",raw,out _));

    [Fact]
    public void GroundAddressRejectsAliasAndWrongContainer()
    {
        Assert.False(HostGroundSlotAddress.TryParse(new("stardew.inventory","location:Farm","debris:%61"),out _,out _));
        Assert.False(HostGroundSlotAddress.TryParse(new("stardew.inventory","player:1","debris:a"),out _,out _));
    }

    [Fact]
    public void PickupPreservesMaterialIdentityAndDuplicateGroundAndPlayerCopiesReject()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"material",2,new GeneticTime("game",1),"created");
        var raw=MaterialBindingCodec.Encode(new(1,"save","material"));
        var ground=new ObservedInventorySlot(HostGroundSlotAddress.Create("Farm","material"),
            raw,2,SpeciesId:"pack.plant",PhysicalFingerprint:"item",RequireSpeciesMapping:true);
        var player=ground with {Address=new("stardew.inventory","player:1","3")};
        InventoryScanResult Scan(params ObservedInventorySlot[] slots)
            =>InventoryScan.Scan("stardew.inventory",0,"save",slots,save.Lifecycle.Find);
        var onGround=Scan(ground).Snapshot!;
        Assert.True(HostGroundSlotAddress.ContainsTransientSlots(onGround));
        var picked=Scan(player).Snapshot!;
        Assert.False(HostGroundSlotAddress.ContainsTransientSlots(picked));
        Assert.Equal(Assert.Single(onGround.Slots).MaterialId,Assert.Single(picked.Slots).MaterialId);
        Assert.Equal(2,Assert.Single(picked.Slots).Quantity);
        Assert.Null(Scan(ground,player).Snapshot);
        Assert.Null(Scan(ground,ground).Snapshot);
        Assert.Null(Scan(ground with {Quantity=1}).Snapshot);
        Assert.Null(Scan(ground with {Binding=MaterialBindingCodec.Encode(new(1,"other","material"))}).Snapshot);
        Assert.Null(Scan(ground with {SpeciesId=null}).Snapshot);
    }
}
