using StardewGenetics.Core.Integration;

namespace StardewGenetics.Tests.Production;

public sealed class HarvestSlotGuardTests
{
    private static HarvestSlotEvidence Valid()=>new(
        new("smapi","Farm:4,5","crop"),
        new("smapi","player:1","12"),
        "save","plant-material","species","seed-id","(O)fruit",
        "binding-v1","crop-fingerprint",2,12,
        true,true,true,true,true,true,true,true,true,true,true,true,true);

    [Fact]
    public void IsValid_AcceptsCompleteMatureGrabHarvestProof()
        =>Assert.True(HarvestSlotGuard.IsValid(Valid()));

    [Theory]
    [InlineData(nameof(HarvestSlotEvidence.IsMainPlayer))]
    [InlineData(nameof(HarvestSlotEvidence.IsLoadedLocation))]
    [InlineData(nameof(HarvestSlotEvidence.IsCurrentLocation))]
    [InlineData(nameof(HarvestSlotEvidence.IsHoeDirt))]
    [InlineData(nameof(HarvestSlotEvidence.IsExactCrop))]
    [InlineData(nameof(HarvestSlotEvidence.IsMature))]
    [InlineData(nameof(HarvestSlotEvidence.IsLiving))]
    [InlineData(nameof(HarvestSlotEvidence.IsGrabRoute))]
    [InlineData(nameof(HarvestSlotEvidence.HasNoJunimoHarvester))]
    [InlineData(nameof(HarvestSlotEvidence.IsNotForcedScytheHarvest))]
    [InlineData(nameof(HarvestSlotEvidence.HasValidPlantMapping))]
    [InlineData(nameof(HarvestSlotEvidence.HasValidHarvestMapping))]
    [InlineData(nameof(HarvestSlotEvidence.OutputSlotIsEmpty))]
    public void IsValid_RejectsMissingPhysicalOrRouteEvidence(string property)
    {
        var evidence=Valid();
        var invalid=property switch
        {
            nameof(HarvestSlotEvidence.IsMainPlayer)=>evidence with {IsMainPlayer=false},
            nameof(HarvestSlotEvidence.IsLoadedLocation)=>evidence with {IsLoadedLocation=false},
            nameof(HarvestSlotEvidence.IsCurrentLocation)=>evidence with {IsCurrentLocation=false},
            nameof(HarvestSlotEvidence.IsHoeDirt)=>evidence with {IsHoeDirt=false},
            nameof(HarvestSlotEvidence.IsExactCrop)=>evidence with {IsExactCrop=false},
            nameof(HarvestSlotEvidence.IsMature)=>evidence with {IsMature=false},
            nameof(HarvestSlotEvidence.IsLiving)=>evidence with {IsLiving=false},
            nameof(HarvestSlotEvidence.IsGrabRoute)=>evidence with {IsGrabRoute=false},
            nameof(HarvestSlotEvidence.HasNoJunimoHarvester)=>evidence with {HasNoJunimoHarvester=false},
            nameof(HarvestSlotEvidence.IsNotForcedScytheHarvest)=>evidence with {IsNotForcedScytheHarvest=false},
            nameof(HarvestSlotEvidence.HasValidPlantMapping)=>evidence with {HasValidPlantMapping=false},
            nameof(HarvestSlotEvidence.HasValidHarvestMapping)=>evidence with {HasValidHarvestMapping=false},
            _=>evidence with {OutputSlotIsEmpty=false}
        };
        Assert.False(HarvestSlotGuard.IsValid(invalid));
    }

    [Fact]
    public void Matches_RejectsChangedCropCycleOrReservedOutputSlot()
    {
        var expected=Valid();
        Assert.True(HarvestSlotGuard.Matches(expected,expected));
        Assert.False(HarvestSlotGuard.Matches(expected,expected with {MaturityCycle=3}));
        Assert.False(HarvestSlotGuard.Matches(expected,expected with {OutputSlot=13}));
        Assert.False(HarvestSlotGuard.Matches(expected,expected with {CropFingerprint="changed"}));
    }

    [Fact]
    public void IsValid_RejectsAliasedPlantAndOutputAddresses()
    {
        var evidence=Valid();
        Assert.False(HarvestSlotGuard.IsValid(evidence with {OutputAddress=evidence.PlantAddress}));
    }
}
