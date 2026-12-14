using StardewGenetics.Core.Integration;

namespace StardewGenetics.Tests;

public sealed class PhysicalPlanGuardTests
{
    [Fact]
    public void OutputRequiresActuallyEmptySlot()
    {
        var address=new InventoryAddress("game","player","0");
        var snapshot=new GeneticInventorySnapshot("game",3,Array.Empty<GeneticInventorySlot>());
        var plan=new GeneticInventoryPlan("tx","game",3,new[]{new InventorySlotChange(address,null,new(address,"new",1))});
        var ordinary=new ObservedInventorySlot(address,null,1,PhysicalFingerprint:"ordinary");
        Assert.Null(PhysicalInventoryGuard.ForPlan(snapshot,plan,new[]{ordinary}));
        var guard=PhysicalInventoryGuard.ForPlan(snapshot,plan,Array.Empty<ObservedInventorySlot>());
        Assert.NotNull(guard);
        Assert.True(guard!.Matches(3,Array.Empty<ObservedInventorySlot>(),new[]{"player"},"game"));
        Assert.False(guard.Matches(3,new[]{ordinary},new[]{"player"},"game"));
        Assert.False(guard.Matches(4,Array.Empty<ObservedInventorySlot>(),new[]{"player"},"game"));
    }

    [Fact]
    public void ExistingMaterialRequiresExactPhysicalObservation()
    {
        var address=new InventoryAddress("game","player","0");
        var before=new GeneticInventorySlot(address,"old",2);
        var snapshot=new GeneticInventorySnapshot("game",3,new[]{before});
        var plan=new GeneticInventoryPlan("tx","game",3,new[]{new InventorySlotChange(address,before,null)});
        var observed=new ObservedInventorySlot(address,"binding",2,PhysicalFingerprint:"original");
        Assert.Null(PhysicalInventoryGuard.ForPlan(snapshot,plan,Array.Empty<ObservedInventorySlot>()));
        Assert.Null(PhysicalInventoryGuard.ForPlan(snapshot,plan,new[]{observed with {Binding=null}}));
        Assert.Null(PhysicalInventoryGuard.ForPlan(snapshot,plan,new[]{observed with {Quantity=1}}));
        var guard=PhysicalInventoryGuard.ForPlan(snapshot,plan,new[]{observed});
        Assert.NotNull(guard);
        Assert.True(guard!.Matches(3,new[]{observed},new[]{"player"},"game"));
        Assert.False(guard.Matches(3,new[]{observed with {PhysicalFingerprint="changed"}},new[]{"player"},"game"));
    }
}
