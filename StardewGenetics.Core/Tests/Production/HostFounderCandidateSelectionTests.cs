using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostFounderCandidateSelectionTests
{
    private static SpeciesBinding Item(string species="Test.Crop")
        =>new("stardew","(O)472",MaterialRoles.Item,species);

    private static SpeciesBinding Seed(string species="Test.Crop")
        =>new("stardew","(O)472",MaterialRoles.Seed,species);

    [Fact]
    public void AcceptsOnlySeedWithMatchingItemAndSeedMappings()
    {
        Assert.True(HostFounderCandidateSelection.IsEligibleSeed(
            true,Item(),Seed(),"Test.Crop"));
    }

    [Fact]
    public void RejectsHarvestedProduceWithoutSeedRole()
    {
        Assert.False(HostFounderCandidateSelection.IsEligibleSeed(
            false,Item(),null,"Test.Crop"));
    }

    [Fact]
    public void RejectsMissingOrConflictingMappings()
    {
        Assert.False(HostFounderCandidateSelection.IsEligibleSeed(
            true,Item(),null,"Test.Crop"));
        Assert.False(HostFounderCandidateSelection.IsEligibleSeed(
            true,Item(),Seed("Other.Crop"),"Test.Crop"));
        Assert.False(HostFounderCandidateSelection.IsEligibleSeed(
            true,Item(),Seed(),"Other.Crop"));
    }

    [Fact]
    public void RejectsMappingsForDifferentPhysicalObjectIdsOrRoles()
    {
        var differentObject=new SpeciesBinding("stardew","(O)473",
            MaterialRoles.Seed,"Test.Crop");
        var wrongRole=new SpeciesBinding("stardew","(O)472",
            MaterialRoles.Harvest,"Test.Crop");

        Assert.False(HostFounderCandidateSelection.IsEligibleSeed(
            true,Item(),differentObject,"Test.Crop"));
        Assert.False(HostFounderCandidateSelection.IsEligibleSeed(
            true,Item(),wrongRole,"Test.Crop"));
    }

    [Fact]
    public void RejectsGenericCarriers()
    {
        var carrier=Item() with {CarrierDefinitionId="carrier.seed"};
        Assert.False(HostFounderCandidateSelection.IsEligibleSeed(
            true,carrier,Seed(),"Test.Crop"));
    }

    private static SpeciesBinding Harvest(string species="Test.Mushroom")
        =>new("stardew","(O)404",MaterialRoles.Harvest,species);

    private static SpeciesBinding MushroomItem(string species="Test.Mushroom")
        =>new("stardew","(O)404",MaterialRoles.Item,species);

    [Fact]
    public void AcceptsOnlyMappedClonalHarvestProduces()
    {
        Assert.True(HostFounderCandidateSelection.IsEligibleAsexualHarvest(
            true,MushroomItem(),Harvest(),"Test.Mushroom",hasClonalOnlyRule:true));
        Assert.False(HostFounderCandidateSelection.IsEligibleAsexualHarvest(
            true,MushroomItem(),Harvest(),"Test.Mushroom",hasClonalOnlyRule:false));
        Assert.False(HostFounderCandidateSelection.IsEligibleAsexualHarvest(
            true,MushroomItem(),null,"Test.Mushroom",hasClonalOnlyRule:true));
        Assert.False(HostFounderCandidateSelection.IsEligibleAsexualHarvest(
            true,MushroomItem(),Harvest("Other.Mushroom"),"Test.Mushroom",hasClonalOnlyRule:true));
        Assert.False(HostFounderCandidateSelection.IsEligibleAsexualHarvest(
            true,MushroomItem() with {CarrierDefinitionId="carrier.item"},
            Harvest(),"Test.Mushroom",hasClonalOnlyRule:true));
    }
}
