using StardewGenetics.Core.Integration;
namespace StardewGenetics.Tests;
public sealed class GrowthBaselineStateTests
{
    [Fact]
    public void RoundTripAndRecalculateWithoutCompounding()
    {
        var state=new GrowthBaselineState(1,"save","plant",new[]{2,0,8},new[]{2,0,8});
        var next=GrowthBaselineStateCodec.Prepare(state,state.LastApplied,1.25)!;
        Assert.Equal(8,next.LastApplied.Sum());
        var restored=GrowthBaselineStateCodec.Decode(GrowthBaselineStateCodec.Encode(next),"save","plant")!;
        Assert.Equal(next.LastApplied,GrowthBaselineStateCodec.Prepare(restored,restored.LastApplied,1.25)!.LastApplied);
        Assert.Equal(state.Baseline,GrowthBaselineStateCodec.Prepare(restored,restored.LastApplied,1)!.LastApplied);
        Assert.Null(GrowthBaselineStateCodec.Prepare(restored,new[]{1,0,4},1.25));
        Assert.Null(GrowthBaselineStateCodec.Decode(GrowthBaselineStateCodec.Encode(next),"other","plant"));
        Assert.Null(GrowthBaselineStateCodec.Decode("{","save","plant"));
    }
}
