using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Tests;

public sealed class CoreTransactionTests
{
    [Fact]
    public void CandidateIsIsolatedAndCommitIsIdempotent()
    {
        var defs=new DefinitionRegistry();
        var store=new InMemoryCoreTransactionStore(CoreSaveState.Create(defs,"save").Export(0));
        var tx=new CoreTransactions(store,s=>CoreSaveState.TryRestore(defs,"save",s,out var state)?state:null);
        Assert.Equal(TransactionStatus.Rejected,tx.Prepare("bad","f",0,s=>{
            s.Extensions.TryWrite("pack","key",1,"bad",0);return false;
        },out _).Status);
        Assert.Empty(store.Read().Extensions.Entries);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("a","f",0,s=>
            s.Extensions.TryWrite("pack","key",1,"good",0),out var a).Status);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("b","g",0,s=>true,out var b).Status);
        Assert.Empty(store.Read().Extensions.Entries);
        Assert.Equal(TransactionStatus.Committed,tx.Commit(a!).Status);
        Assert.Equal(TransactionStatus.Reused,tx.Commit(a!).Status);
        Assert.Equal(TransactionStatus.Conflict,tx.Commit(b!).Status);
        Assert.Equal("good",Assert.Single(store.Read().Extensions.Entries).Payload);
        Assert.Equal(1L,store.Read().Revision);
    }
}
