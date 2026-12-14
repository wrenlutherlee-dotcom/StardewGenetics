using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostPlantingSlotGuardTests
{
    private static HostPlantingSlotEvidence Valid()=>new(
        HostPlantSlotAddress.Create("Farm",12,8),"Pack.Crop","(O)472",
        "seed-fingerprint",3,"dirt-fingerprint",true,true,false,true);

    [Fact]
    public void AcceptsOnlyAnExistingEmptyHoeDirtThatCanAcceptTheSeed()
        =>Assert.True(HostPlantingSlotGuard.IsValid(Valid()));

    [Theory]
    [InlineData("missing-terrain")]
    [InlineData("not-hoe-dirt")]
    [InlineData("occupied")]
    [InlineData("season-or-seed-rejected")]
    [InlineData("missing-seed-fingerprint")]
    [InlineData("missing-dirt-fingerprint")]
    [InlineData("invalid-address")]
    public void RejectsIncompleteOrInvalidPlantingEvidence(string failure)
    {
        var evidence=Valid();
        evidence=failure switch
        {
            "missing-terrain"=>evidence with {TerrainFeatureExists=false},
            "not-hoe-dirt"=>evidence with {IsHoeDirt=false},
            "occupied"=>evidence with {HasCrop=true},
            "season-or-seed-rejected"=>evidence with {CanPlant=false},
            "missing-seed-fingerprint"=>evidence with {SeedFingerprint=""},
            "missing-dirt-fingerprint"=>evidence with {DirtFingerprint=""},
            "invalid-address"=>evidence with {Address=new("wrong","location:Farm","crop:12,8")},
            _=>evidence
        };
        Assert.False(HostPlantingSlotGuard.IsValid(evidence));
    }

    [Theory]
    [InlineData("address")]
    [InlineData("species")]
    [InlineData("seed-id")]
    [InlineData("seed-fingerprint")]
    [InlineData("seed-quantity")]
    [InlineData("dirt-fingerprint")]
    [InlineData("crop-appeared")]
    [InlineData("seed-no-longer-eligible")]
    public void RevalidationRejectsAnyChangedPlantingEvidence(string change)
    {
        var expected=Valid();
        var actual=change switch
        {
            "address"=>expected with {Address=HostPlantSlotAddress.Create("Farm",13,8)},
            "species"=>expected with {SpeciesId="Other.Crop"},
            "seed-id"=>expected with {SeedObjectId="(O)473"},
            "seed-fingerprint"=>expected with {SeedFingerprint="changed"},
            "seed-quantity"=>expected with {SeedQuantity=2},
            "dirt-fingerprint"=>expected with {DirtFingerprint="changed"},
            "crop-appeared"=>expected with {HasCrop=true},
            "seed-no-longer-eligible"=>expected with {CanPlant=false},
            _=>expected
        };
        Assert.False(HostPlantingSlotGuard.Matches(expected,actual));
    }

    [Fact]
    public void AcceptsAnUnchangedFreshObservation()
    {
        var expected=Valid();
        Assert.True(HostPlantingSlotGuard.Matches(expected,Valid()));
    }
}