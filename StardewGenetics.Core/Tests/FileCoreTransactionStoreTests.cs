using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
namespace StardewGenetics.Tests;
public sealed class FileCoreTransactionStoreTests
{
    [Fact]
    public void ReopenPreservesCommittedReceiptAndRejectsCorruptFile()
    {
        var dir=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        var path=Path.Combine(dir,"checkpoint.json");
        var core=new GeneticsCore();
        var initial=core.CreateSave("save").Export(0);
        CoreSaveState? Restore(CoreSaveSnapshot s)=>core.TryRestoreSave("save",s,out var state)?state:null;
        try
        {
            using(var store=new FileCoreTransactionStore(path,initial,Restore))
            {
                var tx=new CoreTransactions(store,Restore);
                Assert.Equal(TransactionStatus.Prepared,tx.Prepare("id","fp",0,_=>true,out var prepared).Status);
                Assert.Equal(TransactionStatus.Committed,tx.Commit(prepared!).Status);
            }
            using(var store=new FileCoreTransactionStore(path,initial,Restore))
            {
                Assert.Equal(1,store.Read().Revision);
                Assert.Equal("fp",store.Find("id")!.Fingerprint);
            }
            File.WriteAllText(path,"broken");
            Assert.Throws<InvalidDataException>(()=>new FileCoreTransactionStore(path,initial,Restore));
            Assert.Equal("broken",File.ReadAllText(path));
        }
        finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
    }
}
