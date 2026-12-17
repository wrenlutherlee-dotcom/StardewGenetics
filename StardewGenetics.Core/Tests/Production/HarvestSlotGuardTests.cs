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

    [Fact]
    public void ScytheRouteRequiresExclusiveRouteAndStableEvidence()
    {
        var grab=Valid();
        var scythe=grab with {IsGrabRoute=false,IsScytheRoute=true};
        Assert.True(HarvestSlotGuard.IsValid(scythe));
        Assert.True(HarvestSlotGuard.Matches(scythe,scythe));
        Assert.False(HarvestSlotGuard.Matches(grab,scythe));
        Assert.False(HarvestSlotGuard.IsValid(grab with {IsScytheRoute=true}));
        Assert.False(HarvestSlotGuard.IsValid(scythe with {IsNotForcedScytheHarvest=false}));
        Assert.False(HarvestSlotGuard.IsValid(scythe with {HasNoJunimoHarvester=false}));
    }

    [Fact]
    public void NonIndexedOutputRequiresExplicitSentinelAndStableAddress()
    {
        var indexed=Valid() with {IsGrabRoute=false,IsScytheRoute=true};
        var ground=indexed with {UsesNonIndexedOutput=true,OutputSlot=-1,
            OutputAddress=new InventoryAddress("smapi","Farm","debris:material")};
        Assert.True(HarvestSlotGuard.IsValid(ground));
        Assert.True(HarvestSlotGuard.Matches(ground,ground));
        Assert.False(HarvestSlotGuard.IsValid(ground with {UsesNonIndexedOutput=false}));
        Assert.False(HarvestSlotGuard.IsValid(ground with {OutputSlot=0}));
        Assert.False(HarvestSlotGuard.Matches(indexed,ground));
        Assert.False(HarvestSlotGuard.Matches(ground,ground with {
            OutputAddress=new InventoryAddress("smapi","Farm","debris:other")}));
    }

    [Fact]
    public void AuthorizedForcedScytheRequiresScytheRouteAndStableInvocation()
    {
        var grab=Valid();
        var scythe=grab with {IsGrabRoute=false,IsScytheRoute=true};
        var forced=scythe with {IsNotForcedScytheHarvest=false,IsAuthorizedForcedScytheRoute=true};
        Assert.True(HarvestSlotGuard.IsValid(forced));
        Assert.True(HarvestSlotGuard.Matches(forced,forced));
        Assert.False(HarvestSlotGuard.Matches(scythe,forced));
        Assert.False(HarvestSlotGuard.IsValid(forced with {IsAuthorizedForcedScytheRoute=false}));
        Assert.False(HarvestSlotGuard.IsValid(forced with {IsNotForcedScytheHarvest=true}));
        Assert.False(HarvestSlotGuard.IsValid(forced with {IsScytheRoute=false,IsGrabRoute=true}));
    }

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
    public void IsValid_RequiresAllAdditionalOutputAddressesToBeUniqueAndInSameAdapter()
    {
        var evidence=Valid();
        var second=new InventoryAddress("smapi","player:1","13");
        var third=new InventoryAddress("smapi","player:1","14");
        Assert.True(HarvestSlotGuard.IsValid(evidence with
        {
            AdditionalOutputAddresses=new[]{second,third}
        }));
        Assert.False(HarvestSlotGuard.IsValid(evidence with
        {
            AdditionalOutputAddresses=new[]{second,second}
        }));
        Assert.False(HarvestSlotGuard.IsValid(evidence with
        {
            AdditionalOutputAddresses=new[]{new InventoryAddress("other","player:1","14")}
        }));
        Assert.False(HarvestSlotGuard.IsValid(evidence with
        {
            AdditionalOutputAddresses=new[]{evidence.PlantAddress}
        }));
    }

    [Fact]
    public void Matches_RejectsChangedAdditionalOutputReservations()
    {
        var expected=Valid() with
        {
            AdditionalOutputAddresses=new[]{new InventoryAddress("smapi","player:1","13")}
        };
        Assert.True(HarvestSlotGuard.Matches(expected,expected));
        Assert.False(HarvestSlotGuard.Matches(expected,expected with
        {
            AdditionalOutputAddresses=new[]{new InventoryAddress("smapi","player:1","14")}
        }));
    }

    [Fact]
    public void JunimoHarvestRequiresExplicitAuthorityAndUnforcedRoute()
    {
        var grab=Valid();
        Assert.False(HarvestSlotGuard.IsValid(grab with {HasNoJunimoHarvester=false}));
        var junimo=grab with {HasNoJunimoHarvester=false,IsJunimoHarvest=true};
        Assert.True(HarvestSlotGuard.IsValid(junimo));
        Assert.True(HarvestSlotGuard.Matches(junimo,junimo));
        Assert.False(HarvestSlotGuard.IsValid(junimo with {IsNotForcedScytheHarvest=false}));
        Assert.False(HarvestSlotGuard.IsValid(junimo with
            {IsNotForcedScytheHarvest=false,IsAuthorizedForcedScytheRoute=true}));
        var scythe=junimo with {IsGrabRoute=false,IsScytheRoute=true};
        Assert.True(HarvestSlotGuard.IsValid(scythe));
        Assert.False(HarvestSlotGuard.Matches(junimo,scythe));
    }

    [Fact]
    public void IsValid_RejectsAliasedPlantAndOutputAddresses()
    {
        var evidence=Valid();
        Assert.False(HarvestSlotGuard.IsValid(evidence with {OutputAddress=evidence.PlantAddress}));
    }
}
