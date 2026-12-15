using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Tests;

public sealed class PollinationCycleIdentityTests
{
    [Fact]
    public void IdentitySeparatesPlantsAndCycles()
    {
        var id=PollinationCycleIdentity.Create("plant",0);
        Assert.Equal(id,PollinationCycleIdentity.Create("plant",0));
        Assert.NotEqual(id,PollinationCycleIdentity.Create("plant",1));
        Assert.NotEqual(id,PollinationCycleIdentity.Create("other",0));
        Assert.Equal(id+":seed",PollinationOffspringRegistration.MaterialId("plant",0));
        Assert.Throws<ArgumentException>(()=>PollinationCycleIdentity.Create(" ",0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>PollinationCycleIdentity.Create("plant",-1));
    }

    [Fact]
    public void CommittedCycleCannotExecuteAgainAfterCheckpointRestore()
    {
        var defs=new DefinitionRegistry();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
            CoreSaveState.TryRestore(defs,"save",snapshot,out var state)?state:null;
        var store=new InMemoryCoreTransactionStore(CoreSaveState.Create(defs,"save").Export(0));
        var id=PollinationCycleIdentity.Create("plant",0);
        var transactions=new CoreTransactions(store,Restore);
        Assert.Equal(TransactionStatus.Prepared,transactions.Prepare(id,id,0,_=>true,out var prepared).Status);
        Assert.Equal(TransactionStatus.Committed,transactions.Commit(prepared!).Status);
        Assert.True(InMemoryCoreTransactionStore.TryRestore(store.Export(),Restore,out var restored));
        var replay=new CoreTransactions(restored!,Restore);
        Assert.Equal(TransactionStatus.Reused,replay.Prepare(id,id,1,_=>throw new InvalidOperationException("Unexpected replay"),out var duplicate).Status);
        Assert.Null(duplicate);
        Assert.Equal(1L,restored!.Read().Revision);
    }
}
