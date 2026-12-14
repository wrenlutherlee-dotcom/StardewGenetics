using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostMaturityCycleMarkerTests
{
    [Fact]
    public void NewMaturityCyclePersistsItsOriginalPendingTimestamp()
    {
        Assert.True(HostMaturityCycleMarker.TryBegin(
            null,"save","plant",12345,out var marker,out var completed));

        Assert.NotNull(marker);
        Assert.False(completed);
        Assert.Equal(0,marker!.Cycle);
        Assert.Equal(12345,marker.PendingTick);

        Assert.True(HostMaturityCycleMarker.TryBegin(
            marker.Encode(),"save","plant",99999,out var retried,out completed));
        Assert.Equal(12345,retried!.PendingTick);
        Assert.False(completed);
    }

    [Fact]
    public void CompletedCycleIsIdempotentlyRecognized()
    {
        var marker=new HostMaturityCycleMarker(1,"save","plant",0,12345,false).Complete();

        Assert.True(HostMaturityCycleMarker.TryBegin(
            marker.Encode(),"save","plant",99999,out var restored,out var completed));

        Assert.True(completed);
        Assert.Equal(marker,restored);
    }

    [Theory]
    [InlineData("save-other","plant")]
    [InlineData("save","plant-other")]
    public void MarkerCannotBeReusedForAnotherSaveOrPlant(string saveId,string materialId)
    {
        var marker=new HostMaturityCycleMarker(1,"save","plant",0,12345,false);

        Assert.False(HostMaturityCycleMarker.TryBegin(
            marker.Encode(),saveId,materialId,99999,out _,out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("{\"Version\":2,\"SaveId\":\"save\",\"MaterialId\":\"plant\",\"Cycle\":0,\"PendingTick\":1,\"Completed\":false}")]
    [InlineData("{\"Version\":1,\"SaveId\":\"save\",\"MaterialId\":\"plant\",\"Cycle\":-1,\"PendingTick\":1,\"Completed\":false}")]
    public void InvalidOrUnsupportedMarkerIsRejected(string raw)
    {
        Assert.False(HostMaturityCycleMarker.TryBegin(
            raw,"save","plant",12345,out _,out _));
    }
}
