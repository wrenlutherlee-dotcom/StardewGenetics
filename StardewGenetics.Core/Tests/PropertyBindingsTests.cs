using StardewGenetics.Core.Integration;
namespace StardewGenetics.Tests;
public sealed class PropertyBindingsTests
{
    [Fact]
    public void AppliesAbsoluteValuesAndRejectsStaleRevision()
    {
        double growth=100;long revision=1;string[] color={"red"};
        var adapter=new PropertyBindings("plant",()=>revision,
            new[]{new NumericPropertyBinding("growth",()=>growth,v=>growth=v)},
            new[]{new DiscretePropertyBinding("color",()=>color,v=>color=v.ToArray())});
        var plan=PropertyWritePlanning.Prepare(adapter.Read("plant")!,
            new[]{new NumericPropertyTarget("growth",100,125)},new[]{new DiscretePropertyTarget("color",new[]{"blue"})})!;
        revision++;
        Assert.Equal(PropertyApplicationStatus.Conflict,PropertyApplication.Apply(adapter,plan));
        revision--;
        Assert.Equal(PropertyApplicationStatus.Applied,PropertyApplication.Apply(adapter,plan));
        Assert.Equal(125d,growth);Assert.Equal("blue",color.Single());
    }
    [Fact]
    public void FailedSetterAttemptsCompensationAndRequiresRecovery()
    {
        double a=1,b=2;
        var adapter=new PropertyBindings("plant",()=>1,
            new[]{new NumericPropertyBinding("a",()=>a,v=>a=v),
                new NumericPropertyBinding("b",()=>b,v=>{b=v;if(v==4)throw new InvalidOperationException();})},
            Array.Empty<DiscretePropertyBinding>());
        var plan=PropertyWritePlanning.Prepare(adapter.Read("plant")!,
            new[]{new NumericPropertyTarget("a",1,3),new NumericPropertyTarget("b",2,4)},Array.Empty<DiscretePropertyTarget>())!;
        Assert.Equal(PropertyApplicationStatus.RecoveryRequired,PropertyApplication.Apply(adapter,plan));
        Assert.Equal(1d,a);Assert.Equal(2d,b);
    }
}
