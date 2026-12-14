using StardewGenetics.Core.Integration;
namespace StardewGenetics.Tests;
public sealed class NumericEffectProjectionTests
{
    private static readonly NumericPropertyBaseline[] Baselines={new("growth",100,0,200)};
    [Fact]
    public void RecalculationDoesNotCompoundAndRemovalRestoresBaseline()
    {
        var modifiers=new[]{new NumericPropertyModifier("growth","gene.a",NumericModifierMode.Multiply,1.25)};
        var first=NumericEffectProjection.Calculate(Baselines,modifiers)!;
        var second=NumericEffectProjection.Calculate(Baselines,modifiers)!;
        Assert.Equal(125d,first.Single().Value);
        Assert.Equal(first.Single(),second.Single());
        Assert.Equal(100d,NumericEffectProjection.Calculate(Baselines,Array.Empty<NumericPropertyModifier>())!.Single().Value);
    }
    [Fact]
    public void AggregatesDeterministicallyAndRejectsConflictingOverrides()
    {
        var add=new NumericPropertyModifier("growth","a",NumericModifierMode.Add,20);
        var multiply=new NumericPropertyModifier("growth","b",NumericModifierMode.Multiply,1.5);
        Assert.Equal(180d,NumericEffectProjection.Calculate(Baselines,new[]{multiply,add})!.Single().Value);
        var first=new NumericPropertyModifier("growth","c",NumericModifierMode.Override,50,1);
        var second=new NumericPropertyModifier("growth","d",NumericModifierMode.Override,60,1);
        Assert.Null(NumericEffectProjection.Calculate(Baselines,new[]{first,second}));
        Assert.Equal(60d,NumericEffectProjection.Calculate(Baselines,new[]{first,second with {Priority=2},add})!.Single().Value);
        Assert.Null(NumericEffectProjection.Calculate(Baselines,new[]{add,add}));
        Assert.Equal(200d,NumericEffectProjection.Calculate(Baselines,new[]{multiply with {Value=10}})!.Single().Value);
    }
}
