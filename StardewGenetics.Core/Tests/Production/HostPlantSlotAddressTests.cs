using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostPlantSlotAddressTests
{
    [Theory]
    [InlineData("Farm",0,0)]
    [InlineData("Custom Location: West",12,34)]
    [InlineData("Modded/Greenhouse #2",999,2048)]
    public void AddressRoundTripsCanonicalLocationAndTile(string location,int x,int y)
    {
        var address=HostPlantSlotAddress.Create(location,x,y);

        Assert.True(HostPlantSlotAddress.TryParse(address,out var actualLocation,
            out var actualX,out var actualY));
        Assert.Equal(location,actualLocation);
        Assert.Equal(x,actualX);
        Assert.Equal(y,actualY);
    }

    [Fact]
    public void DistinctTilesAndLocationsHaveDistinctAddresses()
    {
        var first=HostPlantSlotAddress.Create("Farm",1,2);
        Assert.NotEqual(first,HostPlantSlotAddress.Create("Farm",2,1));
        Assert.NotEqual(first,HostPlantSlotAddress.Create("Greenhouse",1,2));
    }

    [Theory]
    [InlineData("other.adapter","location:Farm","crop:1,2")]
    [InlineData("stardew.inventory","location:Farm","crop:01,2")]
    [InlineData("stardew.inventory","location:Farm","crop:1,-2")]
    [InlineData("stardew.inventory","location:Farm","crop:1,2,3")]
    [InlineData("stardew.inventory","location:","crop:1,2")]
    public void ParserRejectsNonCanonicalOrInvalidAddresses(string adapter,string container,string slot)
    {
        Assert.False(HostPlantSlotAddress.TryParse(new(adapter,container,slot),
            out _,out _,out _));
    }

    [Fact]
    public void BoundCropObservationIsSingleIndividualWithExplicitSpeciesMapping()
    {
        var address=HostPlantSlotAddress.Create("Farm",8,9);
        var observation=HostPlantSlotAddress.Observe(address,"binding","Pack.Crop","fingerprint");

        Assert.Equal(address,observation.Address);
        Assert.Equal("binding",observation.Binding);
        Assert.Equal(1,observation.Quantity);
        Assert.Equal("Pack.Crop",observation.SpeciesId);
        Assert.Equal(StardewGenetics.Core.Contracts.GeneticMaterialKind.Individual,observation.Kind);
        Assert.Equal("fingerprint",observation.PhysicalFingerprint);
        Assert.True(observation.RequireSpeciesMapping);
    }

    [Fact]
    public void CropObservationRejectsMissingIdentityEvidence()
    {
        var address=HostPlantSlotAddress.Create("Farm",8,9);
        Assert.Throws<ArgumentException>(()=>HostPlantSlotAddress.Observe(address,"","Pack.Crop","fingerprint"));
        Assert.Throws<ArgumentException>(()=>HostPlantSlotAddress.Observe(address,"binding","","fingerprint"));
        Assert.Throws<ArgumentException>(()=>HostPlantSlotAddress.Observe(address,"binding","Pack.Crop",""));
    }
}
