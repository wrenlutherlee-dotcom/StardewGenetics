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
        Assert.True(HostNetworkWire.TryDecode(wire,out var decoded,allowPayload:true));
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
        // 差量同样要求严格规范化载荷；非规范空白或非法基础修订解码拒绝。
        var before=f.Observe()!;
        var slots=f.First.Slots.ToArray();
        slots[0]=new RemoteInventorySlot(null,null);
        slots[2]=BoundSlot(2,2,f.A,"a",10,Fingerprint);
        f.First=f.First with {Slots=slots};
        var after=f.Observe()!;
        Assert.True(RemoteInventoryDelta.TryDifference(before,after,before.ViewRevision.ToString(),2,out var delta));
        string canonical=delta!.Encode()!;
        Assert.NotNull(RemoteInventoryDelta.Decode(canonical));
        Assert.Null(RemoteInventoryDelta.Decode(canonical+" "));
        var invalidDelta=delta with {BaseViewRevision=0};
        Assert.Null(invalidDelta.Encode());
        var tampered=delta with {Upserts=Array.AsReadOnly(new[]{delta.Upserts[0],delta.Upserts[0]})};
        Assert.Null(tampered.Encode());
        f.First=f.First with {Slots=new[]{Slot(2,0,f.A,"a",10),Slot(2,1,new object(),null,1),new RemoteInventorySlot(null,null)}};
        f.Unchanged();
    }

    private static RemoteInventorySlot BoundSlot(int actor,int index,object item,string material,int quantity,
        string fingerprint)
        =>new(item,new(new(Adapter,HostRemoteInventoryObservation.ContainerId(actor),index.ToString()),
            MaterialBindingCodec.Encode(new(1,SaveId,material)),quantity,PhysicalFingerprint:fingerprint));

    private static NetworkPacket EstablishObserved(HostNetworkSession host,HostNetworkClient client,
        List<NetworkPacket> outbox,long now=100)
    {
        var challenge=Receive(host,client.Tick(now)!,now:now);
        var confirm=client.Receive(challenge,true,now)!;
        var ready=Receive(host,confirm,now:now);
        var probe=client.Receive(ready,true,now)!;
        Assert.Equal(HostNetworkWire.Probe,probe.Operation);
        Assert.Null(Receive(host,probe,now:now));
        outbox.Clear();
        host.Drain(now,true,_=>true,(_,p)=>outbox.Add(p));
        var probeResult=Assert.Single(outbox);
        Assert.Equal(NetworkStatus.Accepted.ToString(),probeResult.Status);
        var observation=client.Receive(probeResult,true,now)!;
        Assert.NotNull(observation);
        Assert.Equal(HostNetworkWire.Observe,observation.Operation);
        Assert.Null(Receive(host,observation,now:now));
        outbox.Clear();
        host.Drain(now,true,_=>true,(_,p)=>outbox.Add(p));
        var observed=Assert.Single(outbox);
        Assert.Equal("result",observed.Kind);
        Assert.Equal(NetworkStatus.Observed.ToString(),observed.Status);
        Assert.Null(client.Receive(observed,true,now));
        return ready;
    }

    [Fact]
    public void PhysicalMoveDeltaUpdatesPhysicalAndViewRevisionWithoutCoreRevision()
    {
        var f=new Fixture();
        var host=new HostNetworkSession(Handshake,actor=>f.Observe(actor));
        var client=new HostNetworkClient(Handshake,2,true);
        var outbox=new List<NetworkPacket>();
        int changes=0;
        client.ViewChanged+=view=>{if(view!=null)changes++;};
        var ready=EstablishObserved(host,client,outbox);
        var initial=client.InventoryView!;
        Assert.Equal(0L,initial.CoreRevision);
        Assert.Equal(1L,initial.PhysicalRevision);
        Assert.Equal("a",Assert.Single(initial.Materials).MaterialId);
        Assert.Equal(initial.ViewRevision,client.Cache!.Read()!.Revision);
        Assert.True(client.HasUsableView(100));

        // 纯物理槽位移动：Core 材料数量/修订不变，但物理与视图修订必须前进并产生差量。
        var slots=f.First.Slots.ToArray();
        slots[0]=new RemoteInventorySlot(null,null);
        slots[2]=BoundSlot(2,2,f.A,"a",10,Fingerprint);
        f.First=f.First with {Slots=slots};
        host.MarkViewDirty(2);
        outbox.Clear();
        host.Drain(100,true,_=>true,(_,p)=>outbox.Add(p));
        var push=Assert.Single(outbox);
        Assert.Equal("view",push.Kind);
        Assert.Equal(HostNetworkWire.Observe,push.Operation);
        Assert.Equal("",push.RequestId);
        Assert.True(HostNetworkWire.TryDecode(HostNetworkWire.Encode(push),out var decoded,true));
        var delta=RemoteInventoryDelta.Decode(decoded!.Payload)!;
        Assert.Equal(initial.ViewRevision,delta.BaseViewRevision);
        Assert.Equal(0L,delta.CoreRevision);
        Assert.Contains(2,delta.Upserts.Select(u=>u.Index));
        Assert.Contains(0,delta.Removed);
        Assert.Null(client.Receive(decoded,true,100));
        var moved=client.InventoryView!;
        Assert.Equal(0L,moved.CoreRevision);
        Assert.True(moved.PhysicalRevision>initial.PhysicalRevision);
        Assert.True(moved.ViewRevision>initial.ViewRevision);
        var material=Assert.Single(moved.Materials);
        Assert.Equal(2,material.Index);
        Assert.Equal("a",material.MaterialId);
        Assert.Equal(moved.ViewRevision,client.Cache!.Read()!.Revision);
        Assert.Equal(2,changes);
        f.Unchanged();
    }

    [Fact]
    public void ClientRefreshDeltaSupportsAddModifyRemoveAndKeepsCacheInSync()
    {
        var f=new Fixture();
        f.Save.Lifecycle.Track(f.Core.InitialMaterials.Create("pack.plant"),"c",8,
            new GeneticTime("game",1),"created-c");
        var cItem=new object();
        var host=new HostNetworkSession(Handshake,actor=>f.Observe(actor));
        var client=new HostNetworkClient(Handshake,2,true);
        var outbox=new List<NetworkPacket>();
        EstablishObserved(host,client,outbox);
        var initial=client.InventoryView!;

        // 修改同一槽位实体指纹（modify）并新增第二个材料槽（add）。
        var changedFingerprint=new string('B',64);
        var slots=f.First.Slots.ToArray();
        slots[0]=BoundSlot(2,0,f.A,"a",10,changedFingerprint);
        slots[1]=BoundSlot(2,1,cItem,"c",8,new string('C',64));
        f.First=f.First with {Slots=slots};
        Assert.True(client.RequestViewRefresh());
        var refresh=client.NextViewRefresh(200)!;
        Assert.Equal(HostNetworkWire.Observe,refresh.Operation);
        Assert.Null(Receive(host,refresh,now:200));
        outbox.Clear();
        host.Drain(200,true,_=>true,(_,p)=>outbox.Add(p));
        var reply=Assert.Single(outbox);
        var addModify=RemoteInventoryDelta.Decode(reply.Payload)!;
        Assert.Equal(initial.ViewRevision,addModify.BaseViewRevision);
        Assert.Equal(new[]{0,1},addModify.Upserts.Select(u=>u.Index).OrderBy(i=>i).ToArray());
        Assert.Empty(addModify.Removed);
        Assert.Null(client.Receive(reply,true,200));
        var afterAdd=client.InventoryView!;
        Assert.Equal(0L,afterAdd.CoreRevision);
        Assert.Equal(2,afterAdd.Materials.Count);
        Assert.Equal(changedFingerprint,afterAdd.Materials.Single(m=>m.Index==0).Fingerprint);
        Assert.Equal(afterAdd.ViewRevision,client.Cache!.Read()!.Revision);

        // 移除槽位 0（remove）并将材料 a 移动到槽位 2。
        slots[0]=new RemoteInventorySlot(null,null);
        slots[2]=BoundSlot(2,2,f.A,"a",10,changedFingerprint);
        f.First=f.First with {Slots=slots};
        Assert.True(client.RequestViewRefresh());
        var nextRefresh=client.NextViewRefresh(1200)!;
        Assert.Equal(HostNetworkWire.Observe,nextRefresh.Operation);
        Assert.Null(Receive(host,nextRefresh,now:1200));
        outbox.Clear();
        host.Drain(1200,true,_=>true,(_,p)=>outbox.Add(p));
        var removeReply=Assert.Single(outbox);
        var removeDelta=RemoteInventoryDelta.Decode(removeReply.Payload)!;
        Assert.Equal(new[]{0},removeDelta.Removed);
        Assert.Contains(2,removeDelta.Upserts.Select(u=>u.Index));
        Assert.Null(client.Receive(removeReply,true,1200));
        var afterRemove=client.InventoryView!;
        Assert.Equal(2,afterRemove.Materials.Count);
        Assert.DoesNotContain(afterRemove.Materials,m=>m.Index==0);
        Assert.Equal(afterRemove.ViewRevision,client.Cache!.Read()!.Revision);
        f.Unchanged();
    }

    [Fact]
    public void OutOfOrderDeltaInvalidatesViewAndBoundedFullSnapshotRecovers()
    {
        var f=new Fixture();
        var host=new HostNetworkSession(Handshake,actor=>f.Observe(actor));
        var client=new HostNetworkClient(Handshake,2,true);
        var outbox=new List<NetworkPacket>();
        var ready=EstablishObserved(host,client,outbox);
        var initial=client.InventoryView!;
        var slots=f.First.Slots.ToArray();
        slots[0]=new RemoteInventorySlot(null,null);
        slots[2]=BoundSlot(2,2,f.A,"a",10,Fingerprint);
        f.First=f.First with {Slots=slots};
        host.MarkViewDirty(2);
        host.Drain(100,true,_=>true,(_,p)=>outbox.Add(p));
        var push=outbox.Single(p=>p.Kind=="view");
        var delta=RemoteInventoryDelta.Decode(push.Payload)!;
        var futureBase=delta with {BaseViewRevision=delta.ViewRevision,ViewRevision=delta.ViewRevision+1};
        Assert.NotNull(futureBase.Encode());
        var staleDelta=ready with {Kind="view",Status=NetworkStatus.Observed.ToString(),
            RequestId="",Operation=HostNetworkWire.Observe,Payload=futureBase.Encode()!};
        Assert.True(HostNetworkWire.TryDecode(HostNetworkWire.Encode(staleDelta),out var decodedDelta,true));
        Assert.Null(client.Receive(decodedDelta!,true,100));
        Assert.Null(client.InventoryView);
        Assert.Null(client.Cache);
        Assert.True(client.RequestViewRefresh()||client.NextViewRefresh(1200)!=null);

        var full=client.NextViewRefresh(1200)??client.NextViewRefresh(2200);
        Assert.NotNull(full);
        Assert.Equal(HostNetworkWire.ObserveFull,full!.Operation);
        Assert.Null(Receive(host,full,now:2200));
        outbox.Clear();
        host.Drain(2200,true,_=>true,(_,p)=>outbox.Add(p));
        var snapshotReply=Assert.Single(outbox);
        Assert.NotNull(RemoteInventoryView.Decode(snapshotReply.Payload));
        Assert.Null(client.Receive(snapshotReply,true,2200));
        var recovered=client.InventoryView!;
        Assert.Equal(2,Assert.Single(recovered.Materials).Index);
        Assert.True(recovered.ViewRevision>initial.ViewRevision);
        Assert.Equal(recovered.ViewRevision,client.Cache!.Read()!.Revision);

        // 旧快照必须拒绝且不覆盖当前有效视图。
        var oldSnapshot=ready with {Kind="view",Status=NetworkStatus.Observed.ToString(),
            RequestId="",Operation=HostNetworkWire.Observe,Payload=initial.Encode()!};
        Assert.Null(client.Receive(oldSnapshot,true,2200));
        Assert.Same(recovered,client.InventoryView);
        // 错误会话/存档/作用域数据不应用。
        Assert.Null(client.Receive(oldSnapshot with {Session=Guid.NewGuid().ToString("N")},true,2200));
        Assert.Null(client.Receive(oldSnapshot with {SaveId="other-save"},true,2200));
        f.Unchanged();
    }

    [Fact]
    public void FailedObservationOrRefreshInvalidatesViewWithoutAuthorization()
    {
        var f=new Fixture();
        RemoteInventoryView? view=f.Observe()!;
        var host=new HostNetworkSession(Handshake,actor=>view);
        var client=new HostNetworkClient(Handshake,2,true);
        var outbox=new List<NetworkPacket>();
        EstablishObserved(host,client,outbox);
        Assert.NotNull(client.InventoryView);
        view=null;
        Assert.True(client.RequestViewRefresh());
        var refresh=client.NextViewRefresh(1000)!;
        Assert.Null(Receive(host,refresh,now:1000));
        outbox.Clear();
        host.Drain(1000,true,_=>true,(_,p)=>outbox.Add(p));
        var failed=Assert.Single(outbox);
        Assert.Equal(NetworkStatus.Unavailable.ToString(),failed.Status);
        Assert.Null(client.Receive(failed,true,1000));
        Assert.Null(client.InventoryView);
        Assert.Null(client.Cache);
        Assert.False(client.HasUsableView(1000));
        f.Unchanged();
    }

    [Fact]
    public void ViewExpiryInvalidatesCacheAndNotifiesReadOnlyEntry()
    {
        var f=new Fixture();
        var host=new HostNetworkSession(Handshake,actor=>f.Observe(actor));
        var client=new HostNetworkClient(Handshake,2,true);
        var outbox=new List<NetworkPacket>();
        var events=new List<RemoteInventoryView?>();
        client.ViewChanged+=events.Add;
        var ready=EstablishObserved(host,client,outbox);
        Assert.NotNull(client.InventoryView);
        Assert.True(events.Count>=1&&events[^1]!=null);
        Assert.True(client.HasUsableView(100+HostNetworkSession.LeaseMs-1));
        Assert.False(client.HasUsableView(100+HostNetworkSession.LeaseMs));
        Assert.Null(client.InventoryView);
        Assert.Null(client.Cache);
        Assert.False(client.Ready);
        Assert.Null(events[^1]);
        Assert.False(client.RequestViewRefresh());
        f.Unchanged();
    }

    [Fact]
    public void OldSessionErrorInvalidatesClientViewAndRequiresReauthentication()
    {
        var f=new Fixture();
        var host=new HostNetworkSession(Handshake,actor=>f.Observe(actor));
        var client=new HostNetworkClient(Handshake,2,true);
        var outbox=new List<NetworkPacket>();
        var ready=EstablishObserved(host,client,outbox);
        Assert.NotNull(client.InventoryView);
        host.Suspend();
        Assert.True(client.RequestViewRefresh());
        var request=client.NextViewRefresh(1200)!;
        var error=Receive(host,request,now:1200)!;
        Assert.Equal("error",error.Kind);
        Assert.Equal(NetworkStatus.SessionMismatch.ToString(),error.Status);
        Assert.Null(client.Receive(error,true,1200));
        Assert.False(client.Ready);
        Assert.Null(client.InventoryView);
        Assert.Null(client.Cache);
        Assert.False(client.HasUsableView(1200));
        // 重新认证后仍可重新取得授权视图，旧连接缓存不迁移。
        outbox.Clear();
        EstablishObserved(host,client,outbox,1200+10000);
        Assert.NotNull(client.InventoryView);
        Assert.Equal("a",Assert.Single(client.InventoryView!.Materials).MaterialId);
        f.Unchanged();
    }

    [Fact]
    public void ViewNotificationSeesAtomicallyCommittedSnapshotAndDelta()
    {
        var f=new Fixture();
        var host=new HostNetworkSession(Handshake,actor=>f.Observe(actor));
        var client=new HostNetworkClient(Handshake,2,true);
        var outbox=new List<NetworkPacket>();
        bool? usable=null;
        RemoteInventoryView? seenView=null;
        long? cacheRevision=null;
        long notifyNow=100;
        client.ViewChanged+=view=>{
            if(view==null)return;
            usable=client.HasUsableView(notifyNow);
            seenView=client.InventoryView;
            cacheRevision=client.Cache?.Read()?.Revision;
        };
        EstablishObserved(host,client,outbox,100);
        Assert.True(usable);
        Assert.NotNull(seenView);
        Assert.Same(client.InventoryView,seenView);
        Assert.Equal(seenView!.ViewRevision,cacheRevision);
        Assert.NotNull(client.InventoryView);
        Assert.True(client.HasUsableView(100));

        // 差量通知同样必须在新缓存、修订、有效期与刷新状态提交之后触发。
        var slots=f.First.Slots.ToArray();
        slots[0]=new RemoteInventorySlot(null,null);
        slots[2]=BoundSlot(2,2,f.A,"a",10,Fingerprint);
        f.First=f.First with {Slots=slots};
        usable=null;seenView=null;cacheRevision=null;notifyNow=1200;
        host.MarkViewDirty(2);
        outbox.Clear();
        host.Drain(1200,true,_=>true,(_,p)=>outbox.Add(p));
        var push=Assert.Single(outbox);
        Assert.True(HostNetworkWire.TryDecode(HostNetworkWire.Encode(push),out var decoded,true));
        Assert.Null(client.Receive(decoded!,true,1200));
        Assert.True(usable);
        Assert.Same(client.InventoryView,seenView);
        Assert.Equal(seenView!.ViewRevision,cacheRevision);
        Assert.NotNull(client.InventoryView);
        Assert.NotNull(client.Cache);
        Assert.True(client.HasUsableView(1200));
        f.Unchanged();
    }

    [Fact]
    public void InvalidatedCacheRejectsOldSnapshotsUntilNewerSnapshotOnSameConnection()
    {
        var f=new Fixture();
        bool available=true;
        var host=new HostNetworkSession(Handshake,actor=>available?f.Observe(actor):null);
        var client=new HostNetworkClient(Handshake,2,true);
        var outbox=new List<NetworkPacket>();
        var ready=EstablishObserved(host,client,outbox);
        var initial=client.InventoryView!;
        var slots=f.First.Slots.ToArray();
        slots[0]=new RemoteInventorySlot(null,null);
        slots[2]=BoundSlot(2,2,f.A,"a",10,Fingerprint);
        f.First=f.First with {Slots=slots};
        Assert.True(client.RequestViewRefresh());
        var request=client.NextViewRefresh(200)!;
        Assert.Null(Receive(host,request,now:200));
        outbox.Clear();
        host.Drain(200,true,_=>true,(_,p)=>outbox.Add(p));
        var reply=Assert.Single(outbox);
        Assert.Null(client.Receive(reply,true,200));
        var accepted=client.InventoryView!;
        Assert.True(accepted.ViewRevision>initial.ViewRevision);
        Assert.NotNull(RemoteInventoryDelta.Decode(reply.Payload));

        // 差量失败仅失效缓存，不丢弃同连接最高已接受修订；旧快照与同修订重放均不能恢复缓存。
        var scope=ready.Session+":"+ready.Connection;
        var badDelta=new RemoteInventoryDelta(scope,2,accepted.CoreRevision,accepted.PhysicalRevision,
            accepted.ViewRevision+5,accepted.ViewRevision+6,
            Array.AsReadOnly(Array.Empty<RemoteMaterialView>()),Array.AsReadOnly(Array.Empty<int>()));
        var badPacket=ready with {Kind="view",Status=NetworkStatus.Observed.ToString(),
            RequestId="",Operation=HostNetworkWire.Observe,Payload=badDelta.Encode()!};
        Assert.True(HostNetworkWire.TryDecode(HostNetworkWire.Encode(badPacket),out var decodedBad,true));
        Assert.Null(client.Receive(decodedBad!,true,200));
        Assert.Null(client.InventoryView);
        Assert.Null(client.Cache);
        var oldAccepted=ready with {Kind="view",Status=NetworkStatus.Observed.ToString(),
            RequestId="",Operation=HostNetworkWire.Observe,Payload=accepted.Encode()!};
        Assert.Null(client.Receive(oldAccepted,true,200));
        Assert.Null(client.InventoryView);
        Assert.Null(client.Cache);
        var oldInitial=ready with {Kind="view",Status=NetworkStatus.Observed.ToString(),
            RequestId="",Operation=HostNetworkWire.Observe,Payload=initial.Encode()!};
        Assert.Null(client.Receive(oldInitial,true,200));
        Assert.Null(client.InventoryView);
        Assert.Null(client.Cache);
        // 当前连接内新完整快照可重建有效缓存。
        var retry=client.NextViewRefresh(1200)!;
        Assert.Equal(HostNetworkWire.ObserveFull,retry.Operation);
        Assert.Null(Receive(host,retry,now:1200));
        outbox.Clear();
        host.Drain(1200,true,_=>true,(_,p)=>outbox.Add(p));
        var recoveredReply=Assert.Single(outbox);
        Assert.NotNull(RemoteInventoryView.Decode(recoveredReply.Payload));
        Assert.Null(client.Receive(recoveredReply,true,1200));
        var recovered=client.InventoryView!;
        Assert.True(recovered.ViewRevision>accepted.ViewRevision);
        Assert.NotNull(client.Cache);
        Assert.Equal(recovered.ViewRevision,client.Cache!.Read()!.Revision);

        // 观察失败同样失效缓存但保留修订下限；旧快照不能恢复，随后由更新完整快照重建。
        available=false;
        Assert.True(client.RequestViewRefresh());
        var failedRequest=client.NextViewRefresh(2200)!;
        Assert.Null(Receive(host,failedRequest,now:2200));
        outbox.Clear();
        host.Drain(2200,true,_=>true,(_,p)=>outbox.Add(p));
        var failed=Assert.Single(outbox);
        Assert.Equal(NetworkStatus.Unavailable.ToString(),failed.Status);
        Assert.Null(client.Receive(failed,true,2200));
        Assert.Null(client.InventoryView);
        Assert.Null(client.Cache);
        var replay=ready with {Kind="view",Status=NetworkStatus.Observed.ToString(),
            RequestId="",Operation=HostNetworkWire.Observe,Payload=recovered.Encode()!};
        Assert.Null(client.Receive(replay,true,2200));
        Assert.Null(client.InventoryView);
        Assert.Null(client.Cache);
        available=true;
        var fullRequest=client.NextViewRefresh(3200)!;
        Assert.Equal(HostNetworkWire.ObserveFull,fullRequest.Operation);
        Assert.Null(Receive(host,fullRequest,now:3200));
        outbox.Clear();
        host.Drain(3200,true,_=>true,(_,p)=>outbox.Add(p));
        var fullReply=Assert.Single(outbox);
        Assert.Null(client.Receive(fullReply,true,3200));
        Assert.NotNull(client.InventoryView);
        Assert.True(client.InventoryView!.ViewRevision>recovered.ViewRevision);
        Assert.NotNull(client.Cache);
        f.Unchanged();
    }

    [Fact]
    public void NewConnectionGenerationResetsViewRevisionFloor()
    {
        var f=new Fixture();
        var host=new HostNetworkSession(Handshake,actor=>f.Observe(actor));
        var client=new HostNetworkClient(Handshake,2,true);
        var outbox=new List<NetworkPacket>();
        var oldReady=EstablishObserved(host,client,outbox);
        var accepted=client.InventoryView!;
        var scope=oldReady.Session+":"+oldReady.Connection;
        var badDelta=new RemoteInventoryDelta(scope,2,accepted.CoreRevision,accepted.PhysicalRevision,
            accepted.ViewRevision+5,accepted.ViewRevision+6,
            Array.AsReadOnly(Array.Empty<RemoteMaterialView>()),Array.AsReadOnly(Array.Empty<int>()));
        var badPacket=oldReady with {Kind="view",Status=NetworkStatus.Observed.ToString(),
            RequestId="",Operation=HostNetworkWire.Observe,Payload=badDelta.Encode()!};
        Assert.Null(client.Receive(badPacket,true,200));
        Assert.Null(client.InventoryView);
        var replayOld=oldReady with {Kind="view",Status=NetworkStatus.Observed.ToString(),
            RequestId="",Operation=HostNetworkWire.Observe,Payload=accepted.Encode()!};
        Assert.Null(client.Receive(replayOld,true,200));
        Assert.Null(client.InventoryView);

        // 真实连接代际变化：旧连接包被拒绝，新连接可重置修订约束并以完整快照建立视图。
        host.Disconnect(2);
        long reconnect=100+20000;
        var nextChallenge=Receive(host,client.Tick(reconnect)!,now:reconnect);
        var nextConfirm=client.Receive(nextChallenge,true,reconnect)!;
        var nextReady=Receive(host,nextConfirm,now:reconnect);
        var probe=client.Receive(nextReady,true,reconnect)!;
        Assert.Equal(HostNetworkWire.Probe,probe.Operation);
        var freshSnapshot=nextReady with {Kind="view",Status=NetworkStatus.Observed.ToString(),
            RequestId="",Operation=HostNetworkWire.Observe,Payload=accepted.Encode()!};
        Assert.Null(client.Receive(freshSnapshot,true,reconnect));
        Assert.NotNull(client.InventoryView);
        Assert.Equal(accepted.ViewRevision,client.InventoryView!.ViewRevision);
        Assert.NotNull(client.Cache);
        Assert.Null(client.Receive(replayOld,true,reconnect));
        Assert.Equal(accepted.ViewRevision,client.InventoryView!.ViewRevision);
        f.Unchanged();
    }

    [Fact]
    public void ObservationTimeoutInvalidatesViewAndRetriesWithinSameConnection()
    {
        var f=new Fixture();
        var host=new HostNetworkSession(Handshake,actor=>f.Observe(actor));
        var client=new HostNetworkClient(Handshake,2,true);
        var outbox=new List<NetworkPacket>();
        EstablishObserved(host,client,outbox);
        var initial=client.InventoryView!;
        var slots=f.First.Slots.ToArray();
        slots[0]=new RemoteInventorySlot(null,null);
        slots[2]=BoundSlot(2,2,f.A,"a",10,Fingerprint);
        f.First=f.First with {Slots=slots};
        Assert.True(client.RequestViewRefresh());
        long sentAt=200;
        var request=client.NextViewRefresh(sentAt)!;
        Assert.Equal(HostNetworkWire.Observe,request.Operation);
        Assert.Null(Receive(host,request,now:sentAt));
        outbox.Clear();
        host.Drain(sentAt,true,_=>true,(_,p)=>outbox.Add(p));
        var lostResponse=Assert.Single(outbox);
        Assert.Equal(NetworkStatus.Observed.ToString(),lostResponse.Status);

        // 响应丢失：超时后旧视图不再被认为有效，当前连接内可以重试且受原有冷却限制。
        long timedOut=sentAt+HostNetworkClient.ObservationTimeoutMs;
        Assert.False(client.HasUsableView(timedOut));
        Assert.Null(client.InventoryView);
        Assert.Null(client.Cache);
        Assert.Null(client.NextViewRefresh(timedOut));
        // 超时旧响应不得污染当前缓存或恢复旧视图。
        Assert.Null(client.Receive(lostResponse,true,timedOut));
        Assert.Null(client.InventoryView);
        Assert.Null(client.Cache);
        long retryAt=timedOut+1000;
        var retry=client.NextViewRefresh(retryAt)!;
        Assert.Equal(HostNetworkWire.ObserveFull,retry.Operation);
        Assert.Null(Receive(host,retry,now:retryAt));
        outbox.Clear();
        host.Drain(retryAt,true,_=>true,(_,p)=>outbox.Add(p));
        var fresh=Assert.Single(outbox);
        Assert.NotNull(RemoteInventoryView.Decode(fresh.Payload));
        Assert.Null(client.Receive(fresh,true,retryAt));
        var recovered=client.InventoryView!;
        Assert.True(recovered.ViewRevision>initial.ViewRevision);
        Assert.NotNull(client.Cache);
        Assert.True(client.HasUsableView(retryAt));
        // 新视图建立后，迟到旧响应仍被忽略。
        var current=client.InventoryView!;
        Assert.Null(client.Receive(lostResponse,true,retryAt));
        Assert.Same(current,client.InventoryView);
        Assert.Equal(current.ViewRevision,client.Cache!.Read()!.Revision);
        f.Unchanged();
    }

    [Fact]
    public void RefreshRequestedDuringInFlightObservationIsPreserved()
    {
        var f=new Fixture();
        f.Save.Lifecycle.Track(f.Core.InitialMaterials.Create("pack.plant"),"c",8,
            new GeneticTime("game",1),"created-c");
        var cItem=new object();
        var host=new HostNetworkSession(Handshake,actor=>f.Observe(actor));
        var client=new HostNetworkClient(Handshake,2,true);
        var outbox=new List<NetworkPacket>();
        EstablishObserved(host,client,outbox,100);
        var slots=f.First.Slots.ToArray();
        slots[0]=new RemoteInventorySlot(null,null);
        slots[2]=BoundSlot(2,2,f.A,"a",10,Fingerprint);
        f.First=f.First with {Slots=slots};
        Assert.True(client.RequestViewRefresh());
        long firstTime=200;
        var firstRequest=client.NextViewRefresh(firstTime)!;
        Assert.Null(Receive(host,firstRequest,now:firstTime));
        outbox.Clear();
        host.Drain(firstTime,true,_=>true,(_,p)=>outbox.Add(p));
        var firstResponse=Assert.Single(outbox);
        // 在途观察期间出现新的库存变化/刷新需求。
        slots[1]=BoundSlot(2,1,cItem,"c",8,new string('C',64));
        f.First=f.First with {Slots=slots};
        Assert.True(client.RequestViewRefresh());
        Assert.Null(client.Receive(firstResponse,true,firstTime));
        var afterFirst=client.InventoryView!;
        Assert.DoesNotContain(afterFirst.Materials,m=>m.MaterialId=="c");
        long secondTime=firstTime+1000;
        var secondRequest=client.NextViewRefresh(secondTime)!;
        Assert.NotNull(secondRequest);
        Assert.Equal(HostNetworkWire.Observe,secondRequest.Operation);
        Assert.Null(Receive(host,secondRequest,now:secondTime));
        outbox.Clear();
        host.Drain(secondTime,true,_=>true,(_,p)=>outbox.Add(p));
        var secondResponse=Assert.Single(outbox);
        Assert.Null(client.Receive(secondResponse,true,secondTime));
        var afterSecond=client.InventoryView!;
        Assert.Contains(afterSecond.Materials,m=>m.MaterialId=="c");
        Assert.True(afterSecond.ViewRevision>afterFirst.ViewRevision);
        // 已满足全部刷新需求后不再重复请求。
        Assert.Null(client.NextViewRefresh(secondTime+1000));
        Assert.Equal(8,f.Save.Lifecycle.Find("c")!.Quantity);
        f.Unchanged();
    }

    [Fact]
    public void MaxSizeAuthorizedViewFitsExistingPayloadBound()
    {
        var materials=Enumerable.Range(0,RemoteInventoryView.MaxSlots).Select(index=>
            new RemoteMaterialView(index,index.ToString("D3")+new string('m',125),1,
                new string('A',64))).ToArray();
        var view=new RemoteInventoryView(long.MaxValue,long.MaxValue,long.MaxValue,
            Array.AsReadOnly(materials));
        Assert.True(view.Valid());
        string? encoded=view.Encode();
        Assert.NotNull(encoded);
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(encoded!)<=RemoteInventoryView.MaxPayloadBytes);
        Assert.NotNull(RemoteInventoryView.Decode(encoded!));
    }

    [Fact]
    public void UnobservedOrOfflinePlayerIsNotTreatedAsAbsent()
    {
        var f=new Fixture();
        // 仅观察 actor 2（例如 actor 3 离线/未加载）：不得把未观察玩家库存当成空，也不得把 Core 中其他材料当作丢失。
        var view=f.Observer.Observe(2,SaveId,0,new[]{f.First},f.Save.Lifecycle.Find);
        Assert.NotNull(view);
        Assert.Equal("a",Assert.Single(view!.Materials).MaterialId);
        // actor 3 不可观察时不返回空视图，也不改变其材料。
        Assert.Null(f.Observer.Observe(3,SaveId,0,new[]{f.First},f.Save.Lifecycle.Find));
        f.Unchanged();
    }

    [Fact]
    public void ShippingStockOwnerAndMiniContainerAddressesRemainDistinct()
    {
        var shared=HostInventoryAddressEvidence.ChestSlot("Farm",4,5,1,true);
        var sharedAgain=HostInventoryAddressEvidence.ChestSlot("Farm",4,5,1,true);
        var main=HostInventoryAddressEvidence.StockSlot("shipping","2",1);
        var mainOther=HostInventoryAddressEvidence.StockSlot("shipping","3",1);
        Assert.Equal(shared,sharedAgain);
        Assert.NotEqual(shared,main);
        Assert.NotEqual(main,mainOther);
        Assert.True(HostInventoryAddressEvidence.TryChestSlot(shared,out _,out _,out _,out _,true));
        Assert.True(HostInventoryAddressEvidence.TryStockSlot(main,out var kind,out var owner,out _));
        Assert.Equal("shipping",kind);
        Assert.Equal("2",owner);
    }

    private static (NetworkPacket Ready,NetworkPacket Probe) ConnectObservationClient(
        HostNetworkSession host,HostNetworkClient client,long now)
    {
        var challenge=Receive(host,client.Tick(now)!,now:now);
        var confirm=client.Receive(challenge,true,now)!;
        var ready=Receive(host,confirm,now:now);
        var probe=client.Receive(ready,true,now)!;
        Assert.Equal(HostNetworkWire.Probe,probe.Operation);
        return (ready,probe);
    }

    [Fact]
    public void ActiveRefreshBeforeProbeResultIsNotOverwrittenOrDropped()
    {
        var f=new Fixture();
        var host=new HostNetworkSession(Handshake,actor=>f.Observe(actor));
        var client=new HostNetworkClient(Handshake,2,true);
        var outbox=new List<NetworkPacket>();
        var (_,probe)=ConnectObservationClient(host,client,100);
        Assert.Null(Receive(host,probe,now:100));
        host.Drain(100,true,_=>true,(_,p)=>outbox.Add(p));
        var probeResult=Assert.Single(outbox);
        Assert.Equal(NetworkStatus.Accepted.ToString(),probeResult.Status);
        outbox.Clear();

        // Probe 未返回前主动请求刷新并发出在途观察。
        Assert.True(client.RequestViewRefresh());
        var refresh=client.NextViewRefresh(100)!;
        Assert.Equal(HostNetworkWire.ObserveFull,refresh.Operation);
        string refreshRequestId=refresh.RequestId;
        Assert.Null(Receive(host,refresh,now:100));
        host.Drain(100,true,_=>true,(_,p)=>outbox.Add(p));
        var refreshResult=Assert.Single(outbox);
        Assert.Equal(NetworkStatus.Observed.ToString(),refreshResult.Status);
        // 在途观察期间再次产生刷新需求。
        Assert.True(client.RequestViewRefresh());
        // Probe 迟到不得覆盖在途请求身份或清除待处理刷新需求。
        Assert.Null(client.Receive(probeResult,true,100));
        Assert.False(client.HasUsableView(100));
        Assert.Null(client.Receive(refreshResult,true,100));
        Assert.NotNull(client.InventoryView);
        Assert.NotNull(client.Cache);
        Assert.Equal(refreshRequestId,refresh.RequestId);
        // 重复迟到 Probe 结果被忽略，不重新开启初始观察。
        Assert.Null(client.Receive(probeResult,true,100));
        Assert.Null(client.NextViewRefresh(100));
        var next=client.NextViewRefresh(1100)!;
        Assert.Equal(HostNetworkWire.Observe,next.Operation);
        Assert.NotEqual(refreshRequestId,next.RequestId);
        f.Unchanged();
    }

    [Fact]
    public void ProbeResultAfterCompletedRefreshDoesNotCreateDuplicateObservation()
    {
        var f=new Fixture();
        var host=new HostNetworkSession(Handshake,actor=>f.Observe(actor));
        var client=new HostNetworkClient(Handshake,2,true);
        var outbox=new List<NetworkPacket>();
        var (_,probe)=ConnectObservationClient(host,client,100);
        Assert.Null(Receive(host,probe,now:100));
        host.Drain(100,true,_=>true,(_,p)=>outbox.Add(p));
        var probeResult=Assert.Single(outbox);
        outbox.Clear();
        Assert.True(client.RequestViewRefresh());
        var refresh=client.NextViewRefresh(100)!;
        Assert.Null(Receive(host,refresh,now:100));
        host.Drain(100,true,_=>true,(_,p)=>outbox.Add(p));
        Assert.Null(client.Receive(Assert.Single(outbox),true,100));
        var view=client.InventoryView;
        Assert.NotNull(view);
        // Probe 结果在主动刷新完成后才到达：已有有效视图，不覆盖也不再发额外初始观察。
        Assert.Null(client.Receive(probeResult,true,100));
        Assert.Same(view,client.InventoryView);
        Assert.Null(client.NextViewRefresh(1100));
        f.Unchanged();
    }

    [Fact]
    public void LostProbeDoesNotBlockRefreshAndConnectionSwitchResetsInFlightObservation()
    {
        var f=new Fixture();
        var host=new HostNetworkSession(Handshake,actor=>f.Observe(actor));
        var client=new HostNetworkClient(Handshake,2,true);
        var outbox=new List<NetworkPacket>();
        var (_,probe)=ConnectObservationClient(host,client,100);
        // Probe 请求丢失：主动刷新仍可在 Ready 会话内工作。
        Assert.True(client.RequestViewRefresh());
        var refresh=client.NextViewRefresh(100)!;
        Assert.Null(Receive(host,refresh,now:100));
        host.Drain(100,true,_=>true,(_,p)=>outbox.Add(p));
        Assert.Null(client.Receive(Assert.Single(outbox),true,100));
        Assert.NotNull(client.InventoryView);
        // 连接切换：清空在途观察并重新认证，新请求身份不受旧请求影响。
        outbox.Clear();
        host.Disconnect(2);
        long reconnect=100+20000;
        Assert.True(client.RequestViewRefresh());
        client.Clear();
        var (_,nextProbe)=ConnectObservationClient(host,client,reconnect);
        Assert.Null(Receive(host,nextProbe,now:reconnect));
        host.Drain(reconnect,true,_=>true,(_,p)=>outbox.Add(p));
        var probeResult=Assert.Single(outbox);
        outbox.Clear();
        var initial=client.Receive(probeResult,true,reconnect)!;
        Assert.Equal(HostNetworkWire.Observe,initial.Operation);
        Assert.NotEqual(refresh.RequestId,initial.RequestId);
        Assert.Null(Receive(host,initial,now:reconnect));
        host.Drain(reconnect,true,_=>true,(_,p)=>outbox.Add(p));
        Assert.Null(client.Receive(Assert.Single(outbox),true,reconnect));
        Assert.NotNull(client.InventoryView);
        f.Unchanged();
    }
}
