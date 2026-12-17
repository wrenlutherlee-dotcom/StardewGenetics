using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>Host 处理规范拆分意图后的裁决结果；授权身份、Core 候选与新输出身份均由 Host 生成。</summary>
internal sealed record HostSplitRequestOutcome(RemoteTransactionStatus Status,
    HostInventoryAuthorization? Authorization=null);

/// <summary>
/// Host 侧最小拆分请求处理链：校验客机意图与当前真实观察，生成 Core 候选与规范授权，
/// 对既有请求只返回已有授权或裁决状态，不重复执行或重新签发不确定事务。
/// </summary>
internal sealed class HostRemoteSplitService
{
    private readonly GeneticsCore core;
    private readonly ICoreTransactionStore store;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private readonly Func<string,TrackedMaterial?> find;
    private readonly Func<long,IReadOnlyList<RemoteSlotExpectation>?> observeSlots;
    private readonly string adapterId;
    private readonly string saveId;
    private readonly Func<GeneticTime> time;
    private readonly HostRemoteTransactionCoordinator coordinator;

    internal HostRemoteSplitService(GeneticsCore core,ICoreTransactionStore store,
        Func<CoreSaveSnapshot,CoreSaveState?> restore,Func<string,TrackedMaterial?> find,
        Func<long,IReadOnlyList<RemoteSlotExpectation>?> observeSlots,string adapterId,string saveId,
        Func<GeneticTime> time,HostRemoteTransactionCoordinator coordinator)
    {
        this.core=core??throw new ArgumentNullException(nameof(core));
        this.store=store??throw new ArgumentNullException(nameof(store));
        this.restore=restore??throw new ArgumentNullException(nameof(restore));
        this.find=find??throw new ArgumentNullException(nameof(find));
        this.observeSlots=observeSlots??throw new ArgumentNullException(nameof(observeSlots));
        this.adapterId=adapterId??throw new ArgumentNullException(nameof(adapterId));
        this.saveId=saveId??throw new ArgumentNullException(nameof(saveId));
        this.time=time??throw new ArgumentNullException(nameof(time));
        this.coordinator=coordinator??throw new ArgumentNullException(nameof(coordinator));
    }

    /// <summary>Host 生成的新拆分材料身份；只由存档及请求事务身份确定性派生，不接受客机指定。</summary>
    internal static string OutputIdFor(string saveId,string transactionId)
    {
        var bytes=SHA256.HashData(Encoding.UTF8.GetBytes(saveId+"\n"+transactionId));
        return "remote.split:"+Convert.ToHexString(bytes).ToLowerInvariant();
    }

    internal HostSplitRequestOutcome Handle(long actor,string requestId,RemoteSplitRequest? request,long now,
        bool queryOnly=false)
    {
        if(actor<=0||!HostNetworkWire.Token(requestId)||request==null||!request.Valid())
            return new(RemoteTransactionStatus.Rejected);
        string? requestHash=request.ContentHash();
        if(requestHash==null)return new(RemoteTransactionStatus.Rejected);
        var lookup=coordinator.Lookup(actor,requestId,requestHash,now);
        if(lookup.Status is { } existing)
        {
            if(queryOnly)
            {
                // 历史查询只返回可与当前行动者/请求摘要安全关联的真实裁决状态；
                // 不返回已有授权，不触发 Verify/Core 提交，也不推断请求仍可执行。
                var status=existing is RemoteTransactionStatus.Authorized
                    or RemoteTransactionStatus.Executed or RemoteTransactionStatus.PendingConfirmation
                    ?RemoteTransactionStatus.PendingConfirmation:existing;
                return new(status);
            }
            if(existing==RemoteTransactionStatus.Authorized&&lookup.Authorization!=null)
            {
                if(!RemoteSplitPlanRules.TryParse(lookup.Authorization,out var existingPlan)||
                    existingPlan==null||!RemoteSplitPlanRules.MatchesRequest(existingPlan,request))
                    return new(RemoteTransactionStatus.Rejected);
                return new(existing,lookup.Authorization);
            }
            if(existing is RemoteTransactionStatus.Executed or RemoteTransactionStatus.PendingConfirmation)
            {
                var verified=coordinator.Verify(
                    HostInventoryAuthorization.TransactionIdOf(actor,requestId),now);
                return new(verified);
            }
            return new(existing);
        }
        // 查询未命中：仅拒绝，不进入观察、Core 候选准备、材料身份派生或授权签发。
        if(queryOnly)return new(RemoteTransactionStatus.Rejected);
        if(!core.RulesFrozen||string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint))
            return new(RemoteTransactionStatus.Rejected);
        var raw=observeSlots(actor);
        if(raw==null||raw.Count is <1 or >RemoteInventoryView.MaxSlots)
            return new(RemoteTransactionStatus.Rejected);
        var byIndex=new Dictionary<int,RemoteSlotExpectation>();
        foreach(var slot in raw)
        {
            if(slot==null||!slot.Valid(requireFingerprint:true,allowUnbound:true)||
                !byIndex.TryAdd(slot.Index,slot))return new(RemoteTransactionStatus.Rejected);
        }
        if(!byIndex.TryGetValue(request.SourceIndex,out var sourceSlot)||
            !byIndex.TryGetValue(request.TargetIndex,out var targetSlot)||
            sourceSlot.Binding!=request.ExpectedSourceBinding||
            sourceSlot.Quantity!=request.ExpectedSourceQuantity||
            sourceSlot.Fingerprint!=request.ExpectedSourceFingerprint||
            !RemoteSlotExpectation.IsFingerprint(sourceSlot.StableFingerprint)||
            targetSlot.Quantity!=0||targetSlot.Binding!=null||targetSlot.Fingerprint!=null||
            targetSlot.StableFingerprint!=null)
            return new(RemoteTransactionStatus.Rejected);
        var snapshot=store.Read();
        if(snapshot.SaveId!=saveId||restore(snapshot)==null)
            return new(RemoteTransactionStatus.Rejected);
        string container=HostRemoteInventoryObservation.ContainerId(actor);
        var observations=raw.Where(slot=>slot.Quantity>0&&slot.Binding!=null)
            .Select(slot=>new ObservedInventorySlot(
                new(adapterId,container,slot.Index.ToString(CultureInfo.InvariantCulture)),
                slot.Binding,slot.Quantity,PhysicalFingerprint:slot.Fingerprint)).ToArray();
        var baseline=InventoryScan.Scan(adapterId,snapshot.Revision,saveId,observations,find).Snapshot;
        if(baseline==null)return new(RemoteTransactionStatus.Rejected);
        var source=new InventoryAddress(adapterId,container,
            request.SourceIndex.ToString(CultureInfo.InvariantCulture));
        var target=new InventoryAddress(adapterId,container,
            request.TargetIndex.ToString(CultureInfo.InvariantCulture));
        if(!baseline.Slots.Any(slot=>slot.Address==source))
            return new(RemoteTransactionStatus.Rejected);
        var id=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        var splitTime=time();
        if(splitTime==null)return new(RemoteTransactionStatus.Rejected);
        var intent=new BatchJointPreparation(store,restore,core.Merge).Prepare(id,
            core.EffectiveRuleFingerprint!,snapshot.Revision,baseline,source,target,
            OutputIdFor(saveId,id),splitTime,request.Quantity,RemoteSlotExpectation.MaxStack);
        if(intent==null)return new(RemoteTransactionStatus.Rejected);
        var authorization=coordinator.Issue(actor,requestId,intent.Core,baseline,intent.Inventory,
            observations,now,requestHash,raw);
        return authorization==null?new(RemoteTransactionStatus.Rejected):
            new(RemoteTransactionStatus.Authorized,authorization);
    }

    /// <summary>传输回调：解析严格规范请求并返回授权封包或裁决结果；查询封包只做历史状态查询。</summary>
    internal NetworkPacket? HandlePacket(long actor,NetworkPacket? packet,long now)
    {
        if(packet==null||(packet.Kind!="request"&&packet.Kind!="query")||
            packet.Operation!=HostRemoteTransactionOperations.Split||packet.Status!=""||
            !HostNetworkWire.Token(packet.RequestId)||
            RemoteSplitRequest.Decode(packet.Payload) is not { } request)return null;
        return ToPacket(packet,Handle(actor,packet.RequestId,request,now,queryOnly:packet.Kind=="query"));
    }

    internal static NetworkPacket? ToPacket(NetworkPacket? request,HostSplitRequestOutcome? outcome)
    {
        if(request==null||outcome==null)return null;
        if(outcome.Status==RemoteTransactionStatus.Authorized&&outcome.Authorization!=null&&
            request.Kind!="query")
        {
            string? payload=outcome.Authorization.Encode();
            if(payload==null)return request.Reply("result",NetworkStatus.Unavailable) with {Payload=""};
            return request with
            {
                Kind="authorization",
                Status=NetworkStatus.Authorized.ToString(),
                Operation=HostRemoteTransactionOperations.Split,
                Payload=payload
            };
        }
        var status=outcome.Status switch
        {
            RemoteTransactionStatus.Committed=>NetworkStatus.Committed,
            RemoteTransactionStatus.Rejected=>NetworkStatus.Rejected,
            RemoteTransactionStatus.PendingConfirmation=>NetworkStatus.Pending,
            RemoteTransactionStatus.Quarantined=>NetworkStatus.Quarantined,
            RemoteTransactionStatus.Authorized=>NetworkStatus.Pending,
            _=>NetworkStatus.Unavailable
        };
        return request.Reply("result",status) with {Payload=""};
    }
}
