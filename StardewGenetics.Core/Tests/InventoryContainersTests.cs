using StardewGenetics.Core.Integration;
namespace StardewGenetics.Tests;
public sealed class InventoryContainersTests
{
    private sealed record Container(string Id,Func<IReadOnlyList<ObservedInventorySlot>> Reader):IInventoryContainer
    {public IReadOnlyList<ObservedInventorySlot> Read()=>Reader();}
    [Fact]
    public void FailedOrMisaddressedContainerBlocksSnapshot()
    {
        var registry=new InventoryContainers("game");
        Assert.True(registry.Register(new Container("player",()=>Array.Empty<ObservedInventorySlot>())));
        Assert.False(registry.Register(new Container("player",()=>throw new Exception())));
        Assert.NotNull(registry.Scan(0,"save",_=>null).Snapshot);
        Assert.True(registry.Register(new Container("chest",()=>throw new InvalidOperationException())));
        var failed=registry.Scan(0,"save",_=>null);
        Assert.Null(failed.Snapshot);
        Assert.Equal("container-read-failed",Assert.Single(failed.Issues).Code);
        Assert.True(registry.Remove("chest"));
        Assert.True(registry.Register(new Container("chest",()=>new[]{
            new ObservedInventorySlot(new("game","player","0"),null,1)})));
        var invalid=registry.Scan(0,"save",_=>null);
        Assert.Null(invalid.Snapshot);
        Assert.Equal("invalid-container-observation",Assert.Single(invalid.Issues).Code);
        Assert.True(registry.Remove("chest"));
        Assert.NotNull(registry.Scan(0,"save",_=>null).Snapshot);
    }
}
