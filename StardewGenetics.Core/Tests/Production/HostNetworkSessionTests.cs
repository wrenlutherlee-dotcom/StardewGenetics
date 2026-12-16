using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostNetworkSessionTests
{
    private static readonly GeneticHandshake Handshake=new(1,"stardew:42","runtime");
    private const long Actor=2, Host=1;
    private const string Mod="StardewGenetics.Host";

    private sealed class Fixture
    {
        internal readonly HostNetworkSession Session=new(Handshake);
        internal readonly List<NetworkPacket> Replies=new();
        internal int ManagedEntityExecutions;
        internal NetworkPacket? Receive(NetworkPacket p,long sender=Actor,long now=100,bool ready=true,
            string mod=Mod,string type=HostNetworkWire.MessageType,bool connected=true)
        {
            if(!HostNetworkWire.TrustedSource(mod,type,Mod,sender,Host,connected,false,true,Host)||
                !Session.Admit(sender,now))return null;
            return HostNetworkWire.TryDecode(HostNetworkWire.Encode(p),out var decoded)&&decoded!=null
                ?Session.Receive(sender,decoded,now,ready):null;
        }
        internal NetworkPacket Challenge(long actor=Actor,long now=100)
            =>Receive(NetworkPacket.Hello(Handshake,actor),actor,now)!;
        internal NetworkPacket Confirm(NetworkPacket c,long now=100)
            =>Receive(c with {Kind="confirm",Status=""},c.Actor,now)!;
        internal NetworkPacket Request(NetworkPacket c)=>c with {Kind="request",Status="",
            Operation=HostNetworkWire.Probe,RequestId=Guid.NewGuid().ToString("N")};
        internal void Drain(long now=100,bool ready=true,Func<long,bool>? connected=null)
            =>Session.Drain(now,ready,connected??(_=>true),(_,p)=>{
                Replies.Add(p);
                // 任意被允许的非探测操作均会触发业务边界；A3.1 必须永远不开放。
                if(p.Status=="Accepted"&&p.Operation!=HostNetworkWire.Probe)ManagedEntityExecutions++;
            });
        internal void NoManagedExecution()
        {
            Assert.Equal(0,ManagedEntityExecutions);
            Assert.All(Replies,p=>Assert.Equal(HostNetworkWire.Probe,p.Operation));
        }
    }

    [Fact]
    public void NormalHandshakeAndProbeAreProtocolOnly()
    {
        var f=new Fixture();
        var client=new HostNetworkClient(Handshake,Actor);
        var hello=client.Tick(100)!;
        var challenge=f.Receive(hello)!;
        Assert.False(client.Ready);
        var confirm=client.Receive(challenge,true,100)!;
        var ready=f.Receive(confirm)!;
        var probe=client.Receive(ready,true,100)!;
        Assert.True(client.Ready);
        Assert.Null(client.Cache!.Read());
        Assert.Null(f.Receive(probe));
        f.Drain();
        Assert.Single(f.Replies);
        Assert.Equal("Accepted",f.Replies[0].Status);
        client.Receive(f.Replies[0],true,100);
        Assert.Equal(NetworkStatus.Accepted,client.LastResult);
        f.NoManagedExecution();
    }

    [Theory]
    [InlineData(2,"stardew:42","runtime")]
    [InlineData(1,"stardew:wrong","runtime")]
    [InlineData(1,"stardew:42","wrong")]
    public void IncompatibleHandshakeNeverEnqueues(int version,string save,string revision)
    {
        var f=new Fixture();
        var hello=NetworkPacket.Hello(new GeneticHandshake(version,save,revision),Actor);
        Assert.Equal("Rejected",f.Receive(hello)!.Status);
        f.Drain();
        Assert.Empty(f.Replies);
        f.NoManagedExecution();
    }

    [Fact]
    public void UnconfirmedAndWrongSessionRequestsAreRejected()
    {
        var f=new Fixture();
        var c=f.Challenge();
        var request=f.Request(c);
        Assert.Equal("Rejected",f.Receive(request)!.Status);
        Assert.Equal("SessionMismatch",f.Receive(request with {Session=Guid.NewGuid().ToString("N")})!.Status);
        Assert.Equal("SessionMismatch",f.Receive(request with {Connection=Guid.NewGuid().ToString("N")})!.Status);
        Assert.Equal("SessionMismatch",f.Receive(request with {ExpiresAt=request.ExpiresAt+1})!.Status);
        f.Drain();
        Assert.Empty(f.Replies);
        f.NoManagedExecution();
    }

    [Fact]
    public void SpoofedActorWrongModAndUnknownPeerNeverEnqueue()
    {
        var f=new Fixture();
        var c=f.Challenge();
        f.Confirm(c);
        var request=f.Request(c);
        Assert.Equal("Rejected",f.Receive(request,sender:3)!.Status);
        Assert.Equal("SessionMismatch",f.Receive(request with {Actor=3},sender:3)!.Status);
        Assert.Null(f.Receive(request,mod:"other.mod"));
        Assert.Null(f.Receive(request,type:"unrelated"));
        Assert.Null(f.Receive(request,connected:false));
        f.Drain();
        Assert.Empty(f.Replies);
        f.NoManagedExecution();
    }

    [Fact]
    public void UnknownAndMalformedOperationsCannotExecute()
    {
        var f=new Fixture();
        var c=f.Challenge();
        f.Confirm(c);
        var request=f.Request(c);
        Assert.Equal("InvalidRequest",f.Receive(request with {Operation="inventory.split"})!.Status);
        Assert.Equal("InvalidRequest",f.Receive(request with {RequestId=""})!.Status);
        var raw=HostNetworkWire.Encode(request);
        foreach(var input in new[]{"{", "[]", new string('x',HostNetworkWire.MaxBytes+1),
            raw.Replace("\"Actor\":2","\"Actor\":\"2\""),
            raw.Replace("\"Kind\":","\"Extra\":1,\"Kind\":"),
            raw.Replace("\"Kind\":","\"Kind\":\"request\",\"Kind\":"),
            raw.Replace("\"Operation\":\"protocol.probe\"","\"Operation\":null")})
            Assert.False(HostNetworkWire.TryDecode(input,out _));
        f.Drain();
        Assert.Empty(f.Replies);
        f.NoManagedExecution();
    }

    [Fact]
    public void NotReadyOrExpiredRequestCannotExecute()
    {
        var f=new Fixture();
        Assert.Equal("Unavailable",f.Receive(NetworkPacket.Hello(Handshake,Actor),ready:false)!.Status);
        var c=f.Challenge();
        f.Confirm(c);
        var request=f.Request(c);
        Assert.Equal("Unavailable",f.Receive(request,ready:false)!.Status);
        Assert.Equal("SessionMismatch",f.Receive(request,now:c.ExpiresAt)!.Status);
        // 独立时间线验证队列超时，而非混用倒退的时钟。
        var g=new Fixture();
        var gc=g.Challenge();
        g.Confirm(gc);
        Assert.Null(g.Receive(g.Request(gc)));
        g.Drain(100+HostNetworkSession.QueueMs);
        Assert.Equal("Rejected",Assert.Single(g.Replies).Status);
        g.NoManagedExecution();
        f.NoManagedExecution();
    }

    [Fact]
    public void SavingAfterEnqueueRejectsProbe()
    {
        var f=new Fixture();
        var c=f.Challenge();
        f.Confirm(c);
        Assert.Null(f.Receive(f.Request(c)));
        f.Drain(ready:false);
        Assert.Equal("Unavailable",Assert.Single(f.Replies).Status);
        f.NoManagedExecution();
    }

    [Fact]
    public void SavingBoundaryInvalidatesQueuedAndPreviouslyConfirmedRequests()
    {
        var f=new Fixture();
        var c=f.Challenge();
        f.Confirm(c);
        var request=f.Request(c);
        Assert.Null(f.Receive(request));
        f.Session.Suspend();
        Assert.Equal(0,f.Session.QueueCount);
        Assert.Equal("SessionMismatch",f.Receive(request)!.Status);
        f.Drain();
        Assert.Empty(f.Replies);
        f.NoManagedExecution();
    }

    [Fact]
    public void DuplicatePendingAndCompletedProbeAreNotRequeued()
    {
        var f=new Fixture();
        var c=f.Challenge();
        f.Confirm(c);
        var request=f.Request(c);
        Assert.Null(f.Receive(request));
        Assert.Null(f.Receive(request));
        Assert.Equal(1,f.Session.QueueCount);
        f.Drain();
        Assert.Single(f.Replies);
        Assert.Equal("Accepted",f.Receive(request)!.Status);
        Assert.Equal("Conflict",f.Receive(request with {Operation="inventory.split"})!.Status);
        Assert.Equal(0,f.Session.QueueCount);
        f.NoManagedExecution();
    }

    [Fact]
    public void QueueAndRateAreBounded()
    {
        var f=new Fixture();
        var c=f.Challenge();
        f.Confirm(c);
        for(int i=0;i<HostNetworkSession.MaxQueue;i++)
            Assert.Null(f.Receive(f.Request(c),now:100+(i/8)*1000));
        Assert.Equal(HostNetworkSession.MaxQueue,f.Session.QueueCount);
        Assert.Equal("Unavailable",f.Receive(f.Request(c),now:9000)!.Status);
        f.Drain(9000);
        Assert.Equal("Unavailable",f.Receive(f.Request(c),now:9000)!.Status);
        var g=new Fixture();
        for(int i=0;i<HostNetworkSession.MaxPerSecond;i++)Assert.True(g.Session.Admit(Actor,100));
        Assert.False(g.Session.Admit(Actor,100));
        Assert.True(g.Session.Admit(Actor,1100));
        f.NoManagedExecution();
        g.NoManagedExecution();
    }

    [Fact]
    public void DisconnectAndReloadInvalidateOldConnection()
    {
        var f=new Fixture();
        var c=f.Challenge();
        f.Confirm(c);
        var request=f.Request(c);
        Assert.Null(f.Receive(request));
        f.Session.Disconnect(Actor);
        Assert.Equal(0,f.Session.QueueCount);
        var next=f.Challenge(now:200);
        f.Confirm(next,200);
        Assert.NotEqual(c.Connection,next.Connection);
        Assert.Equal("SessionMismatch",f.Receive(request,now:200)!.Status);
        var reloaded=new Fixture();
        var fresh=reloaded.Challenge(now:200);
        reloaded.Confirm(fresh,200);
        Assert.NotEqual(c.Session,fresh.Session);
        Assert.Equal("SessionMismatch",reloaded.Receive(request,now:200)!.Status);
        f.Drain(200);
        reloaded.Drain(200);
        Assert.Empty(f.Replies);
        Assert.Empty(reloaded.Replies);
        f.NoManagedExecution();
        reloaded.NoManagedExecution();
    }

    [Fact]
    public void UnobservedPeerAndSupersededChallengeCannotCompleteQueuedRequests()
    {
        var f=new Fixture();
        var c=f.Challenge();
        f.Confirm(c);
        Assert.Null(f.Receive(f.Request(c)));
        f.Drain(connected:_=>false);
        Assert.Empty(f.Replies);
        Assert.Equal("SessionMismatch",f.Receive(f.Request(c))!.Status);
        var next=f.Challenge(now:200);
        f.Confirm(next,200);
        Assert.Null(f.Receive(f.Request(next),now:200));
        var newer=f.Challenge(now:300);
        f.Confirm(newer,300);
        f.Drain(300);
        Assert.Empty(f.Replies);
        f.NoManagedExecution();
    }

    [Fact]
    public void PeerTableHasFixedCapacity()
    {
        var f=new Fixture();
        for(int i=0;i<HostNetworkSession.MaxPeers;i++)Assert.True(f.Session.Admit(10+i,100));
        Assert.False(f.Session.Admit(9999,100));
        f.Session.Disconnect(10);
        Assert.True(f.Session.Admit(9999,100));
        f.NoManagedExecution();
    }

    [Fact]
    public void ClientRejectsWrongResponseSourceAndOldHandshake()
    {
        var f=new Fixture();
        var client=new HostNetworkClient(Handshake,Actor);
        var hello=client.Tick(100)!;
        var challenge=f.Receive(hello)!;
        Assert.False(HostNetworkWire.TrustedSource(Mod,HostNetworkWire.MessageType,Mod,3,Actor,true,true,false,Host));
        Assert.False(HostNetworkWire.TrustedSource(Mod,HostNetworkWire.MessageType,Mod,Host,Actor,true,false,false,Host));
        Assert.Null(client.Receive(challenge,false,100));
        Assert.False(client.Ready);
        var confirm=client.Receive(challenge,true,100)!;
        var ready=f.Receive(confirm)!;
        Assert.Null(client.Receive(ready,false,100));
        Assert.False(client.Ready);
        client.Clear();
        client.Tick(200);
        Assert.Null(client.Receive(ready,true,200));
        Assert.False(client.Ready);
        f.NoManagedExecution();
    }
}
