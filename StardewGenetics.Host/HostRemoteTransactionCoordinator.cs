using System.Globalization;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>远端库存协同事务状态；客机执行、Host 验证与最终提交分别记录，不互相替代。</summary>
internal enum RemoteTransactionStatus { Authorized, Executed, Committed, Rejected, PendingConfirmation, Quarantined }

/// <summary>
/// Host 权威的远端库存事务裁决器：签发受控授权、接收客机执行证据、独立观察验证后才提交 Core，
/// 并复用既有事务去重、补偿隔离与观察边界。无法确认实际执行结果时不盲目重试或补偿，
/// 进入待确认或隔离状态；不构成通用分布式事务系统。
/// </summary>
internal sealed class HostRemoteTransactionCoordinator
{
    internal const int MaxPending=64;
    internal const long DefaultLeaseMs=30000;
    private readonly ICoreTransactionStore store;
    private readonly CoreTransactions transactions;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private readonly string adapterId;
    private readonly string saveId;
    private readonly Func<long,IReadOnlyList<RemoteSlotExpectation>?> observeSlots;
    private readonly Func<string,TrackedMaterial?> find;
    private readonly Action quarantine;
    private readonly long leaseMs;
    private readonly Dictionary<string,Entry> ledger=new(StringComparer.Ordinal);

    private sealed class Entry
    {
        internal HostInventoryAuthorization Authorization=null!;
        internal PreparedTransaction? Core;
        internal RemoteTransactionStatus Status=RemoteTransactionStatus.Authorized;
        internal RemoteExecutionEvidence? Evidence;
        internal TransactionReceipt? Receipt;
        internal long ExpiresAt;
    }

    /// <param name="observeSlots">Host 对目标玩家当前背包的原始槽位观察（绑定/数量/指纹，
    /// 不做生命周期解析，因为新拆分材料在 Core 提交前尚不存在）；返回 null 表示无法观察。</param>
    internal HostRemoteTransactionCoordinator(ICoreTransactionStore store,
        Func<CoreSaveSnapshot,CoreSaveState?> restore,string adapterId,string saveId,
        Func<long,IReadOnlyList<RemoteSlotExpectation>?> observeSlots,
        Func<string,TrackedMaterial?> find,Action quarantine,long leaseMs=DefaultLeaseMs)
    {
        this.store=store??throw new ArgumentNullException(nameof(store));
        this.restore=restore??throw new ArgumentNullException(nameof(restore));
        this.adapterId=adapterId??throw new ArgumentNullException(nameof(adapterId));
        this.saveId=saveId??throw new ArgumentNullException(nameof(saveId));
        this.observeSlots=observeSlots??throw new ArgumentNullException(nameof(observeSlots));
        this.find=find??throw new ArgumentNullException(nameof(find));
        this.quarantine=quarantine??throw new ArgumentNullException(nameof(quarantine));
        if(leaseMs<=0)throw new ArgumentOutOfRangeException(nameof(leaseMs));
        this.leaseMs=leaseMs;
        transactions=new(store,restore);
    }

    /// <summary>
    /// 为所属客机签发一次已授权拆分的受控授权。复用 InventoryScan、PhysicalInventoryGuard、
    /// BatchInventoryPlan.FindSplitSource 与 InventoryTransactionValidation 验证材料身份、数量、
    /// 槽位前态及 Core 候选；事务标识与 Core 回执共用同一身份。
    /// </summary>
    internal HostInventoryAuthorization? Issue(long actor,string requestId,PreparedTransaction core,
        GeneticInventorySnapshot baseline,GeneticInventoryPlan plan,
        IReadOnlyList<ObservedInventorySlot> observations,long now)
    {
        if(actor<=0||!HostNetworkWire.Token(requestId)||core==null||baseline==null||plan==null||
            observations==null||ledger.Count>=MaxPending)return null;
        var id=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        if(core.Id!=id||plan.TransactionId!=id||ledger.ContainsKey(id))return null;
        // 当前最小闭环仅允许规范拆分计划；整批移动等物理-only 操作留待真实回传证明后开放。
        if(BatchInventoryPlan.FindSplitSource(baseline,plan)==null)return null;
        var container=HostRemoteInventoryObservation.ContainerId(actor);
        if(plan.Changes.Any(c=>SlotIndex(c.Address,container)<0))return null;
        var scan=InventoryScan.Scan(adapterId,baseline.Revision,saveId,observations,find);
        if(scan.Snapshot==null)return null;
        var guard=PhysicalInventoryGuard.ForPlan(scan.Snapshot,plan,observations);
        if(guard==null||!guard.Matches(baseline.Revision,observations,new[]{container},adapterId))return null;
        if(!InventoryTransactionValidation.TryValidate(store.Read(),core,scan.Snapshot,plan,restore,out _))
            return null;
        var byAddress=new Dictionary<InventoryAddress,ObservedInventorySlot>();
        foreach(var slot in observations)
        {
            if(slot==null||slot.Address==null||!byAddress.TryAdd(slot.Address,slot))return null;
        }
        var before=new List<RemoteSlotExpectation>();
        var after=new List<RemoteSlotExpectation>();
        foreach(var change in plan.Changes)
        {
            int index=SlotIndex(change.Address,container);
            if(change.Before!=null)
            {
                if(!byAddress.TryGetValue(change.Address,out var observed)||observed.Binding==null||
                    observed.Quantity!=change.Before.Quantity||observed.PhysicalFingerprint==null)return null;
                before.Add(new(index,observed.Binding,change.Before.Quantity,observed.PhysicalFingerprint));
            }
            else before.Add(new(index,null,0,null));
            if(change.After!=null)
                after.Add(new(index,MaterialBindingCodec.Encode(new(1,saveId,change.After.MaterialId)),
                    change.After.Quantity,null));
            else after.Add(new(index,null,0,null));
        }
        var authorization=new HostInventoryAuthorization(id,requestId,
            HostRemoteTransactionOperations.Split,actor,
            Array.AsReadOnly(before.OrderBy(s=>s.Index).ToArray()),
            Array.AsReadOnly(after.OrderBy(s=>s.Index).ToArray()));
        if(authorization.Encode()==null)return null;
        ledger.Add(id,new Entry{Authorization=authorization,Core=core,ExpiresAt=now+leaseMs});
        return authorization;
    }

    /// <summary>接收客机执行证据并裁决；已提交/拒绝/隔离事务不再变化，冲突证据进入待确认。</summary>
    internal RemoteTransactionStatus ReportEvidence(long actor,string requestId,
        RemoteExecutionEvidence evidence,long now)
    {
        if(evidence==null||!ledger.TryGetValue(evidence.TransactionId,out var entry))
            return RemoteTransactionStatus.Rejected;
        if(actor<=0||actor!=entry.Authorization.Actor||evidence.Actor!=actor||
            requestId!=entry.Authorization.RequestId||
            evidence.Operation!=entry.Authorization.Operation)return RemoteTransactionStatus.Rejected;
        if(entry.Status is RemoteTransactionStatus.Committed or RemoteTransactionStatus.Rejected
            or RemoteTransactionStatus.Quarantined)return entry.Status;
        if(now>entry.ExpiresAt)
        {
            entry.Status=RemoteTransactionStatus.PendingConfirmation;
            return entry.Status;
        }
        if(entry.Evidence!=null&&entry.Evidence!=evidence)
        {
            entry.Status=RemoteTransactionStatus.PendingConfirmation;
            return entry.Status;
        }
        if(!evidence.Applied)
        {
            entry.Evidence=evidence;
            return VerifyEntry(entry);
        }
        // 客机声称已执行：其执行前观察必须与授权前态一致，执行后必须与授权后态一致。
        if(!entry.Authorization.Before.SequenceEqual(evidence.Observed)||
            evidence.Result==null||!ResultMatches(entry.Authorization,evidence.Result))
        {
            Quarantine(entry);
            return entry.Status;
        }
        // 客机执行成功不等于 Host 验证成功或最终提交；由调用方随后 Verify 独立观察裁决。
        entry.Evidence=evidence;
        entry.Status=RemoteTransactionStatus.Executed;
        return entry.Status;
    }

    /// <summary>对指定事务执行 Host 独立观察验证；验证通过才提交 Core，不依赖客机自报成功。</summary>
    internal RemoteTransactionStatus Verify(string transactionId,long now)
    {
        if(!ledger.TryGetValue(transactionId,out var entry))return RemoteTransactionStatus.Rejected;
        if(entry.Status is RemoteTransactionStatus.Committed or RemoteTransactionStatus.Rejected
            or RemoteTransactionStatus.Quarantined)
            return entry.Status;
        return VerifyEntry(entry);
    }

    /// <summary>重新观察并复核该玩家全部待确认事务（断线重连、观察恢复后调用），绝不重复执行。</summary>
    internal RemoteTransactionStatus Reconcile(long actor,long now)
    {
        bool any=false;
        RemoteTransactionStatus worst=RemoteTransactionStatus.Committed;
        foreach(var entry in ledger.Values)
        {
            if(entry.Authorization.Actor!=actor||entry.Status is RemoteTransactionStatus.Committed
                or RemoteTransactionStatus.Rejected or RemoteTransactionStatus.Quarantined)continue;
            any=true;
            var status=VerifyEntry(entry);
            if(Rank(status)>Rank(worst))worst=status;
        }
        return any?worst:RemoteTransactionStatus.Rejected;
    }

    /// <summary>是否存在待确认事务（供宿主按需触发复核，无待确认时零开销）。</summary>
    internal bool HasPendingConfirmation=>ledger.Values.Any(e=>e.Status==RemoteTransactionStatus.PendingConfirmation);

    /// <summary>复核全部待确认事务：观察恢复即裁决（结果丢失可提交、未执行可拒绝），
    /// 绝不重复执行或盲目补偿；仅做只读观察，有界于会话内事务数量。</summary>
    internal void ReconcilePending(long now)
    {
        foreach(var entry in ledger.Values)
            if(entry.Status==RemoteTransactionStatus.PendingConfirmation)VerifyEntry(entry);
    }

    /// <summary>授权租期到期且未收到证据：进入待确认，不盲目重新签发或重试。</summary>
    internal void Expire(long now)
    {
        foreach(var entry in ledger.Values)
        {
            if((entry.Status==RemoteTransactionStatus.Authorized||
                entry.Status==RemoteTransactionStatus.Executed)&&now>entry.ExpiresAt)
                entry.Status=RemoteTransactionStatus.PendingConfirmation;
        }
    }

    /// <summary>目标玩家断线：其未终态事务进入待确认，证据保留，恢复后经 Reconcile 裁决。</summary>
    internal void MarkDisconnected(long actor)
    {
        foreach(var entry in ledger.Values)
        {
            if(entry.Authorization.Actor==actor&&entry.Status is RemoteTransactionStatus.Authorized
                or RemoteTransactionStatus.Executed)
                entry.Status=RemoteTransactionStatus.PendingConfirmation;
        }
    }

    /// <summary>保存/会话失效：未终态事务全部待确认，不再接受新签发。</summary>
    internal void Suspend()
    {
        foreach(var entry in ledger.Values)
        {
            if(entry.Status is not (RemoteTransactionStatus.Committed or RemoteTransactionStatus.Rejected
                or RemoteTransactionStatus.Quarantined))
                entry.Status=RemoteTransactionStatus.PendingConfirmation;
        }
    }

    internal RemoteTransactionStatus? StatusOf(string transactionId)
        =>ledger.TryGetValue(transactionId,out var entry)?entry.Status:null;

    private static int Rank(RemoteTransactionStatus status)=>status switch
    {
        RemoteTransactionStatus.Committed or RemoteTransactionStatus.Authorized or
            RemoteTransactionStatus.Executed=>0,
        RemoteTransactionStatus.Rejected=>1,
        RemoteTransactionStatus.PendingConfirmation=>2,
        _=>3
    };

    private static bool ResultMatches(HostInventoryAuthorization authorization,
        IReadOnlyList<RemoteSlotExpectation> result)
    {
        if(result.Count!=authorization.After.Count)return false;
        for(int i=0;i<result.Count;i++)
        {
            var expected=authorization.After[i];
            var actual=result[i];
            if(actual==null||actual.Index!=expected.Index||actual.Quantity!=expected.Quantity||
                actual.Binding!=expected.Binding)return false;
            if(actual.Quantity>0&&actual.Fingerprint==null)return false;
            if(actual.Quantity==0&&actual.Fingerprint!=null)return false;
        }
        return true;
    }

    /// <summary>Host 独立观察裁决：客机执行成功、Host 验证成功与 Core 提交分别记录。</summary>
    private RemoteTransactionStatus VerifyEntry(Entry entry)
    {
        IReadOnlyList<RemoteSlotExpectation>? observed=null;
        try{observed=observeSlots(entry.Authorization.Actor);}catch{observed=null;}
        if(observed==null||!ValidObservation(observed))
        {
            entry.Status=RemoteTransactionStatus.PendingConfirmation;
            return entry.Status;
        }
        bool applied=entry.Evidence is {Applied:true};
        if(applied)
        {
            if(ObservationMatches(entry.Authorization.After,entry.Evidence!.Result,observed))
                return Commit(entry);
            // 客机声称已执行但 Host 仍观察旧前态：写入可能未同步，保留待确认并允许观察复核。
            if(ObservationMatches(entry.Authorization.Before,null,observed))
            {
                entry.Status=RemoteTransactionStatus.PendingConfirmation;
                return entry.Status;
            }
            Quarantine(entry);
            return entry.Status;
        }
        // 未执行报告：先以观察确认前态未变（安全拒绝），再识别实际已执行但证据丢失的情况。
        if(ObservationMatches(entry.Authorization.Before,null,observed))
        {
            entry.Status=RemoteTransactionStatus.Rejected;
            return entry.Status;
        }
        if(ObservationMatches(entry.Authorization.After,null,observed))return Commit(entry);
        entry.Status=RemoteTransactionStatus.PendingConfirmation;
        return entry.Status;
    }

    private static bool ValidObservation(IReadOnlyList<RemoteSlotExpectation> observed)
    {
        if(observed.Count is <1 or >RemoteInventoryView.MaxSlots)return false;
        var indices=new HashSet<int>();
        foreach(var slot in observed)
        {
            if(slot==null||!slot.Valid(requireFingerprint:true,allowUnbound:true)||!indices.Add(slot.Index))
                return false;
        }
        return true;
    }

    private static bool ObservationMatches(IReadOnlyList<RemoteSlotExpectation> expected,
        IReadOnlyList<RemoteSlotExpectation>? reported,IReadOnlyList<RemoteSlotExpectation> observed)
    {
        var byIndex=new Dictionary<int,RemoteSlotExpectation>();
        foreach(var slot in observed)
        {
            if(slot==null||!byIndex.TryAdd(slot.Index,slot))return false;
        }
        var fingerprints=reported==null?null:new Dictionary<int,RemoteSlotExpectation>();
        if(reported!=null)
        {
            foreach(var slot in reported)
            {
                if(slot==null||!fingerprints!.TryAdd(slot.Index,slot))return false;
            }
        }
        foreach(var slot in expected)
        {
            if(!byIndex.TryGetValue(slot.Index,out var actual))return false;
            if(slot.Quantity==0)
            {
                if(actual.Quantity!=0||actual.Binding!=null||actual.Fingerprint!=null)return false;
                continue;
            }
            if(actual.Binding!=slot.Binding||actual.Quantity!=slot.Quantity||actual.Fingerprint==null)
                return false;
            if(fingerprints!=null&&fingerprints.TryGetValue(slot.Index,out var reportedSlot)&&
                reportedSlot.Fingerprint!=null&&reportedSlot.Fingerprint!=actual.Fingerprint)return false;
        }
        return true;
    }

    private RemoteTransactionStatus Commit(Entry entry)
    {
        if(entry.Core==null)
        {
            Quarantine(entry);
            return entry.Status;
        }
        TransactionResult result;
        try{result=transactions.Commit(entry.Core);}
        catch
        {
            Quarantine(entry);
            return entry.Status;
        }
        if(result.Status is TransactionStatus.Committed or TransactionStatus.Reused)
        {
            entry.Receipt=result.Receipt;
            entry.Status=RemoteTransactionStatus.Committed;
            return entry.Status;
        }
        Quarantine(entry);
        return entry.Status;
    }

    private void Quarantine(Entry entry)
    {
        entry.Status=RemoteTransactionStatus.Quarantined;
        try{quarantine();}catch{}
    }

    private int SlotIndex(InventoryAddress address,string container)
    {
        if(address==null||address.AdapterId!=adapterId||address.ContainerId!=container)return -1;
        return int.TryParse(address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out int index)&&
            index>=0&&index<RemoteInventoryView.MaxSlots?index:-1;
    }
}
