using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostPlantingInputPolicyTests
{
    [Theory]
    [InlineData(false,false,false)]
    [InlineData(false,true,false)]
    [InlineData(true,false,false)]
    [InlineData(true,true,true)]
    public void InterceptsOnlyOrdinarySeedsWithExplicitSeedMapping(
        bool isOrdinarySeed,bool hasExplicitSeedMapping,bool expected)
    {
        Assert.Equal(expected,HostPlantingInputPolicy.ShouldIntercept(
            isOrdinarySeed,hasExplicitSeedMapping));
    }

    [Fact]
    public void InterceptedAttemptNeverReturnsSuccessToVanillaPlacementAction()
    {
        Assert.False(HostPlantingInputPolicy.VanillaPlacementResultForInterceptedAttempt);
    }

    [Theory]
    [InlineData(0,0,true,0,0)]
    [InlineData(63,63,true,0,0)]
    [InlineData(64,64,true,1,1)]
    [InlineData(127,191,true,1,2)]
    [InlineData(-1,64,false,0,0)]
    [InlineData(64,-1,false,0,0)]
    public void ConvertsPlacementPixelsToTilesAndRejectsNegativeCoordinates(
        int pixelX,int pixelY,bool expectedValid,int expectedTileX,int expectedTileY)
    {
        bool valid=HostPlantingInputPolicy.TryGetTileCoordinates(
            pixelX,pixelY,out int tileX,out int tileY);

        Assert.Equal(expectedValid,valid);
        Assert.Equal(expectedTileX,tileX);
        Assert.Equal(expectedTileY,tileY);
    }
}
