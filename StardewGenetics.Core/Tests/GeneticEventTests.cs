using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.Events;

namespace StardewGenetics.Tests;

public sealed class GeneticEventTests
{
    [Fact]
    public void DispatchOnlyCommittedAndIsolateSubscriberFailure()
    {
        var defs=new DefinitionRegistry();
        var store=new InMemoryCoreTransactionStore(CoreSaveState.Create(defs,"save").Export(0));
        var tx=new CoreTransactions(store,s=>CoreSaveState.TryRestore(defs,"save",s,out var state)?state:null);
        var dispatcher=new GeneticEventDispatcher();
        var seen=new List<GeneticEvent>();
        dispatcher.Subscribe("a",_=>throw new InvalidOperationException());
        dispatcher.Subscribe("b",seen.Add);
        var result=tx.Prepare("id","fp",0,_=>true,out var plan,
            new[]{new GeneticEventDraft(GeneticEventTypes.MaterialCreated,"m","{}")});
        Assert.Empty(dispatcher.Dispatch(result));
        Assert.Empty(seen);
        Assert.Single(dispatcher.Dispatch(tx.Commit(plan!)));
        Assert.Single(seen);
        Assert.Equal(1L,seen[0].Revision);
        Assert.Empty(dispatcher.Dispatch(tx.Commit(plan!)));
        Assert.Single(seen);
        Assert.Single(store.Find("id")!.Events);
    }
}
