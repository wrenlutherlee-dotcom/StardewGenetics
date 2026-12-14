using StardewGenetics.Core.Integration;
namespace StardewGenetics.Tests;
public sealed class PhysicalInventoryGuardTests
{
    [Fact]
    public void RejectsStaleResourcesAndUnobservedContainers()
    {
        var address=new InventoryAddress("game","player","0");
        var item=new ObservedInventorySlot(address,null,3,PhysicalFingerprint:"carrier",CarrierDefinitionId:"pack.carrier");
        var guard=new PhysicalInventoryGuard(4,new[]{new PhysicalSlotRequirement(address,item,2)});
        bool Check(long rev,params ObservedInventorySlot[] slots)=>guard.Matches(rev,slots,new[]{"player"},"game");
        Assert.True(Check(4,item));
        Assert.False(Check(5,item));
        Assert.False(Check(4,item with {Quantity=2}));
        Assert.False(Check(4,item with {PhysicalFingerprint="other"}));
        Assert.False(Check(4,item with {Binding="loaded"}));
        Assert.False(Check(4,item,item));
        Assert.False(Check(4));
        Assert.False(guard.Matches(4,new[]{item},Array.Empty<string>(),"game"));
        Assert.False((guard with {Requirements=new[]{new PhysicalSlotRequirement(address,item,4)}}).Matches(4,new[]{item},new[]{"player"},"game"));
        var empty=new PhysicalInventoryGuard(4,new[]{new PhysicalSlotRequirement(address,null)});
        Assert.True(empty.Matches(4,Array.Empty<ObservedInventorySlot>(),new[]{"player"},"game"));
        Assert.False(empty.Matches(4,Array.Empty<ObservedInventorySlot>(),Array.Empty<string>(),"game"));
    }
    [Fact]
    public void FounderRegistrationCanGuardAnExistingMappedUnboundItem()
    {
        var address=new InventoryAddress("game","player","2");
        var observed=new ObservedInventorySlot(address,null,5,SpeciesId:"pack.plant",
            PhysicalFingerprint:"physical",RequireSpeciesMapping:true);
        var baseline=new GeneticInventorySnapshot("game",7,Array.Empty<GeneticInventorySlot>());
        var plan=FounderInventoryPlan.Register("founder-transaction",baseline,observed,"founder-material");

        Assert.NotNull(plan);
        var guard=PhysicalInventoryGuard.ForPlan(baseline,plan!,new[]{observed});
        Assert.NotNull(guard);
        Assert.True(guard!.Matches(7,new[]{observed},new[]{"player"},"game"));
        Assert.False(guard.Matches(7,new[]{observed with {Quantity=4}},new[]{"player"},"game"));
        Assert.False(guard.Matches(7,new[]{observed with {PhysicalFingerprint="changed"}},new[]{"player"},"game"));
    }

    [Fact]
    public void FounderRegistrationRejectsUnmappedOrAlreadyBoundItems()
    {
        var address=new InventoryAddress("game","player","0");
        var baseline=new GeneticInventorySnapshot("game",0,Array.Empty<GeneticInventorySlot>());
        var mapped=new ObservedInventorySlot(address,null,1,SpeciesId:"pack.plant",
            PhysicalFingerprint:"physical",RequireSpeciesMapping:true);
        Assert.Null(FounderInventoryPlan.Register("tx",baseline,mapped with {RequireSpeciesMapping=false},"material"));
        Assert.Null(FounderInventoryPlan.Register("tx",baseline,mapped with {Binding="already-bound"},"material"));
        Assert.Null(FounderInventoryPlan.Register("tx",baseline,mapped with {CarrierDefinitionId="pack.carrier"},"material"));
        Assert.Null(FounderInventoryPlan.Register("tx",baseline,mapped with {PhysicalFingerprint=null},"material"));
    }

}
