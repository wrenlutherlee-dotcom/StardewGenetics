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
        internal IReadOnlyList<RemoteSlotExpectation> ReadSlots()
            =>Enumerable.Range(0,RemoteInventoryView.MaxSlots).Select(i=>
                RemoteSlots.TryGetValue(i,out var s)?s:new(i,null,0,null)).ToArray();
        internal HostRemoteTransactionCoordinator Coordinator()
            =>new(Store,Restore,Adapter,SaveId,_=>{ObserveCount++;return ObservationUnavailable?null:ReadSlots();},
                Find,()=>Quarantined++,canOperate:()=>GateOpen);
        internal (PreparedTransaction Core,GeneticInventorySnapshot Baseline,GeneticInventoryPlan Plan,string RequestId)
            PrepareSplit(int quantity=3,string outputId="new",int targetIndex=2)
        {
            var requestId=Guid.NewGuid().ToString("N");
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
        internal IReadOnlyList<RemoteSlotExpectation> ReadClientSlots(IReadOnlyList<int> indices)
            =>indices.Select(i=>RemoteSlots.TryGetValue(i,out var s)?s:new(i,null,0,null)).ToArray();
        // 受控执行适配器：仅核对前态后应用授权后态；不判定任何遗传结果。
        internal IReadOnlyList<RemoteSlotExpectation> Execute(HostInventoryAuthorization auth,
            IReadOnlyList<RemoteSlotExpectation> observed)
        {
            Executed++;
            if(!observed.SequenceEqual(auth.Before))return null!;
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
            return result.ToArray();
        }
    }

    private static NetworkPacket Receive(HostNetworkSession host,NetworkPacket p,long? sender=null,long now=Now)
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

    private static NetworkPacket? ExecuteReport(Fixture f,HostRemoteTransactionCoordinator coordinator,
        long sender,NetworkPacket p)
    {
        var evidence=RemoteExecutionEvidence.Decode(p.Payload)!;
        var status=coordinator.ReportEvidence(sender,p.RequestId,evidence,Now);
        if(status is RemoteTransactionStatus.Executed or RemoteTransactionStatus.PendingConfirmation)
            status=coordinator.Verify(evidence.TransactionId,Now);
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
        // 相同执行结果重放复用回执，不再次提交；冲突载荷拒绝。
        Assert.Equal(reply.Status,Receive(host,first).Status);
        var conflicting=first with {Payload=new RemoteExecutionEvidence(
            HostInventoryAuthorization.TransactionIdOf(2,requestId),first.Operation,2,true,
            authorization.Before,
            new[]{new RemoteSlotExpectation(0,Binding("a"),9,Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),4,Fp("new-2"))}).Encode()!};
        Assert.Equal(NetworkStatus.Conflict.ToString(),Receive(host,conflicting).Status);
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
            new[]{new RemoteSlotExpectation(0,Binding("a"),9,Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"))},
            new[]{new RemoteSlotExpectation(0,Binding("b"),7,Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"))}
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
            authorization.Before,new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"))});
        // 客机执行成功：仅记录执行证据，尚未验证、未提交。
        Assert.Equal(RemoteTransactionStatus.Executed,
            coordinator.ReportEvidence(2,requestId,evidence,Now));
        Assert.Equal(0L,f.Store.Read().Revision);
        f.RemoteSlots[0]=new(0,Binding("a"),7,Fp("a-0"));
        f.RemoteSlots[2]=new(2,Binding("new"),3,Fp("new-2"));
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
        // 观察恢复但执行证据缺失：旧前态不能证明未执行，同步宽限内保持待确认，仍不执行。
        f.ObservationUnavailable=false;
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,coordinator.Reconcile(2,Now));
        Assert.Equal(0,f.Executed);
        Assert.Equal(0L,f.Store.Read().Revision);
        // 超过宽限仍观察前态：安全拒绝，仍不执行。
        long settled=Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+
            HostRemoteTransactionCoordinator.SyncGraceMs+1;
        Assert.Equal(RemoteTransactionStatus.Rejected,coordinator.Reconcile(2,settled));
        Assert.Equal(0,f.Executed);
        Assert.Equal(0L,f.Store.Read().Revision);
        // 已执行但断线且结果丢失：待确认后经观察提交，不重新执行。
        var (secondCore,secondBaseline,secondPlan,secondRequest)=f.PrepareSplit(targetIndex:1,outputId:"new2");
        var second=coordinator.Issue(2,secondRequest,secondCore,secondBaseline,secondPlan,f.Observations(),Now)!;
        var (host,client)=ConnectClient(f,coordinator);
        Assert.NotNull(client.Receive(host.Authorize(2,second)!,true,Now));
        Assert.Equal(1,f.Executed);
        coordinator.MarkDisconnected(2);
        Assert.Equal(RemoteTransactionStatus.Committed,coordinator.Reconcile(2,Now));
        Assert.Equal(1,f.Executed);
        Assert.Equal(1L,f.Store.Read().Revision);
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
    public void MissingExecutionEvidenceWithPreStateStaysPendingWithinSyncGrace()
    {
        var f=new Fixture();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var coordinator=f.Coordinator();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        // 执行证据缺失（结果丢失/断线）：仅凭旧前态不能证明未执行，同步宽限内保持待确认。
        coordinator.Expire(Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1);
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,
            coordinator.Reconcile(2,Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+1));
        Assert.Equal(0L,f.Store.Read().Revision);
        // 超过宽限仍观察前态：未执行得到证明，安全拒绝。
        long settled=Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+
            HostRemoteTransactionCoordinator.SyncGraceMs+1;
        Assert.Equal(RemoteTransactionStatus.Rejected,coordinator.Reconcile(2,settled));
        Assert.Equal(0L,f.Store.Read().Revision);
        Assert.Equal(0,f.Quarantined);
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
        long settled=Now+HostRemoteTransactionCoordinator.DefaultLeaseMs+
            HostRemoteTransactionCoordinator.SyncGraceMs+1;
        Assert.Equal(RemoteTransactionStatus.PendingConfirmation,coordinator.Reconcile(2,settled));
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
            authorization.Before,new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"))});
        f.RemoteSlots[0]=new(0,Binding("a"),7,Fp("a-0"));
        f.RemoteSlots[2]=new(2,Binding("new"),3,Fp("new-2"));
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
    public void LedgerCapacityCountsOpenTransactionsOnly()
    {
        var f=new Fixture();
        var coordinator=f.Coordinator();
        var issued=new List<(HostInventoryAuthorization Auth,string RequestId)>();
        for(int i=0;i<HostRemoteTransactionCoordinator.MaxPending;i++)
        {
            var (core,baseline,plan,requestId)=f.PrepareSplit();
            var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now);
            Assert.NotNull(authorization);
            issued.Add((authorization!,requestId));
        }
        // 未完成事务容量耗尽时拒绝新签发。
        {
            var (core,baseline,plan,requestId)=f.PrepareSplit();
            Assert.Null(coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now));
        }
        // 全部明确拒绝（客机报告未执行且观察前态未变）后释放容量。
        foreach(var (authorization,requestId) in issued)
        {
            var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,false,
                authorization.Before,null);
            Assert.Equal(RemoteTransactionStatus.Rejected,
                coordinator.ReportEvidence(2,requestId,evidence,Now));
        }
        Assert.Equal(0L,f.Store.Read().Revision);
        // 终态记录不占容量：可以继续签发。
        var (nextCore,nextBaseline,nextPlan,nextRequest)=f.PrepareSplit();
        Assert.NotNull(coordinator.Issue(2,nextRequest,nextCore,nextBaseline,nextPlan,f.Observations(),Now));
        // 已裁剪的拒绝记录重放保持拒绝。
        var first=issued[0];
        var replay=new RemoteExecutionEvidence(first.Auth.TransactionId,first.Auth.Operation,2,false,
            first.Auth.Before,null);
        Assert.Equal(RemoteTransactionStatus.Rejected,
            coordinator.ReportEvidence(2,first.RequestId,replay,Now));
    }

    [Fact]
    public void TrimmedCommittedEntryReplaysAsCommittedViaReceipt()
    {
        var f=new Fixture();
        var coordinator=f.Coordinator();
        var (core,baseline,plan,requestId)=f.PrepareSplit();
        var authorization=coordinator.Issue(2,requestId,core,baseline,plan,f.Observations(),Now)!;
        var evidence=new RemoteExecutionEvidence(authorization.TransactionId,authorization.Operation,2,true,
            authorization.Before,new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"))});
        Assert.Equal(RemoteTransactionStatus.Executed,coordinator.ReportEvidence(2,requestId,evidence,Now));
        f.RemoteSlots[0]=new(0,Binding("a"),7,Fp("a-0"));
        f.RemoteSlots[2]=new(2,Binding("new"),3,Fp("new-2"));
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
            authorization.Before,new[]{new RemoteSlotExpectation(0,Binding("a"),7,Fp("a-0")),
                new RemoteSlotExpectation(2,Binding("new"),3,Fp("new-2"))});
        Assert.Equal(RemoteTransactionStatus.Executed,coordinator.ReportEvidence(2,requestId,evidence,Now));
        f.RemoteSlots[0]=new(0,Binding("a"),7,Fp("a-0"));
        f.RemoteSlots[2]=new(2,Binding("new"),3,Fp("new-2"));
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
}
