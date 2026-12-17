using System.Security.Cryptography;
using System.Text;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

/// <summary>
/// A3.3 远端库存协同事务：Host 签发受控授权、所属客机受控执行、Host 独立观察验证后提交 Core。
/// 覆盖非法来源、非所属库存、前态漂移、重复授权/结果、非法材料、验证前中间态、
/// 结果丢失、断线不确定、真实写入门禁及严格编解码；不修改既有主机库存事务。
/// </summary>
public sealed class HostRemoteTransactionTests
{
    private const string Adapter="game", SaveId="save";
    private const long Now=100;
    private static readonly GeneticHandshake Handshake=new(1,"stardew:42","runtime");
    private static string Fp(string seed)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(seed)));
    private static string Binding(string material)=>MaterialBindingCodec.Encode(new(1,SaveId,material));

    private sealed class Fixture
    {
        internal readonly GeneticsCore Core=new();
        internal readonly CoreSaveState Save;
        internal readonly InMemoryCoreTransactionStore Store;
        // 受控执行目标：客机（actor 2）的实际物理槽位状态。
        internal readonly Dictionary<int,RemoteSlotExpectation> RemoteSlots=new();
        internal int Executed;
        internal int Quarantined;
        internal int ObserveCount;
        internal bool ObservationUnavailable;
        internal bool ObservationStableUnavailable;
        internal bool ObservationMalformed;
        internal bool GateOpen=true;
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
            Store=new InMemoryCoreTransactionStore(Save.Export(0));
            RemoteSlots[0]=new(0,Binding("a"),10,Fp("a-0"));
        }
        internal CoreSaveState? Restore(CoreSaveSnapshot value)=>
            Core.TryRestoreSave(SaveId,value,out var state)?state:null;
        internal TrackedMaterial? Find(string id)=>Restore(Store.Read())?.Lifecycle.Find(id);
        internal IReadOnlyList<ObservedInventorySlot> Observations()
            =>RemoteSlots.Where(kv=>kv.Value.Quantity>0).Select(kv=>new ObservedInventorySlot(
                new(Adapter,HostRemoteInventoryObservation.ContainerId(2),
                    kv.Key.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                kv.Value.Binding,kv.Value.Quantity,PhysicalFingerprint:kv.Value.Fingerprint)).ToArray();
        // Host 对目标玩家全部 48 槽的原始观察。
        internal static RemoteSlotExpectation Normalize(RemoteSlotExpectation slot)
            =>slot.Quantity>0&&slot.StableFingerprint==null?slot with {StableFingerprint=slot.Fingerprint}:slot;
        internal IReadOnlyList<RemoteSlotExpectation> ReadSlots()
            =>Enumerable.Range(0,RemoteInventoryView.MaxSlots).Select(i=>
                RemoteSlots.TryGetValue(i,out var s)?Normalize(s):new(i,null,0,null)).ToArray();
        internal IReadOnlyList<RemoteSlotExpectation>? HostSlots()
        {
            ObserveCount++;
            if(ObservationUnavailable)return null;
            var slots=ReadSlots();
            if(ObservationStableUnavailable)
                return slots.Select(s=>s.Quantity>0?s with {StableFingerprint=null}:s).ToArray();
            if(ObservationMalformed)
                return slots.Select(s=>s.Index==2&&s.Quantity>0?s with {Fingerprint="bad"}:s).ToArray();
            return slots;
        }
        internal HostRemoteTransactionCoordinator Coordinator(StardewGenetics.Core.Transactions.ICoreTransactionStore? store=null)
            =>new(store??Store,Restore,Adapter,SaveId,_=>HostSlots(),Find,()=>Quarantined++,canOperate:()=>GateOpen);
        internal HostRemoteSplitService SplitService(HostRemoteTransactionCoordinator coordinator,
            Func<long,IReadOnlyList<RemoteSlotExpectation>?>? observe=null)
        {
            Core.FreezeRules();
            return new HostRemoteSplitService(Core,Store,Restore,
                id=>Restore(Store.Read())?.Lifecycle.Find(id),observe??(_=>ReadSlots()),Adapter,SaveId,
                ()=>new GeneticTime("game",2),coordinator);
        }
        internal (PreparedTransaction Core,GeneticInventorySnapshot Baseline,GeneticInventoryPlan Plan,string RequestId)
            PrepareSplit(int quantity=3,string outputId="new",int targetIndex=2)
            =>PrepareSplitFor(Guid.NewGuid().ToString("N"),quantity,outputId,targetIndex);
        internal (PreparedTransaction Core,GeneticInventorySnapshot Baseline,GeneticInventoryPlan Plan,string RequestId)
            PrepareSplitFor(string requestId,int quantity=3,string outputId="new",int targetIndex=2)
        {
            var id=HostInventoryAuthorization.TransactionIdOf(2,requestId);
            var observations=Observations();
            var current=Store.Read();
            var baseline=InventoryScan.Scan(Adapter,current.Revision,SaveId,observations,Find).Snapshot!;
            var source=new InventoryAddress(Adapter,"player:2","0");
            var target=new InventoryAddress(Adapter,"player:2",
                targetIndex.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var prepare=new BatchJointPreparation(Store,Restore,Core.Merge);
            var intent=prepare.Prepare(id,"rules",current.Revision,baseline,source,target,outputId,
                new GeneticTime("game",2),quantity,999);
            Assert.NotNull(intent);
            return (intent!.Core,baseline,intent.Inventory,requestId);
        }
        internal void AdvanceCoreRevision()
        {
            var current=Store.Read();
            var observations=Observations().Append(new ObservedInventorySlot(
                new(Adapter,"player:2","1"),Binding("b"),5,PhysicalFingerprint:Fp("b-1"))).ToArray();
            var baseline=InventoryScan.Scan(Adapter,current.Revision,SaveId,observations,Find).Snapshot!;
            string id="other-"+Guid.NewGuid().ToString("N");
            var intent=new BatchJointPreparation(Store,Restore,Core.Merge).Prepare(id,"rules",current.Revision,
                baseline,new(Adapter,"player:2","1"),new(Adapter,"player:2","3"),"other-out",
                new GeneticTime("game",2),1,999);
            Assert.NotNull(intent);
            var result=new CoreTransactions(Store,Restore).Commit(intent!.Core);
            Assert.Equal(TransactionStatus.Committed,result.Status);
        }
        internal IReadOnlyList<RemoteSlotExpectation> ReadClientSlots(IReadOnlyList<int> indices)
            =>indices.Select(i=>RemoteSlots.TryGetValue(i,out var s)?Normalize(s):new(i,null,0,null)).ToArray();
        // 受控执行适配器：仅核对前态后应用授权后态；不判定任何遗传结果。
        internal RemoteExecutionOutcome? Execute(HostInventoryAuthorization auth,
            IReadOnlyList<RemoteSlotExpectation> observed)
        {
            Executed++;
            if(!observed.SequenceEqual(auth.Before))return null;
            var prev=observed.ToDictionary(o=>o.Index);
            var result=new List<RemoteSlotExpectation>();
            foreach(var slot in auth.After)
            {
                RemoteSlotExpectation after;
                if(slot.Quantity==0)after=slot with {Fingerprint=null};
                else
                {
                    // 原位减量保留同一实体指纹；新槽位为新实体指纹。
                    string fp=prev.TryGetValue(slot.Index,out var before)&&
                        before.Binding==slot.Binding&&before.Fingerprint!=null
                        ?before.Fingerprint:Fp("new-"+slot.Index.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    after=slot with {Fingerprint=fp};
                }
                result.Add(after);
                RemoteSlots[slot.Index]=after;
            }
            return RemoteExecutionOutcome.Executed(result.ToArray());
        }
    }

    private sealed class FaultingStore : StardewGenetics.Core.Transactions.ICoreTransactionStore
    {
        private readonly StardewGenetics.Core.Transactions.ICoreTransactionStore inner;
        internal bool FailCommit;
        internal FaultingStore(StardewGenetics.Core.Transactions.ICoreTransactionStore inner)=>this.inner=inner;
        public CoreSaveSnapshot Read()=>inner.Read();
        public TransactionReceipt? Find(string id)=>inner.Find(id);
        public bool TryCommit(long expectedRevision,CoreSaveSnapshot next,TransactionReceipt receipt)
            =>!FailCommit&&inner.TryCommit(expectedRevision,next,receipt);
    }

    private static NetworkPacket Receive(HostNetworkSession host,NetworkPacket p,long? sender=null,long now=Now,
        bool sessionReady=true,bool authorizeReady=true)
    {
        var actor=sender??p.Actor;
        Assert.True(host.Admit(actor,now));
        return host.Receive(actor,p,now,sessionReady,authorizeReady)!;
    }

    private static NetworkPacket Connect(HostNetworkSession host,long actor,long now=Now)
    {
        var challenge=Receive(host,NetworkPacket.Hello(Handshake,actor),now:now);
        return Receive(host,challenge with {Kind="confirm",Status=""},now:now);
    }

    private sealed class SplitChain : IDisposable
    {
        internal Fixture F=null!;
        internal HostSaveSession? Session;
        internal HostSaveLifecycle? Lifecycle;
        internal HostRemoteTransactionCoordinator Coordinator=null!;
        internal HostRemoteSplitService Service=null!;
        internal HostNetworkSession Host=null!;
        internal HostNetworkClient Client=null!;
        internal readonly List<NetworkPacket> Outbox=new();
        internal int Observes;
        public void Dispose()=>Session?.Dispose();
    }

    private static SplitChain OpenSplitChain(bool sessionBacked=false,
        Func<Fixture,HostNetworkClient>? clientFactory=null,long now=Now)
    {
        var chain=new SplitChain{F=new Fixture()};
        chain.F.Core.FreezeRules();
        CoreSaveState? Restore(CoreSaveSnapshot value)=>
            chain.F.Core.TryRestoreSave(value.SaveId,value,out var state)?state:null;
        TrackedMaterial? Find(string id)=>Restore(
            chain.Session?.Store.Read()??chain.F.Store.Read())?.Lifecycle.Find(id);
        if(sessionBacked)
        {
            var saved=TransactionCheckpointCodec.Encode(
                new InMemoryCoreTransactionStore(chain.F.Save.Export(0)).Export());
            chain.Session=HostSaveSession.Open(chain.F.Core,SaveId,saved);
            chain.Coordinator=new HostRemoteTransactionCoordinator(chain.Session.Store,Restore,Adapter,SaveId,
                _=>chain.F.HostSlots(),Find,
                ()=>{chain.Session.BlockTransactions();chain.F.Quarantined++;},
                canOperate:()=>chain.Session.SessionUsable);
            chain.Session.SetExternalGate(()=>!chain.Coordinator.HasOpenTransaction);
            chain.Lifecycle=new HostSaveLifecycle(chain.Session);
        }
        else
            chain.Coordinator=new HostRemoteTransactionCoordinator(chain.F.Store,Restore,Adapter,SaveId,
                _=>chain.F.HostSlots(),Find,()=>chain.F.Quarantined++,
                canOperate:()=>chain.F.GateOpen);
        var store=chain.Session?.Store??chain.F.Store;
        var service=new HostRemoteSplitService(chain.F.Core,store,Restore,Find,
            _=>{chain.Observes++;return chain.F.ReadSlots();},Adapter,SaveId,
            ()=>new GeneticTime("game",2),chain.Coordinator);
        chain.Service=service;
        var host=new HostNetworkSession(Handshake,
            execute:(sender,p)=>ExecuteReport(chain.F,chain.Coordinator,sender,p,now),
            split:(sender,p)=>service.HandlePacket(sender,p,now));
        chain.Host=host;
        var client=clientFactory?.Invoke(chain.F)??
            new HostNetworkClient(Handshake,2,true,chain.F.ReadClientSlots,null);
        chain.Client=client;
        bool authorizeReady=chain.Session?.CanBeginTransaction??true;
        var challenge=Receive(host,client.Tick(now)!,now:now,sessionReady:true,
            authorizeReady:authorizeReady);
        var ready=Receive(host,client.Receive(challenge,true,now)!,now:now,sessionReady:true,
            authorizeReady:authorizeReady);
        var probe=client.Receive(ready,true,now)!;
        Assert.Null(Receive(host,probe,now:now,sessionReady:true,authorizeReady:authorizeReady));
        host.Drain(now,true,authorizeReady,_=>true,(_,_)=>{});
        return chain;
    }

    private static NetworkPacket SendSplitApplication(SplitChain chain,string requestId,
        RemoteSplitRequest request,long now=Now,bool authorizeReady=true)
    {
        Assert.Null(Receive(chain.Host,chain.Client.RequestSplit(requestId,request)!,
            now:now,sessionReady:true,authorizeReady:authorizeReady));
        chain.Outbox.Clear();
        chain.Host.Drain(now,true,authorizeReady,_=>true,(_,p)=>chain.Outbox.Add(p));
        var reply=Assert.Single(chain.Outbox);
        chain.Outbox.Clear();
        return reply;
    }

    private static NetworkPacket SendSplitQuery(SplitChain chain,string requestId,
        long now=Now,bool authorizeReady=true)
    {
        var packet=chain.Client.QuerySplit(requestId)!;
        Assert.Null(Receive(chain.Host,packet,now:now,sessionReady:true,authorizeReady:authorizeReady));
        chain.Outbox.Clear();
        chain.Host.Drain(now,true,authorizeReady,_=>true,(_,p)=>chain.Outbox.Add(p));
        var reply=Assert.Single(chain.Outbox);
        chain.Outbox.Clear();
        return reply;
    }

    private static void ReconnectSplitClient(SplitChain chain,long now)
    {
        chain.Host.Disconnect(2);
        var hello=chain.Client.Tick(now)!;
        var challenge=Receive(chain.Host,hello,now:now);
        var confirm=chain.Client.Receive(challenge,true,now)!;
        var ready=Receive(chain.Host,confirm,now:now);
        var probe=chain.Client.Receive(ready,true,now)!;
        Assert.Null(Receive(chain.Host,probe,now:now));
        chain.Host.Drain(now,true,_=>true,(_,_)=>{});
    }

    private static (Fixture F,HostRemoteTransactionCoordinator C,HostRemoteSplitService Service,
        HostInventoryAuthorization Auth,string RequestId) CreateTrimmedRejectedTransaction()
    {
        var f=new Fixture();
        var c=f.Coordinator();
        var service=f.SplitService(c);
        string requestId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var auth=service.Handle(2,requestId,request,Now).Authorization!;
        var notExecuted=new RemoteExecutionEvidence(auth.TransactionId,auth.Operation,2,false,auth.Before,null);
        Assert.Equal(RemoteTransactionStatus.Rejected,c.ReportEvidence(2,requestId,notExecuted,Now));
        var next=service.Handle(2,Guid.NewGuid().ToString("N"),
            new RemoteSplitRequest(0,1,2,Binding("a"),10,Fp("a-0")),Now);
        Assert.Equal(RemoteTransactionStatus.Authorized,next.Status);
        var nextReject=new RemoteExecutionEvidence(next.Authorization!.TransactionId,
            next.Authorization.Operation,2,false,next.Authorization.Before,null);
        Assert.Equal(RemoteTransactionStatus.Rejected,c.ReportEvidence(2,next.Authorization.RequestId,
            nextReject,Now));
        Assert.Null(c.StatusOf(auth.TransactionId));
        Assert.False(c.HasOpenTransaction);
        Assert.False(c.HasUnresolvedTransaction);
        return (f,c,service,auth,requestId);
    }

    private static NetworkPacket? ExecuteReport(Fixture f,HostRemoteTransactionCoordinator coordinator,
        long sender,NetworkPacket p,long now=Now)
    {
        var evidence=RemoteExecutionEvidence.Decode(p.Payload)!;
        var status=coordinator.ReportEvidence(sender,p.RequestId,evidence,now);
        if(status is RemoteTransactionStatus.Executed or RemoteTransactionStatus.PendingConfirmation)
            status=coordinator.Verify(evidence.TransactionId,now);
        var wire=status switch
        {
            RemoteTransactionStatus.Committed=>NetworkStatus.Committed,
            RemoteTransactionStatus.Rejected=>NetworkStatus.Rejected,
            RemoteTransactionStatus.PendingConfirmation=>NetworkStatus.Pending,
            RemoteTransactionStatus.Quarantined=>NetworkStatus.Quarantined,
            _=>NetworkStatus.Unavailable
        };
        return p.Reply("result",wire) with {Payload=""};
    }

    private static (HostNetworkSession Host,HostNetworkClient Client) ConnectClient(Fixture f,
        HostRemoteTransactionCoordinator coordinator,long actor=2)
    {
        var host=new HostNetworkSession(Handshake,execute:(sender,p)=>ExecuteReport(f,coordinator,sender,p));
        var client=new HostNetworkClient(Handshake,actor,true,f.ReadClientSlots,actor==2?f.Execute:null);
        var challenge=Receive(host,client.Tick(Now)!);
        var ready=Receive(host,client.Receive(challenge,true,Now)!);
        Assert.Null(Receive(host,client.Receive(ready,true,Now)!));
        return (host,client);
    }

    [Fact]
    public void HostAuthorizationAndOwnedClientExecutionCommitOnce()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        Assert.NotNull(authorization);
        Assert.Equal(HostRemoteTransactionOperations.Split,authorization.Operation);
        Assert.Equal(2L,authorization.Actor);
        var (host,client)=ConnectClient(f,coordinator);
        var packet=host.Authorize(2,authorization)!;
        Assert.Equal("authorization",packet.Kind);
        var report=client.Receive(packet,true,Now)!;
        Assert.Equal("execution",report.Kind);
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        var wire=HostNetworkWire.Encode(report);
        Assert.False(HostNetworkWire.TryDecode(wire,out _));
        Assert.True(HostNetworkWire.TryDecode(wire,out var decoded,allowPayload:true));
        var reply=Receive(host,decoded!);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        Assert.Equal(1,f.Executed);
        Assert.Equal(1L,f.Store.Read().Revision);
        Assert.Equal(RemoteTransactionStatus.Committed,coordinator.StatusOf(authorization.TransactionId));
        var receipt=f.Store.Find(authorization.TransactionId);
        Assert.NotNull(receipt);
        Assert.Equal(7,f.Find("a")!.Quantity);
        Assert.Equal(3,f.Find("new")!.Quantity);
        Assert.Equal(0,f.Quarantined);
        Assert.Equal(7,f.RemoteSlots[0].Quantity);
        Assert.Equal(3,f.RemoteSlots[2].Quantity);
    }

    [Fact]
    public void IllegalSenderAndUntrustedSourceAreRejected()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var (host,client)=ConnectClient(f,coordinator);
        var packet=host.Authorize(2,authorization)!;
        // 非可信主机来源的授权被忽略，不执行。
        Assert.Null(client.Receive(packet,false,Now));
        Assert.Equal(0,f.Executed);
        // 授权目标不属于该客机时同样不执行、不报告。
        var other=new HostNetworkClient(Handshake,3,true,f.ReadClientSlots,null);
        var otherChallenge=Receive(host,other.Tick(Now)!);
        var otherReady=Receive(host,other.Receive(otherChallenge,true,Now)!);
        Assert.Null(Receive(host,other.Receive(otherReady,true,Now)!));
        Assert.Null(other.Receive(packet,true,Now));
        Assert.Equal(0,f.Executed);
        // 伪造发送者提交他人事务执行结果：裁决器拒绝，不提交。
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,3,false,
            authorization.Before,null);
        var forged=otherReady with {Kind="execution",Status=NetworkStatus.NotExecuted.ToString(),
            RequestId=authorization.RequestId,Operation=authorization.Operation,Payload=evidence.Encode()!};
        var reply=Receive(host,forged,sender:3);
        Assert.Equal(NetworkStatus.Rejected.ToString(),reply.Status);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void ChangedPreStateIsReportedAndNeverBlindlyExecuted()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var (host,client)=ConnectClient(f,coordinator);
        // 客机执行前库存漂移：数量 10 -> 9。
        f.RemoteSlots[0]=new(0,Binding("a"),9,Fp("a-0"));
        var report=client.Receive(host.Authorize(2,authorization)!,true,Now)!;
        Assert.Equal(NetworkStatus.NotExecuted.ToString(),report.Status);
        Assert.Equal(0,f.Executed);
        var reply=Receive(host,report);
        // Host 重新观察亦无法确认前态或后态：进入待确认，绝不提交或补偿。
        Assert.Equal(NetworkStatus.Pending.ToString(),reply.Status);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Null(f.Store.Find(authorization.TransactionId));
        Assert.Equal(0,f.Quarantined);
    }

    [Fact]
    public void DuplicateAuthorizationAndDuplicateResultDoNotRepeatExecutionOrCommit()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var (host,client)=ConnectClient(f,coordinator);
        var packet=host.Authorize(2,authorization)!;
        var first=client.Receive(packet,true,Now)!;
        var second=client.Receive(packet,true,Now)!;
        Assert.Equal(first,second);
        Assert.Equal(1,f.Executed);
        var reply=Receive(host,first);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        // 相同执行结果重放复用回执，不再次提交；冲突载荷交由协调器按终态语义裁决（已提交不回退）。
        Assert.Equal(reply.Status,Receive(host,first).Status);
        var conflicting=first with {Payload=new RemoteExecutionEvidence(
            HostInventoryAuthorization.TransactionIdOf(2,requestId),first.Operation,2,true,
            authorization.Before,
            new[]{new RemoteSlotExpectation(0,Binding("a"),9,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),4,Fp("new-2"),Fp("a-0"))}).Encode()!};
        Assert.Equal(NetworkStatus.Committed.ToString(),Receive(host,conflicting).Status);
        Assert.Equal(1,f.Executed);
        Assert.Equal(1L,f.Store.Read().Revision);
        Assert.Equal(7,f.Find("a")!.Quantity);
        Assert.Equal(3,f.Find("new")!.Quantity);
    }

    [Fact]
    public void IllegalMaterialIdentityAndQuantityAreRejectedWithoutCommit()
    {
        var f=new Fixture();
        var (core,baseline,plan,_)=f.PrepareSplit();
        // 生命周期中不存在的材料身份无法签发授权。
        var ghost=f.Observations().Select(o=>o.Address.SlotId=="0"
            ?o with {Binding=Binding("ghost")}:o).ToArray();
        Assert.Null(f.Coordinator().Issue(2,Guid.NewGuid().ToString("N"),core,baseline,plan,ghost,Now));
        // 数量不守恒的观察同样拒绝签发。
        var wrongQuantity=f.Observations().Select(o=>o.Address.SlotId=="0"?o with {Quantity=9}:o).ToArray();
        Assert.Null(f.Coordinator().Issue(2,Guid.NewGuid().ToString("N"),core,baseline,plan,wrongQuantity,Now));
        Assert.Equal(0L,f.Store.Read().Revision);
        // 伪造执行后态（错误数量/材料身份）：裁决器隔离，不提交。
        var coordinator=f.Coordinator();
        foreach(var forged in new[]
        {
            new[]{new RemoteSlotExpectation(0,Binding("a"),9,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"),Fp("a-0"))},
            new[]{new RemoteSlotExpectation(0,Binding("b"),7,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"),Fp("a-0"))}
        })
        {
            var (nextCore,nextBaseline,nextPlan,nextRequest)=f.PrepareSplit();
            var next=coordinator.Issue(2,nextRequest,nextCore,nextBaseline,nextPlan,f.Observations(),Now)!;
            var evidence=new RemoteExecutionEvidence(next.TransactionId,next.Operation,2,true,
                next.Before,forged);
            Assert.Equal(RemoteTransactionStatus.Quarantined,
                coordinator.ReportEvidence(2,nextRequest,evidence,Now));
            Assert.Equal(0L,f.Store.Read().Revision);
        }
        Assert.Equal(2,f.Quarantined);
        Assert.Equal(0,f.Executed);
    }

    [Fact]
    public void ClientExecutedButHostNotYetVerifiedStaysDistinctUntilVerification()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,true,
            authorization.Before,new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"),Fp("a-0"))});
        // 客机执行成功：仅记录执行证据，尚未验证、未提交。
        Assert.Equal(RemoteTransactionStatus.Executed,
            coordinator.ReportEvidence(2,requestId,evidence,Now));
        Assert.Equal(0L,f.Store.Read().Revision);
        f.RemoteSlots[0]=new(0,Binding("a"),7,Fp("a-0"));
        f.RemoteSlots[2]=new(2,Binding("new"),3,Fp("new-2"),Fp("a-0"));
        // 观察不可用：保持待确认。
        f.ObservationUnavailable=true;
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.Verify(authorization.TransactionId,Now));
        Assert.Equal(0L,f.Store.Read().Revision);
        // 观察恢复后独立验证并提交；不重新执行。
        f.ObservationUnavailable=false;
        Assert.Equal(RemoteTransactionStatus.Committed,coordinator.Verify(authorization.TransactionId,Now));
        Assert.Equal(1L,f.Store.Read().Revision);
        Assert.Equal(0,f.Executed);
        Assert.Equal(7,f.Find("a")!.Quantity);
        Assert.Equal(3,f.Find("new")!.Quantity);
    }

    [Fact]
    public void LostExecutionResultIsRecoveredByObservationWithoutReExecution()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var (host,client)=ConnectClient(f,coordinator);
        // 客机执行成功，但结果消息丢失，Host 未收到。
        Assert.NotNull(client.Receive(host.Authorize(2,authorization)!,true,Now));
        Assert.Equal(1,f.Executed);
        Assert.Equal(0L,f.Store.Read().Revision);
        // Host 通过独立观察确认后态并提交，绝不重新执行。
        Assert.Equal(RemoteTransactionStatus.Committed,coordinator.Reconcile(2,Now));
        Assert.Equal(1,f.Executed);
        Assert.Equal(1L,f.Store.Read().Revision);
        Assert.Equal(7,f.Find("a")!.Quantity);
        Assert.Equal(3,f.Find("new")!.Quantity);
    }

    [Fact]
    public void DisconnectAndUnverifiableStateForbidBlindRetry()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        // 断线且观察不可用：待确认，不重试不补偿。
        coordinator.MarkDisconnected(2);
        f.ObservationUnavailable=true;
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,coordinator.Reconcile(2,Now));
        Assert.Equal(0,f.Executed);
        Assert.Equal(0L,f.Store.Read().Revision);
        // 观察恢复但执行证据缺失：旧前态与任何固定超时都不能证明未执行，始终待确认。
        f.ObservationUnavailable=false;
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,coordinator.Reconcile(2,Now));
        long later=Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+600000;
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,coordinator.Reconcile(2,later));
        Assert.Equal(0,f.Executed);
        Assert.Equal(0L,f.Store.Read().Revision);
        // 已执行但断线且结果丢失：待确认后经观察提交，不重新执行。
        var g=new Fixture();
        var (secondCore,secondBaseline,secondPlan,secondRequest)=g.PrepareSplit();
        var secondCoordinator=g.Coordinator();
        var second=secondCoordinator.Issue(2,secondRequest,secondCore,secondBaseline,secondPlan,g.Observations(),Now)!;
        var (host,client)=ConnectClient(g,secondCoordinator);
        Assert.NotNull(client.Receive(host.Authorize(2,second)!,true,Now));
        Assert.Equal(1,g.Executed);
        secondCoordinator.MarkDisconnected(2);
        Assert.Equal(RemoteTransactionStatus.Committed,secondCoordinator.Reconcile(2,Now));
        Assert.Equal(1,g.Executed);
        Assert.Equal(1L,g.Store.Read().Revision);
    }

    [Fact]
    public void RealRemoteWriteGateStaysClosedWithoutExecutor()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        // 生产形态：客机无受控执行器（写入门禁关闭），只报告未执行。
        var host=new HostNetworkSession(Handshake,execute:(sender,p)=>ExecuteReport(f,coordinator,sender,p));
        var client=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,null);
        var challenge=Receive(host,client.Tick(Now)!);
        var ready=Receive(host,client.Receive(challenge,true,Now)!);
        Assert.Null(Receive(host,client.Receive(ready,true,Now)!));
        var report=client.Receive(host.Authorize(2,authorization)!,true,Now)!;
        Assert.Equal(NetworkStatus.NotExecuted.ToString(),report.Status);
        Assert.Equal(0,f.Executed);
        Assert.Equal(10,f.RemoteSlots[0].Quantity);
        var reply=Receive(host,report);
        Assert.Equal(NetworkStatus.Rejected.ToString(),reply.Status);
        Assert.Equal(RemoteTransactionStatus.Rejected,coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Equal(10,f.Find("a")!.Quantity);
    }

    [Fact]
    public void PendingTransactionsAreReconciledByObservationOnly()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var (host,client)=ConnectClient(f,coordinator);
        Assert.NotNull(client.Receive(host.Authorize(2,authorization)!,true,Now));
        Assert.Equal(1,f.Executed);
        Assert.Equal(0L,f.Store.Read().Revision);
        coordinator.Expire(Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1);
        Assert.True(coordinator.HasPendingConfirmation);
        // 生产适配器周期复核：只读观察裁决，不重新执行。
        coordinator.ReconcilePending(Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1);
        Assert.Equal(RemoteTransactionStatus.Committed,coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(1,f.Executed);
        Assert.Equal(1L,f.Store.Read().Revision);
    }

    [Fact]
    public void ExpiredAuthorizationIsPendingConfirmationNotRetried()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        coordinator.Expire(Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.StatusOf(authorization.TransactionId));
        // 租期外证据不再执行或提交。
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,false,
            authorization.Before,null);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.ReportEvidence(2,requestId,evidence,Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1));
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void SessionWithoutCoordinatorRefusesExecutionReports()
    {
        var host=new HostNetworkSession(Handshake);
        var ready=Connect(host,2);
        var report=ready with {Kind="execution",Status=NetworkStatus.Executed.ToString(),
            RequestId=Guid.NewGuid().ToString("N"),Operation=HostRemoteTransactionOperations.Split,
            Payload="x"};
        Assert.Equal(NetworkStatus.Unavailable.ToString(),Receive(host,report).Status);
    }

    [Fact]
    public void AuthorizationAndExecutionWireStrictlyRejectSpoofs()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var payload=authorization.Encode()!;
        var auth=NetworkPacket.Hello(Handshake,2) with {Kind="authorization",RequestId=requestId,
            Operation=HostRemoteTransactionOperations.Split,Status=NetworkStatus.Authorized.ToString(),
            Payload=payload};
        Assert.True(HostNetworkWire.TryDecode(HostNetworkWire.Encode(auth),out _,allowPayload:true));
        Assert.False(HostNetworkWire.TryDecode(HostNetworkWire.Encode(auth with {Kind="request"}),out _,true));
        Assert.False(HostNetworkWire.TryDecode(HostNetworkWire.Encode(auth with {Operation="inventory.merge"}),out _,true));
        Assert.False(HostNetworkWire.TryDecode(HostNetworkWire.Encode(auth with {Status="Accepted"}),out _,true));
        Assert.False(HostNetworkWire.TryDecode(HostNetworkWire.Encode(auth with {Payload=payload+" "}),out _,true));
        Assert.False(HostNetworkWire.TryDecode(HostNetworkWire.Encode(auth with {Payload=""}),out _,true));
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,false,
            authorization.Before,null);
        var execution=auth with {Kind="execution",Status=NetworkStatus.NotExecuted.ToString(),
            Payload=evidence.Encode()!};
        Assert.True(HostNetworkWire.TryDecode(HostNetworkWire.Encode(execution),out _,allowPayload:true));
        Assert.False(HostNetworkWire.TryDecode(HostNetworkWire.Encode(execution with {Status="Committed"}),out _,true));
        Assert.False(HostNetworkWire.TryDecode(HostNetworkWire.Encode(execution with {Payload=""}),out _,true));
        Assert.Null(RemoteExecutionEvidence.Decode(evidence.Encode()!+" "));
        Assert.Null(HostInventoryAuthorization.Decode(payload+" "));
    }

    [Fact]
    public void MissingExecutionEvidenceWithPreStateNeverRejectsByTimeout()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        // 执行证据缺失（结果丢失/断线）：仅凭旧前态不能证明未执行，租期后仍待确认。
        coordinator.Expire(Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.Reconcile(2,Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1));
        Assert.Equal(0L,f.Store.Read().Revision);
        // 远超旧同步宽限仍观察前态：超时本身不是未执行证明，继续保持待确认且不隔离。
        long later=Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+600000;
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,coordinator.Reconcile(2,later));
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Equal(0,f.Quarantined);
        Assert.Equal(0,f.Executed);
    }

    [Fact]
    public void PreStateFingerprintSubstitutionIsNotAcceptedAsUnchanged()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        // 同绑定同数量的实体被替换（物理指纹漂移）：不能当作前态未变而拒绝。
        f.RemoteSlots[0]=new(0,Binding("a"),10,Fp("replaced-entity"));
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,false,
            authorization.Before,null);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.ReportEvidence(2,requestId,evidence,Now));
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Equal(0,f.Quarantined);
        Assert.Equal(0,f.Executed);
    }

    [Fact]
    public void DuplicateBindingAcrossSlotsKeepsObservationPending()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        // 同一物理绑定出现在两个槽位：材料身份不再唯一，观察无效，
        // 即使超过同步宽限也不提交、不拒绝、不隔离。
        f.RemoteSlots[3]=new(3,Binding("a"),5,Fp("a-duplicate"));
        long later=Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+60000;
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,coordinator.Reconcile(2,later));
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Equal(0,f.Quarantined);
    }

    [Fact]
    public void SaveGateBlocksIssueAndCommitAndResumes()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        // 保存/会话门禁关闭：不能签发新授权。
        f.GateOpen=false;
        var (nextCore,nextBaseline,nextPlan,nextRequest)=f.PrepareSplit(targetIndex:1,outputId:"new2");
        Assert.Null(coordinator.Issue(2,nextRequest,nextCore,nextBaseline,nextPlan,f.Observations(),Now));
        // 客机已执行，但门禁关闭期间 Host 不提交 Core 事务，保持待确认。
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,true,
            authorization.Before,new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"),Fp("a-0"))});
        f.RemoteSlots[0]=new(0,Binding("a"),7,Fp("a-0"));
        f.RemoteSlots[2]=new(2,Binding("new"),3,Fp("new-2"),Fp("a-0"));
        Assert.Equal(RemoteTransactionStatus.Executed,coordinator.ReportEvidence(2,requestId,evidence,Now));
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.Verify(authorization.TransactionId,Now));
        Assert.Equal(0L,f.Store.Read().Revision);
        // 门禁恢复后复核提交，不重新执行。
        f.GateOpen=true;
        Assert.Equal(RemoteTransactionStatus.Committed,coordinator.Verify(authorization.TransactionId,Now));
        Assert.Equal(1L,f.Store.Read().Revision);
        Assert.Equal(0,f.Quarantined);
        Assert.Equal(0,f.Executed);
    }

    [Fact]
    public void LedgerSerializesOpenTransactionsAndKeepsTrimmedRejectionsClosed()
    {
        var f=new Fixture();
        var coordinator=f.Coordinator();
        // 简单保守串行控制：单个在途事务占用槽位与 Core 修订，期间拒绝重复授权。
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var first=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        Assert.NotNull(first);
        Assert.True(coordinator.HasOpenTransaction);
        var (nextCore,nextBaseline,nextPlan,nextRequest)=f.PrepareSplit(targetIndex:1,outputId:"new2");
        Assert.Null(coordinator.Issue(2,nextRequest,nextCore,nextBaseline,nextPlan,f.Observations(),Now));
        // 明确拒绝后释放串行门禁与资源占用。
        var evidence=new RemoteExecutionEvidence(first.TransactionId,first.Operation,2,false,
            first.Before,null);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            coordinator.ReportEvidence(2,requestId,evidence,Now));
        Assert.False(coordinator.HasOpenTransaction);
        Assert.Equal(0L,f.Store.Read().Revision);
        // 连续拒绝 64 笔后仍可触发终态裁剪并继续签发；终态记录不占未完成容量。
        var rejected=new List<(HostInventoryAuthorization Auth,string RequestId)>();
        for(int i=0;i<HostRemoteTransactionCoordinator.MaxPending;i++)
        {
            var prepared=f.PrepareSplit(targetIndex:(i%20)+1,outputId:"o"+i.ToString(System.Globalization.CultureInfo.InvariantCulture));
            var authorization=coordinator.Issue(2,prepared.RequestId,prepared.Core,prepared.Baseline,
                prepared.Plan,f.Observations(),Now);
            Assert.NotNull(authorization);
            rejected.Add((authorization!,prepared.RequestId));
            var rejectEvidence=new RemoteExecutionEvidence(authorization!.TransactionId,
                authorization.Operation,2,false,authorization.Before,null);
            Assert.Equal(RemoteTransactionStatus.Rejected,
                coordinator.ReportEvidence(2,prepared.RequestId,rejectEvidence,Now));
        }
        var (next2Core,next2Baseline,next2Plan,next2Request)=f.PrepareSplit(targetIndex:21,outputId:"after");
        Assert.NotNull(coordinator.Issue(2,next2Request,next2Core,next2Baseline,next2Plan,f.Observations(),Now));
        // 已裁剪的拒绝记录重放保持拒绝，且不能重新准备/签发同一请求。
        var trimmed=rejected[0];
        var replay=new RemoteExecutionEvidence(trimmed.Auth.TransactionId,trimmed.Auth.Operation,2,false,
            trimmed.Auth.Before,null);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            coordinator.ReportEvidence(2,trimmed.RequestId,replay,Now));
        Assert.Equal(RemoteTransactionStatus.Rejected,
            coordinator.ReportEvidence(2,trimmed.RequestId,replay,Now));
        // 串行在途事务仍存在，即使构造新的候选也不能重新签发已拒绝请求。
        var forged=f.PrepareSplitFor(trimmed.RequestId,targetIndex:22,outputId:"forged");
        Assert.Null(coordinator.Issue(2,trimmed.RequestId,forged.Core,forged.Baseline,forged.Plan,
            f.Observations(),Now));
    }

    [Fact]
    public void TrimmedCommittedEntryReplaysAsCommittedViaReceipt()
    {
        var f=new Fixture();
        var coordinator=f.Coordinator();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,true,
            authorization.Before,new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"),Fp("a-0"))});
        Assert.Equal(RemoteTransactionStatus.Executed,coordinator.ReportEvidence(2,requestId,evidence,Now));
        f.RemoteSlots[0]=new(0,Binding("a"),7,Fp("a-0"));
        f.RemoteSlots[2]=new(2,Binding("new"),3,Fp("new-2"),Fp("a-0"));
        Assert.Equal(RemoteTransactionStatus.Committed,coordinator.Verify(authorization.TransactionId,Now));
        // 再次签发触发终态裁剪；已提交事务重放经 Core 回执仍裁决为 Committed。
        var (secondCore,secondBaseline,secondPlan,secondRequest)=f.PrepareSplit(targetIndex:1,outputId:"new2");
        Assert.NotNull(coordinator.Issue(2,secondRequest,secondCore,secondBaseline,secondPlan,
            f.Observations(),Now));
        Assert.Null(coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(RemoteTransactionStatus.Committed,
            coordinator.ReportEvidence(2,requestId,evidence,Now));
        Assert.Equal(1L,f.Store.Read().Revision);
    }

    [Fact]
    public void PendingReconcileIsThrottledPerInterval()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        // 客机执行成功但观察不可用：保持待确认。
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,true,
            authorization.Before,new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"),Fp("a-0"))});
        Assert.Equal(RemoteTransactionStatus.Executed,coordinator.ReportEvidence(2,requestId,evidence,Now));
        f.RemoteSlots[0]=new(0,Binding("a"),7,Fp("a-0"));
        f.RemoteSlots[2]=new(2,Binding("new"),3,Fp("new-2"),Fp("a-0"));
        f.ObservationUnavailable=true;
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.Verify(authorization.TransactionId,Now));
        long t0=Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1;
        coordinator.Expire(t0);
        coordinator.ReconcilePending(t0);
        int observed=f.ObserveCount;
        Assert.True(observed>0);
        Assert.Equal(0L,f.Store.Read().Revision);
        // 节流：相同或相近时刻不重复扫描库存与计算指纹。
        coordinator.ReconcilePending(t0);
        coordinator.ReconcilePending(t0+500);
        Assert.Equal(observed,f.ObserveCount);
        // 超过节流间隔才重新观察；观察恢复后独立验证提交，不重新执行。
        f.ObservationUnavailable=false;
        coordinator.ReconcilePending(t0+HostRemoteTransactionCoordinator.ReconcileIntervalMs);
        Assert.True(f.ObserveCount>observed);
        Assert.Equal(RemoteTransactionStatus.Committed,coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(1L,f.Store.Read().Revision);
    }

    [Fact]
    public void CoreRevisionChangeInvalidatesPreparedCandidateAndQuarantines()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        // 未经过门禁的其他写入推进 Core 修订后，旧候选不能静默重建或覆盖。
        f.AdvanceCoreRevision();
        Assert.Equal(1L,f.Store.Read().Revision);
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,true,
            authorization.Before,new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"),Fp("a-0"))});
        f.RemoteSlots[0]=new(0,Binding("a"),7,Fp("a-0"));
        f.RemoteSlots[2]=new(2,Binding("new"),3,Fp("new-2"),Fp("a-0"));
        Assert.Equal(RemoteTransactionStatus.Executed,coordinator.ReportEvidence(2,requestId,evidence,Now));
        Assert.Equal(RemoteTransactionStatus.Quarantined,coordinator.Verify(authorization.TransactionId,Now));
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(1L,f.Store.Read().Revision);
        Assert.Null(f.Store.Find(authorization.TransactionId));
        Assert.Equal(RemoteTransactionStatus.Quarantined,coordinator.Verify(authorization.TransactionId,Now));
    }

    [Fact]
    public void CoreCommitFailureAfterGuestExecutionQuarantinesWithoutRetry()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var faulting=new FaultingStore(f.Store);
        var coordinator=f.Coordinator(faulting);
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var (host,client)=ConnectClient(f,coordinator);
        faulting.FailCommit=true;
        var report=client.Receive(host.Authorize(2,authorization)!,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        var reply=Receive(host,report);
        Assert.Equal(NetworkStatus.Quarantined.ToString(),reply.Status);
        Assert.Equal(RemoteTransactionStatus.Quarantined,coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Null(f.Store.Find(authorization.TransactionId));
        Assert.Equal(1,f.Executed);
        // 故障解除后也不得重试提交或重新执行。
        faulting.FailCommit=false;
        Assert.Equal(RemoteTransactionStatus.Quarantined,coordinator.Verify(authorization.TransactionId,Now));
        coordinator.Reconcile(2,Now);
        Assert.Equal(RemoteTransactionStatus.Quarantined,coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Equal(1,f.Executed);
    }

    [Fact]
    public void ConflictingOrUncertainEvidenceQuarantinesWithoutCommit()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        // 前态观察漂移使首次未执行证据保持待确认，而不是立即拒绝。
        f.RemoteSlots[0]=new(0,Binding("a"),9,Fp("a-0"));
        var first=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,false,
            authorization.Before,null);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.ReportEvidence(2,requestId,first,Now));
        var same=RemoteExecutionEvidence.Decode(first.Encode()!)!;
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.ReportEvidence(2,requestId,same,Now));
        Assert.Equal(0,f.Quarantined);
        // 相同请求的不同执行证据冲突：隔离而非错误裁决。
        var conflicting=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,true,
            authorization.Before,new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"),Fp("a-0"))});
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.ReportEvidence(2,requestId,conflicting,Now));
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(0L,f.Store.Read().Revision);
        // 客机无法证明补偿结果：Host 直接隔离，不虚报未执行。
        var g=new Fixture();
        var (c2,b2,p2,r2)=g.PrepareSplit();
        var coordinator2=g.Coordinator();
        var authorization2=coordinator2.Issue(2,r2,c2,b2,p2,g.Observations(),Now)!;
        var uncertain=new RemoteExecutionEvidence(authorization2.TransactionId,authorization2.Operation,2,false,
            authorization2.Before,null){Uncertain=true};
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator2.ReportEvidence(2,r2,uncertain,Now));
        Assert.Equal(1,g.Quarantined);
        Assert.Equal(0L,g.Store.Read().Revision);
        Assert.Null(g.Store.Find(authorization2.TransactionId));
    }

    [Fact]
    public void LateEvidenceDoesNotReopenTerminalTransactions()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var notExecuted=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,false,
            authorization.Before,null);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            coordinator.ReportEvidence(2,requestId,notExecuted,Now));
        // 已拒绝事务收到迟到"已执行"证据时隔离而不重开、不提交。
        var lateExecuted=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,true,
            authorization.Before,new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"),Fp("a-0"))});
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.ReportEvidence(2,requestId,lateExecuted,Now));
        Assert.Null(f.Store.Find(authorization.TransactionId));
        Assert.Equal(0L,f.Store.Read().Revision);
        // 已提交事务保持已提交，迟到不同证据不改变终态或重复提交。
        var g=new Fixture();
        var (c2,b2,p2,r2)=g.PrepareSplit();
        var coordinator2=g.Coordinator();
        var auth2=coordinator2.Issue(2,r2,c2,b2,p2,g.Observations(),Now)!;
        g.RemoteSlots[0]=new(0,Binding("a"),7,Fp("a-0"));
        g.RemoteSlots[2]=new(2,Binding("new"),3,Fp("new-2"),Fp("a-0"));
        var executed2=new RemoteExecutionEvidence(auth2.TransactionId,auth2.Operation,2,true,
            auth2.Before,new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"),Fp("a-0"))});
        Assert.Equal(RemoteTransactionStatus.Executed,
            coordinator2.ReportEvidence(2,r2,executed2,Now));
        Assert.Equal(RemoteTransactionStatus.Committed,coordinator2.Verify(auth2.TransactionId,Now));
        var lateNotExecuted=new RemoteExecutionEvidence(auth2.TransactionId,auth2.Operation,2,false,
            auth2.Before,null);
        Assert.Equal(RemoteTransactionStatus.Committed,
            coordinator2.ReportEvidence(2,r2,lateNotExecuted,Now));
        Assert.Equal(1L,g.Store.Read().Revision);
        Assert.Equal(0,g.Executed);
    }

    [Fact]
    public void TrimmedCommittedRecordCannotBeReauthorizedOrCreateCandidate()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        f.RemoteSlots[0]=new(0,Binding("a"),7,Fp("a-0"));
        f.RemoteSlots[2]=new(2,Binding("new"),3,Fp("new-2"),Fp("a-0"));
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,true,
            authorization.Before,new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"),Fp("a-0"))});
        Assert.Equal(RemoteTransactionStatus.Executed,
            coordinator.ReportEvidence(2,requestId,evidence,Now));
        Assert.Equal(RemoteTransactionStatus.Committed,coordinator.Verify(authorization.TransactionId,Now));
        var (nextCore,nextBaseline,nextPlan,nextRequest)=f.PrepareSplit(quantity:2,outputId:"new2",targetIndex:1);
        Assert.NotNull(coordinator.Issue(2,nextRequest,nextCore,nextBaseline,nextPlan,f.Observations(),Now));
        Assert.Null(coordinator.StatusOf(authorization.TransactionId));
        // 已提交终态裁剪后：旧候选/同一请求不能重新签发，当前修订也不会改变。
        Assert.Null(coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now));
        Assert.Equal(1L,f.Store.Read().Revision);
        Assert.NotNull(f.Store.Find(authorization.TransactionId));
    }

    [Fact]
    public void ForgedNonOwnerReceiptQueryDoesNotLeakResult()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        f.RemoteSlots[0]=new(0,Binding("a"),7,Fp("a-0"));
        f.RemoteSlots[2]=new(2,Binding("new"),3,Fp("new-2"),Fp("a-0"));
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,true,
            authorization.Before,new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"),Fp("a-0"))});
        Assert.Equal(RemoteTransactionStatus.Executed,
            coordinator.ReportEvidence(2,requestId,evidence,Now));
        Assert.Equal(RemoteTransactionStatus.Committed,coordinator.Verify(authorization.TransactionId,Now));
        var (nextCore,nextBaseline,nextPlan,nextRequest)=f.PrepareSplit(quantity:2,outputId:"new2",targetIndex:1);
        Assert.NotNull(coordinator.Issue(2,nextRequest,nextCore,nextBaseline,nextPlan,f.Observations(),Now));
        Assert.Null(coordinator.StatusOf(authorization.TransactionId));
        // 非所属玩家不能借 Core 回执查询或伪造他人的已提交结果。
        var forgedOwnerIdentity=new RemoteExecutionEvidence(authorization.TransactionId,
            authorization.Operation,3,true,authorization.Before,evidence.Result);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            coordinator.ReportEvidence(3,requestId,forgedOwnerIdentity,Now));
        var ownDerived=new RemoteExecutionEvidence(HostInventoryAuthorization.TransactionIdOf(3,requestId),
            authorization.Operation,3,true,authorization.Before,evidence.Result);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            coordinator.ReportEvidence(3,requestId,ownDerived,Now));
        Assert.True(RemoteSplitPlanRules.TryParse(authorization,out var splitPlan));
        string requestHash=RemoteSplitRequest.ContentHashOf(splitPlan!)!;
        var otherLookup=coordinator.Lookup(3,requestId,requestHash,Now);
        Assert.Null(otherLookup.Status);
        Assert.Null(otherLookup.Authorization);
        var ownerLookup=coordinator.Lookup(2,requestId,requestHash,Now);
        Assert.Equal(RemoteTransactionStatus.Committed,ownerLookup.Status);
        Assert.Null(ownerLookup.Authorization);
    }

    [Fact]
    public void ReconnectedClientReusesExecutedReportWithoutReexecution()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var (host,client)=ConnectClient(f,coordinator);
        var first=client.Receive(host.Authorize(2,authorization)!,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),first.Status);
        Assert.Equal(1,f.Executed);
        // 模拟断线重连与新连接代际：已执行事务不得再次执行，只复用报告。
        host.Disconnect(2);
        long reconnect=Now+20000;
        var hello=client.Tick(reconnect)!;
        var challenge=Receive(host,hello,now:reconnect);
        var ready=Receive(host,client.Receive(challenge,true,reconnect)!,now:reconnect);
        Assert.Null(Receive(host,client.Receive(ready,true,reconnect)!,now:reconnect));
        var resent=host.Authorize(2,authorization)!;
        Assert.NotEqual(first.Connection,resent.Connection);
        var report=client.Receive(resent,true,reconnect)!;
        Assert.Equal(first.Payload,report.Payload);
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        Assert.Equal(resent.Session,report.Session);
        Assert.Equal(resent.Connection,report.Connection);
        Assert.Equal(1,f.Executed);
        var reply=Receive(host,report,now:reconnect);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        Assert.Equal(1L,f.Store.Read().Revision);
    }

    [Fact]
    public void LatePhysicalSyncAfterLeaseTimeoutCommitsWithoutReexecution()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        // 结果丢失且租期到期：仅观察旧前态不能拒绝，保持待确认。
        coordinator.Expire(Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.Reconcile(2,Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1));
        Assert.Equal(0L,f.Store.Read().Revision);
        // 超时之后迟到同步到达完整后态：Host 只读观察恢复验证并提交，不重新执行。
        f.RemoteSlots[0]=new(0,Binding("a"),7,Fp("a-0"));
        f.RemoteSlots[2]=new(2,Binding("new"),3,Fp("new-2"),Fp("a-0"));
        Assert.Equal(RemoteTransactionStatus.Committed,
            coordinator.Reconcile(2,Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+100000));
        Assert.Equal(0,f.Executed);
        Assert.Equal(1L,f.Store.Read().Revision);
        Assert.Equal(3,f.Find("new")!.Quantity);
        Assert.Equal(7,f.Find("a")!.Quantity);
    }

    [Fact]
    public void HostSplitServiceGeneratesCandidateAndRejectsPreconditionOrCompetition()
    {
        var f=new Fixture();
        f.Core.FreezeRules();
        var coordinator=f.Coordinator();
        Func<long,IReadOnlyList<RemoteSlotExpectation>?> observe=_=>f.ReadSlots();
        var service=new HostRemoteSplitService(f.Core,f.Store,f.Restore,
            id=>f.Restore(f.Store.Read())?.Lifecycle.Find(id),observe,Adapter,SaveId,
            ()=>new GeneticTime("game",2),coordinator);
        string requestId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var outcome=service.Handle(2,requestId,request,Now);
        Assert.Equal(RemoteTransactionStatus.Authorized,outcome.Status);
        var auth=outcome.Authorization!;
        Assert.Equal(HostRemoteTransactionOperations.Split,auth.Operation);
        Assert.Equal(2L,auth.Actor);
        var outputBinding=auth.After.Single(s=>s.Index==2).Binding!;
        Assert.True(MaterialBindingCodec.TryDecode(outputBinding,out var outputMaterial));
        Assert.Equal(SaveId,outputMaterial!.SaveId);
        Assert.True(MaterialBindingCodec.TryDecode(Binding("a"),out var sourceMaterial));
        Assert.NotEqual(sourceMaterial!.MaterialId,outputMaterial.MaterialId);
        Assert.Equal(outputMaterial.MaterialId,HostRemoteSplitService.OutputIdFor(SaveId,auth.TransactionId));
        Assert.True(RemoteSplitPlanRules.TryParse(auth,out _));
        // 同一请求查询复用同一授权，不重新生成候选。
        var again=service.Handle(2,requestId,request,Now);
        Assert.Equal(RemoteTransactionStatus.Authorized,again.Status);
        Assert.Same(auth,again.Authorization);
        Assert.Equal(auth.TransactionId,again.Authorization!.TransactionId);
        // 同一槽位/材料的竞争请求被拒绝。
        var competing=service.Handle(2,Guid.NewGuid().ToString("N"),
            new RemoteSplitRequest(0,1,2,Binding("a"),10,Fp("a-0")),Now);
        Assert.Equal(RemoteTransactionStatus.Rejected,competing.Status);
        var otherActor=service.Handle(3,Guid.NewGuid().ToString("N"),request,Now);
        Assert.Equal(RemoteTransactionStatus.Rejected,otherActor.Status);
        // 客机预期前态不一致或目标占用时拒绝，不签发授权。
        var wrongPre=service.Handle(2,Guid.NewGuid().ToString("N"),
            new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("wrong")),Now);
        Assert.Equal(RemoteTransactionStatus.Rejected,wrongPre.Status);
        // 非规范请求编解码拒绝。
        Assert.Null(RemoteSplitRequest.Decode(request.Encode()!+" "));
        Assert.False(new RemoteSplitRequest(0,2,10,Binding("a"),10,Fp("a-0")).Valid());
        Assert.False(new RemoteSplitRequest(0,2,3,Binding("a"),10,"bad").Valid());
        // 目标槽被普通物品占用时 Host 拒绝，不生成候选或授权。
        var g=new Fixture();
        g.Core.FreezeRules();
        g.RemoteSlots[2]=new(2,null,1,Fp("occupied"));
        var occupiedCoordinator=g.Coordinator();
        var occupiedService=new HostRemoteSplitService(g.Core,g.Store,g.Restore,
            id=>g.Restore(g.Store.Read())?.Lifecycle.Find(id),_=>g.ReadSlots(),Adapter,SaveId,
            ()=>new GeneticTime("game",2),occupiedCoordinator);
        var occupied=occupiedService.Handle(2,Guid.NewGuid().ToString("N"),request,Now);
        Assert.Equal(RemoteTransactionStatus.Rejected,occupied.Status);
        Assert.Null(occupied.Authorization);
        Assert.False(occupiedCoordinator.HasOpenTransaction);
        Assert.Equal(0L,g.Store.Read().Revision);
    }

    [Fact]
    public void HostSplitRequestNetworkChainAndReconnectResultQuery()
    {
        var f=new Fixture();
        f.Core.FreezeRules();
        var coordinator=f.Coordinator();
        HostRemoteSplitService? service=null;
        var host=new HostNetworkSession(Handshake,
            execute:(sender,p)=>ExecuteReport(f,coordinator,sender,p),
            split:(sender,p)=>service!.HandlePacket(sender,p,Now));
        service=new HostRemoteSplitService(f.Core,f.Store,f.Restore,
            id=>f.Restore(f.Store.Read())?.Lifecycle.Find(id),_=>f.ReadSlots(),Adapter,SaveId,
            ()=>new GeneticTime("game",2),coordinator);
        // 绕过 probe 队列：仅验证 ready 后的拆分请求/授权/执行/裁决链。
        var client=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,f.Execute);
        var challenge=Receive(host,client.Tick(Now)!);
        var ready=Receive(host,client.Receive(challenge,true,Now)!);
        Assert.Null(Receive(host,client.Receive(ready,true,Now)!));
        // 先清空登录后的只读 probe，再验证拆分请求链。
        host.Drain(Now,true,_=>true,(_,_)=>{});
        string requestId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var splitPacket=client.RequestSplit(requestId,request)!;
        Assert.Equal(HostRemoteTransactionOperations.Split,splitPacket.Operation);
        Assert.Equal("request",splitPacket.Kind);
        Assert.Null(Receive(host,splitPacket));
        var outbox=new List<NetworkPacket>();
        host.Drain(Now,true,_=>true,(_,p)=>outbox.Add(p));
        var authorizationPacket=Assert.Single(outbox);
        Assert.Equal("authorization",authorizationPacket.Kind);
        Assert.Equal(NetworkStatus.Authorized.ToString(),authorizationPacket.Status);
        Assert.Equal(requestId,authorizationPacket.RequestId);
        var report=client.Receive(authorizationPacket,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        Assert.Equal(1,f.Executed);
        var reply=Receive(host,report);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        Assert.Equal(1L,f.Store.Read().Revision);
        var completed=HostInventoryAuthorization.Decode(authorizationPacket.Payload)!;
        Assert.True(MaterialBindingCodec.TryDecode(
            completed.After.Single(s=>s.Index==2).Binding!,out var outputMaterial));
        Assert.Equal(3,f.Find(outputMaterial!.MaterialId)!.Quantity);
        Assert.Equal(7,f.Find("a")!.Quantity);
        // 断线重连后用相同请求身份查询既有终态结果，不重新签发或执行。
        host.Disconnect(2);
        long reconnect=Now+20000;
        var newChallenge=Receive(host,client.Tick(reconnect)!,now:reconnect);
        var newReady=Receive(host,client.Receive(newChallenge,true,reconnect)!,now:reconnect);
        Assert.Null(Receive(host,client.Receive(newReady,true,reconnect)!,now:reconnect));
        host.Drain(reconnect,true,_=>true,(_,_)=>{});
        var query=client.QuerySplit(requestId)!;
        Assert.Null(Receive(host,query,now:reconnect));
        outbox.Clear();
        host.Drain(reconnect,true,_=>true,(_,p)=>outbox.Add(p));
        var result=Assert.Single(outbox);
        Assert.Equal("result",result.Kind);
        Assert.Equal(NetworkStatus.Committed.ToString(),result.Status);
        client.Receive(result,true,reconnect);
        Assert.Equal(NetworkStatus.Committed,client.SplitResult(requestId));
        Assert.Equal(1,f.Executed);
        Assert.Equal(1L,f.Store.Read().Revision);
    }

    [Fact]
    public void CommittedTransactionStaysTerminalWhenPhysicalStateLaterChanges()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        f.RemoteSlots[0]=new(0,Binding("a"),7,Fp("a-0"));
        f.RemoteSlots[2]=new(2,Binding("new"),3,Fp("new-2"),Fp("a-0"));
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,true,
            authorization.Before,new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"),Fp("a-0"))});
        Assert.Equal(RemoteTransactionStatus.Executed,
            coordinator.ReportEvidence(2,requestId,evidence,Now));
        Assert.Equal(RemoteTransactionStatus.Committed,coordinator.Verify(authorization.TransactionId,Now));
        var receipt=f.Store.Find(authorization.TransactionId)!;
        // 提交后远端物理状态后续变化不重开、不重提、不误隔离。
        f.RemoteSlots[0]=new(0,null,0,null);
        f.RemoteSlots[2]=new(2,Binding("new"),1,Fp("new-2"));
        Assert.Equal(RemoteTransactionStatus.Committed,coordinator.Verify(authorization.TransactionId,Now));
        Assert.Equal(RemoteTransactionStatus.Committed,coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(0,f.Quarantined);
        Assert.Equal(1L,f.Store.Read().Revision);
        var unchanged=f.Store.Find(authorization.TransactionId)!;
        Assert.Equal(receipt.Id,unchanged.Id);
        Assert.Equal(receipt.Fingerprint,unchanged.Fingerprint);
        Assert.Equal(receipt.Revision,unchanged.Revision);
    }

    [Fact]
    public void SaveSuspensionMarksExecutedPendingUntilGateReopens()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        f.RemoteSlots[0]=new(0,Binding("a"),7,Fp("a-0"));
        f.RemoteSlots[2]=new(2,Binding("new"),3,Fp("new-2"),Fp("a-0"));
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,true,
            authorization.Before,new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"),Fp("a-0"))});
        Assert.Equal(RemoteTransactionStatus.Executed,
            coordinator.ReportEvidence(2,requestId,evidence,Now));
        f.GateOpen=false;
        coordinator.Suspend();
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.Verify(authorization.TransactionId,Now));
        Assert.Equal(0L,f.Store.Read().Revision);
        // 保存门禁恢复后仍须独立观察核验后提交，不重新执行。
        f.GateOpen=true;
        Assert.Equal(RemoteTransactionStatus.Committed,coordinator.Verify(authorization.TransactionId,Now));
        Assert.Equal(1L,f.Store.Read().Revision);
        Assert.Equal(0,f.Executed);
        Assert.Equal(0,f.Quarantined);
    }

    [Fact]
    public void SaveBoundarySuspendsInFlightAndBlocksHostTransactionsOrCommit()
    {
        var f=new Fixture();
        f.Core.FreezeRules();
        var saved=TransactionCheckpointCodec.Encode(new InMemoryCoreTransactionStore(f.Save.Export(0)).Export());
        using var session=HostSaveSession.Open(f.Core,SaveId,saved);
        CoreSaveState? Restore(CoreSaveSnapshot value)=>f.Core.TryRestoreSave(value.SaveId,value,out var state)?state:null;
        TrackedMaterial? Find(string id)=>Restore(session.Store.Read())?.Lifecycle.Find(id);
        var coordinator=new HostRemoteTransactionCoordinator(session.Store,Restore,Adapter,SaveId,
            _=>f.ReadSlots(),Find,()=>f.Quarantined++,canOperate:()=>session.SessionUsable);
        session.SetExternalGate(()=>!coordinator.HasOpenTransaction);
        string requestId=Guid.NewGuid().ToString("N");
        var id=HostInventoryAuthorization.TransactionIdOf(2,requestId);
        var current=session.Store.Read();
        var observations=f.Observations();
        var baseline=InventoryScan.Scan(Adapter,current.Revision,SaveId,observations,Find).Snapshot!;
        var intent=new BatchJointPreparation(session.Store,Restore,f.Core.Merge).Prepare(id,"rules",
            current.Revision,baseline,new(Adapter,"player:2","0"),new(Adapter,"player:2","2"),
            "new",new GeneticTime("game",2),3,999);
        Assert.NotNull(intent);
        var authorization=coordinator.Issue(2,requestId,intent!.Core,baseline,intent.Inventory,
            observations,Now)!;
        // 在途远端事务阻塞本地/自动事务进入，同时协调器自身仍可复核。
        Assert.True(coordinator.HasOpenTransaction);
        Assert.False(session.CanBeginTransaction);
        Assert.True(session.SessionUsable);
        var second=f.PrepareSplitFor(Guid.NewGuid().ToString("N"),targetIndex:1,outputId:"new2");
        Assert.Null(coordinator.Issue(2,second.RequestId,second.Core,second.Baseline,second.Plan,
            f.Observations(),Now));
        // 保存开始：在途事务挂起为待确认，不签发、不提交；保存门禁期间保持。
        coordinator.Suspend();
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.StatusOf(authorization.TransactionId));
        session.CaptureForSaving();
        Assert.False(session.SessionUsable);
        coordinator.Verify(authorization.TransactionId,Now);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.StatusOf(authorization.TransactionId));
        session.OnSaved();
        Assert.True(session.SessionUsable);
        // 证据缺失且观察前态：保存后不得凭超时拒绝或推进，仍待确认并继续阻塞本地事务。
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.Reconcile(2,Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+600000));
        Assert.False(session.CanBeginTransaction);
        Assert.Equal(0L,session.Store.Read().Revision);
        // 明确未执行证据加前态观察才安全拒绝并释放资源与本地门禁。
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,false,
            authorization.Before,null);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            coordinator.ReportEvidence(2,requestId,evidence,Now));
        Assert.True(session.CanBeginTransaction);
        Assert.False(coordinator.HasOpenTransaction);
        Assert.Equal(0L,session.Store.Read().Revision);
    }

    [Fact]
    public void RealWriteGateClosedRejectsSplitRequestWhenUnwired()
    {
        var f=new Fixture();
        f.Core.FreezeRules();
        var host=new HostNetworkSession(Handshake);
        var client=new HostNetworkClient(Handshake,2);
        var challenge=Receive(host,client.Tick(Now)!);
        var ready=Receive(host,client.Receive(challenge,true,Now)!);
        Assert.Null(Receive(host,client.Receive(ready,true,Now)!));
        var request=ready with {Kind="request",Status="",
            RequestId=Guid.NewGuid().ToString("N"),Operation=HostRemoteTransactionOperations.Split,
            Payload=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0")).Encode()!};
        Assert.True(HostNetworkWire.TryDecode(HostNetworkWire.Encode(request),out var decoded,true));
        Assert.Equal(NetworkStatus.InvalidRequest.ToString(),
            Receive(host,decoded!).Status);
        // 客机无执行器时任何授权只报告未执行且不修改库存。
        var coordinator=f.Coordinator();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var client2=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,null);
        var host2=new HostNetworkSession(Handshake,execute:(s,p)=>ExecuteReport(f,coordinator,s,p));
        var c2=Receive(host2,client2.Tick(Now)!);
        var r2=Receive(host2,client2.Receive(c2,true,Now)!);
        Assert.Null(Receive(host2,client2.Receive(r2,true,Now)!));
        var report=client2.Receive(host2.Authorize(2,authorization)!,true,Now)!;
        Assert.Equal(NetworkStatus.NotExecuted.ToString(),report.Status);
        Assert.Equal(0,f.Executed);
        Assert.Equal(10,f.RemoteSlots[0].Quantity);
    }

    [Fact]
    public void SplitWireStrictlyRejectsSpoofAndMismatchedExecutionStatus()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var splitRequest=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var request=NetworkPacket.Hello(Handshake,2) with {Kind="request",Status="",
            RequestId=requestId,Operation=HostRemoteTransactionOperations.Split,Payload=splitRequest.Encode()!};
        string encoded=HostNetworkWire.Encode(request);
        Assert.True(HostNetworkWire.TryDecode(encoded,out _,true));
        string tamperedPayload=request.Payload.Replace("\"Quantity\":3","\"Quantity\":0");
        Assert.NotEqual(request.Payload,tamperedPayload);
        Assert.False(HostNetworkWire.TryDecode(HostNetworkWire.Encode(
            request with {Payload=tamperedPayload}),out _,true));
        Assert.False(HostNetworkWire.TryDecode(HostNetworkWire.Encode(
            request with {Operation="inventory.merge"}),out _,true));
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,false,
            authorization.Before,null){Uncertain=true};
        var execution=request with {Kind="execution",Status=NetworkStatus.Indeterminate.ToString(),
            Payload=evidence.Encode()!};
        Assert.True(HostNetworkWire.TryDecode(HostNetworkWire.Encode(execution),out _,true));
        Assert.False(HostNetworkWire.TryDecode(HostNetworkWire.Encode(
            execution with {Status=NetworkStatus.NotExecuted.ToString()}),out _,true));
        Assert.False(HostNetworkWire.TryDecode(HostNetworkWire.Encode(
            execution with {Status=NetworkStatus.Executed.ToString()}),out _,true));
        // 伪造事务身份不匹配的授权/执行载荷被严格拒绝。
        var spoofed=new RemoteExecutionEvidence(HostInventoryAuthorization.TransactionIdOf(3,requestId),
            authorization.Operation,2,false,authorization.Before,null);
        Assert.False(HostNetworkWire.TryDecode(HostNetworkWire.Encode(
            execution with {Status=NetworkStatus.NotExecuted.ToString(),Payload=spoofed.Encode()!}),out _,true));
    }

    [Fact]
    public void SplitRequestCanonicalHashBindsAllRequestFields()
    {
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        string? encoded=request.Encode();
        Assert.NotNull(encoded);
        Assert.Equal(HostNetworkSession.PayloadHash(encoded!),request.ContentHash());
        Assert.Equal(request.ContentHash(),RemoteSplitRequest.Decode(encoded!)!.ContentHash());
        Assert.Equal(request.ContentHash(),new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0")).ContentHash());
        var variants=new[]
        {
            new RemoteSplitRequest(0,1,3,Binding("a"),10,Fp("a-0")),
            new RemoteSplitRequest(1,2,3,Binding("a"),10,Fp("a-0")),
            new RemoteSplitRequest(0,2,2,Binding("a"),10,Fp("a-0")),
            new RemoteSplitRequest(0,2,3,Binding("b"),10,Fp("a-0")),
            new RemoteSplitRequest(0,2,3,Binding("a"),9,Fp("a-0")),
            new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("other"))
        };
        foreach(var variant in variants)
        {
            Assert.True(variant.Valid());
            Assert.NotEqual(request.ContentHash(),variant.ContentHash());
        }
        // 非规范 JSON（空白/字段顺序变化）不能绕过规范解码；摘要始终基于规范内容。
        string nonCanonical=encoded!.Replace("{\"SourceIndex\":0","{ \"SourceIndex\":0");
        Assert.NotEqual(encoded,nonCanonical);
        Assert.Null(RemoteSplitRequest.Decode(nonCanonical));
        Assert.NotNull(RemoteSplitRequest.Decode(encoded));
    }

    [Fact]
    public void SplitServiceRejectsSameRequestIdWithChangedContent()
    {
        var f=new Fixture();
        var coordinator=f.Coordinator();
        var service=f.SplitService(coordinator);
        string requestId=Guid.NewGuid().ToString("N");
        string transactionId=HostInventoryAuthorization.TransactionIdOf(2,requestId);
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var first=service.Handle(2,requestId,request,Now);
        Assert.Equal(RemoteTransactionStatus.Authorized,first.Status);
        Assert.NotNull(first.Authorization);
        // 同一请求、相同内容重复发送：复用既有授权，不重新生成候选。
        var repeat=service.Handle(2,requestId,request,Now);
        Assert.Equal(RemoteTransactionStatus.Authorized,repeat.Status);
        Assert.Same(first.Authorization,repeat.Authorization);
        // 同一 RequestId、不同来源槽/目标槽/数量/绑定/指纹：同一事务标识下全部拒绝，
        // 不返回旧授权，也不签发新的执行权。
        foreach(var changed in new[]
        {
            new RemoteSplitRequest(1,2,3,Binding("a"),10,Fp("a-0")),
            new RemoteSplitRequest(0,1,3,Binding("a"),10,Fp("a-0")),
            new RemoteSplitRequest(0,2,2,Binding("a"),10,Fp("a-0")),
            new RemoteSplitRequest(0,2,3,Binding("b"),5,Fp("b-0"))
        })
        {
            var rejected=service.Handle(2,requestId,changed,Now);
            Assert.Equal(RemoteTransactionStatus.Rejected,rejected.Status);
            Assert.Null(rejected.Authorization);
            Assert.Equal(transactionId,HostInventoryAuthorization.TransactionIdOf(2,requestId));
        }
        Assert.Equal(RemoteTransactionStatus.Authorized,coordinator.StatusOf(transactionId));
        Assert.Equal(0,f.Executed);
        Assert.Equal(0L,f.Store.Read().Revision);
        // 相同 RequestId 被非所属玩家使用不能读取或复用所属玩家授权。
        var otherActor=service.Handle(3,requestId,request,Now);
        Assert.Equal(RemoteTransactionStatus.Rejected,otherActor.Status);
        Assert.Null(otherActor.Authorization);
        var otherLookup=coordinator.Lookup(3,requestId,request.ContentHash()!,Now);
        Assert.NotEqual(RemoteTransactionStatus.Authorized,otherLookup.Status);
        Assert.Null(otherLookup.Authorization);
    }

    [Fact]
    public void ReconnectWithChangedSplitPayloadIsRejectedByHostTransactionBinding()
    {
        var f=new Fixture();
        var coordinator=f.Coordinator();
        HostRemoteSplitService? service=null;
        var host=new HostNetworkSession(Handshake,split:(sender,p)=>service!.HandlePacket(sender,p,Now));
        service=f.SplitService(coordinator);
        var client=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,null);
        var challenge=Receive(host,client.Tick(Now)!);
        var ready=Receive(host,client.Receive(challenge,true,Now)!);
        Assert.Null(Receive(host,client.Receive(ready,true,Now)!));
        host.Drain(Now,true,_=>true,(_,_)=>{});
        string requestId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        Assert.Null(Receive(host,client.RequestSplit(requestId,request)!));
        var outbox=new List<NetworkPacket>();
        host.Drain(Now,true,_=>true,(_,p)=>outbox.Add(p));
        var authorization=Assert.Single(outbox);
        Assert.Equal("authorization",authorization.Kind);
        Assert.Equal(NetworkStatus.Authorized.ToString(),authorization.Status);
        // 断线重连后连接级去重缓存清空；新连接同一 RequestId 携带不同内容必须由 Host 事务层拒绝。
        host.Disconnect(2);
        long reconnect=Now+20000;
        var second=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,null);
        var reconnectChallenge=Receive(host,second.Tick(reconnect)!,now:reconnect);
        var reconnectReady=Receive(host,second.Receive(reconnectChallenge,true,reconnect)!,now:reconnect);
        Assert.Null(Receive(host,second.Receive(reconnectReady,true,reconnect)!,now:reconnect));
        host.Drain(reconnect,true,_=>true,(_,_)=>{});
        var changed=new RemoteSplitRequest(0,2,2,Binding("a"),10,Fp("a-0"));
        Assert.NotEqual(request.ContentHash(),changed.ContentHash());
        Assert.Null(Receive(host,second.RequestSplit(requestId,changed)!,now:reconnect));
        outbox.Clear();
        host.Drain(reconnect,true,_=>true,(_,p)=>outbox.Add(p));
        var rejected=Assert.Single(outbox);
        Assert.Equal("result",rejected.Kind);
        Assert.Equal(NetworkStatus.Rejected.ToString(),rejected.Status);
        Assert.Equal(RemoteTransactionStatus.Authorized,
            coordinator.StatusOf(HostInventoryAuthorization.TransactionIdOf(2,requestId)));
        Assert.Equal(0,f.Executed);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void SplitQueryMissBeforeRequestDoesNotBlockLaterAuthorizationAndCommit()
    {
        using var chain=OpenSplitChain(clientFactory:f=>
            new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,f.Execute));
        string requestId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var pending=chain.Client.RequestSplit(requestId,request)!;
        Assert.Equal("request",pending.Kind);
        var miss=SendSplitQuery(chain,requestId);
        Assert.Equal("result",miss.Kind);
        Assert.Equal(NetworkStatus.Unavailable.ToString(),miss.Status);
        chain.Client.Receive(miss,true,Now);
        Assert.Null(chain.Client.SplitResult(requestId));
        Assert.Null(chain.Coordinator.StatusOf(HostInventoryAuthorization.TransactionIdOf(2,requestId)));
        Assert.Equal(0L,chain.F.Store.Read().Revision);
        // 原始合法申请随后抵达并正常授权、执行、提交。
        Assert.Null(Receive(chain.Host,chain.Client.RequestSplit(requestId,request)!,now:Now));
        chain.Outbox.Clear();
        chain.Host.Drain(Now,true,true,_=>true,(_,p)=>chain.Outbox.Add(p));
        var authorization=Assert.Single(chain.Outbox);
        Assert.Equal("authorization",authorization.Kind);
        Assert.Equal(NetworkStatus.Authorized.ToString(),authorization.Status);
        var report=chain.Client.Receive(authorization,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        Assert.Equal(1,chain.F.Executed);
        var reply=Receive(chain.Host,report,now:Now);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        Assert.Equal(1L,chain.F.Store.Read().Revision);
        Assert.Equal(RemoteTransactionStatus.Committed,
            chain.Coordinator.StatusOf(HostInventoryAuthorization.TransactionIdOf(2,requestId)));
    }

    [Fact]
    public void LateSplitQueryMissDoesNotOverwriteAuthorizedOrConfirmEvidence()
    {
        using var chain=OpenSplitChain(clientFactory:f=>
            new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,f.Execute));
        string requestId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var pending=chain.Client.RequestSplit(requestId,request)!;
        var miss=SendSplitQuery(chain,requestId);
        Assert.Equal(NetworkStatus.Unavailable.ToString(),miss.Status);
        // 未命中回复延迟；原始申请先获得授权，客机执行并生成未确认证据。
        Assert.Null(Receive(chain.Host,pending,now:Now));
        chain.Outbox.Clear();
        chain.Host.Drain(Now,true,true,_=>true,(_,p)=>chain.Outbox.Add(p));
        var authorization=Assert.Single(chain.Outbox);
        var report=chain.Client.Receive(authorization,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        Assert.Equal(1,chain.F.Executed);
        chain.Client.Receive(miss,true,Now);
        Assert.Equal(NetworkStatus.Authorized,chain.Client.SplitResult(requestId));
        Assert.Equal(RemoteTransactionStatus.Authorized,
            chain.Coordinator.StatusOf(HostInventoryAuthorization.TransactionIdOf(2,requestId)));
        // 迟到未命中未确认执行证据；重连后仍可重传原报告并提交。
        ReconnectSplitClient(chain,Now+40000);
        var retransmit=chain.Client.NextRetransmission(Now+40000)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),retransmit.Status);
        Assert.Equal(report.RequestId,retransmit.RequestId);
        var reply=Receive(chain.Host,retransmit,now:Now+40000);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        Assert.Equal(1L,chain.F.Store.Read().Revision);
    }

    [Fact]
    public void ReauthenticatedDuplicateSplitRequestTimeoutDoesNotLockOutCommittedQuery()
    {
        using var chain=OpenSplitChain(clientFactory:f=>
            new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,f.Execute));
        string requestId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var pending=chain.Client.RequestSplit(requestId,request)!;
        Assert.Null(Receive(chain.Host,pending,now:Now));
        chain.Outbox.Clear();
        chain.Host.Drain(Now,true,true,_=>true,(_,p)=>chain.Outbox.Add(p));
        var authorization=Assert.Single(chain.Outbox);
        var report=chain.Client.Receive(authorization,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        var commitReply=Receive(chain.Host,report,now:Now);
        Assert.Equal(NetworkStatus.Committed.ToString(),commitReply.Status);
        Assert.Equal(1L,chain.F.Store.Read().Revision);
        Assert.Equal(1,chain.F.Executed);
        // 客机未收到最终回复；同一 Host 会话重连后连接级去重清空。
        long reconnect=Now+40000;
        ReconnectSplitClient(chain,reconnect);
        Assert.Equal(NetworkStatus.Authorized,chain.Client.SplitResult(requestId));
        Assert.Null(Receive(chain.Host,chain.Client.RequestSplit(requestId,request)!,now:reconnect));
        chain.Outbox.Clear();
        long timedOutAt=reconnect+HostNetworkSession.QueueMs;
        chain.Host.Drain(timedOutAt,true,true,_=>true,(_,p)=>chain.Outbox.Add(p));
        var timeout=Assert.Single(chain.Outbox);
        Assert.Equal("result",timeout.Kind);
        Assert.Equal(NetworkStatus.Unavailable.ToString(),timeout.Status);
        chain.Client.Receive(timeout,true,timedOutAt);
        Assert.Equal(NetworkStatus.Authorized,chain.Client.SplitResult(requestId));
        // 随后历史查询得到真实 Committed 并收敛，不重复执行或提交。
        var queried=SendSplitQuery(chain,requestId,now:timedOutAt,authorizeReady:true);
        Assert.Equal(NetworkStatus.Committed.ToString(),queried.Status);
        chain.Client.Receive(queried,true,timedOutAt);
        Assert.Equal(NetworkStatus.Committed,chain.Client.SplitResult(requestId));
        Assert.Null(chain.Client.NextRetransmission(timedOutAt));
        Assert.Equal(1,chain.F.Executed);
        Assert.Equal(1L,chain.F.Store.Read().Revision);
    }

    [Fact]
    public void TrimmedRejectedAndCommittedEntriesKeepRequestHashBinding()
    {
        // 已拒绝终态裁剪后：相同内容保持拒绝，不同内容同样拒绝，不能重新签发。
        var rejectedFixture=new Fixture();
        var rejectedCoordinator=rejectedFixture.Coordinator();
        var rejectedService=rejectedFixture.SplitService(rejectedCoordinator);
        string rejectedId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var rejectedAuth=rejectedService.Handle(2,rejectedId,request,Now).Authorization!;
        var notExecuted=new RemoteExecutionEvidence(rejectedAuth.TransactionId,rejectedAuth.Operation,
            2,false,rejectedAuth.Before,null);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            rejectedCoordinator.ReportEvidence(2,rejectedId,notExecuted,Now));
        var nextRejected=rejectedService.Handle(2,Guid.NewGuid().ToString("N"),
            new RemoteSplitRequest(0,1,2,Binding("a"),10,Fp("a-0")),Now);
        Assert.Equal(RemoteTransactionStatus.Authorized,nextRejected.Status);
        Assert.Null(rejectedCoordinator.StatusOf(rejectedAuth.TransactionId));
        Assert.Equal(RemoteTransactionStatus.Rejected,rejectedService.Handle(2,rejectedId,request,Now).Status);
        Assert.Equal(RemoteTransactionStatus.Rejected,rejectedService.Handle(2,rejectedId,
            new RemoteSplitRequest(0,2,2,Binding("a"),10,Fp("a-0")),Now).Status);

        // 已提交终态裁剪后：相同内容经墓碑保持已提交，不同内容拒绝且不能重新签发。
        var committedFixture=new Fixture();
        var committedCoordinator=committedFixture.Coordinator();
        var committedService=committedFixture.SplitService(committedCoordinator);
        string committedId=Guid.NewGuid().ToString("N");
        var committedRequest=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var committedAuth=committedService.Handle(2,committedId,committedRequest,Now).Authorization!;
        var committedExecution=committedFixture.Execute(committedAuth,committedAuth.Before)!;
        var committedEvidence=new RemoteExecutionEvidence(committedAuth.TransactionId,
            committedAuth.Operation,2,true,committedAuth.Before,committedExecution.Result);
        Assert.Equal(RemoteTransactionStatus.Executed,
            committedCoordinator.ReportEvidence(2,committedId,committedEvidence,Now));
        Assert.Equal(RemoteTransactionStatus.Committed,
            committedCoordinator.Verify(committedAuth.TransactionId,Now));
        var nextCommitted=committedService.Handle(2,Guid.NewGuid().ToString("N"),
            new RemoteSplitRequest(0,1,2,Binding("a"),7,Fp("a-0")),Now);
        Assert.Equal(RemoteTransactionStatus.Authorized,nextCommitted.Status);
        Assert.Null(committedCoordinator.StatusOf(committedAuth.TransactionId));
        Assert.Equal(RemoteTransactionStatus.Committed,
            committedService.Handle(2,committedId,committedRequest,Now).Status);
        Assert.Equal(RemoteTransactionStatus.Rejected,committedService.Handle(2,committedId,
            new RemoteSplitRequest(0,2,2,Binding("a"),10,Fp("a-0")),Now).Status);
        Assert.Equal(1,committedFixture.Executed);
    }

    [Fact]
    public void HostSplitAuthorizationBindsStableAttributeConstraintAndIndependentVerification()
    {
        var f=new Fixture();
        f.RemoteSlots[0]=new(0,Binding("a"),10,Fp("a-0"),Fp("a-stable"));
        var coordinator=f.Coordinator();
        var service=f.SplitService(coordinator);
        string requestId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var outcome=service.Handle(2,requestId,request,Now);
        Assert.Equal(RemoteTransactionStatus.Authorized,outcome.Status);
        var authorization=outcome.Authorization!;
        Assert.Equal(Fp("a-stable"),authorization.Before.Single(s=>s.Index==0).StableFingerprint);
        Assert.Equal(Fp("a-stable"),authorization.After.Single(s=>s.Index==0).StableFingerprint);
        // 新拆分材料物理指纹未知，但稳定属性约束必须由 Host 根据真实来源物品生成。
        var targetAfter=authorization.After.Single(s=>s.Index==2);
        Assert.Null(targetAfter.Fingerprint);
        Assert.Equal(Fp("a-stable"),targetAfter.StableFingerprint);
        Assert.True(RemoteSplitPlanRules.TryParse(authorization,out _));
        var executed=f.Execute(authorization,authorization.Before)!;
        Assert.True(executed.Applied);
        Assert.Equal(Fp("a-stable"),f.RemoteSlots[2]!.StableFingerprint);
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,
            2,true,authorization.Before,executed.Result);
        Assert.Equal(RemoteTransactionStatus.Executed,
            coordinator.ReportEvidence(2,requestId,evidence,Now));
        Assert.Equal(RemoteTransactionStatus.Committed,
            coordinator.Verify(authorization.TransactionId,Now));
        Assert.Equal(1L,f.Store.Read().Revision);
        Assert.Equal(7,f.Find("a")!.Quantity);
        Assert.True(MaterialBindingCodec.TryDecode(targetAfter.Binding!,out var outputMaterial));
        Assert.Equal(3,f.Find(outputMaterial!.MaterialId)!.Quantity);
        Assert.Equal(3,f.Find(HostRemoteSplitService.OutputIdFor(SaveId,authorization.TransactionId))!.Quantity);
        Assert.Equal(0,f.Quarantined);
    }

    [Fact]
    public void HostIndependentObservationRejectsTamperedStableAttributes()
    {
        var f=new Fixture();
        f.RemoteSlots[0]=new(0,Binding("a"),10,Fp("a-0"),Fp("a-stable"));
        var coordinator=f.Coordinator();
        var service=f.SplitService(coordinator);
        string requestId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var authorization=service.Handle(2,requestId,request,Now).Authorization!;
        var executed=f.Execute(authorization,authorization.Before)!;
        // 目标材料身份与数量正确，但品质/非遗传属性被篡改（稳定属性指纹漂移）。
        f.RemoteSlots[2]=f.RemoteSlots[2]! with {StableFingerprint=Fp("tampered")};
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,
            2,true,authorization.Before,executed.Result);
        Assert.Equal(RemoteTransactionStatus.Executed,
            coordinator.ReportEvidence(2,requestId,evidence,Now));
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.Verify(authorization.TransactionId,Now));
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Null(f.Store.Find(authorization.TransactionId));
        Assert.True(coordinator.HasUnresolvedTransaction);
        Assert.False(coordinator.HasOpenTransaction);
    }

    [Fact]
    public void GuestReportedStableFingerprintMismatchCannotSubstituteHostObservation()
    {
        var f=new Fixture();
        f.RemoteSlots[0]=new(0,Binding("a"),10,Fp("a-0"),Fp("a-stable"));
        var coordinator=f.Coordinator();
        var service=f.SplitService(coordinator);
        string requestId=Guid.NewGuid().ToString("N");
        var authorization=service.Handle(2,requestId,
            new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0")),Now).Authorization!;
        var executed=f.Execute(authorization,authorization.Before)!;
        var tamperedEvidence=new RemoteExecutionEvidence(authorization.TransactionId,
            authorization.Operation,2,true,authorization.Before,
            new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-stable")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"),Fp("reported"))});
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.ReportEvidence(2,requestId,tamperedEvidence,Now));
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(0L,f.Store.Read().Revision);
        // Host 独立观察到正确属性也不能凭客机篡改后的自报结果通过。
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.Verify(authorization.TransactionId,Now));
    }

    [Fact]
    public void HostAttributeObservationUnavailableOrMalformedNeverCommits()
    {
        var f=new Fixture();
        f.RemoteSlots[0]=new(0,Binding("a"),10,Fp("a-0"),Fp("a-stable"));
        var coordinator=f.Coordinator();
        var service=f.SplitService(coordinator);
        string requestId=Guid.NewGuid().ToString("N");
        var authorization=service.Handle(2,requestId,
            new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0")),Now).Authorization!;
        var executed=f.Execute(authorization,authorization.Before)!;
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,
            2,true,authorization.Before,executed.Result);
        // 客机报告新物品指纹为空或格式非法：证据本身无效，拒绝且不提交。
        var missing=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,
            2,true,authorization.Before,
            new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-stable")),
                new RemoteSlotExpectation(2,Binding("new"),3,null,Fp("a-stable"))});
        Assert.False(missing.Valid());
        Assert.Equal(RemoteTransactionStatus.Rejected,
            coordinator.ReportEvidence(2,requestId,missing,Now));
        Assert.Equal(0L,f.Store.Read().Revision);
        // Host 无法读取新物品稳定属性：保持待确认，不提交。
        f.ObservationStableUnavailable=true;
        Assert.Equal(RemoteTransactionStatus.Executed,
            coordinator.ReportEvidence(2,requestId,evidence,Now));
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.Verify(authorization.TransactionId,Now));
        Assert.Equal(0L,f.Store.Read().Revision);
        // 指纹格式非法同样不能通过独立观察。
        f.ObservationStableUnavailable=false;
        f.ObservationMalformed=true;
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.Verify(authorization.TransactionId,Now));
        Assert.Equal(0L,f.Store.Read().Revision);
        // 属性恢复可读后仍可经独立观察验证提交，不重新执行。
        f.ObservationMalformed=false;
        Assert.Equal(RemoteTransactionStatus.Committed,
            coordinator.Verify(authorization.TransactionId,Now));
        Assert.Equal(1L,f.Store.Read().Revision);
        Assert.Equal(1,f.Executed);
    }

    [Fact]
    public void SplitServiceRejectsMissingSourceStableAttributes()
    {
        var f=new Fixture();
        var coordinator=f.Coordinator();
        var service=f.SplitService(coordinator,_=>f.ReadSlots()
            .Select(s=>s.Index==0?s with {StableFingerprint=null}:s).ToArray());
        var outcome=service.Handle(2,Guid.NewGuid().ToString("N"),
            new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0")),Now);
        Assert.Equal(RemoteTransactionStatus.Rejected,outcome.Status);
        Assert.Null(outcome.Authorization);
        Assert.False(coordinator.HasOpenTransaction);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void ClientSplitExecutorRejectsTamperedCloneAttributesAndType()
    {
        // 品质被篡改。
        var quality=CreateSplitFixture();
        quality.Store.MutateClone=clone=>clone.Quality=2;
        var qualityOutcome=HostRemoteSplitExecution.Execute(quality.Auth,2,quality.Store);
        Assert.False(qualityOutcome.Applied);
        Assert.False(qualityOutcome.Uncertain);
        Assert.Equal(10,quality.Store.Slots[0]!.Stack);
        Assert.Null(quality.Store.Slots[2]);
        // 原版类型被替换。
        var type=CreateSplitFixture();
        type.Store.MutateClone=clone=>clone.Kind="ColoredObject";
        var typeOutcome=HostRemoteSplitExecution.Execute(type.Auth,2,type.Store);
        Assert.False(typeOutcome.Applied);
        Assert.False(typeOutcome.Uncertain);
        Assert.Equal("Object",type.Store.Slots[0]!.Kind);
        Assert.Null(type.Store.Slots[2]);
        // 非遗传 ModData 被篡改。
        var modData=CreateSplitFixture();
        modData.Store.MutateClone=clone=>clone.ModData["extra"]="tampered";
        var modDataOutcome=HostRemoteSplitExecution.Execute(modData.Auth,2,modData.Store);
        Assert.False(modDataOutcome.Applied);
        Assert.False(modDataOutcome.Uncertain);
        Assert.Equal(10,modData.Store.Slots[0]!.Stack);
        Assert.Null(modData.Store.Slots[2]);
    }

    [Fact]
    public void ExpiredLeaseStillQuarantinesUncertainEvidenceAndPreservesIsolation()
    {
        var f=new Fixture();
        var coordinator=f.Coordinator();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        long expired=Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1000;
        coordinator.Expire(expired);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.StatusOf(authorization.TransactionId));
        var uncertain=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,
            2,false,authorization.Before,null){Uncertain=true};
        // 租期结束后收到 Uncertain：优先隔离并保留证据，不降级为待确认。
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.ReportEvidence(2,requestId,uncertain,expired));
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.True(coordinator.HasUnresolvedTransaction);
        Assert.False(coordinator.HasOpenTransaction);
        // 重复 Uncertain 与乱序证据保持幂等，不重复触发隔离门禁。
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.ReportEvidence(2,requestId,uncertain,expired));
        Assert.Equal(1,f.Quarantined);
        var applied=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,
            2,true,authorization.Before,
            new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"),Fp("a-0"))});
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.ReportEvidence(2,requestId,applied,expired));
        var notExecuted=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,
            2,false,authorization.Before,null);
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.ReportEvidence(2,requestId,notExecuted,expired));
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.Verify(authorization.TransactionId,expired));
        Assert.Equal(RemoteTransactionStatus.Quarantined,coordinator.Reconcile(2,expired));
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Null(f.Store.Find(authorization.TransactionId));
    }

    [Fact]
    public void ExpiredLeasePreservesNotExecutedEvidenceAndStillRejectsOnObservation()
    {
        var f=new Fixture();
        var coordinator=f.Coordinator();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        long expired=Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1000;
        coordinator.Expire(expired);
        var notExecuted=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,
            2,false,authorization.Before,null);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.ReportEvidence(2,requestId,notExecuted,expired));
        // 过期收到的执行失败证据被保留：观察确认前态后可安全拒绝，而非丢弃证据永久待确认。
        Assert.Equal(RemoteTransactionStatus.Rejected,coordinator.Reconcile(2,expired));
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Equal(0,f.Executed);
        // 重复证据与后续正常报告保持终态拒绝，不重新提交。
        Assert.Equal(RemoteTransactionStatus.Rejected,
            coordinator.ReportEvidence(2,requestId,notExecuted,expired));
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void UnresolvedSaveBoundaryFreezesSessionUntilReloadWithoutCommitting()
    {
        var f=new Fixture();
        f.Core.FreezeRules();
        var saved=TransactionCheckpointCodec.Encode(new InMemoryCoreTransactionStore(f.Save.Export(0)).Export());
        using var session=HostSaveSession.Open(f.Core,SaveId,saved);
        CoreSaveState? Restore(CoreSaveSnapshot value)=>
            f.Core.TryRestoreSave(value.SaveId,value,out var state)?state:null;
        TrackedMaterial? Find(string id)=>Restore(session.Store.Read())?.Lifecycle.Find(id);
        var coordinator=new HostRemoteTransactionCoordinator(session.Store,Restore,Adapter,SaveId,
            _=>f.HostSlots(),Find,()=>f.Quarantined++,canOperate:()=>session.SessionUsable);
        session.SetExternalGate(()=>!coordinator.HasOpenTransaction);
        var lifecycle=new HostSaveLifecycle(session);
        string requestId=Guid.NewGuid().ToString("N");
        var id=HostInventoryAuthorization.TransactionIdOf(2,requestId);
        var current=session.Store.Read();
        var observations=f.Observations();
        var baseline=InventoryScan.Scan(Adapter,current.Revision,SaveId,observations,Find).Snapshot!;
        var intent=new BatchJointPreparation(session.Store,Restore,f.Core.Merge).Prepare(id,"rules",
            current.Revision,baseline,new(Adapter,"player:2","0"),new(Adapter,"player:2","2"),
            "new",new GeneticTime("game",2),3,999);
        Assert.NotNull(intent);
        var authorization=coordinator.Issue(2,requestId,intent!.Core,baseline,intent.Inventory,
            observations,Now,observedSlots:f.ReadSlots())!;
        var second=f.PrepareSplitFor(Guid.NewGuid().ToString("N"),targetIndex:1,outputId:"new2");
        var executed=f.Execute(authorization,authorization.Before)!;
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,
            2,true,authorization.Before,executed.Result);
        Assert.Equal(RemoteTransactionStatus.Executed,
            coordinator.ReportEvidence(2,requestId,evidence,Now));
        // 保存边界无法由 SMAPI Saving 取消：网络挂起并把事务转待确认，Host 冻结到重载。
        coordinator.Suspend();
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.StatusOf(authorization.TransactionId));
        lifecycle.FreezeForUnresolvedRemoteSave();
        Assert.False(session.SessionUsable);
        Assert.False(session.CanBeginTransaction);
        // OnSaved 不能重新开放被冻结的会话，保存后也不得凭保存前内存证据提交 Core。
        lifecycle.OnSaved();
        Assert.False(session.SessionUsable);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.Verify(authorization.TransactionId,Now));
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,coordinator.Reconcile(2,Now));
        Assert.Equal(0L,session.Store.Read().Revision);
        Assert.Null(session.Store.Find(authorization.TransactionId));
        Assert.True(coordinator.HasUnresolvedTransaction);
        // 冻结期间不签发新授权。
        Assert.Null(coordinator.Issue(2,second.RequestId,second.Core,second.Baseline,second.Plan,
            f.Observations(),Now));
    }

    [Fact]
    public void OpenTransactionSerialGateDoesNotBlockOwnedEvidenceOrCommit()
    {
        var f=new Fixture();
        f.Core.FreezeRules();
        var saved=TransactionCheckpointCodec.Encode(new InMemoryCoreTransactionStore(f.Save.Export(0)).Export());
        using var session=HostSaveSession.Open(f.Core,SaveId,saved);
        CoreSaveState? Restore(CoreSaveSnapshot value)=>f.Core.TryRestoreSave(value.SaveId,value,out var state)?state:null;
        TrackedMaterial? Find(string id)=>Restore(session.Store.Read())?.Lifecycle.Find(id);
        var coordinator=new HostRemoteTransactionCoordinator(session.Store,Restore,Adapter,SaveId,
            _=>f.HostSlots(),Find,()=>{session.BlockTransactions();f.Quarantined++;},
            canOperate:()=>session.SessionUsable);
        session.SetExternalGate(()=>!coordinator.HasOpenTransaction);
        string requestId=Guid.NewGuid().ToString("N");
        var id=HostInventoryAuthorization.TransactionIdOf(2,requestId);
        var current=session.Store.Read();
        var observations=f.Observations();
        var baseline=InventoryScan.Scan(Adapter,current.Revision,SaveId,observations,Find).Snapshot!;
        var intent=new BatchJointPreparation(session.Store,Restore,f.Core.Merge).Prepare(id,"rules",
            current.Revision,baseline,new(Adapter,"player:2","0"),new(Adapter,"player:2","2"),
            "new",new GeneticTime("game",2),3,999);
        Assert.NotNull(intent);
        string secondRequestId=Guid.NewGuid().ToString("N");
        string secondId=HostInventoryAuthorization.TransactionIdOf(2,secondRequestId);
        var secondIntent=new BatchJointPreparation(session.Store,Restore,f.Core.Merge).Prepare(secondId,"rules",
            current.Revision,baseline,new(Adapter,"player:2","0"),new(Adapter,"player:2","1"),
            "new2",new GeneticTime("game",2),2,999);
        Assert.NotNull(secondIntent);
        var authorization=coordinator.Issue(2,requestId,intent!.Core,baseline,intent.Inventory,
            observations,Now,observedSlots:f.ReadSlots())!;
        // 生产门禁组合：本地事务串行门禁关闭，但会话自身仍允许既有远端事务证据回传与提交。
        Assert.True(coordinator.HasOpenTransaction);
        Assert.False(session.CanBeginTransaction);
        Assert.True(session.SessionUsable);
        int splitCalls=0;
        var host=new HostNetworkSession(Handshake,
            execute:(sender,p)=>ExecuteReport(f,coordinator,sender,p,Now),
            split:(_,p)=>{splitCalls++;return p.Reply("result",NetworkStatus.Unavailable) with {Payload=""};});
        var client=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,f.Execute);
        var challenge=Receive(host,client.Tick(Now)!,now:Now,sessionReady:true,
            authorizeReady:session.CanBeginTransaction);
        var ready=Receive(host,client.Receive(challenge,true,Now)!,now:Now,sessionReady:true,
            authorizeReady:session.CanBeginTransaction);
        var probe=client.Receive(ready,true,Now)!;
        Assert.Equal("request",probe.Kind);
        var authPacket=host.Authorize(2,authorization)!;
        var report=client.Receive(authPacket,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        Assert.Equal(1,f.Executed);
        // 同期新远端事务仍被拒绝；新候选也不能越过在途串行门禁。
        var newSplit=new RemoteSplitRequest(0,1,2,Binding("a"),10,Fp("a-0"));
        var splitRequest=authPacket with {Kind="request",Status="",RequestId=Guid.NewGuid().ToString("N"),
            Operation=HostRemoteTransactionOperations.Split,Payload=newSplit.Encode()!};
        Assert.Equal(NetworkStatus.Unavailable.ToString(),
            Receive(host,splitRequest,now:Now,sessionReady:true,
                authorizeReady:session.CanBeginTransaction).Status);
        Assert.Equal(0,splitCalls);
        Assert.Null(coordinator.Issue(2,secondRequestId,secondIntent!.Core,baseline,secondIntent.Inventory,
            observations,Now));
        // 合法所属客机执行报告仍能通过通信/证据门禁抵达协调器并在会话允许时提交既有候选。
        var reply=Receive(host,report,now:Now,sessionReady:true,
            authorizeReady:session.CanBeginTransaction);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        Assert.Equal(RemoteTransactionStatus.Committed,coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(1L,session.Store.Read().Revision);
        Assert.Equal(0,f.Quarantined);
    }

    [Fact]
    public void FrozenSessionCollectsKnownEvidenceButNeverAuthorizesOrCommits()
    {
        var f=new Fixture();
        f.Core.FreezeRules();
        var saved=TransactionCheckpointCodec.Encode(new InMemoryCoreTransactionStore(f.Save.Export(0)).Export());
        using var session=HostSaveSession.Open(f.Core,SaveId,saved);
        CoreSaveState? Restore(CoreSaveSnapshot value)=>f.Core.TryRestoreSave(value.SaveId,value,out var state)?state:null;
        TrackedMaterial? Find(string id)=>Restore(session.Store.Read())?.Lifecycle.Find(id);
        var coordinator=new HostRemoteTransactionCoordinator(session.Store,Restore,Adapter,SaveId,
            _=>f.HostSlots(),Find,()=>{session.BlockTransactions();f.Quarantined++;},
            canOperate:()=>session.SessionUsable);
        session.SetExternalGate(()=>!coordinator.HasOpenTransaction);
        var lifecycle=new HostSaveLifecycle(session);
        string requestId=Guid.NewGuid().ToString("N");
        var id=HostInventoryAuthorization.TransactionIdOf(2,requestId);
        var current=session.Store.Read();
        var observations=f.Observations();
        var baseline=InventoryScan.Scan(Adapter,current.Revision,SaveId,observations,Find).Snapshot!;
        var intent=new BatchJointPreparation(session.Store,Restore,f.Core.Merge).Prepare(id,"rules",
            current.Revision,baseline,new(Adapter,"player:2","0"),new(Adapter,"player:2","2"),
            "new",new GeneticTime("game",2),3,999);
        Assert.NotNull(intent);
        var authorization=coordinator.Issue(2,requestId,intent!.Core,baseline,intent.Inventory,
            observations,Now,observedSlots:f.ReadSlots())!;
        int splitCalls=0;
        var host=new HostNetworkSession(Handshake,
            execute:(sender,p)=>ExecuteReport(f,coordinator,sender,p,Now),
            split:(_,p)=>{splitCalls++;return p.Reply("result",NetworkStatus.Unavailable) with {Payload=""};});
        var client=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,f.Execute);
        var challenge=Receive(host,client.Tick(Now)!);
        var ready=Receive(host,client.Receive(challenge,true,Now)!);
        var probe=client.Receive(ready,true,Now)!;
        Assert.Equal("request",probe.Kind);
        var authPacket=host.Authorize(2,authorization)!;
        var report=client.Receive(authPacket,true,Now)!;
        // 保存边界冻结当前会话；既有证据仍允许收集，但不得重新开放授权或提交 Core。
        coordinator.Suspend();
        lifecycle.FreezeForUnresolvedRemoteSave();
        lifecycle.OnSaved();
        Assert.False(session.SessionUsable);
        Assert.False(session.CanBeginTransaction);
        var reply=Receive(host,report,now:Now,sessionReady:true,authorizeReady:session.CanBeginTransaction);
        Assert.Equal(NetworkStatus.Pending.ToString(),reply.Status);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(0L,session.Store.Read().Revision);
        Assert.Null(session.Store.Find(authorization.TransactionId));
        var newSplit=new RemoteSplitRequest(0,1,2,Binding("a"),10,Fp("a-0"));
        var splitRequest=authPacket with {Kind="request",Status="",RequestId=Guid.NewGuid().ToString("N"),
            Operation=HostRemoteTransactionOperations.Split,Payload=newSplit.Encode()!};
        Assert.Equal(NetworkStatus.Unavailable.ToString(),
            Receive(host,splitRequest,now:Now,sessionReady:true,authorizeReady:false).Status);
        Assert.Equal(0,splitCalls);
        Assert.False(session.SessionUsable);
        Assert.Equal(0L,session.Store.Read().Revision);
    }

    [Fact]
    public void NotExecutedThenUncertainThroughNetworkQuarantinesOnce()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var host=new HostNetworkSession(Handshake,execute:(sender,p)=>ExecuteReport(f,coordinator,sender,p,Now));
        var client=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,null);
        var challenge=Receive(host,client.Tick(Now)!);
        var ready=Receive(host,client.Receive(challenge,true,Now)!);
        Assert.Null(Receive(host,client.Receive(ready,true,Now)!));
        var report=client.Receive(host.Authorize(2,authorization)!,true,Now)!;
        Assert.Equal(NetworkStatus.NotExecuted.ToString(),report.Status);
        Assert.Equal(NetworkStatus.Rejected.ToString(),Receive(host,report).Status);
        Assert.Equal(RemoteTransactionStatus.Rejected,coordinator.StatusOf(authorization.TransactionId));
        var uncertain=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,false,
            authorization.Before,null){Uncertain=true};
        var uncertainReport=report with {Status=NetworkStatus.Indeterminate.ToString(),
            Payload=uncertain.Encode()!};
        Assert.Equal(NetworkStatus.Quarantined.ToString(),Receive(host,uncertainReport).Status);
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(NetworkStatus.Quarantined.ToString(),Receive(host,uncertainReport).Status);
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Null(f.Store.Find(authorization.TransactionId));
    }

    [Fact]
    public void DifferentValidEvidenceThroughNetworkQuarantinesOnce()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        f.ObservationUnavailable=true;
        var host=new HostNetworkSession(Handshake,execute:(sender,p)=>ExecuteReport(f,coordinator,sender,p,Now));
        var client=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,f.Execute);
        var challenge=Receive(host,client.Tick(Now)!);
        var ready=Receive(host,client.Receive(challenge,true,Now)!);
        Assert.Null(Receive(host,client.Receive(ready,true,Now)!));
        var first=client.Receive(host.Authorize(2,authorization)!,true,Now)!;
        Assert.Equal(NetworkStatus.Pending.ToString(),Receive(host,first).Status);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(0,f.Quarantined);
        var secondEvidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,true,
            authorization.Before,
            new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("other-2"),Fp("a-0"))});
        var second=first with {Payload=secondEvidence.Encode()!};
        Assert.Equal(NetworkStatus.Quarantined.ToString(),Receive(host,second).Status);
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(NetworkStatus.Quarantined.ToString(),Receive(host,second).Status);
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(RemoteTransactionStatus.Quarantined,coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Null(f.Store.Find(authorization.TransactionId));
    }

    [Fact]
    public void ExpiredLeaseReauthRetransmitsUncertainWithoutReexecution()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        long hostNow=1_000_000;
        long guestNow=5_000_000;
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),hostNow)!;
        int localExecutions=0;
        var host=new HostNetworkSession(Handshake,
            execute:(sender,p)=>ExecuteReport(f,coordinator,sender,p,hostNow));
        var client=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,
            (_,_)=>{localExecutions++;return RemoteExecutionOutcome.Indeterminate();});
        var challenge=Receive(host,client.Tick(guestNow)!,now:hostNow);
        var confirm=client.Receive(challenge,true,guestNow)!;
        var ready=Receive(host,confirm,now:hostNow);
        var probe=client.Receive(ready,true,guestNow)!;
        Assert.Equal("request",probe.Kind);
        var report=client.Receive(host.Authorize(2,authorization)!,true,guestNow)!;
        Assert.Equal(NetworkStatus.Indeterminate.ToString(),report.Status);
        Assert.Equal(1,localExecutions);
        // 报告丢失且双方租期过期；客机合法重新认证后重传同一未确认证据，不重新执行。
        host.Disconnect(2);
        long reconnectGuest=guestNow+HostNetworkSession.LeaseMs+1000;
        long reconnectHost=hostNow+HostRemoteTransactionCoordinator.DefaultLeaseMs+1000;
        coordinator.Expire(reconnectHost);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.StatusOf(authorization.TransactionId));
        var hello=client.Tick(reconnectGuest)!;
        var reconnectChallenge=Receive(host,hello,now:reconnectHost);
        var reconnectReady=Receive(host,client.Receive(reconnectChallenge,true,reconnectGuest)!,
            now:reconnectHost);
        var reconnectProbe=client.Receive(reconnectReady,true,reconnectGuest)!;
        Assert.Equal("request",reconnectProbe.Kind);
        var retransmit=client.NextRetransmission(reconnectGuest)!;
        Assert.Equal(NetworkStatus.Indeterminate.ToString(),retransmit.Status);
        Assert.Equal(reconnectReady.Session,retransmit.Session);
        Assert.Equal(reconnectReady.Connection,retransmit.Connection);
        Assert.Equal(reconnectReady.ExpiresAt,retransmit.ExpiresAt);
        Assert.Equal(NetworkStatus.Quarantined.ToString(),
            Receive(host,retransmit,now:reconnectHost).Status);
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(1,localExecutions);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Null(client.NextRetransmission(reconnectGuest));
    }

    [Fact]
    public void ReauthenticatedClientRetransmitsExecutedReportWithoutReexecution()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var host=new HostNetworkSession(Handshake,execute:(sender,p)=>ExecuteReport(f,coordinator,sender,p,Now));
        var client=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,f.Execute);
        var challenge=Receive(host,client.Tick(Now)!);
        var ready=Receive(host,client.Receive(challenge,true,Now)!);
        Assert.Null(Receive(host,client.Receive(ready,true,Now)!));
        var report=client.Receive(host.Authorize(2,authorization)!,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        Assert.Equal(1,f.Executed);
        // 结果报告丢失；同一 Host 存档会话重新认证后自动重传缓存报告并提交，不重复执行。
        host.Disconnect(2);
        long reconnect=Now+20000;
        var newChallenge=Receive(host,client.Tick(reconnect)!,now:reconnect);
        var newReady=Receive(host,client.Receive(newChallenge,true,reconnect)!,now:reconnect);
        var probe=client.Receive(newReady,true,reconnect)!;
        Assert.Equal("request",probe.Kind);
        var retransmit=client.NextRetransmission(reconnect)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),retransmit.Status);
        Assert.Equal(newReady.Connection,retransmit.Connection);
        var reply=Receive(host,retransmit,now:reconnect);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        Assert.Equal(1,f.Executed);
        Assert.Equal(1L,f.Store.Read().Revision);
        Assert.Equal(RemoteTransactionStatus.Committed,coordinator.StatusOf(authorization.TransactionId));
    }

    [Fact]
    public void OldConnectionAndOldHostSessionCannotReexecuteAuthorization()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var host=new HostNetworkSession(Handshake,execute:(sender,p)=>ExecuteReport(f,coordinator,sender,p,Now));
        var client=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,f.Execute);
        var challenge=Receive(host,client.Tick(Now)!);
        var ready=Receive(host,client.Receive(challenge,true,Now)!);
        Assert.Null(Receive(host,client.Receive(ready,true,Now)!));
        var authPacket=host.Authorize(2,authorization)!;
        var oldReport=client.Receive(authPacket,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),oldReport.Status);
        Assert.Equal(1,f.Executed);
        // 同 Host 会话新连接：旧连接授权与报告均不能重新执行或提交。
        host.Disconnect(2);
        long next=Now+1000;
        var fresh=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,f.Execute);
        var freshChallenge=Receive(host,fresh.Tick(next)!,now:next);
        var freshReady=Receive(host,fresh.Receive(freshChallenge,true,next)!,now:next);
        var freshProbe=fresh.Receive(freshReady,true,next)!;
        Assert.Equal("request",freshProbe.Kind);
        Assert.Null(fresh.Receive(authPacket,true,next));
        Assert.Equal(1,f.Executed);
        Assert.Equal(NetworkStatus.SessionMismatch.ToString(),
            Receive(host,oldReport,now:next).Status);
        Assert.Equal(0L,f.Store.Read().Revision);
        // Host 存档会话已改变：旧缓存执行证据不得迁移到新会话执行权。
        var newHost=new HostNetworkSession(Handshake);
        long reconnect=Now+21000;
        var newHello=client.Tick(reconnect)!;
        var newChallenge=Receive(newHost,newHello,now:reconnect);
        var newReady=Receive(newHost,client.Receive(newChallenge,true,reconnect)!,now:reconnect);
        var newProbe=client.Receive(newReady,true,reconnect)!;
        Assert.Equal("request",newProbe.Kind);
        Assert.Null(client.NextRetransmission(reconnect));
        Assert.Null(client.Receive(authPacket,true,reconnect));
        Assert.Equal(1,f.Executed);
        Assert.Equal(NetworkStatus.SessionMismatch.ToString(),
            Receive(newHost,oldReport,now:reconnect).Status);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void ExpiredInvalidAppliedEvidenceQuarantinesWithoutCommit()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        long hostNow=Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1000;
        f.RemoteSlots[0]=new(0,Binding("a"),7,Fp("a-0"),Fp("a-0"));
        f.RemoteSlots[2]=new(2,Binding("new"),3,Fp("new-2"),Fp("a-0"));
        var host=new HostNetworkSession(Handshake,
            execute:(sender,p)=>ExecuteReport(f,coordinator,sender,p,hostNow));
        var ready=Connect(host,2,hostNow);
        var authPacket=host.Authorize(2,authorization)!;
        // 过期 Applied 证据的执行前观察与授权前态不一致，即使执行后态和 Host 观察一致也不得提交。
        var invalid=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,true,
            new[]{new RemoteSlotExpectation(0,Binding("a"),9,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,null,0,null)},
            new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"),Fp("a-0"))});
        Assert.True(invalid.Valid());
        var packet=authPacket with {Kind="execution",Status=NetworkStatus.Executed.ToString(),
            Payload=invalid.Encode()!};
        Assert.Equal(NetworkStatus.Quarantined.ToString(),Receive(host,packet,now:hostNow).Status);
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(RemoteTransactionStatus.Quarantined,coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Null(f.Store.Find(authorization.TransactionId));
        Assert.Equal(NetworkStatus.Accepted.ToString(),ready.Status);
    }

    [Fact]
    public void CachedSplitAuthorizationDoesNotMaskLatestCoordinatorStatus()
    {
        static (Fixture F,HostRemoteTransactionCoordinator Coordinator,HostRemoteSplitService Service,
            HostNetworkSession Host,HostNetworkClient Client,NetworkPacket Authorization,string RequestId,
            List<NetworkPacket> Outbox) ConnectSplitChain()
        {
            var f=new Fixture();
            f.Core.FreezeRules();
            var coordinator=f.Coordinator();
            HostRemoteSplitService? service=null;
            var host=new HostNetworkSession(Handshake,
                execute:(sender,p)=>ExecuteReport(f,coordinator,sender,p,Now),
                split:(sender,p)=>service!.HandlePacket(sender,p,Now));
            service=f.SplitService(coordinator);
            var client=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,null);
            var challenge=Receive(host,client.Tick(Now)!);
            var ready=Receive(host,client.Receive(challenge,true,Now)!);
            Assert.Null(Receive(host,client.Receive(ready,true,Now)!));
            host.Drain(Now,true,_=>true,(_,_)=>{});
            string requestId=Guid.NewGuid().ToString("N");
            Assert.Null(Receive(host,client.RequestSplit(requestId,
                new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0")))!));
            var outbox=new List<NetworkPacket>();
            host.Drain(Now,true,_=>true,(_,p)=>outbox.Add(p));
            var authorization=Assert.Single(outbox);
            outbox.Clear();
            return (f,coordinator,service,host,client,authorization,requestId,outbox);
        }

        // 已拒绝后同连接重发拆分请求必须返回最新 Rejected，而非缓存的旧授权。
        var rejected=ConnectSplitChain();
        var report=rejected.Client.Receive(rejected.Authorization,true,Now)!;
        Assert.Equal(NetworkStatus.NotExecuted.ToString(),report.Status);
        Assert.Equal(NetworkStatus.Rejected.ToString(),Receive(rejected.Host,report).Status);
        var rejectedQuery=rejected.Client.QuerySplit(rejected.RequestId)!;
        Assert.Null(Receive(rejected.Host,rejectedQuery));
        rejected.Host.Drain(Now,true,_=>true,(_,p)=>rejected.Outbox.Add(p));
        var rejectedResult=Assert.Single(rejected.Outbox);
        Assert.Equal("result",rejectedResult.Kind);
        Assert.Equal(NetworkStatus.Rejected.ToString(),rejectedResult.Status);

        // 进入待确认后同连接重发拆分请求不得再次返回缓存的 Authorized 授权。
        var pending=ConnectSplitChain();
        var pendingAuth=HostInventoryAuthorization.Decode(pending.Authorization.Payload)!;
        pending.Coordinator.Expire(Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            pending.Coordinator.StatusOf(pendingAuth.TransactionId));
        var pendingQuery=pending.Client.QuerySplit(pending.RequestId)!;
        Assert.Null(Receive(pending.Host,pendingQuery));
        pending.Host.Drain(Now,true,_=>true,(_,p)=>pending.Outbox.Add(p));
        var pendingResult=Assert.Single(pending.Outbox);
        Assert.Equal("result",pendingResult.Kind);
        Assert.Equal(NetworkStatus.Pending.ToString(),pendingResult.Status);
    }

    [Fact]
    public void UnknownAndNonOwnerEvidenceCannotQuarantineOtherTransactions()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var host=new HostNetworkSession(Handshake,execute:(sender,p)=>ExecuteReport(f,coordinator,sender,p,Now));
        Connect(host,2);
        var ready3=Connect(host,3);
        var unknown=new RemoteExecutionEvidence(HostInventoryAuthorization.TransactionIdOf(3,requestId),
            HostRemoteTransactionOperations.Split,3,false,authorization.Before,null);
        var unknownPacket=ready3 with {Kind="execution",Status=NetworkStatus.NotExecuted.ToString(),
            RequestId=requestId,Operation=HostRemoteTransactionOperations.Split,Payload=unknown.Encode()!};
        Assert.Equal(NetworkStatus.Rejected.ToString(),
            Receive(host,unknownPacket,sender:3).Status);
        // 非所属玩家伪造他人物业事务身份同样拒绝，不影响原事务。
        var forged=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,false,
            authorization.Before,null);
        var forgedPacket=ready3 with {Kind="execution",Status=NetworkStatus.NotExecuted.ToString(),
            RequestId=requestId,Operation=HostRemoteTransactionOperations.Split,Payload=forged.Encode()!};
        Assert.Equal(NetworkStatus.Rejected.ToString(),
            Receive(host,forgedPacket,sender:3).Status);
        Assert.Equal(NetworkStatus.Rejected.ToString(),
            Receive(host,forgedPacket with {Actor=2},sender:3).Status);
        Assert.Equal(0,f.Quarantined);
        Assert.Equal(RemoteTransactionStatus.Authorized,coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void TrimmedRejectedTombstoneLateAppliedEscalatesQuarantine()
    {
        var (f,coordinator,service,authorization,requestId)=CreateTrimmedRejectedTransaction();
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var applied=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,true,
            authorization.Before,
            new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,authorization.After.Single(s=>s.Index==2).Binding!,
                    3,Fp("new-2"),Fp("a-0"))});
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.ReportEvidence(2,requestId,applied,Now));
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(RemoteTransactionStatus.Quarantined,coordinator.StatusOf(authorization.TransactionId));
        Assert.True(coordinator.HasUnresolvedTransaction);
        Assert.False(coordinator.HasOpenTransaction);
        Assert.Equal(RemoteTransactionStatus.Quarantined,coordinator.Verify(authorization.TransactionId,Now));
        Assert.Equal(RemoteTransactionStatus.Quarantined,coordinator.Reconcile(2,Now));
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.Lookup(2,requestId,RemoteSplitRequest.ContentHashOf(
                RemoteSplitPlanRules.TryParse(authorization,out var plan)?plan:null)!,Now).Status);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            coordinator.Lookup(2,requestId,Fp("wrong"),Now).Status);
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            service.Handle(2,requestId,request,Now).Status);
        // 重复迟到证据与隔离后的普通报告保持幂等且不重新开放事务。
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.ReportEvidence(2,requestId,applied,Now));
        Assert.Equal(1,f.Quarantined);
        var notExecuted=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,
            2,false,authorization.Before,null);
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.ReportEvidence(2,requestId,notExecuted,Now));
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Null(f.Store.Find(authorization.TransactionId));
    }

    [Fact]
    public void TrimmedRejectedTombstoneLateUncertainEscalatesQuarantine()
    {
        var (f,coordinator,service,authorization,requestId)=CreateTrimmedRejectedTransaction();
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var uncertain=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,false,
            authorization.Before,null){Uncertain=true};
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.ReportEvidence(2,requestId,uncertain,Now));
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(RemoteTransactionStatus.Quarantined,coordinator.StatusOf(authorization.TransactionId));
        Assert.True(coordinator.HasUnresolvedTransaction);
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.ReportEvidence(2,requestId,uncertain,Now));
        Assert.Equal(1,f.Quarantined);
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            service.Handle(2,requestId,request,Now).Status);
        // 非所属玩家与未知证据不能影响隔离状态或重新开放事务。
        var forged=new RemoteExecutionEvidence(HostInventoryAuthorization.TransactionIdOf(3,requestId),
            authorization.Operation,3,false,authorization.Before,null){Uncertain=true};
        Assert.Equal(RemoteTransactionStatus.Rejected,
            coordinator.ReportEvidence(3,requestId,forged,Now));
        Assert.Equal(RemoteTransactionStatus.Quarantined,
            coordinator.StatusOf(authorization.TransactionId));
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Null(f.Store.Find(authorization.TransactionId));
    }

    [Theory]
    [InlineData(10_000_000L,100L)]
    [InlineData(100L,10_000_000L)]
    public void ClockSkewBothDirectionsAllowsHandshakeAndExecutionWithinLocalWindow(
        long hostStart,long guestStart)
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        long hostNow=hostStart,guestNow=guestStart;
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),hostNow)!;
        var host=new HostNetworkSession(Handshake,
            execute:(sender,p)=>ExecuteReport(f,coordinator,sender,p,hostNow));
        var client=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,f.Execute);
        var challenge=Receive(host,client.Tick(guestNow)!,now:hostNow);
        var confirm=client.Receive(challenge,true,guestNow)!;
        var ready=Receive(host,confirm,now:hostNow);
        var probe=client.Receive(ready,true,guestNow)!;
        Assert.Equal("request",probe.Kind);
        var report=client.Receive(host.Authorize(2,authorization)!,true,guestNow)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        Assert.Equal(NetworkStatus.Committed.ToString(),Receive(host,report,now:hostNow).Status);
        Assert.Equal(1,f.Executed);
        Assert.Equal(1L,f.Store.Read().Revision);
    }

    [Fact]
    public void GuestLocalWindowExpiresWithoutComparingHostAbsoluteClock()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        long hostNow=10_000_000;
        long guestNow=100;
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),hostNow)!;
        var host=new HostNetworkSession(Handshake,
            execute:(sender,p)=>ExecuteReport(f,coordinator,sender,p,hostNow));
        var client=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,f.Execute);
        var challenge=Receive(host,client.Tick(guestNow)!,now:hostNow);
        var confirm=client.Receive(challenge,true,guestNow)!;
        var ready=Receive(host,confirm,now:hostNow);
        var probe=client.Receive(ready,true,guestNow)!;
        Assert.Equal("request",probe.Kind);
        var delayed=host.Authorize(2,authorization)!;
        Assert.Null(client.Receive(delayed,true,guestNow+HostNetworkSession.LeaseMs));
        Assert.False(client.Ready);
        Assert.Equal(0,f.Executed);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void DelayedDuplicateAndOldConnectionAuthorizationAreRejected()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        long hostNow=10_000_000;
        long guestNow=100;
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),hostNow)!;
        var host=new HostNetworkSession(Handshake,
            execute:(sender,p)=>ExecuteReport(f,coordinator,sender,p,hostNow));
        var client=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,f.Execute);
        var challenge=Receive(host,client.Tick(guestNow)!,now:hostNow);
        var confirm=client.Receive(challenge,true,guestNow)!;
        var ready=Receive(host,confirm,now:hostNow);
        var probe=client.Receive(ready,true,guestNow)!;
        Assert.Equal("request",probe.Kind);
        var authPacket=host.Authorize(2,authorization)!;
        var report=client.Receive(authPacket,true,guestNow)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        Assert.Equal(1,f.Executed);
        // 重复授权复用既有缓存报告，不重复执行物理操作。
        Assert.Equal(report,client.Receive(authPacket,true,guestNow));
        Assert.Equal(1,f.Executed);
        // 本地有效窗口到期后延迟授权被拒绝，不能借 Host 较大的绝对时钟延长权限。
        long expired=guestNow+HostNetworkSession.LeaseMs;
        var oldAuth=host.Authorize(2,authorization);
        Assert.Null(client.Receive(oldAuth??authPacket,true,expired));
        Assert.False(client.Ready);
        // 重新认证后旧连接报告被 Host 拒绝，旧连接授权被客机拒绝。
        long nextHost=hostNow+1000;
        var newHello=client.Tick(expired)!;
        var newChallenge=Receive(host,newHello,now:nextHost);
        var newReady=Receive(host,client.Receive(newChallenge,true,expired)!,now:nextHost);
        var newProbe=client.Receive(newReady,true,expired)!;
        Assert.Equal("request",newProbe.Kind);
        Assert.Null(client.Receive(authPacket,true,expired));
        Assert.Equal(1,f.Executed);
        Assert.Equal(NetworkStatus.SessionMismatch.ToString(),
            Receive(host,report,now:nextHost).Status);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void ClockOffsetDoesNotExtendHostAuthorizationLease()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        long hostNow=100;
        long guestNow=10_000_000;
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),hostNow)!;
        long expiredHost=hostNow+HostRemoteTransactionCoordinator.DefaultLeaseMs+1000;
        coordinator.Expire(expiredHost);
        // 即使客机本地时钟仍在连接窗口内，Host 仍按自身时钟拒绝重新授予执行权。
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.StatusOf(authorization.TransactionId));
        var hash=RemoteSplitRequest.ContentHashOf(RemoteSplitPlanRules.TryParse(
            authorization,out var splitPlan)?splitPlan:null)!;
        var lookup=coordinator.Lookup(2,requestId,hash,expiredHost);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,lookup.Status);
        Assert.Null(lookup.Authorization);
        Assert.True(guestNow-expiredHost>HostNetworkSession.LeaseMs);
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void RejectedApplicationQueryAfterSlotFreeNeverCreatesAuthorization()
    {
        using var chain=OpenSplitChain();
        chain.F.RemoteSlots[2]=new(2,null,1,Fp("occupied"));
        string requestId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var first=SendSplitApplication(chain,requestId,request);
        Assert.Equal("result",first.Kind);
        Assert.Equal(NetworkStatus.Rejected.ToString(),first.Status);
        Assert.Equal(1,chain.Observes);
        Assert.Null(chain.Coordinator.StatusOf(HostInventoryAuthorization.TransactionIdOf(2,requestId)));
        // 首次申请被前置条件拒绝且未建立协调器记录；目标槽恢复空闲后历史查询不得创建候选或授权。
        chain.F.RemoteSlots.Remove(2);
        var queryPacket=chain.Client.QuerySplit(requestId)!;
        Assert.Equal("query",queryPacket.Kind);
        Assert.True(HostNetworkWire.TryDecode(HostNetworkWire.Encode(queryPacket),out var decoded,true));
        Assert.Equal("query",decoded!.Kind);
        var queried=SendSplitQuery(chain,requestId);
        Assert.Equal("result",queried.Kind);
        Assert.Equal(NetworkStatus.Unavailable.ToString(),queried.Status);
        chain.Client.Receive(queried,true,Now);
        Assert.Null(chain.Client.SplitResult(requestId));
        Assert.Equal(1,chain.Observes);
        Assert.Null(chain.Coordinator.StatusOf(HostInventoryAuthorization.TransactionIdOf(2,requestId)));
        Assert.Equal(0L,chain.F.Store.Read().Revision);
        Assert.Null(chain.F.Store.Find(HostInventoryAuthorization.TransactionIdOf(2,requestId)));
        Assert.Equal(0,chain.F.Executed);
    }

    [Fact]
    public void QueryForNeverArrivedRequestCreatesNoCandidate()
    {
        using var chain=OpenSplitChain();
        string requestId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var unsent=chain.Client.RequestSplit(requestId,request)!;
        Assert.Equal("request",unsent.Kind);
        // 申请未抵达 Host，不产生任何协调器记录；历史查询未命中仅拒绝且不观察/准备候选。
        var queried=SendSplitQuery(chain,requestId);
        Assert.Equal("result",queried.Kind);
        Assert.Equal(NetworkStatus.Unavailable.ToString(),queried.Status);
        chain.Client.Receive(queried,true,Now);
        Assert.Null(chain.Client.SplitResult(requestId));
        Assert.Equal(0,chain.Observes);
        Assert.Null(chain.Coordinator.StatusOf(HostInventoryAuthorization.TransactionIdOf(2,requestId)));
        Assert.Equal(0L,chain.F.Store.Read().Revision);
        Assert.Null(chain.F.Store.Find(HostInventoryAuthorization.TransactionIdOf(2,requestId)));
        Assert.Equal(0,chain.F.Executed);
    }

    [Fact]
    public void ReconnectQueriesReturnExistingStatesWithoutNewCandidates()
    {
        void VerifyCase(string expectedStatus,long expectedRevision,
            Func<Fixture,HostNetworkClient>? clientFactory,
            Action<SplitChain,string,NetworkPacket> settle)
        {
            using var chain=OpenSplitChain(clientFactory:clientFactory);
            string requestId=Guid.NewGuid().ToString("N");
            var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
            var auth=SendSplitApplication(chain,requestId,request);
            Assert.Equal("authorization",auth.Kind);
            Assert.Equal(NetworkStatus.Authorized.ToString(),auth.Status);
            settle(chain,requestId,auth);
            int observes=chain.Observes;
            ReconnectSplitClient(chain,Now+40000);
            // 连接级请求缓存已清空；合法查询仍返回当前真实状态且不创建新候选。
            var queried=SendSplitQuery(chain,requestId,now:Now+40000,authorizeReady:true);
            Assert.Equal("result",queried.Kind);
            Assert.Equal(expectedStatus,queried.Status);
            Assert.Equal(observes,chain.Observes);
            Assert.Equal(expectedRevision,chain.F.Store.Read().Revision);
            chain.Client.Receive(queried,true,Now+40000);
            Assert.Equal(Enum.Parse<NetworkStatus>(expectedStatus),chain.Client.SplitResult(requestId));
        }

        VerifyCase(NetworkStatus.Pending.ToString(),0L,null,
            (chain,_,_)=>chain.Coordinator.Expire(Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1));
        VerifyCase(NetworkStatus.Committed.ToString(),1L,
            f=>new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,f.Execute),
            (chain,_,auth)=>{
                var report=chain.Client.Receive(auth,true,Now)!;
                Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
                Assert.Equal(NetworkStatus.Committed.ToString(),Receive(chain.Host,report).Status);
            });
        VerifyCase(NetworkStatus.Rejected.ToString(),0L,null,
            (chain,_,auth)=>{
                var report=chain.Client.Receive(auth,true,Now)!;
                Assert.Equal(NetworkStatus.NotExecuted.ToString(),report.Status);
                Assert.Equal(NetworkStatus.Rejected.ToString(),Receive(chain.Host,report).Status);
            });
        VerifyCase(NetworkStatus.Quarantined.ToString(),0L,
            f=>new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,
                (_,_)=>RemoteExecutionOutcome.Indeterminate()),
            (chain,_,auth)=>{
                var report=chain.Client.Receive(auth,true,Now)!;
                Assert.Equal(NetworkStatus.Indeterminate.ToString(),report.Status);
                Assert.Equal(NetworkStatus.Quarantined.ToString(),Receive(chain.Host,report).Status);
                Assert.Equal(1,chain.F.Quarantined);
            });
    }

    [Fact]
    public void InFlightTransactionOwnerQueryAllowedWhenBusinessGateClosed()
    {
        using var chain=OpenSplitChain(sessionBacked:true);
        Assert.True(chain.Session!.CanBeginTransaction);
        string requestId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var auth=SendSplitApplication(chain,requestId,request);
        Assert.Equal("authorization",auth.Kind);
        Assert.True(chain.Coordinator.HasOpenTransaction);
        Assert.False(chain.Session.CanBeginTransaction);
        Assert.True(chain.Session.SessionUsable);
        int observes=chain.Observes;
        var queried=SendSplitQuery(chain,requestId,authorizeReady:chain.Session.CanBeginTransaction);
        Assert.Equal("result",queried.Kind);
        Assert.Equal(NetworkStatus.Pending.ToString(),queried.Status);
        Assert.Equal(observes,chain.Observes);
        Assert.False(chain.Session.CanBeginTransaction);
        Assert.True(chain.Coordinator.HasOpenTransaction);
        Assert.Equal(RemoteTransactionStatus.Authorized,
            chain.Coordinator.StatusOf(HostInventoryAuthorization.TransactionIdOf(2,requestId)));
        Assert.Equal(0L,chain.Session.Store.Read().Revision);
    }

    [Fact]
    public void FrozenAndIsolatedQueriesDoNotRestoreAuthorizationOrCommit()
    {
        using(var chain=OpenSplitChain(sessionBacked:true))
        {
            string requestId=Guid.NewGuid().ToString("N");
            var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
            var auth=SendSplitApplication(chain,requestId,request);
            Assert.Equal("authorization",auth.Kind);
            chain.Coordinator.Suspend();
            chain.Lifecycle!.FreezeForUnresolvedRemoteSave();
            chain.Lifecycle.OnSaved();
            Assert.False(chain.Session!.SessionUsable);
            Assert.False(chain.Session.CanBeginTransaction);
            int observes=chain.Observes;
            var queried=SendSplitQuery(chain,requestId,authorizeReady:false);
            Assert.Equal("result",queried.Kind);
            Assert.Equal(NetworkStatus.Pending.ToString(),queried.Status);
            Assert.Equal(observes,chain.Observes);
            Assert.False(chain.Session.SessionUsable);
            Assert.False(chain.Session.CanBeginTransaction);
            Assert.Equal(0L,chain.Session.Store.Read().Revision);
            Assert.Null(chain.Session.Store.Find(HostInventoryAuthorization.TransactionIdOf(2,requestId)));
        }

        using(var chain=OpenSplitChain(sessionBacked:true,
            clientFactory:f=>new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,
                (_,_)=>RemoteExecutionOutcome.Indeterminate())))
        {
            string requestId=Guid.NewGuid().ToString("N");
            var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
            var auth=SendSplitApplication(chain,requestId,request);
            var report=chain.Client.Receive(auth,true,Now)!;
            Assert.Equal(NetworkStatus.Indeterminate.ToString(),report.Status);
            Assert.Equal(NetworkStatus.Quarantined.ToString(),Receive(chain.Host,report).Status);
            Assert.False(chain.Session!.SessionUsable);
            Assert.False(chain.Session.CanBeginTransaction);
            Assert.Equal(1,chain.F.Quarantined);
            int observes=chain.Observes;
            var queried=SendSplitQuery(chain,requestId,authorizeReady:false);
            Assert.Equal("result",queried.Kind);
            Assert.Equal(NetworkStatus.Quarantined.ToString(),queried.Status);
            Assert.Equal(observes,chain.Observes);
            Assert.False(chain.Session.SessionUsable);
            Assert.False(chain.Session.CanBeginTransaction);
            Assert.Equal(0L,chain.Session.Store.Read().Revision);
            Assert.Null(chain.Session.Store.Find(HostInventoryAuthorization.TransactionIdOf(2,requestId)));
        }
    }

    [Fact]
    public void QuerySameRequestIdWithChangedContentHashIsRejected()
    {
        using var chain=OpenSplitChain();
        string requestId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var auth=SendSplitApplication(chain,requestId,request);
        Assert.Equal("authorization",auth.Kind);
        int observes=chain.Observes;
        var changed=new RemoteSplitRequest(0,2,2,Binding("a"),10,Fp("a-0"));
        var query=chain.Client.QuerySplit(requestId)! with {Payload=changed.Encode()!};
        Assert.True(HostNetworkWire.TryDecode(HostNetworkWire.Encode(query),out var decoded,true));
        Assert.Null(Receive(chain.Host,decoded!,now:Now,sessionReady:true,authorizeReady:false));
        chain.Outbox.Clear();
        chain.Host.Drain(Now,true,false,_=>true,(_,p)=>chain.Outbox.Add(p));
        var result=Assert.Single(chain.Outbox);
        Assert.Equal("result",result.Kind);
        Assert.Equal(NetworkStatus.Conflict.ToString(),result.Status);
        Assert.Equal(observes,chain.Observes);
        Assert.Equal(RemoteTransactionStatus.Authorized,
            chain.Coordinator.StatusOf(HostInventoryAuthorization.TransactionIdOf(2,requestId)));
        Assert.Equal(0L,chain.F.Store.Read().Revision);
    }

    [Fact]
    public void NonOwnerUnknownAndForgedQueriesCannotReadOrAuthorize()
    {
        using var chain=OpenSplitChain();
        string requestId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var auth=SendSplitApplication(chain,requestId,request);
        Assert.Equal("authorization",auth.Kind);
        int observes=chain.Observes;
        var ready3=Connect(chain.Host,3,Now);
        var foreign=ready3 with {Kind="query",Status="",RequestId=requestId,
            Operation=HostRemoteTransactionOperations.Split,Payload=request.Encode()!};
        Assert.True(HostNetworkWire.TryDecode(HostNetworkWire.Encode(foreign),out var decodedForeign,true));
        Assert.Null(Receive(chain.Host,decodedForeign!,sender:3,now:Now,sessionReady:true,authorizeReady:true));
        chain.Outbox.Clear();
        chain.Host.Drain(Now,true,true,_=>true,(_,p)=>chain.Outbox.Add(p));
        var foreignReply=Assert.Single(chain.Outbox);
        Assert.Equal("result",foreignReply.Kind);
        Assert.Equal(NetworkStatus.Unavailable.ToString(),foreignReply.Status);
        // 未知事务查询同样拒绝且不观察/建候选。
        string unknownId=Guid.NewGuid().ToString("N");
        var unknownQuery=ready3 with {Kind="query",Status="",RequestId=unknownId,
            Operation=HostRemoteTransactionOperations.Split,Payload=request.Encode()!};
        Assert.Null(Receive(chain.Host,unknownQuery,sender:3,now:Now,sessionReady:true,authorizeReady:true));
        chain.Outbox.Clear();
        chain.Host.Drain(Now,true,true,_=>true,(_,p)=>chain.Outbox.Add(p));
        var unknownReply=Assert.Single(chain.Outbox);
        Assert.Equal("result",unknownReply.Kind);
        Assert.Equal(NetworkStatus.Unavailable.ToString(),unknownReply.Status);
        // 伪造 Actor 的查询在会话层拒绝，不进入业务链。
        Assert.Equal(NetworkStatus.Rejected.ToString(),
            Receive(chain.Host,foreign with {Actor=2},sender:3,now:Now,sessionReady:true,
                authorizeReady:true).Status);
        Assert.Equal(observes,chain.Observes);
        Assert.Equal(0,chain.F.Quarantined);
        Assert.Equal(RemoteTransactionStatus.Authorized,
            chain.Coordinator.StatusOf(HostInventoryAuthorization.TransactionIdOf(2,requestId)));
        Assert.Equal(0L,chain.F.Store.Read().Revision);
        Assert.Null(chain.F.Store.Find(HostInventoryAuthorization.TransactionIdOf(2,requestId)));
    }

    private sealed class FakeItem
    {
        internal string Kind="Object";
        internal int Quality;
        internal string? Color;
        internal int Stack;
        internal Dictionary<string,string> ModData=new(StringComparer.Ordinal);
    }

    private sealed class FakeSplitStore : IRemoteSplitSlotStore<FakeItem>
    {
        private const string BindingKey="StardewGenetics.Host/material";
        internal readonly FakeItem?[] Slots=new FakeItem?[4];
        internal Action<int,FakeItem?>? OnWrite;
        internal Action<FakeItem>? MutateClone;
        public bool SessionValid()=>true;
        public bool InRange(int index)=>index>=0&&index<Slots.Length;
        public FakeItem? Read(int index)=>InRange(index)?Slots[index]:null;
        public void Write(int index,FakeItem? item)
        {
            if(!InRange(index))throw new InvalidOperationException();
            OnWrite?.Invoke(index,item);
            if(OnWrite!=null)return;
            Slots[index]=item;
        }
        public bool IsSupportedSource(FakeItem item)=>item.Kind is "Object" or "ColoredObject";
        public bool IsSameItemType(FakeItem left,FakeItem right)=>left.Kind==right.Kind;
        public bool IsOnlyAt(FakeItem item,int index)=>InRange(index)&&ReferenceEquals(Slots[index],item)&&
            !Slots.Where((_,i)=>i!=index).Any(other=>ReferenceEquals(other,item));
        public bool IsDetached(FakeItem item)=>!Slots.Any(other=>ReferenceEquals(other,item));
        public int Quantity(FakeItem item)=>item.Stack;
        public void SetQuantity(FakeItem item,int quantity)=>item.Stack=quantity;
        public string? Binding(FakeItem item)
            =>item.ModData.TryGetValue(BindingKey,out var value)?value:null;
        public void SetBinding(FakeItem item,string? binding)
        {
            if(binding==null)item.ModData.Remove(BindingKey);
            else item.ModData[BindingKey]=binding;
        }
        public string Fingerprint(FakeItem item)
        {
            var data=item.ModData.OrderBy(p=>p.Key,StringComparer.Ordinal)
                .Select(p=>p.Key+"="+p.Value).ToArray();
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                item.Kind+"|"+item.Quality+"|"+item.Color+"|"+string.Join("&",data))));
        }
        public string StableFingerprint(FakeItem item)
        {
            var data=item.ModData.Where(p=>p.Key!=BindingKey).OrderBy(p=>p.Key,StringComparer.Ordinal)
                .Select(p=>p.Key+"="+p.Value).ToArray();
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                item.Kind+"|"+item.Quality+"|"+item.Color+"|"+string.Join("&",data))));
        }
        public FakeItem? CloneOne(FakeItem source)
        {
            var clone=new FakeItem{Kind=source.Kind,Quality=source.Quality,Color=source.Color,
                Stack=source.Stack,ModData=source.ModData.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal)};
            MutateClone?.Invoke(clone);
            return clone;
        }
    }

    private static (HostInventoryAuthorization Auth,FakeSplitStore Store,FakeItem Source) CreateSplitFixture(
        long actor=2,int quantity=3)
    {
        var store=new FakeSplitStore();
        var sourceBinding=Binding("a");
        var outputBinding=Binding("new");
        string requestId=Guid.NewGuid().ToString("N");
        var source=new FakeItem{Kind="Object",Quality=1,Stack=10,
            ModData=new(StringComparer.Ordinal){{"StardewGenetics.Host/material",sourceBinding},{"extra","keep"}}};
        store.Slots[0]=source;
        store.Slots[2]=null;
        store.Slots[1]=null;
        string sourceStable=store.StableFingerprint(source);
        var before=Array.AsReadOnly(new[]{
            new RemoteSlotExpectation(0,sourceBinding,10,store.Fingerprint(source),sourceStable),
            new RemoteSlotExpectation(2,null,0,null)});
        var after=Array.AsReadOnly(new[]{
            new RemoteSlotExpectation(0,sourceBinding,10-quantity,store.Fingerprint(source),sourceStable),
            new RemoteSlotExpectation(2,outputBinding,quantity,null,sourceStable)});
        var auth=new HostInventoryAuthorization(
            HostInventoryAuthorization.TransactionIdOf(actor,requestId),requestId,
            HostRemoteTransactionOperations.Split,actor,before,after);
        return (auth,store,source);
    }

    [Fact]
    public void ClientSplitExecutorAppliesCanonicalSplitAndPreservesAttributes()
    {
        var (auth,store,source)=CreateSplitFixture();
        var outcome=HostRemoteSplitExecution.Execute(auth,2,store);
        Assert.True(outcome.Applied);
        Assert.False(outcome.Uncertain);
        Assert.NotNull(outcome.Result);
        // 实际核心：来源减量保留原实体，目标获得 Host 授权的新身份与独立实例。
        Assert.Equal(7,source.Stack);
        Assert.Equal(Binding("a"),store.Binding(source));
        var created=store.Slots[2]!;
        Assert.NotSame(source,created);
        Assert.Equal(3,created.Stack);
        Assert.Equal(Binding("new"),store.Binding(created));
        Assert.Equal(1,created.Quality);
        Assert.Equal("keep",created.ModData["extra"]);
        Assert.Equal(store.StableFingerprint(source),store.StableFingerprint(created));
        Assert.Equal(auth.After.Single(s=>s.Index==2).StableFingerprint,store.StableFingerprint(created));
        Assert.NotEqual(store.Fingerprint(source),store.Fingerprint(created));
        Assert.True(RemoteSlotExpectationRules.MatchesAfter(auth,outcome.Result));
        Assert.Equal(10,store.Slots.Where(s=>s!=null).Sum(s=>s!.Stack));
    }

    [Fact]
    public void ClientSplitExecutorRejectsMismatchOccupiedNonOwnerAndNonCanonical()
    {
        var (auth,store,_)=CreateSplitFixture();
        // 非所属玩家。
        var wrongActor=HostRemoteSplitExecution.Execute(auth,3,store);
        Assert.False(wrongActor.Applied);
        Assert.False(wrongActor.Uncertain);
        // 目标槽被占用。
        store.Slots[2]=new FakeItem{Kind="Object",Stack=1};
        var occupied=HostRemoteSplitExecution.Execute(auth,2,store);
        Assert.False(occupied.Applied);
        Assert.False(occupied.Uncertain);
        Assert.Equal(1,store.Slots[2]!.Stack);
        store.Slots[2]=null;
        // 前态指纹不一致。
        store.Slots[0]!.ModData["extra"]="changed";
        var drifted=HostRemoteSplitExecution.Execute(auth,2,store);
        Assert.False(drifted.Applied);
        Assert.False(drifted.Uncertain);
        Assert.Equal(10,store.Slots[0]!.Stack);
        // 非规范拆分（目标后态带指纹或数量不守恒）不执行。
        store.Slots[0]!.ModData["extra"]="keep";
        var source=store.Slots[0]!;
        string sourceStable=store.StableFingerprint(source);
        var before=auth.Before;
        var afterWrong=Array.AsReadOnly(new[]{
            new RemoteSlotExpectation(0,Binding("a"),7,store.Fingerprint(source),sourceStable),
            new RemoteSlotExpectation(2,Binding("new"),2,Fp("new-2"),sourceStable)});
        var nonCanonical=auth with {After=afterWrong};
        var rejected=HostRemoteSplitExecution.Execute(nonCanonical,2,store);
        Assert.False(rejected.Applied);
        Assert.False(rejected.Uncertain);
        Assert.Equal(10,store.Slots[0]!.Stack);
        Assert.Null(store.Slots[2]);
    }

    [Fact]
    public void ClientSplitExecutorCompensatesFirstWriteFailureAsNotExecuted()
    {
        var (auth,store,source)=CreateSplitFixture();
        store.OnWrite=(index,_)=>{
            if(index==2)throw new InvalidOperationException("simulated target failure");
            throw new InvalidOperationException("unexpected direct write");
        };
        // OnWrite 截断所有写入：来源变更在写入时抛出，需验证补偿成功才报告未执行。
        var outcome=HostRemoteSplitExecution.Execute(auth,2,store);
        Assert.False(outcome.Applied);
        Assert.False(outcome.Uncertain);
        Assert.Equal(10,store.Slots[0]!.Stack);
        Assert.Null(store.Slots[2]);
    }

    [Fact]
    public void ClientSplitExecutorReportsIndeterminateWhenCompensationCannotBeProven()
    {
        var (auth,store,source)=CreateSplitFixture();
        // 目标写入被原版路径替换为另一个实例（模拟合堆吞掉新身份），
        // 目标无法精确撤销且来源已减量，必须进入不确定而非虚报未执行。
        store.OnWrite=(index,item)=>{
            if(index==2)
            {
                store.Slots[2]=new FakeItem{Kind="Object",Stack=item?.Stack??0,
                    ModData=new(StringComparer.Ordinal){{"StardewGenetics.Host/material",Binding("intruder")}}};
            }
            else
            {
                store.Slots[index]=item;
            }
        };
        var outcome=HostRemoteSplitExecution.Execute(auth,2,store);
        Assert.False(outcome.Applied);
        Assert.True(outcome.Uncertain);
        Assert.Null(outcome.Result);
    }

    [Fact]
    public void ClientAndHostRejectCrossOperationRequestIdReuse()
    {
        using var chain=OpenSplitChain();
        string requestId=Guid.NewGuid().ToString("N");
        var splitRequest=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var authorization=SendSplitApplication(chain,requestId,splitRequest);
        Assert.Equal("authorization",authorization.Kind);
        var fieldRequest=new RemoteFieldRequest(HostRemoteFieldOperations.FounderRegister,0,"",1,
            Fp("field"),"",-1,-1,-1,"","");
        var storageRequest=new RemoteStorageRequest(HostRemoteStorageOperations.ConsumeFood,0,
            Binding("a"),10,Fp("a-0"),-1,"",0,"","farm",-1,-1,"",-1,"",0,"",1,"");
        Assert.True(fieldRequest.Valid());
        Assert.True(storageRequest.Valid());
        // 客机禁止不同业务操作复用同一 RequestId；同操作变更内容同样拒绝。
        Assert.Null(chain.Client.RequestField(requestId,fieldRequest));
        Assert.Null(chain.Client.RequestStorage(requestId,storageRequest));
        Assert.Null(chain.Client.RequestSplit(requestId,
            new RemoteSplitRequest(0,2,2,Binding("a"),10,Fp("a-0"))));
        Assert.Null(chain.Client.QueryField(requestId));
        Assert.Null(chain.Client.QueryStorage(requestId));
        Assert.NotNull(chain.Client.QuerySplit(requestId));
        // Host 同一事务身份已属于拆分操作：字段/存储查询与申请均拒绝，不产生新候选或授权。
        Assert.Equal(RemoteTransactionStatus.Rejected,chain.Coordinator.LookupManaged(2,requestId,
            HostRemoteFieldOperations.FounderRegister,fieldRequest.ContentHash()!,Now).Status);
        Assert.Equal(RemoteTransactionStatus.Rejected,chain.Coordinator.LookupManaged(2,requestId,
            HostRemoteStorageOperations.ConsumeFood,storageRequest.ContentHash()!,Now).Status);
        Assert.Equal(RemoteTransactionStatus.Authorized,
            chain.Coordinator.Lookup(2,requestId,splitRequest.ContentHash()!,Now).Status);
        Assert.Equal(0L,chain.F.Store.Read().Revision);
        Assert.Equal(0,chain.F.Executed);
    }

    [Fact]
    public void ResultOperationMismatchAndLateStatusesDoNotOverwriteConfirmedTerminalStates()
    {
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        using(var rejected=OpenSplitChain())
        {
            string requestId=Guid.NewGuid().ToString("N");
            var authorization=SendSplitApplication(rejected,requestId,request);
            var report=rejected.Client.Receive(authorization,true,Now)!;
            Assert.Equal(NetworkStatus.NotExecuted.ToString(),report.Status);
            var reply=Receive(rejected.Host,report);
            Assert.Equal(NetworkStatus.Rejected.ToString(),reply.Status);
            rejected.Client.Receive(reply,true,Now);
            Assert.Equal(NetworkStatus.Rejected,rejected.Client.SplitResult(requestId));
            // 迟到 Pending、异操作结果与已确认 Rejected 不覆盖原终态。
            var stalePending=reply with {Status=NetworkStatus.Pending.ToString()};
            rejected.Client.Receive(stalePending,true,Now);
            rejected.Client.Receive(reply with {Status=NetworkStatus.Authorized.ToString()},true,Now);
            rejected.Client.Receive(reply with
            {
                Operation=HostRemoteFieldOperations.FounderRegister,
                Status=NetworkStatus.Committed.ToString()
            },true,Now);
            Assert.Equal(NetworkStatus.Rejected,rejected.Client.SplitResult(requestId));
            // 合法的隔离升级仍可作用于已拒绝终态。
            var quarantine=reply with {Status=NetworkStatus.Quarantined.ToString()};
            rejected.Client.Receive(quarantine,true,Now);
            Assert.Equal(NetworkStatus.Quarantined,rejected.Client.SplitResult(requestId));
            rejected.Client.Receive(stalePending,true,Now);
            Assert.Equal(NetworkStatus.Quarantined,rejected.Client.SplitResult(requestId));
        }
        using(var committed=OpenSplitChain(clientFactory:f=>
            new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,f.Execute)))
        {
            string requestId=Guid.NewGuid().ToString("N");
            var authorization=SendSplitApplication(committed,requestId,request);
            var report=committed.Client.Receive(authorization,true,Now)!;
            Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
            var reply=Receive(committed.Host,report);
            Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
            committed.Client.Receive(reply,true,Now);
            Assert.Equal(NetworkStatus.Committed,committed.Client.SplitResult(requestId));
            foreach(var stale in new[]{
                reply with {Status=NetworkStatus.Pending.ToString()},
                reply with {Status=NetworkStatus.Rejected.ToString()},
                reply with {Status=NetworkStatus.Quarantined.ToString()},
                reply with {Operation=HostRemoteFieldOperations.FounderRegister,
                    Status=NetworkStatus.Rejected.ToString()}})
            {
                committed.Client.Receive(stale,true,Now);
                Assert.Equal(NetworkStatus.Committed,committed.Client.SplitResult(requestId));
            }
            // 迟到重复授权不重新执行，只复用既有确认报告。
            var duplicateReplay=committed.Client.Receive(authorization,true,Now);
            Assert.NotNull(duplicateReplay);
            Assert.Equal(NetworkStatus.Executed.ToString(),duplicateReplay!.Status);
            Assert.Equal(1,committed.F.Executed);
            Assert.Equal(1L,committed.F.Store.Read().Revision);
        }
    }

    [Fact]
    public void ExpiredLeaseDoesNotReadOrPushAuthorizedView()
    {
        var view=new RemoteInventoryView(0,1,1,Array.Empty<RemoteMaterialView>());
        int observes=0;
        var host=new HostNetworkSession(Handshake,observe:actor=>{observes++;return view;});
        Connect(host,2);
        host.MarkViewDirty(2);
        var outbox=new List<NetworkPacket>();
        host.Drain(Now+HostNetworkSession.LeaseMs,true,_=>true,(_,p)=>outbox.Add(p));
        Assert.Equal(0,observes);
        Assert.Empty(outbox);
        host.Drain(Now+HostNetworkSession.LeaseMs+1000,true,_=>true,(_,p)=>outbox.Add(p));
        Assert.Equal(0,observes);
        Assert.Empty(outbox);
    }

    [Fact]
    public void SavingBoundaryClearsPushedViewCacheAndRequiresFreshSnapshot()
    {
        var view=new RemoteInventoryView(0,1,1,Array.Empty<RemoteMaterialView>());
        int observes=0;
        var host=new HostNetworkSession(Handshake,observe:actor=>{observes++;return view;});
        Connect(host,2);
        host.MarkViewDirty(2);
        var outbox=new List<NetworkPacket>();
        host.Drain(Now,true,_=>true,(_,p)=>outbox.Add(p));
        Assert.Equal(1,observes);
        var first=Assert.Single(outbox);
        Assert.Equal("view",first.Kind);
        // 保存挂起清空连接视图与待推送状态；保存门禁及暂停后的旧连接均不读取/不发送。
        host.Suspend();
        host.MarkViewDirty(2);
        host.Drain(Now,false,_=>true,(_,p)=>outbox.Add(p));
        host.Drain(Now,true,_=>true,(_,p)=>outbox.Add(p));
        Assert.Equal(1,observes);
        Assert.Single(outbox);
        // 正常保存恢复后重新认证属于新连接代际：旧 LastView 不迁移，重新建立完整快照。
        outbox.Clear();
        Connect(host,2,Now+1000);
        host.MarkViewDirty(2);
        host.Drain(Now+1000,true,_=>true,(_,p)=>outbox.Add(p));
        Assert.Equal(2,observes);
        var second=Assert.Single(outbox);
        Assert.Equal("view",second.Kind);
        Assert.NotNull(RemoteInventoryView.Decode(second.Payload));
        Assert.Null(RemoteInventoryDelta.Decode(second.Payload));
    }

    [Fact]
    public void TerminalTransactionResultMarksViewDirtyAndPushesReadOnlyView()
    {
        var view=new RemoteInventoryView(0,1,1,Array.Empty<RemoteMaterialView>());
        int observes=0;
        var host=new HostNetworkSession(Handshake,
            observe:actor=>{observes++;return view;},
            split:(sender,p)=>p.Reply("result",NetworkStatus.Rejected) with {Payload=""});
        var ready=Connect(host,2);
        string requestId=Guid.NewGuid().ToString("N");
        var request=ready with
        {
            Kind="request",Status="",RequestId=requestId,
            Operation=HostRemoteTransactionOperations.Split,
            Payload=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0")).Encode()!
        };
        Assert.Null(Receive(host,request));
        var outbox=new List<NetworkPacket>();
        host.Drain(Now,true,_=>true,(_,p)=>outbox.Add(p));
        Assert.Equal(2,outbox.Count);
        Assert.Equal(NetworkStatus.Rejected.ToString(),outbox[0].Status);
        var push=Assert.Single(outbox,p=>p.Kind=="view");
        Assert.Equal("",push.RequestId);
        Assert.Equal(NetworkStatus.Observed.ToString(),push.Status);
        Assert.True(HostNetworkWire.TryDecode(HostNetworkWire.Encode(push),out var decoded,true));
        Assert.NotNull(RemoteInventoryView.Decode(decoded!.Payload));
        Assert.Equal(1,observes);
    }

    [Fact]
    public void SavingSuspensionClearsQueuedBusinessRequestWithoutAuthorization()
    {
        int splitCalls=0;
        var host=new HostNetworkSession(Handshake,
            split:(sender,p)=>{splitCalls++;return p.Reply("result",NetworkStatus.Rejected) with {Payload=""};});
        var ready=Connect(host,2);
        string requestId=Guid.NewGuid().ToString("N");
        var request=ready with
        {
            Kind="request",Status="",RequestId=requestId,
            Operation=HostRemoteTransactionOperations.Split,
            Payload=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0")).Encode()!
        };
        Assert.Null(Receive(host,request));
        Assert.Equal(1,host.QueueCount);
        host.Suspend();
        Assert.Equal(0,host.QueueCount);
        var replies=new List<NetworkPacket>();
        host.Drain(Now,true,_=>true,(_,p)=>replies.Add(p));
        Assert.Empty(replies);
        Assert.Equal(0,splitCalls);
        var late=Receive(host,request);
        Assert.Equal(NetworkStatus.SessionMismatch.ToString(),late.Status);
        Assert.Equal(0,splitCalls);
    }

    [Fact]
    public void RetransmissionRespectsRateLimitAndRetainsUnconfirmedEvidence()
    {
        const int total=14;
        const int perWindow=HostNetworkSession.MaxPerSecond/2;
        var f=new Fixture();
        int executed=0;
        var host=new HostNetworkSession(Handshake);
        var client=new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,
            (authorization,_)=>{
                executed++;
                var result=authorization.After.Select(slot=>slot.Quantity>0&&slot.Fingerprint==null
                    ?slot with {Fingerprint=Fp("new-"+slot.Index.ToString(
                        System.Globalization.CultureInfo.InvariantCulture))}:slot).ToArray();
                return RemoteExecutionOutcome.Executed(result);
            });
        var challenge=Receive(host,client.Tick(Now)!);
        var ready=Receive(host,client.Receive(challenge,true,Now)!);
        Assert.Null(Receive(host,client.Receive(ready,true,Now)!));
        for(int i=0;i<total;i++)
        {
            string requestId=Guid.NewGuid().ToString("N");
            var before=Array.AsReadOnly(new[]{
                new RemoteSlotExpectation(0,Binding("a"),10,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,null,0,null)
            });
            var after=Array.AsReadOnly(new[]{
                new RemoteSlotExpectation(0,Binding("a"),9,Fp("a-0"),Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("out-"+i.ToString(
                    System.Globalization.CultureInfo.InvariantCulture)),1,null,Fp("a-0"))
            });
            var authorization=new HostInventoryAuthorization(
                HostInventoryAuthorization.TransactionIdOf(2,requestId),requestId,
                HostRemoteTransactionOperations.Split,2,before,after);
            Assert.True(authorization.Valid());
            var authPacket=host.Authorize(2,authorization)!;
            var report=client.Receive(authPacket,true,Now)!;
            Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        }
        Assert.Equal(total,executed);
        // 重连后自动准备重传全部未确认证据；超过传输限额的部分保留在队列中等待下一窗口。
        host.Disconnect(2);
        long reconnect=Now+20000;
        var nextChallenge=Receive(host,client.Tick(reconnect)!,now:reconnect);
        var nextReady=Receive(host,client.Receive(nextChallenge,true,reconnect)!,now:reconnect);
        var probe=client.Receive(nextReady,true,reconnect)!;
        Assert.Equal(HostNetworkWire.Probe,probe.Operation);
        var seen=new HashSet<string>(StringComparer.Ordinal);
        long now=reconnect;
        while(seen.Count<total)
        {
            int sent=0;
            while(client.NextRetransmission(now) is { } report)
            {
                Assert.Equal(nextReady.Session,report.Session);
                Assert.Equal(nextReady.Connection,report.Connection);
                Assert.True(seen.Add(report.RequestId));
                sent++;
                Assert.True(sent<=perWindow);
            }
            Assert.Null(client.NextRetransmission(now));
            if(seen.Count<total)Assert.Equal(perWindow,sent);
            now+=1000;
        }
        Assert.Equal(total,seen.Count);
        Assert.Equal(total,executed);
    }

    [Fact]
    public void QueryTimeoutDoesNotRejectAuthorizedTransactionOrConfirmExecutionEvidence()
    {
        using var chain=OpenSplitChain(clientFactory:f=>
            new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,f.Execute));
        string requestId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var auth=SendSplitApplication(chain,requestId,request);
        Assert.Equal("authorization",auth.Kind);
        var transactionId=HostInventoryAuthorization.Decode(auth.Payload)!.TransactionId;
        var report=chain.Client.Receive(auth,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        Assert.Equal(1,chain.F.Executed);
        var query=chain.Client.QuerySplit(requestId)!;
        Assert.Null(Receive(chain.Host,query,now:Now));
        chain.Outbox.Clear();
        long timedOutAt=Now+HostNetworkSession.QueueMs;
        chain.Host.Drain(timedOutAt,true,true,_=>true,(_,p)=>chain.Outbox.Add(p));
        var timeout=Assert.Single(chain.Outbox);
        Assert.Equal("result",timeout.Kind);
        Assert.Equal(NetworkStatus.Unavailable.ToString(),timeout.Status);
        chain.Outbox.Clear();
        chain.Client.Receive(timeout,true,timedOutAt);
        Assert.Equal(NetworkStatus.Authorized,chain.Client.SplitResult(requestId));
        Assert.Equal(RemoteTransactionStatus.Authorized,chain.Coordinator.StatusOf(transactionId));
        Assert.Equal(0L,chain.F.Store.Read().Revision);
        // 查询超时未确认执行证据；重新连接后仍重传原报告并最终提交。
        ReconnectSplitClient(chain,Now+40000);
        var retransmit=chain.Client.NextRetransmission(Now+40000)!;
        Assert.Equal(report.Status,retransmit.Status);
        Assert.Equal(report.RequestId,retransmit.RequestId);
        var reply=Receive(chain.Host,retransmit,now:Now+40000);
        Assert.Equal(NetworkStatus.Committed.ToString(),reply.Status);
        Assert.Equal(1L,chain.F.Store.Read().Revision);
        // 迟到合法结果仍可查询收敛。
        var converged=SendSplitQuery(chain,requestId,now:Now+40000,authorizeReady:true);
        Assert.Equal(NetworkStatus.Committed.ToString(),converged.Status);
        chain.Client.Receive(converged,true,Now+40000);
        Assert.Equal(NetworkStatus.Committed,chain.Client.SplitResult(requestId));
    }

    [Fact]
    public void QueryTimeoutDoesNotRejectPendingTransactionOrClearLedger()
    {
        using var chain=OpenSplitChain();
        string requestId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var auth=SendSplitApplication(chain,requestId,request);
        var transactionId=HostInventoryAuthorization.Decode(auth.Payload)!.TransactionId;
        chain.Coordinator.Expire(Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            chain.Coordinator.StatusOf(transactionId));
        Assert.Null(Receive(chain.Host,chain.Client.QuerySplit(requestId)!,now:Now));
        chain.Outbox.Clear();
        chain.Host.Drain(Now+HostNetworkSession.QueueMs,true,true,_=>true,
            (_,p)=>chain.Outbox.Add(p));
        var timeout=Assert.Single(chain.Outbox);
        Assert.Equal(NetworkStatus.Unavailable.ToString(),timeout.Status);
        chain.Client.Receive(timeout,true,Now+HostNetworkSession.QueueMs);
        Assert.NotEqual(NetworkStatus.Rejected,chain.Client.SplitResult(requestId));
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            chain.Coordinator.StatusOf(transactionId));
        Assert.True(chain.Coordinator.HasUnresolvedTransaction);
        Assert.Equal(0L,chain.F.Store.Read().Revision);
    }

    [Fact]
    public void ExternalQueryDoesNotOverwriteOriginalRequestOperationOrPolluteClientState()
    {
        using var chain=OpenSplitChain(clientFactory:f=>
            new HostNetworkClient(Handshake,2,true,f.ReadClientSlots,f.Execute));
        string requestId=Guid.NewGuid().ToString("N");
        var request=new RemoteSplitRequest(0,2,3,Binding("a"),10,Fp("a-0"));
        var auth=SendSplitApplication(chain,requestId,request);
        Assert.Equal("authorization",auth.Kind);
        var transactionId=HostInventoryAuthorization.Decode(auth.Payload)!.TransactionId;
        var report=chain.Client.Receive(auth,true,Now)!;
        Assert.Equal(NetworkStatus.Executed.ToString(),report.Status);
        // 同 RequestId 跨操作只读查询不得覆盖原请求操作或确认执行证据。
        var fieldRequest=new RemoteFieldRequest(HostRemoteFieldOperations.FounderRegister,0,"",1,
            Fp("field"),"",-1,-1,-1,"","");
        Assert.True(fieldRequest.Valid());
        var crossQuery=chain.Client.QuerySplit(requestId)! with
        {
            Operation=HostRemoteFieldOperations.FounderRegister,Payload=fieldRequest.Encode()!
        };
        Assert.True(HostNetworkWire.TryDecode(HostNetworkWire.Encode(crossQuery),out var decoded,true));
        Assert.Null(Receive(chain.Host,decoded!,now:Now));
        chain.Outbox.Clear();
        chain.Host.Drain(Now,true,true,_=>true,(_,p)=>chain.Outbox.Add(p));
        var crossReply=Assert.Single(chain.Outbox);
        Assert.Equal(NetworkStatus.Unavailable.ToString(),crossReply.Status);
        chain.Outbox.Clear();
        chain.Client.Receive(crossReply,true,Now);
        Assert.Equal(NetworkStatus.Authorized,chain.Client.SplitResult(requestId));
        // 原请求记录仍保持 Split 操作与摘要，重复 Split 请求仍按历史查询返回最新状态。
        var duplicate=chain.Client.RequestSplit(requestId,request)!;
        Assert.Equal(HostRemoteTransactionOperations.Split,duplicate.Operation);
        Assert.Null(Receive(chain.Host,duplicate,now:Now));
        chain.Host.Drain(Now,true,true,_=>true,(_,p)=>chain.Outbox.Add(p));
        var duplicateReply=Assert.Single(chain.Outbox);
        Assert.Equal("result",duplicateReply.Kind);
        Assert.Equal(NetworkStatus.Pending.ToString(),duplicateReply.Status);
        Assert.Equal(RemoteTransactionStatus.Authorized,chain.Coordinator.StatusOf(transactionId));
        Assert.Equal(1,chain.F.Executed);
        Assert.Equal(0L,chain.F.Store.Read().Revision);
    }
}
