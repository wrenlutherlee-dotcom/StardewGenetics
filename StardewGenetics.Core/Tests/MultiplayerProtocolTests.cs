using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.Integration;
namespace StardewGenetics.Tests;
public sealed class MultiplayerProtocolTests
{
    [Fact]
    public void HostRejectsMismatchAndReusesCommittedRequest()
    {
        var core=new GeneticsCore();
        var store=new InMemoryCoreTransactionStore(core.CreateSave("save").Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot s)=>core.TryRestoreSave("save",s,out var state)?state:null;
        var tx=new CoreTransactions(store,Restore);
        var handshake=new GeneticHandshake(1,"save","rules");
        int calls=0;
        var host=new GeneticHostProtocol(handshake,store,(peer,request)=>peer=="player",
            (id,fp,request)=>{
                calls++;
                var result=tx.Prepare(id,fp,request.ExpectedRevision,_=>true,out var prepared);
                return result.Status==TransactionStatus.Prepared?tx.Commit(prepared!):result;
            },()=>false);
        var request=new GeneticClientRequest("1","save","rules",0,"pack.operation","{}");
        Assert.Equal(GeneticRequestStatus.Incompatible,host.Handle("player",handshake with {RuntimeRevision="other"},request).Status);
        Assert.Equal(GeneticRequestStatus.Unauthorized,host.Handle("other",handshake,request).Status);
        Assert.Equal(GeneticRequestStatus.Accepted,host.Handle("player",handshake,request).Status);
        Assert.Equal(GeneticRequestStatus.Reused,host.Handle("player",handshake,request).Status);
        Assert.Equal(GeneticRequestStatus.Conflict,host.Handle("player",handshake,request with {Payload="changed"}).Status);
        Assert.Equal(GeneticRequestStatus.Conflict,host.Handle("player",handshake,request with {RequestId="2"}).Status);
        Assert.Equal(1,calls);
    }
}
