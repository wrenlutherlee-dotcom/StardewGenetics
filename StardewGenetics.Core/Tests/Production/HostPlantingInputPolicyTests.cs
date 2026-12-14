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
}
