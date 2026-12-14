using StardewGenetics.Core.Operations;
namespace StardewGenetics.Tests;
public sealed class CalculationRandomTests
{
    [Fact]
    public void StableAcrossInstancesAndSeparatedByDomainAndSave()
    {
        var key=Enumerable.Range(0,32).Select(x=>(byte)x).ToArray();
        var a=new CalculationRandom(key);
        var b=new CalculationRandom(key);
        int[] Draw(Random r)=>Enumerable.Range(0,8).Select(_=>r.Next()).ToArray();
        var first=Draw(a.Create("save-a","engineering","id","fp"));
        Assert.Equal(first,Draw(b.Create("save-a","engineering","id","fp")));
        Assert.False(first.SequenceEqual(Draw(b.Create("save-b","engineering","id","fp"))));
        Assert.False(first.SequenceEqual(Draw(b.Create("save-a","reproduction","id","fp"))));
        Assert.False(first.SequenceEqual(Draw(b.Create("save-a","engineering","id","other"))));
    }
}
