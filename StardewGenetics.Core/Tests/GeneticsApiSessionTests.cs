using StardewGenetics.Core.Api;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Tests;

public sealed class GeneticsApiSessionTests
{
    [Fact]
    public void ScopedEventsFilterAndClose()
    {
        var core=new GeneticsCore();
        var dispatcher=new GeneticEventDispatcher();
        var session=new GeneticsApiSession(core,core.CreateSave("save"),"r",dispatcher,
            (_,_)=>true,(_,_,_)=>true,(owner,e)=>owner=="a");
        var a=session.ForOwner("a");
        var b=session.ForOwner("b");
        var seen=new List<GeneticEvent>();
        Assert.True(a.Events.Subscribe("sub","type",seen.Add));
        Assert.True(b.Events.Subscribe("sub","type",seen.Add));
        var receipt=new TransactionReceipt("tx","fp",1) {Events=new[]{
            new GeneticEvent("tx",0,1,"type","m","{}"),
            new GeneticEvent("tx",1,1,"other","m","{}")
        }};
        Assert.Empty(dispatcher.Dispatch(new(TransactionStatus.Committed,receipt)));
        Assert.Single(seen);
        Assert.Equal(RegistrationStatus.Closed,a.Registry.RegisterSchema(null!));
        session.Close();
        dispatcher.Dispatch(new(TransactionStatus.Committed,receipt));
        Assert.Single(seen);
        Assert.Throws<InvalidOperationException>(()=>a.Resources.FindMaterial("m"));
        Assert.False(a.Events.Subscribe("new","type",seen.Add));
    }
}
