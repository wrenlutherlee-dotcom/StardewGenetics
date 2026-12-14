using StardewGenetics.Core.Integration;
namespace StardewGenetics.Tests;
public sealed class GrowthPhaseProjectionTests
{
    [Fact]
    public void PreservesPositivePhasesAndZeroPhases()
    {
        var baseline=new[]{2,0,3,5};
        Assert.Equal(baseline,GrowthPhaseProjection.Calculate(baseline,1));
        var faster=GrowthPhaseProjection.Calculate(baseline,2)!;
        Assert.Equal(5,faster.Sum());
        Assert.Equal(0,faster[1]);
        Assert.All(new[]{0,2,3},i=>Assert.True(faster[i]>=1));
        Assert.Equal(new[]{1,0,1,1},GrowthPhaseProjection.Calculate(baseline,100));
        Assert.Equal(20,GrowthPhaseProjection.Calculate(baseline,.5)!.Sum());
        Assert.Equal(faster,GrowthPhaseProjection.Calculate(baseline,2));
        Assert.Null(GrowthPhaseProjection.Calculate(baseline,0));
        Assert.Null(GrowthPhaseProjection.Calculate(new[]{-1},1));
    }
}
