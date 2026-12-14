using StardewGenetics.Core.Integration;
namespace StardewGenetics.Tests;
public sealed class InventoryRevisionTrackerTests
{
    private sealed record Container(string Id,Func<IReadOnlyList<ObservedInventorySlot>> Reader):IInventoryContainer
    {public IReadOnlyList<ObservedInventorySlot> Read()=>Reader();}
    [Fact]
    public void TracksOrdinarySlotsScopeAndRecovery()
    {
        var registry=new InventoryContainers("game");
        var slots=new List<ObservedInventorySlot>();
        bool fail=false;
        Assert.True(registry.Register(new Container("player",()=>fail?throw new InvalidOperationException():slots)));
        var tracker=new InventoryRevisionTracker(registry);
        InventoryScanResult Refresh()=>tracker.Refresh("save",_=>null);
        Assert.Equal(1L,Refresh().Snapshot!.Revision);
        Assert.Equal(1L,Refresh().Snapshot!.Revision);
        slots.Add(new(new("game","player","0"),null,1,PhysicalFingerprint:"item-a"));
        Assert.Equal(2L,Refresh().Snapshot!.Revision);
        slots[0]=slots[0] with {PhysicalFingerprint="item-b"};
        Assert.Equal(3L,Refresh().Snapshot!.Revision);
        Assert.True(registry.Register(new Container("empty",()=>Array.Empty<ObservedInventorySlot>())));
        Assert.Equal(4L,Refresh().Snapshot!.Revision);
        fail=true;
        Assert.Null(Refresh().Snapshot);
        Assert.Equal(5L,tracker.Revision);
        fail=false;
        Assert.Equal(6L,Refresh().Snapshot!.Revision);
    }
}
