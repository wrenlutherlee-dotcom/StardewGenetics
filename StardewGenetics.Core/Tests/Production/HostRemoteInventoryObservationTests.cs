using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostRemoteInventoryObservationTests
{
    private const string Adapter="game", SaveId="save";
    private static readonly string Fingerprint=new('A',64);
    private static readonly GeneticHandshake Handshake=new(1,"stardew:42","runtime");

    private sealed class Fixture
    {
        internal readonly GeneticsCore Core=new();
        internal readonly CoreSaveState Save;
        internal readonly HostRemoteInventoryObservation Observer=new(Adapter);
        internal readonly object A=new(),B=new();
        internal RemoteInventoryFrame First,Second;
        internal Fixture()
        {
            var schema=new SchemaReference("pack.schema",1);
            Assert.Empty(Core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
                new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
            Assert.Empty(Core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
                new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
            Save=Core.CreateSave(SaveId);
            Save.Lifecycle.Track(Core.InitialMaterials.Create("pack.plant"),"a",10,new GeneticTime("game",1),"created-a");
            Save.Lifecycle.Track(Core.InitialMaterials.Create("pack.plant"),"b",5,new GeneticTime("game",1),"created-b");
            First=new(2,new object(),new object(),new object(),new[]{
                Slot(2,0,A,"a",10),Slot(2,1,new object(),null,1),new RemoteInventorySlot(null,null)});
            Second=new(3,new object(),new object(),new object(),new[]{
                Slot(3,0,B,"b",5),new RemoteInventorySlot(null,null)});
        }
        internal RemoteInventoryView? Observe(long actor=2,long revision=0)=>
            Observer.Observe(actor,SaveId,revision,new[]{First,Second},Save.Lifecycle.Find);
        internal void Unchanged()
        {
            Assert.Equal(10,Save.Lifecycle.Find("a")!.Quantity);
            Assert.Equal(5,Save.Lifecycle.Find("b")!.Quantity);
            Assert.Equal("core.active",Save.Lifecycle.Find("a")!.State);
            Assert.Equal("core.active",Save.Lifecycle.Find("b")!.State);
        }
    }

    private static RemoteInventorySlot Slot(long actor,int index,object item,string? material,int quantity)
        =>new(item,new(new(Adapter,HostRemoteInventoryObservation.ContainerId(actor),index.ToString()),
            material==null?null:MaterialBindingCodec.Encode(new(1,SaveId,material)),quantity,
            PhysicalFingerprint:Fingerprint));

    [Fact]
    public void EachActorReceivesOnlyOwnBoundSlots()
    {
        var f=new Fixture();
        var first=f.Observe()!;
        var second=f.Observe(3)!;
        Assert.Equal("a",Assert.Single(first.Materials).MaterialId);
        Assert.Equal("b",Assert.Single(second.Materials).MaterialId);
        Assert.Equal(10,first.Materials[0].Quantity);
        Assert.Equal(5,second.Materials[0].Quantity);
        Assert.Equal(1L,first.PhysicalRevision);
        Assert.Equal(1L,second.PhysicalRevision);
        Assert.DoesNotContain("created-b",first.Encode()!);
        f.Unchanged();
    }

    [Fact]
    public void ViewCoreAndPhysicalVersionsAreIndependent()
    {
        var f=new Fixture();
        var initial=f.Observe()!;
        var other=f.Observe(3)!;
        var same=f.Observe(revision:7)!;
        Assert.Equal(7L,same.CoreRevision);
        Assert.Equal(initial.PhysicalRevision,same.PhysicalRevision);
        Assert.True(same.ViewRevision>initial.ViewRevision);

        var slots=f.First.Slots.ToArray();
        slots[1]=Slot(2,1,new object(),null,2);
        f.First=f.First with {Slots=slots};
        var changed=f.Observe(revision:7)!;
        Assert.True(changed.PhysicalRevision>same.PhysicalRevision);
        Assert.Equal(other.PhysicalRevision,f.Observe(3,7)!.PhysicalRevision);
        f.Unchanged();
    }

    [Fact]
    public void EqualContentDifferentReferencesAndLocationInvalidatePhysicalObservation()
    {
        var f=new Fixture();
        var before=f.Observe()!;
        var original=f.First;
        var slots=f.First.Slots.ToArray();
        slots[0]=slots[0] with {Item=new object()};
        f.First=f.First with {Slots=slots,Location=new object()};
        Assert.False(HostRemoteInventoryObservation.SameObservation(original,f.First));
        Assert.True(f.Observe()!.PhysicalRevision>before.PhysicalRevision);
        f.Unchanged();
    }

    [Fact]
    public void MissingPlayerOrUnobservableInventoryIsNotEmpty()
    {
        var f=new Fixture();
        var before=f.Observe()!;
        Assert.Null(f.Observe(999));
        Assert.Null(f.Observer.Observe(2,SaveId,0,null,f.Save.Lifecycle.Find));
        var original=f.First;
        f.First=f.First with {Slots=Array.Empty<RemoteInventorySlot>()};
        Assert.Null(f.Observe());
        f.First=original;
        Assert.True(f.Observe()!.PhysicalRevision>before.PhysicalRevision);
        f.Unchanged();
    }

    [Fact]
    public void DuplicateReferencesAndMaterialsAcrossPlayersRejectBoth()
    {
        var f=new Fixture();
        var original=f.Second;
        f.Second=f.Second with {Slots=new[]{Slot(3,0,f.A,"a",10)}};
        Assert.Null(f.Observe());
        Assert.Null(f.Observe(3));
        f.Second=f.Second with {Slots=new[]{Slot(3,0,new object(),"a",10)}};
        Assert.Null(f.Observe());
        f.Second=original with {Inventory=f.First.Inventory};
        Assert.Null(f.Observe());
        f.Second=original;
        Assert.NotNull(f.Observe());
        f.Unchanged();
    }

    [Fact]
    public void InvalidBindingQuantityAddressAndMissingFingerprintAreRejected()
    {
        var f=new Fixture();
        var original=f.First;
        foreach(var bad in new[]{
            Slot(2,0,f.A,"a",11),Slot(2,0,f.A,"b",5),Slot(3,0,f.A,"a",10),
            new RemoteInventorySlot(f.A,null),
            new RemoteInventorySlot(null,original.Slots[0].Observation),
            original.Slots[0] with {Observation=(original.Slots[0].Observation!) with {PhysicalFingerprint=null}}
        })
        {
            f.First=original with {Slots=new[]{bad}};
            Assert.Null(f.Observe());
            f.Unchanged();
        }
        f.First=original;
        Assert.Null(f.Observer.Observe(2,"another-save",0,new[]{f.First,f.Second},f.Save.Lifecycle.Find));
    }

    [Fact]
    public void DisconnectAndSavingDoNotReuseObservationRevision()
    {
        var f=new Fixture();
        var before=f.Observe()!;
        f.Observer.Invalidate(2);
        var reconnected=f.Observe()!;
        Assert.True(reconnected.PhysicalRevision>before.PhysicalRevision);
        Assert.True(reconnected.ViewRevision>before.ViewRevision);
        f.Observer.InvalidateAll();
        Assert.True(f.Observe()!.PhysicalRevision>reconnected.PhysicalRevision);
        f.Unchanged();
    }

    [Fact]
    public void ExistingExactTransferChangesPhysicalRevisionWithoutCreatingCoreMaterial()
    {
        var f=new Fixture();
        var prior=f.Observe()!;
        var slots=f.First.Slots.ToArray();
        RemoteInventorySlot Empty()=>new(null,null);
        var original=slots[0];
        object? Read(int i)=>slots[i].Item;
        void Set(int i,object? item)=>slots[i]=item==null?Empty():Slot(2,i,item,"a",10);
        var destination=new HostExactEmptySlotWrite<object>(f.A,()=>true,()=>Read(2),value=>Set(2,value),
            item=>ReferenceEquals(item,f.A),()=>true);
        Assert.Equal(PlayerSlotWriteStatus.Applied,HostExactSlotTransfer.Move(f.A,()=>true,()=>Read(0),
            value=>Set(0,value),item=>ReferenceEquals(item,f.A),destination,
            ()=>Read(0)==null&&ReferenceEquals(Read(2),f.A)));
        f.First=f.First with {Slots=slots};
        var moved=f.Observe()!;
        Assert.Equal(0L,moved.CoreRevision);
        Assert.True(moved.PhysicalRevision>prior.PhysicalRevision);
        Assert.Equal(2,Assert.Single(moved.Materials).Index);
        f.Unchanged();

        // 模拟客户端较晚到达的旧前态重新占据源槽；已完成的瞬时写入并不证明最终收敛。
        slots[0]=original with {Item=new object()};
        Assert.Null(f.Observe());
        f.Unchanged();
    }

    [Fact]
    public void ExistingExactTransferReversesFailureWithoutTouchingOtherPlayer()
    {
        var f=new Fixture();
        var slots=f.First.Slots.ToArray();
        var original=slots[0];
        object? Read(int i)=>slots[i].Item;
        void Set(int i,object? item)=>slots[i]=item==null?new(null,null):Slot(2,i,item,"a",10);
        var destination=new HostExactEmptySlotWrite<object>(f.A,()=>true,()=>Read(2),value=>Set(2,value),
            item=>ReferenceEquals(item,f.A),()=>true);
        Assert.Equal(PlayerSlotWriteStatus.Rejected,HostExactSlotTransfer.Move(f.A,()=>true,()=>Read(0),
            value=>Set(0,value),item=>ReferenceEquals(item,f.A),destination,()=>false));
        Assert.Equal(original,slots[0]);
        Assert.Null(slots[2].Item);
        Assert.Same(f.B,f.Second.Slots[0].Item);
        f.Unchanged();
    }

    [Fact]
    public void ActualA2SplitCandidateKeepsOtherPlayerAndRejectsChangedPhysicalGuard()
    {
        var f=new Fixture();
        var current=f.Observe()!;
        var observed=f.First.Slots.Where(s=>s.Observation!=null).Select(s=>s.Observation!).ToArray();
        var baseline=InventoryScan.Scan(Adapter,current.PhysicalRevision,SaveId,observed,f.Save.Lifecycle.Find).Snapshot!;
        var store=new InMemoryCoreTransactionStore(f.Save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot value)=>
            f.Core.TryRestoreSave(SaveId,value,out var state)?state:null;
        var source=new InventoryAddress(Adapter,"player:2","0");
        var target=new InventoryAddress(Adapter,"player:2","2");
        var crossPlayer=new InventoryAddress(Adapter,"player:3","0");
        var prepare=new BatchJointPreparation(store,Restore,f.Core.Merge);
        var intent=prepare.Prepare("split","rules",0,baseline,source,target,"new",
            new GeneticTime("game",2),3,999);
        Assert.NotNull(intent);
        Assert.True(InventoryTransactionValidation.TryValidate(store.Read(),intent!.Core,baseline,
            intent.Inventory,Restore,out var projected));
        Assert.Equal(10,projected!.Slots.Sum(s=>s.Quantity));
        Assert.Equal(7,projected.Slots.Single(s=>s.Address==source).Quantity);
        Assert.Equal(3,projected.Slots.Single(s=>s.Address==target).Quantity);
        var guard=PhysicalInventoryGuard.ForPlan(baseline,intent.Inventory,observed)!;
        Assert.True(guard.Matches(baseline.Revision,observed,new[]{"player:2"},Adapter));
        var drift=observed.Select(s=>s.Address==source?s with {Quantity=9}:s).ToArray();
        Assert.False(guard.Matches(baseline.Revision,drift,new[]{"player:2"},Adapter));
        // Core 计划不是跨玩家权限依据；无可信目标地址覆盖的计划不得应用。
        var cross=prepare.Prepare("cross","rules",0,baseline,source,crossPlayer,"other",
            new GeneticTime("game",2),3,999);
        if(cross!=null)
        {
            var crossGuard=PhysicalInventoryGuard.ForPlan(baseline,cross.Inventory,observed)!;
            Assert.False(crossGuard.Matches(baseline.Revision,observed,new[]{"player:2"},Adapter));
        }
        Assert.Equal(0L,store.Read().Revision);
        Assert.Null(store.Find("split"));
        f.Unchanged();
    }

    [Fact]
    public void ActualA2PartialMergeCandidateConservesQuantityAndChecksCapacity()
    {
        var f=new Fixture();
        f.Save.Lifecycle.Track(f.Core.InitialMaterials.Create("pack.plant"),"c",8,
            new GeneticTime("game",1),"created-c");
        var slots=f.First.Slots.ToArray();
        slots[2]=Slot(2,2,new object(),"c",8);
        f.First=f.First with {Slots=slots};
        var own=f.Observe()!;
        var observed=slots.Where(s=>s.Observation!=null).Select(s=>s.Observation!).ToArray();
        var baseline=InventoryScan.Scan(Adapter,own.PhysicalRevision,SaveId,observed,f.Save.Lifecycle.Find).Snapshot!;
        var store=new InMemoryCoreTransactionStore(f.Save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot value)=>
            f.Core.TryRestoreSave(SaveId,value,out var state)?state:null;
        var a=new InventoryAddress(Adapter,"player:2","0");
        var c=new InventoryAddress(Adapter,"player:2","2");
        var time=new GeneticTime("game",2);
        var prepare=new BatchJointPreparation(store,Restore,f.Core.Merge);
        Assert.Null(prepare.Prepare("over","rules",0,baseline,a,c,"new",time,null,10,mergeQuantity:3));
        var intent=prepare.Prepare("merge","rules",0,baseline,a,c,"new",time,null,10,mergeQuantity:2);
        Assert.NotNull(intent);
        Assert.True(InventoryTransactionValidation.TryValidate(store.Read(),intent!.Core,baseline,
            intent.Inventory,Restore,out var projected));
        Assert.Equal(18,projected!.Slots.Sum(s=>s.Quantity));
        Assert.Equal(8,projected.Slots.Single(s=>s.Address==a).Quantity);
        Assert.Equal(10,projected.Slots.Single(s=>s.Address==c).Quantity);
        Assert.Equal(0L,store.Read().Revision);
        Assert.Null(store.Find("merge"));
        Assert.Equal(8,f.Save.Lifecycle.Find("c")!.Quantity);
        f.Unchanged();
    }

    private static NetworkPacket Receive(HostNetworkSession host,NetworkPacket p,long? sender=null,long now=100)
    {
        var actor=sender??p.Actor;
        Assert.True(host.Admit(actor,now));
        return host.Receive(actor,p,now,true)!;
    }
    private static NetworkPacket Connect(HostNetworkSession host,long actor)
    {
        var challenge=Receive(host,NetworkPacket.Hello(Handshake,actor));
        return Receive(host,challenge with {Kind="confirm",Status=""});
    }
    private static NetworkPacket Request(NetworkPacket ready,string operation)=>ready with
        {Kind="request",Status="",Operation=operation,RequestId=Guid.NewGuid().ToString("N")};

    [Fact]
    public void ObservedViewUsesAuthenticatedActorAndNeverAcceptsMutation()
    {
        var f=new Fixture();
        int calls=0;
        var host=new HostNetworkSession(Handshake,actor=>{calls++;return f.Observe(actor);});
        var ready=Connect(host,2);
        var request=Request(ready,HostNetworkWire.Observe);
        Assert.Equal("Rejected",Receive(host,request,sender:3).Status);
        Assert.Equal("InvalidRequest",Receive(host,request with {Operation="inventory.split"}).Status);
        Assert.Equal("InvalidRequest",Receive(host,request with {Payload="forged"}).Status);
        Assert.Null(Receive(host,request));
        Assert.Null(Receive(host,request));
        Assert.Equal("Conflict",Receive(host,request with {Operation=HostNetworkWire.Probe}).Status);
        NetworkPacket? result=null;
        host.Drain(100,true,_=>true,(actor,p)=>{Assert.Equal(2L,actor);result=p;});
        Assert.Equal(1,calls);
        Assert.Equal("Observed",result!.Status);
        Assert.Equal("a",Assert.Single(RemoteInventoryView.Decode(result.Payload)!.Materials).MaterialId);
        Assert.Equal("Unavailable",Receive(host,request).Status);
        Assert.Equal(1,calls);
        f.Unchanged();
    }

    [Fact]
    public void SavingAndExpiredQueuedObservationNeverDispatch()
    {
        var f=new Fixture();
        int calls=0;
        var host=new HostNetworkSession(Handshake,actor=>{calls++;return f.Observe(actor);});
        var ready=Connect(host,2);
        Assert.Null(Receive(host,Request(ready,HostNetworkWire.Observe)));
        host.Drain(100+HostNetworkSession.QueueMs,true,_=>true,(_,p)=>Assert.Equal("Rejected",p.Status));
        Assert.Null(Receive(host,Request(ready,HostNetworkWire.Observe),now:100+HostNetworkSession.QueueMs));
        host.Suspend();
        host.Drain(100+HostNetworkSession.QueueMs,true,_=>true,(_,_)=>throw new InvalidOperationException());
        Assert.Equal(0,calls);
        f.Unchanged();
    }

    [Fact]
    public void ClientReadOnlyCacheValidatesSourceAndClearsOnReconnect()
    {
        var f=new Fixture();
        var host=new HostNetworkSession(Handshake,actor=>f.Observe(actor));
        var client=new HostNetworkClient(Handshake,2,true);
        var hello=client.Tick(100)!;
        var challenge=Receive(host,hello);
        var confirm=client.Receive(challenge,true,100)!;
        var ready=Receive(host,confirm);
        var probe=client.Receive(ready,true,100)!;
        Assert.Null(Receive(host,probe));
        NetworkPacket? query=null;
        host.Drain(100,true,_=>true,(_,p)=>query=client.Receive(p,true,100));
        Assert.NotNull(query);
        Assert.Null(Receive(host,query!));
        NetworkPacket? result=null;
        host.Drain(100,true,_=>true,(_,p)=>result=p);
        var wire=HostNetworkWire.Encode(result!);
        Assert.False(HostNetworkWire.TryDecode(wire,out _));
        Assert.True(HostNetworkWire.TryDecode(wire,out var decoded,allowInventoryView:true));
        Assert.Null(client.Receive(decoded!,false,100));
        Assert.Null(client.InventoryView);
        Assert.Null(client.Receive(decoded!,true,100));
        Assert.Equal("a",Assert.Single(client.InventoryView!.Materials).MaterialId);
        Assert.Single(client.Cache!.Read()!.Resources);
        client.Clear();
        Assert.Null(client.Cache);
        Assert.Null(client.InventoryView);
        Assert.Null(client.Receive(decoded!,true,200));
        f.Unchanged();
    }

    [Fact]
    public void LateObservationAfterClientViewWindowCannotRestoreCache()
    {
        var f=new Fixture();
        var host=new HostNetworkSession(Handshake,actor=>f.Observe(actor));
        var client=new HostNetworkClient(Handshake,2,true);
        var challenge=Receive(host,client.Tick(100)!);
        var ready=Receive(host,client.Receive(challenge,true,100)!);
        Assert.Null(Receive(host,client.Receive(ready,true,100)!));
        NetworkPacket? query=null;
        host.Drain(100,true,_=>true,(_,p)=>query=client.Receive(p,true,100));
        Assert.Null(Receive(host,query!));
        NetworkPacket? result=null;
        host.Drain(100,true,_=>true,(_,p)=>result=p);
        Assert.NotNull(result);
        Assert.Null(client.Receive(result!,true,20100));
        Assert.False(client.Ready);
        Assert.Null(client.InventoryView);
        Assert.Null(client.Cache);
        f.Unchanged();
    }

    [Fact]
    public void ObservationWireRejectsPayloadSpoofAndNonCanonicalView()
    {
        var f=new Fixture();
        var ready=NetworkPacket.Hello(Handshake,2) with {Kind="result",Operation=HostNetworkWire.Observe,
            Status=NetworkStatus.Observed.ToString(),Payload=f.Observe()!.Encode()!};
        Assert.False(HostNetworkWire.TryDecode(HostNetworkWire.Encode(ready with {Kind="request"}),out _,true));
        Assert.False(HostNetworkWire.TryDecode(HostNetworkWire.Encode(ready with {Payload=ready.Payload+" "}),out _,true));
        Assert.False(HostNetworkWire.TryDecode(HostNetworkWire.Encode(ready with {Payload=""}),out _,true));
        var invalid=f.Observe()! with {Materials=new[]{new RemoteMaterialView(0,"a",0,Fingerprint)}};
        Assert.Null(invalid.Encode());
        f.Unchanged();
    }
}
