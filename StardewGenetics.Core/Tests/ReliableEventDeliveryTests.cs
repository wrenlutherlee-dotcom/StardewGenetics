using StardewGenetics.Core.Events;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
namespace StardewGenetics.Tests;
public sealed class ReliableEventDeliveryTests
{
    [Fact]
    public void FailedEventRetriesAfterRestoreWithoutReplayingAcknowledgedEvent()
    {
        var state=new GeneticsCore().CreateSave("save").Export(1);
        var receipt=new TransactionReceipt("tx","fp",1){Events=new[]{
            new GeneticEvent("tx",0,1,"created","a",""),
            new GeneticEvent("tx",1,1,"created","b","")}};
        var checkpoint=new TransactionCheckpoint(1,state,new[]{receipt});
        var delivery=new ReliableEventDelivery();
        EventDeliverySnapshot? saved=null;
        var result=delivery.Deliver("subscriber",checkpoint,e=>{if(e.Index==1)throw new InvalidOperationException();},s=>saved=s);
        Assert.Equal(1,result.Delivered);
        Assert.NotNull(result.Failure);
        var restored=new ReliableEventDelivery();
        Assert.True(restored.Restore(saved!));
        var seen=new List<int>();
        Assert.Equal(1,restored.Deliver("subscriber",checkpoint,e=>seen.Add(e.Index),_=>{}).Delivered);
        Assert.Equal(new[]{1},seen);
        Assert.Equal(0,restored.Deliver("subscriber",checkpoint,e=>throw new Exception(),_=>{}).Delivered);
    }
}
