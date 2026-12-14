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
}
