using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostCropInventoryObservationTests
{
    private static SpeciesBindings CreateBindings()
    {
        var registry=new DefinitionRegistry();
        var schema=new SchemaReference("test.schema",1);
        Assert.Empty(registry.RegisterSchema(new GenomeSchema(schema,
            new[]{new ChromosomeSpec(1,1)},
            new[]{new LocusSpec("L",1,0,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(registry.RegisterSpecies(new SpeciesDefinition("Test.Crop",schema,2,
            new Dictionary<string,IReadOnlyList<string>> { ["L"]=new[]{"A","A"} })));
        var bindings=new SpeciesBindings(registry);
        Assert.True(bindings.Register(new SpeciesBinding(
            "stardew","O123",MaterialRoles.Plant,"Test.Crop")));
        return bindings;
    }

    [Fact]
    public void MappedCropProducesSingleIndividualObservation()
    {
        var observed=HostCropInventoryObservation.Create(
            "Farm",4,7,"O123","binding","physical-fingerprint",CreateBindings());

        Assert.Equal("stardew.inventory",observed.Address.AdapterId);
        Assert.Equal("location:Farm",observed.Address.ContainerId);
        Assert.Equal("crop:4,7",observed.Address.SlotId);
        Assert.Equal("binding",observed.Binding);
        Assert.Equal(1,observed.Quantity);
        Assert.Equal("Test.Crop",observed.SpeciesId);
        Assert.Equal(GeneticMaterialKind.Individual,observed.Kind);
        Assert.Equal("physical-fingerprint",observed.PhysicalFingerprint);
        Assert.True(observed.RequireSpeciesMapping);
    }

    [Fact]
    public void UnboundMappedCropRemainsDiscoverableWithoutMutation()
    {
        var observed=HostCropInventoryObservation.Create(
            "Farm",4,7,"O123",null,"physical-fingerprint",CreateBindings());

        Assert.Null(observed.Binding);
        Assert.Equal("Test.Crop",observed.SpeciesId);
        Assert.Equal(1,observed.Quantity);
    }

    [Fact]
    public void UnmappedCropIsObservedWithoutInventingSpeciesIdentity()
    {
        var observed=HostCropInventoryObservation.Create(
            "Farm",4,7,"Unknown.Seed",null,"physical-fingerprint",CreateBindings());

        Assert.Null(observed.SpeciesId);
        Assert.True(observed.RequireSpeciesMapping);
    }

    [Theory]
    [InlineData("",0,0,"O123","fingerprint")]
    [InlineData("Farm",-1,0,"O123","fingerprint")]
    [InlineData("Farm",0,0,"","fingerprint")]
    [InlineData("Farm",0,0,"O123","")]
    public void InvalidCropIdentityEvidenceIsRejected(
        string location,int x,int y,string seedId,string fingerprint)
    {
        Assert.Throws<ArgumentException>(()=>HostCropInventoryObservation.Create(
            location,x,y,seedId,null,fingerprint,CreateBindings()));
    }
}