using StardewGenetics.Core.Integration;
namespace StardewGenetics.Tests;
public sealed class PropertyWritePlanTests
{
    [Fact]
    public void RejectsStaleObservationsAndSnapshotsDiscreteValues()
    {
        var colors=new[]{"red"};
        var target=new[]{"blue"};
        var observed=new PropertyObservation("plant",4,new[]{new ObservedNumericProperty("growth",100)},
            new[]{new ObservedDiscreteProperty("color",colors)});
        var plan=PropertyWritePlanning.Prepare(observed,new[]{new NumericPropertyTarget("growth",100,125)},
            new[]{new DiscretePropertyTarget("color",target)})!;
        Assert.True(plan.Matches(observed));
        Assert.False(plan.Matches(observed with {Revision=5}));
        Assert.False(plan.Matches(observed with {SubjectId="other"}));
        Assert.False(plan.Matches(observed with {Numeric=new[]{new ObservedNumericProperty("growth",101)}}));
        Assert.Equal(125d,plan.Numeric.Single().After);
        target[0]="green";
        Assert.Equal("blue",plan.Discrete.Single().After.Single());
        colors[0]="yellow";
        Assert.False(plan.Matches(observed));
        Assert.Equal("red",plan.Discrete.Single().Before.Single());
        Assert.Null(PropertyWritePlanning.Prepare(observed,Array.Empty<NumericPropertyTarget>(),
            new[]{new DiscretePropertyTarget("color",target)}));
    }
}
