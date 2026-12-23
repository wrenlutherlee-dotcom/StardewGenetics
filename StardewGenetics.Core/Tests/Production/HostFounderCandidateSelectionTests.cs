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
    [Theory]
    [InlineData(true,false,false,true)]
    [InlineData(false,true,false,true)]
    [InlineData(false,false,true,true)]
    [InlineData(false,false,false,false)]
    public void MappedHarvestQualificationDoesNotDependOnAcquisitionChannel(
        bool cultivated,bool clonal,bool explicitInput,bool expected)
    {
        var harvest=new SpeciesBinding("stardew","(O)472",MaterialRoles.Harvest,"Test.Crop");
        Assert.Equal(expected,HostFounderCandidateSelection.IsEligibleMappedHarvest(
            Item(),harvest,"Test.Crop",cultivated,clonal,explicitInput));
        Assert.False(HostFounderCandidateSelection.IsEligibleMappedHarvest(
            Item("Other.Crop"),harvest,"Test.Crop",cultivated,clonal,explicitInput));
    }

    [Fact]
    public void UnifiedFounderPlanRegistersMultipleActualSlotsWithoutOverwritingOrDuplicating()
    {
        var a=new InventoryAddress("stardew.inventory","player:42","0");
        var b=HostPlantSlotAddress.Create("Farm",1,2);
        var seed=new ObservedInventorySlot(a,null,3,"Test.Crop",PhysicalFingerprint:"seed",RequireSpeciesMapping:true);
        var plant=new ObservedInventorySlot(b,null,1,"Test.Crop",PhysicalFingerprint:"plant",RequireSpeciesMapping:true);
        var baseline=new GeneticInventorySnapshot(a.AdapterId,0,Array.Empty<GeneticInventorySlot>());
        var plan=FounderInventoryPlan.RegisterMany("tx",baseline,new[]{(seed,"seed-id"),(plant,"plant-id")});
        Assert.NotNull(plan);
        Assert.Equal(2,plan!.Changes.Count);
        Assert.True(GeneticInventoryValidation.TryProject(baseline,plan,out var after));
        Assert.Equal(2,after!.Slots.Count);
        Assert.Null(FounderInventoryPlan.RegisterMany("tx",baseline,new[]{(seed,"seed-id"),(seed,"other-id")}));
        Assert.Null(FounderInventoryPlan.RegisterMany("tx",baseline,new[]{(seed,"same-id"),(plant,"same-id")}));
        Assert.Null(FounderInventoryPlan.RegisterMany("tx",baseline,new[]{(seed with {Binding="existing"},"other-id")}));
        Assert.Null(FounderInventoryPlan.RegisterMany("tx",after,new[]{(seed,"new-id")}));
    }

}
