using StardewGenetics.Core.Integration;
namespace StardewGenetics.Tests;
public sealed class DiscreteEffectProjectionTests
{
    [Fact]
    public void SingleColorUsesPriorityAndRestoresBaseline()
    {
        var b=new[]{new DiscretePropertyBaseline("color",DiscretePropertyMode.Single,new[]{"white"},new[]{"white","red","blue"})};
        var red=new DiscretePropertyModifier("color","a",DiscreteModifierMode.Override,new[]{"red"},1);
        var blue=new DiscretePropertyModifier("color","b",DiscreteModifierMode.Override,new[]{"blue"},1);
        Assert.Null(DiscreteEffectProjection.Calculate(b,new[]{red,blue}));
        Assert.Equal("blue",DiscreteEffectProjection.Calculate(b,new[]{red,blue with {Priority=2}})!.Single().Values.Single());
        Assert.Equal("white",DiscreteEffectProjection.Calculate(b,Array.Empty<DiscretePropertyModifier>())!.Single().Values.Single());
        Assert.Null(DiscreteEffectProjection.Calculate(b,new[]{red with {Mode=DiscreteModifierMode.Add}}));
    }
    [Fact]
    public void SetSupportsMultipleCategoriesAndRejectsContradictions()
    {
        var b=new[]{new DiscretePropertyBaseline("adaptation",DiscretePropertyMode.Set,new[]{"cold"},new[]{"cold","heat","dry"})};
        var add=new DiscretePropertyModifier("adaptation","a",DiscreteModifierMode.Add,new[]{"heat","dry"});
        var remove=new DiscretePropertyModifier("adaptation","b",DiscreteModifierMode.Remove,new[]{"cold"});
        Assert.Equal(new[]{"dry","heat"},DiscreteEffectProjection.Calculate(b,new[]{add,remove})!.Single().Values);
        Assert.Null(DiscreteEffectProjection.Calculate(b,new[]{add,remove with {Values=new[]{"heat"}}}));
        Assert.Null(DiscreteEffectProjection.Calculate(b,new[]{add with {Values=new[]{"unknown"}}}));
        Assert.Null(DiscreteEffectProjection.Calculate(b,new[]{add,add}));
    }
}
