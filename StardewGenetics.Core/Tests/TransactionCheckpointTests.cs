using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
namespace StardewGenetics.Tests;
public sealed class TransactionCheckpointTests
{
    [Fact]
    public void RestoredReceiptPreventsDuplicateCommit()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot s)=>core.TryRestoreSave("save",s,out var state)?state:null;
        var store=new InMemoryCoreTransactionStore(core.CreateSave("save").Export(0));
        var tx=new CoreTransactions(store,Restore);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("id","fp",0,_=>true,out var prepared).Status);
        Assert.Equal(TransactionStatus.Committed,tx.Commit(prepared!).Status);
        var json=TransactionCheckpointCodec.Encode(store.Export());
        Assert.True(TransactionCheckpointCodec.TryDecode(json,out var checkpoint));
        Assert.True(InMemoryCoreTransactionStore.TryRestore(checkpoint!,Restore,out var restored));
        var retry=new CoreTransactions(restored!,Restore);
        Assert.Equal(TransactionStatus.Reused,retry.Commit(prepared!).Status);
        Assert.Equal(1,restored!.Read().Revision);
        Assert.False(TransactionCheckpointCodec.TryDecode("{}",out _));
    }
}
