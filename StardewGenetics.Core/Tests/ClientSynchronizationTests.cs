using StardewGenetics.Core.Integration;
namespace StardewGenetics.Tests;
public sealed class ClientSynchronizationTests
{
    [Fact]
    public void DeltaUpdatesRemovesAndRejectsWrongScopeOrRevision()
    {
        var h=new GeneticHandshake(1,"save","rules");
        var before=new GeneticSyncView(h,"player",1,new[]{new SyncResource("a","old"),new SyncResource("b","remove")});
        var after=new GeneticSyncView(h,"player",3,new[]{new SyncResource("a","new"),new SyncResource("c","add")});
        var delta=GeneticSynchronization.Difference(before,after)!;
        var cache=new GeneticClientCache(h,"player");
        Assert.False(cache.Apply(delta));
        Assert.True(cache.Replace(before));
        Assert.False(cache.Apply(delta with {ScopeId="other"}));
        Assert.False(cache.Apply(delta with {BaseRevision=2}));
        Assert.True(cache.Apply(delta));
        Assert.Equal(after.Resources.ToArray(),cache.Read()!.Resources.ToArray());
        Assert.False(cache.Apply(delta));
        Assert.False(cache.Replace(before));
        cache.Clear();
        Assert.True(cache.Replace(after));
    }
}
