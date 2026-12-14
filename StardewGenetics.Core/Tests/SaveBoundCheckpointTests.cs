using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
namespace StardewGenetics.Tests;
public sealed class SaveBoundCheckpointTests
{
    [Fact]
    public void UnsavedTransactionsDisappearAndSavedReceiptsSurvive()
    {
        var core=new GeneticsCore();
        var initial=core.CreateSave("save").Export(0);
        CoreSaveState? Restore(CoreSaveSnapshot s)=>core.TryRestoreSave("save",s,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(initial,null,Restore);
        var tx=new CoreTransactions(session.Store,Restore);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("first","fp",0,_=>true,out var first).Status);
        Assert.Equal(TransactionStatus.Committed,tx.Commit(first!).Status);
        var saved=session.Capture();
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("second","fp",1,_=>true,out var second).Status);
        Assert.Equal(TransactionStatus.Committed,tx.Commit(second!).Status);
        var reopened=SaveBoundCheckpoint.Open(initial,saved,Restore);
        Assert.Equal(1,reopened.Store.Read().Revision);
        Assert.NotNull(reopened.Store.Find("first"));
        Assert.Null(reopened.Store.Find("second"));
        Assert.Throws<InvalidDataException>(()=>SaveBoundCheckpoint.Open(initial,"broken",Restore));
    }
}
