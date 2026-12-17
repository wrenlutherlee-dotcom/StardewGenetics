using System.Globalization;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>远端库存协同事务状态；客机执行、Host 验证与最终提交分别记录，不互相替代。</summary>
internal enum RemoteTransactionStatus { Authorized, Executed, Committed, Rejected, PendingConfirmation, Quarantined }

/// <summary>只读历史查询的命中分类；冲突与未知不得伪装为业务拒绝终态。</summary>
internal enum RemoteLookupMatch { Matched, Conflict, Unknown }

/// <summary>
/// Host 权威的远端库存事务裁决器：签发受控授权、接收客机执行证据、独立观察验证后才提交 Core，
/// 并复用既有事务去重、补偿隔离与观察边界。无法确认实际执行结果时不盲目重试或补偿，
/// 进入待确认或隔离状态；不构成通用分布式事务系统。
/// </summary>
internal sealed partial class HostRemoteTransactionCoordinator
{
    internal const int MaxPending=64;
    /// <summary>已拒绝/已提交事务的裁剪墓碑上限；达到上限后拒绝新授权，不因裁剪恢复旧请求执行权。</summary>
    internal const int MaxRejectedTombstones=1024;
    internal const long DefaultLeaseMs=30000;
    /// <summary>待确认事务周期复核的最小间隔；避免每个游戏 Tick 重复观察库存与计算指纹。</summary>
    internal const long ReconcileIntervalMs=1000;
    private readonly ICoreTransactionStore store;
    private readonly CoreTransactions transactions;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private readonly string adapterId;
    private readonly string saveId;
    private readonly Func<long,IReadOnlyList<RemoteSlotExpectation>?> observeSlots;
    private readonly Func<string,TrackedMaterial?> find;
    private readonly Action quarantine;
    private readonly Func<bool>? canOperate;
    private readonly long leaseMs;
    private readonly Dictionary<string,Entry> ledger=new(StringComparer.Ordinal);
    private readonly Dictionary<string,Tombstone> tombstones=new(StringComparer.Ordinal);
    private long nextReconcile;

    private sealed class Entry
    {
        internal HostInventoryAuthorization Authorization=null!;
        internal PreparedTransaction? Core;
        internal RemoteTransactionStatus Status=RemoteTransactionStatus.Authorized;
        internal RemoteExecutionEvidence? Evidence;
        internal TransactionReceipt? Receipt;
        internal long ExpiresAt;
        internal string RequestHash="";
    }

    private sealed class Tombstone
    {
        internal RemoteTransactionStatus Status;
        internal string RequestHash;
        internal long Actor;
        internal bool Isolated;
        internal Tombstone(RemoteTransactionStatus status,string requestHash,long actor)
        {Status=status;RequestHash=requestHash;Actor=actor;}
    }

    /// <param name="observeSlots">Host 对目标玩家当前背包的原始槽位观察（绑定/数量/指纹，
    /// 不做生命周期解析，因为新拆分材料在 Core 提交前尚不存在）；返回 null 表示无法观察。</param>
    /// <param name="canOperate">保存/会话可用门禁；返回 false 期间不签发新授权、不提交 Core 事务。</param>
    internal HostRemoteTransactionCoordinator(ICoreTransactionStore store,
        Func<CoreSaveSnapshot,CoreSaveState?> restore,string adapterId,string saveId,
        Func<long,IReadOnlyList<RemoteSlotExpectation>?> observeSlots,
        Func<string,TrackedMaterial?> find,Action quarantine,long leaseMs=DefaultLeaseMs,
        Func<bool>? canOperate=null)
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
        this.canOperate=canOperate;
        transactions=new(store,restore);
    }

    /// <summary>
    /// 为所属客机签发一次已授权拆分的受控授权。复用 InventoryScan、PhysicalInventoryGuard、
    /// BatchInventoryPlan.FindSplitSource 与 InventoryTransactionValidation 验证材料身份、数量、
    /// 槽位前态及 Core 候选；事务标识与 Core 回执共用同一身份。
    /// </summary>
    internal HostInventoryAuthorization? Issue(long actor,string requestId,PreparedTransaction core,
        GeneticInventorySnapshot baseline,GeneticInventoryPlan plan,
        IReadOnlyList<ObservedInventorySlot> observations,long now,
        string? requestHash=null,IReadOnlyList<RemoteSlotExpectation>? observedSlots=null)
    {
        if(actor<=0||!HostNetworkWire.Token(requestId)||core==null||baseline==null||plan==null||
            observations==null||!Available())return null;
        // 终态记录不占未完成容量；裁剪后经 Core 回执或拒绝/提交墓碑保持幂等。
        TrimFinalEntries();
        if(OpenCount()>=MaxPending)return null;
        if(tombstones.Count>=MaxRejectedTombstones)return null;
        var id=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        if(core.Id!=id||plan.TransactionId!=id||ledger.ContainsKey(id)||fieldLedger.ContainsKey(id)||
            tombstones.ContainsKey(id)||store.Find(id)!=null)return null;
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
        var observedByIndex=new Dictionary<int,RemoteSlotExpectation>();
        if(observedSlots!=null)
        {
            foreach(var slot in observedSlots)
            {
                if(slot==null||!observedByIndex.TryAdd(slot.Index,slot))return null;
            }
        }
        string? StableFor(int index,ObservedInventorySlot observed)
        {
            if(observedSlots==null)return observed.PhysicalFingerprint;
            if(!observedByIndex.TryGetValue(index,out var slot)||slot.Binding!=observed.Binding||
                slot.Quantity!=observed.Quantity||slot.Fingerprint!=observed.PhysicalFingerprint||
                !RemoteSlotExpectation.IsFingerprint(slot.StableFingerprint))return null;
            return slot.StableFingerprint;
        }
        var before=new List<RemoteSlotExpectation>();
        var beforeStable=new Dictionary<int,string>();
        foreach(var change in plan.Changes)
        {
            int index=SlotIndex(change.Address,container);
            if(change.Before!=null)
            {
                if(!byAddress.TryGetValue(change.Address,out var observed)||observed.Binding==null||
                    observed.Quantity!=change.Before.Quantity||observed.PhysicalFingerprint==null)return null;
                string? stable=StableFor(index,observed);
                if(stable==null)return null;
                before.Add(new(index,observed.Binding,change.Before.Quantity,observed.PhysicalFingerprint,stable));
                beforeStable[index]=stable;
            }
            else before.Add(new(index,null,0,null));
        }
        var sourceChange=plan.Changes.FirstOrDefault(c=>c.Before!=null&&c.After!=null);
        if(sourceChange==null)return null;
        int sourceIndex=SlotIndex(sourceChange.Address,container);
        if(!beforeStable.TryGetValue(sourceIndex,out var sourceStable))return null;
        var after=new List<RemoteSlotExpectation>();
        foreach(var change in plan.Changes)
        {
            int index=SlotIndex(change.Address,container);
            if(change.After!=null)
            {
                // 原位减量保留同一物理实体：后态期望继承前态物理指纹与稳定属性指纹；
                // 新拆分材料的物理指纹由执行产生（期望留空），稳定属性约束继承来源物品并由 Host 独立核验。
                bool retained=change.Before!=null;
                string? inherited=retained?byAddress[change.Address].PhysicalFingerprint:null;
                string stable=retained?beforeStable[index]:sourceStable;
                after.Add(new(index,MaterialBindingCodec.Encode(new(1,saveId,change.After.MaterialId)),
                    change.After.Quantity,inherited,stable));
            }
            else after.Add(new(index,null,0,null));
        }
        var authorization=new HostInventoryAuthorization(id,requestId,
            HostRemoteTransactionOperations.Split,actor,
            Array.AsReadOnly(before.OrderBy(s=>s.Index).ToArray()),
            Array.AsReadOnly(after.OrderBy(s=>s.Index).ToArray()));
        if(authorization.Encode()==null||!Conservation(authorization)||
            Conflicts(actor,authorization))return null;
        if(!RemoteSplitPlanRules.TryParse(authorization,out var splitPlan)||splitPlan==null)return null;
        string? canonicalHash=RemoteSplitRequest.ContentHashOf(splitPlan);
        if(canonicalHash==null||(requestHash!=null&&requestHash!=canonicalHash))return null;
        // 简单保守的全局串行：Core 候选绑定当前修订，任何并发在途事务都可能使后续提交失效。
        if(HasOpenTransaction)return null;
        ledger.Add(id,new Entry{Authorization=authorization,Core=core,ExpiresAt=now+leaseMs,
            RequestHash=canonicalHash});
        return authorization;
    }

    /// <summary>授权前占用精确槽位与材料身份；任何未终态事务不得与其他授权重叠。</summary>
    private bool Conflicts(long actor,HostInventoryAuthorization authorization)
    {
        var slots=authorization.Before.Concat(authorization.After).Select(s=>s.Index).ToHashSet();
        var bindings=authorization.Before.Concat(authorization.After)
            .Where(s=>s.Binding!=null).Select(s=>s.Binding!).ToHashSet(StringComparer.Ordinal);
        foreach(var entry in ledger.Values)
        {
            if(IsTerminal(entry.Status))continue;
            var open=entry.Authorization;
            if(open.Actor==actor&&open.Before.Concat(open.After).Any(s=>slots.Contains(s.Index)))
                return true;
            if(open.Before.Concat(open.After).Any(s=>s.Binding!=null&&bindings.Contains(s.Binding)))
                return true;
        }
        return false;
    }

    /// <summary>是否存在未终态事务；宿主本地/自动事务据此串行避让，防止 Core 修订在途失效。</summary>
    internal bool HasOpenTransaction=>OpenCount()>0;

    /// <summary>保存边界是否存在未收敛（含已隔离）远端事务：无法取消原版保存时必须保持写入冻结。
    /// 已拒绝事务裁剪后由迟到证据升级的隔离状态同样视为未收敛。</summary>
    internal bool HasUnresolvedTransaction=>ledger.Values.Any(e=>e.Status is RemoteTransactionStatus.Authorized
        or RemoteTransactionStatus.Executed or RemoteTransactionStatus.PendingConfirmation
        or RemoteTransactionStatus.Quarantined)||fieldLedger.Values.Any(e=>e.Status is RemoteTransactionStatus.Authorized
        or RemoteTransactionStatus.Executed or RemoteTransactionStatus.PendingConfirmation
        or RemoteTransactionStatus.Quarantined)||tombstones.Values.Any(t=>t.Isolated);

    /// <summary>接收客机执行证据并裁决；终态事务不重开，冲突或不确定证据进入隔离。</summary>
    internal RemoteTransactionStatus ReportEvidence(long actor,string requestId,
        RemoteExecutionEvidence evidence,long now)
    {
        if(evidence==null||actor<=0||!HostNetworkWire.Token(requestId)||
            !evidence.Valid()||evidence.Actor!=actor||
            evidence.Operation!=HostRemoteTransactionOperations.Split||
            evidence.TransactionId!=HostInventoryAuthorization.TransactionIdOf(actor,requestId))
            return RemoteTransactionStatus.Rejected;
        if(!ledger.TryGetValue(evidence.TransactionId,out var entry))
        {
            // 终态记录已裁剪：身份已绑定当前行动者与请求；复用 Core 回执或终态墓碑。
            if(tombstones.TryGetValue(evidence.TransactionId,out var tombstone))
            {
                if(tombstone.Status==RemoteTransactionStatus.Committed)
                    return RemoteTransactionStatus.Committed;
                if(tombstone.Isolated)return RemoteTransactionStatus.Quarantined;
                if(evidence.Applied||evidence.Uncertain)
                {
                    // 已拒绝事务裁剪后仍保留隔离裁决语义；重复迟到证据幂等且不重复触发门禁。
                    tombstone.Isolated=true;
                    try{quarantine();}catch{}
                    return RemoteTransactionStatus.Quarantined;
                }
                return RemoteTransactionStatus.Rejected;
            }
            return store.Find(evidence.TransactionId)!=null
                ?RemoteTransactionStatus.Committed:RemoteTransactionStatus.Rejected;
        }
        if(actor!=entry.Authorization.Actor||evidence.Actor!=actor||
            requestId!=entry.Authorization.RequestId||
            evidence.Operation!=entry.Authorization.Operation)return RemoteTransactionStatus.Rejected;
        if(IsTerminal(entry.Status))
        {
            // 迟到消息不得重开终态；但已拒绝事务出现可能已执行/不确定的新证据时必须隔离而非忽略。
            if(entry.Status==RemoteTransactionStatus.Rejected&&
                (evidence.Applied||evidence.Uncertain)&&
                (entry.Evidence==null||!SameEvidence(entry.Evidence,evidence)))
            {
                entry.Evidence=evidence;
                Quarantine(entry);
                return entry.Status;
            }
            return entry.Status;
        }
        if(entry.Evidence!=null)
        {
            if(SameEvidence(entry.Evidence,evidence))return entry.Status;
            if(evidence.Uncertain)entry.Evidence=evidence;
            Quarantine(entry);
            return entry.Status;
        }
        // 不确定证据必须先于租期判断保留并隔离，过期不能把补偿失败降级为待确认或丢失。
        if(evidence.Uncertain)
        {
            entry.Evidence=evidence;
            Quarantine(entry);
            return entry.Status;
        }
        // 租期过期不得降低证据内容校验标准：Applied 证据必须同时匹配授权前后态。
        if(evidence.Applied&&
            (!RemoteSlotExpectationRules.SameList(entry.Authorization.Before,evidence.Observed)||
             !RemoteSlotExpectationRules.MatchesAfter(entry.Authorization,evidence.Result)))
        {
            entry.Evidence=evidence;
            Quarantine(entry);
            return entry.Status;
        }
        if(now>entry.ExpiresAt)
        {
            // 过期仍保留收到的执行失败/成功证据，待确认状态不丢弃证据；后续只读复核可据此裁决。
            entry.Evidence=evidence;
            entry.Status=RemoteTransactionStatus.PendingConfirmation;
            return entry.Status;
        }
        if(!evidence.Applied)
        {
            entry.Evidence=evidence;
            return VerifyEntry(entry,now);
        }
        // 客机执行成功不等于 Host 验证成功或最终提交；由调用方随后 Verify 独立观察裁决。
        entry.Evidence=evidence;
        entry.Status=RemoteTransactionStatus.Executed;
        return entry.Status;
    }

    /// <summary>按行动者、请求身份与规范化请求内容摘要查询既有授权或裁决；
    /// 同一 RequestId 携带不同内容一律拒绝，不重新签发不确定或终态事务。</summary>
    internal (RemoteTransactionStatus? Status,HostInventoryAuthorization? Authorization) Lookup(
        long actor,string requestId,string requestHash,long now)
    {
        if(actor<=0||!HostNetworkWire.Token(requestId)||!RemoteSlotExpectation.IsFingerprint(requestHash))
            return (RemoteTransactionStatus.Rejected,null);
        var id=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        if(ledger.TryGetValue(id,out var entry))
        {
            if(entry.Authorization.Actor!=actor||entry.Authorization.RequestId!=requestId||
                entry.RequestHash!=requestHash)
                return (RemoteTransactionStatus.Rejected,null);
            if(entry.Status==RemoteTransactionStatus.Authorized)
            {
                if(now>entry.ExpiresAt)
                {
                    entry.Status=RemoteTransactionStatus.PendingConfirmation;
                    return (entry.Status,null);
                }
                return Available()?(entry.Status,entry.Authorization):
                    (RemoteTransactionStatus.PendingConfirmation,null);
            }
            return (entry.Status,null);
        }
        if(tombstones.TryGetValue(id,out var tombstone))
        {
            if(tombstone.RequestHash!=requestHash)return (RemoteTransactionStatus.Rejected,null);
            if(tombstone.Isolated)return (RemoteTransactionStatus.Quarantined,null);
            return (tombstone.Status==RemoteTransactionStatus.Committed
                ?RemoteTransactionStatus.Committed:RemoteTransactionStatus.Rejected,null);
        }
        // 已提交但缺少请求摘要墓碑时不能证明内容一致，拒绝查询且不允许重新签发。
        return store.Find(id)!=null?(RemoteTransactionStatus.Rejected,null):(null,null);
    }

    /// <summary>只读历史查询拆分事务；只返回匹配行动者、请求身份与摘要的既有裁决，不签发授权。</summary>
    internal (RemoteLookupMatch Match,RemoteTransactionStatus? Status) QuerySplit(long actor,string requestId,
        string requestHash,long now)
    {
        if(actor<=0||!HostNetworkWire.Token(requestId)||!RemoteSlotExpectation.IsFingerprint(requestHash))
            return (RemoteLookupMatch.Conflict,null);
        var id=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        if(ledger.TryGetValue(id,out var entry))
        {
            if(entry.Authorization.Actor!=actor||entry.Authorization.RequestId!=requestId||
                entry.RequestHash!=requestHash)
                return (RemoteLookupMatch.Conflict,null);
            var status=entry.Status==RemoteTransactionStatus.Authorized&&now>entry.ExpiresAt
                ?RemoteTransactionStatus.PendingConfirmation:entry.Status;
            return (RemoteLookupMatch.Matched,QueryStatus(status));
        }
        if(fieldLedger.ContainsKey(id))return (RemoteLookupMatch.Conflict,null);
        if(tombstones.TryGetValue(id,out var tombstone))
        {
            if(tombstone.RequestHash!=requestHash)return (RemoteLookupMatch.Conflict,null);
            if(tombstone.Isolated)return (RemoteLookupMatch.Matched,RemoteTransactionStatus.Quarantined);
            return (RemoteLookupMatch.Matched,tombstone.Status==RemoteTransactionStatus.Committed
                ?RemoteTransactionStatus.Committed:RemoteTransactionStatus.Rejected);
        }
        // 存储存在回执但缺少请求摘要墓碑时不能证明内容一致，不作为可信终态返回。
        if(store.Find(id)!=null)return (RemoteLookupMatch.Conflict,null);
        return (RemoteLookupMatch.Unknown,null);
    }

    /// <summary>只读历史查询共享账本事务；跨操作、非所属与摘要不符均视为查询冲突。</summary>
    internal (RemoteLookupMatch Match,RemoteTransactionStatus? Status) QueryManaged(long actor,
        string requestId,string operation,string requestHash,long now)
    {
        if(actor<=0||!HostNetworkWire.Token(requestId)||
            !HostRemoteFieldOperations.Allowed(operation)&&
            !HostRemoteStorageOperations.Allowed(operation)&&
            !HostRemoteStorageOperations.HostOnly(operation)||
            !RemoteSlotExpectation.IsFingerprint(requestHash))
            return (RemoteLookupMatch.Conflict,null);
        var id=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        if(fieldLedger.TryGetValue(id,out var entry))
        {
            if(entry.Authorization.Actor!=actor||entry.Authorization.RequestId!=requestId||
                entry.Authorization.Operation!=operation||entry.RequestHash!=requestHash)
                return (RemoteLookupMatch.Conflict,null);
            var status=entry.Status==RemoteTransactionStatus.Authorized&&now>entry.ExpiresAt
                ?RemoteTransactionStatus.PendingConfirmation:entry.Status;
            return (RemoteLookupMatch.Matched,QueryStatus(status));
        }
        if(ledger.ContainsKey(id))return (RemoteLookupMatch.Conflict,null);
        if(tombstones.TryGetValue(id,out var tombstone))
        {
            if(tombstone.RequestHash!=requestHash)return (RemoteLookupMatch.Conflict,null);
            if(tombstone.Isolated)return (RemoteLookupMatch.Matched,RemoteTransactionStatus.Quarantined);
            return (RemoteLookupMatch.Matched,tombstone.Status==RemoteTransactionStatus.Committed
                ?RemoteTransactionStatus.Committed:RemoteTransactionStatus.Rejected);
        }
        if(store.Find(id)!=null)return (RemoteLookupMatch.Conflict,null);
        return (RemoteLookupMatch.Unknown,null);
    }

    /// <summary>查询只表达待确认/已拒绝/已提交/隔离，不暴露仍可执行的授权。</summary>
    internal static RemoteTransactionStatus QueryStatus(RemoteTransactionStatus status)
        =>status is RemoteTransactionStatus.Authorized or RemoteTransactionStatus.Executed
            or RemoteTransactionStatus.PendingConfirmation
            ?RemoteTransactionStatus.PendingConfirmation:status;

    /// <summary>统一业务终态判定；查询与执行报告确认共用。</summary>
    internal static bool IsTerminal(RemoteTransactionStatus status)
        =>status is RemoteTransactionStatus.Committed or RemoteTransactionStatus.Rejected
            or RemoteTransactionStatus.Quarantined;

    /// <summary>将内部事务裁决映射为现有网络状态，不引入新协议版本。</summary>
    internal static NetworkStatus NetworkStatusOf(RemoteTransactionStatus status)
        =>status switch
        {
            RemoteTransactionStatus.Committed=>NetworkStatus.Committed,
            RemoteTransactionStatus.Rejected=>NetworkStatus.Rejected,
            RemoteTransactionStatus.PendingConfirmation=>NetworkStatus.Pending,
            RemoteTransactionStatus.Quarantined=>NetworkStatus.Quarantined,
            RemoteTransactionStatus.Authorized=>NetworkStatus.Pending,
            _=>NetworkStatus.Unavailable
        };

    /// <summary>对指定事务执行 Host 独立观察验证；验证通过才提交 Core，不依赖客机自报成功。</summary>
    internal RemoteTransactionStatus Verify(string transactionId,long now)
    {
        if(fieldLedger.TryGetValue(transactionId,out var fieldEntry))
            return VerifyFieldEntry(fieldEntry,now);
        if(!ledger.TryGetValue(transactionId,out var entry))
        {
            if(tombstones.TryGetValue(transactionId,out var tombstone))
                return tombstone.Isolated?RemoteTransactionStatus.Quarantined:tombstone.Status;
            return RemoteTransactionStatus.Rejected;
        }
        if(IsTerminal(entry.Status))return entry.Status;
        return VerifyEntry(entry,now);
    }

    /// <summary>重新观察并复核该玩家全部待确认事务（断线重连、观察恢复后调用），绝不重复执行。</summary>
    internal RemoteTransactionStatus Reconcile(long actor,long now)
    {
        bool any=false;
        RemoteTransactionStatus worst=RemoteTransactionStatus.Committed;
        foreach(var entry in ledger.Values)
        {
            if(entry.Authorization.Actor!=actor||entry.Status is RemoteTransactionStatus.Committed
                or RemoteTransactionStatus.Rejected)continue;
            any=true;
            if(entry.Status==RemoteTransactionStatus.Quarantined)
            {
                worst=RemoteTransactionStatus.Quarantined;
                continue;
            }
            var status=VerifyEntry(entry,now);
            if(Rank(status)>Rank(worst))worst=status;
        }
        foreach(var entry in fieldLedger.Values)
        {
            if(entry.Authorization.Actor!=actor||entry.Status is RemoteTransactionStatus.Committed
                or RemoteTransactionStatus.Rejected)continue;
            any=true;
            if(entry.Status==RemoteTransactionStatus.Quarantined)
            {
                worst=RemoteTransactionStatus.Quarantined;
                continue;
            }
            var status=VerifyFieldEntry(entry,now);
            if(Rank(status)>Rank(worst))worst=status;
        }
        foreach(var tombstone in tombstones.Values)
        {
            if(tombstone.Actor!=actor||!tombstone.Isolated)continue;
            any=true;
            worst=RemoteTransactionStatus.Quarantined;
        }
        return any?worst:RemoteTransactionStatus.Rejected;
    }

    /// <summary>是否存在待确认事务（供宿主按需触发复核，无待确认时零开销）。</summary>
    internal bool HasPendingConfirmation=>ledger.Values.Any(e=>e.Status==RemoteTransactionStatus.PendingConfirmation)||
        fieldLedger.Values.Any(e=>e.Status==RemoteTransactionStatus.PendingConfirmation);

    /// <summary>复核全部待确认事务：观察恢复即裁决（结果丢失可提交、未执行可拒绝），
    /// 绝不重复执行或盲目补偿；仅做只读观察，有界于会话内事务数量。
    /// 按 ReconcileIntervalMs 节流，避免每个游戏 Tick 重复扫描库存与计算物理指纹。</summary>
    internal bool ReconcilePending(long now)
    {
        if(now<nextReconcile)return false;
        nextReconcile=now+ReconcileIntervalMs;
        bool changed=false;
        foreach(var entry in ledger.Values)
            if(entry.Status==RemoteTransactionStatus.PendingConfirmation)
            {
                VerifyEntry(entry,now);
                if(entry.Status!=RemoteTransactionStatus.PendingConfirmation)changed=true;
            }
        foreach(var entry in fieldLedger.Values)
            if(entry.Status==RemoteTransactionStatus.PendingConfirmation)
            {
                VerifyFieldEntry(entry,now);
                if(entry.Status!=RemoteTransactionStatus.PendingConfirmation)changed=true;
            }
        return changed;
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
        foreach(var entry in fieldLedger.Values)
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
        foreach(var entry in fieldLedger.Values)
        {
            if(entry.Authorization.Actor==actor&&entry.Status is RemoteTransactionStatus.Authorized
                or RemoteTransactionStatus.Executed)
                entry.Status=RemoteTransactionStatus.PendingConfirmation;
        }
    }

    /// <summary>保存/会话失效：未终态事务全部待确认且保留已收到证据，不再接受新签发或提交。</summary>
    internal void Suspend()
    {
        foreach(var entry in ledger.Values)
        {
            if(entry.Status is not (RemoteTransactionStatus.Committed or RemoteTransactionStatus.Rejected
                or RemoteTransactionStatus.Quarantined))
                entry.Status=RemoteTransactionStatus.PendingConfirmation;
        }
        foreach(var entry in fieldLedger.Values)
        {
            if(entry.Status is not (RemoteTransactionStatus.Committed or RemoteTransactionStatus.Rejected
                or RemoteTransactionStatus.Quarantined))
                entry.Status=RemoteTransactionStatus.PendingConfirmation;
        }
    }

    internal RemoteTransactionStatus? StatusOf(string transactionId)
    {
        if(fieldLedger.TryGetValue(transactionId,out var fieldEntry))return fieldEntry.Status;
        if(ledger.TryGetValue(transactionId,out var entry))return entry.Status;
        if(tombstones.TryGetValue(transactionId,out var tombstone)&&tombstone.Isolated)
            return RemoteTransactionStatus.Quarantined;
        return null;
    }

    private static int Rank(RemoteTransactionStatus status)=>status switch
    {
        RemoteTransactionStatus.Committed or RemoteTransactionStatus.Authorized or
            RemoteTransactionStatus.Executed=>0,
        RemoteTransactionStatus.Rejected=>1,
        RemoteTransactionStatus.PendingConfirmation=>2,
        _=>3
    };

    private static bool SameEvidence(RemoteExecutionEvidence left,RemoteExecutionEvidence right)
        =>left.TransactionId==right.TransactionId&&left.Operation==right.Operation&&
            left.Actor==right.Actor&&left.Applied==right.Applied&&left.Uncertain==right.Uncertain&&
            RemoteSlotExpectationRules.SameList(left.Observed,right.Observed)&&
            RemoteSlotExpectationRules.SameList(left.Result,right.Result);

    /// <summary>Host 独立观察裁决：客机执行成功、Host 验证成功与 Core 提交分别记录。
    /// 执行证据缺失且仅观察到前态时，远端写入可能尚未同步，无法证明未执行，
    /// 任何固定超时都不构成安全拒绝；保持待确认并继续只读观察，直到明确证据或后态出现。</summary>
    private RemoteTransactionStatus VerifyEntry(Entry entry,long now)
    {
        if(IsTerminal(entry.Status))return entry.Status;
        if(!Available())
        {
            entry.Status=RemoteTransactionStatus.PendingConfirmation;
            return entry.Status;
        }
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
        // 未执行报告或证据缺失：先以观察确认前态未变，再识别实际已执行但证据丢失的情况。
        if(ObservationMatches(entry.Authorization.Before,null,observed))
        {
            if(entry.Evidence!=null)
            {
                // 客机明确报告未执行且 Host 独立观察确认前态：安全拒绝。
                return Reject(entry);
            }
            // 证据缺失：旧前态与任何固定宽限都不能证明远端未执行，迟到同步仍可能到达。
            // 保持待确认，继续只读观察，不盲目重试、拒绝或补偿。
            entry.Status=RemoteTransactionStatus.PendingConfirmation;
            return entry.Status;
        }
        if(ObservationMatches(entry.Authorization.After,null,observed))return Commit(entry);
        // 后态材料身份/数量/物理结构已出现但稳定属性不匹配：属于可证明属性篡改，必须隔离。
        if(ObservationMatches(entry.Authorization.After,null,observed,verifyStable:false))
        {
            Quarantine(entry);
            return entry.Status;
        }
        entry.Status=RemoteTransactionStatus.PendingConfirmation;
        return entry.Status;
    }

    private static bool ValidObservation(IReadOnlyList<RemoteSlotExpectation> observed)
    {
        if(observed.Count is <1 or >RemoteInventoryView.MaxSlots)return false;
        var indices=new HashSet<int>();
        var bindings=new HashSet<string>(StringComparer.Ordinal);
        foreach(var slot in observed)
        {
            if(slot==null||!slot.Valid(requireFingerprint:true,allowUnbound:true)||!indices.Add(slot.Index))
                return false;
            if(slot.Quantity>0&&!RemoteSlotExpectation.IsFingerprint(slot.StableFingerprint))return false;
            // 材料身份唯一性：同一物理实体绑定不得出现在多个槽位。
            if(slot.Quantity>0&&slot.Binding!=null&&!bindings.Add(slot.Binding))return false;
        }
        return true;
    }

    private static bool ObservationMatches(IReadOnlyList<RemoteSlotExpectation> expected,
        IReadOnlyList<RemoteSlotExpectation>? reported,IReadOnlyList<RemoteSlotExpectation> observed,
        bool verifyStable=true)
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
                if(actual.Quantity!=0||actual.Binding!=null||actual.Fingerprint!=null||
                    actual.StableFingerprint!=null)return false;
                continue;
            }
            if(actual.Binding!=slot.Binding||actual.Quantity!=slot.Quantity||
                !RemoteSlotExpectation.IsFingerprint(actual.Fingerprint)||
                !RemoteSlotExpectation.IsFingerprint(actual.StableFingerprint))
                return false;
            // 物理指纹：期望携带指纹（授权前态）时与观察精确一致，拒绝同绑定同数量的实体替换。
            if(slot.Fingerprint!=null&&actual.Fingerprint!=slot.Fingerprint)return false;
            // 稳定属性指纹：Host 独立读取目标物品重新计算，必须继承授权来源约束，
            // 不能依据客机自报结果跳过或替换。
            if(verifyStable&&slot.StableFingerprint!=null&&
                actual.StableFingerprint!=slot.StableFingerprint)return false;
            // 客机报告与 Host 独立观察必须完全一致（绑定/数量/物理与稳定属性指纹），不单独采信任一指纹。
            if(fingerprints!=null)
            {
                if(!fingerprints.TryGetValue(slot.Index,out var reportedSlot)||
                    reportedSlot.Binding!=actual.Binding||reportedSlot.Quantity!=actual.Quantity||
                    reportedSlot.Fingerprint!=actual.Fingerprint||
                    (verifyStable&&reportedSlot.StableFingerprint!=actual.StableFingerprint))return false;
            }
        }
        return true;
    }

    private RemoteTransactionStatus Commit(Entry entry)
    {
        if(!Available())
        {
            entry.Status=RemoteTransactionStatus.PendingConfirmation;
            return entry.Status;
        }
        if(entry.Core==null||entry.Core.Id!=entry.Authorization.TransactionId||
            !Conservation(entry.Authorization))
        {
            Quarantine(entry);
            return entry.Status;
        }
        // Core 候选绑定授权时的修订；其他写入推进修订后不能静默重建或覆盖，必须隔离。
        long revision;
        try{revision=store.Read().Revision;}
        catch
        {
            Quarantine(entry);
            return entry.Status;
        }
        if(revision!=entry.Core.ExpectedRevision)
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
            entry.Core=null;
            entry.Status=RemoteTransactionStatus.Committed;
            return entry.Status;
        }
        Quarantine(entry);
        return entry.Status;
    }

    private void Quarantine(Entry entry)
    {
        entry.Core=null;
        entry.Status=RemoteTransactionStatus.Quarantined;
        try{quarantine();}catch{}
    }

    /// <summary>终态拒绝并释放 Core 候选；重放经裁剪或 ledger 未命中保持拒绝。</summary>
    private static RemoteTransactionStatus Reject(Entry entry)
    {
        entry.Core=null;
        entry.Status=RemoteTransactionStatus.Rejected;
        return entry.Status;
    }

    /// <summary>保存/会话可用门禁；门禁关闭期间不签发新授权、不提交 Core 事务。</summary>
    private bool Available()
    {
        try{return canOperate?.Invoke()??true;}catch{return false;}
    }

    /// <summary>未完成事务数量（Authorized/Executed/PendingConfirmation）；终态记录不占容量。</summary>
    private int OpenCount()
        =>ledger.Values.Count(e=>e.Status is RemoteTransactionStatus.Authorized
            or RemoteTransactionStatus.Executed or RemoteTransactionStatus.PendingConfirmation)+
            fieldLedger.Values.Count(e=>e.Status is RemoteTransactionStatus.Authorized
                or RemoteTransactionStatus.Executed or RemoteTransactionStatus.PendingConfirmation);

    /// <summary>裁剪已提交/已拒绝的终态记录：两者转入有界墓碑并保留规范化请求摘要，
    /// 使裁剪后仍能拒绝不同内容重放且保持幂等；隔离记录保留用于拒绝重放。
    /// 墓碑达到上限后拒绝新授权，绝不因裁剪恢复旧请求执行权。</summary>
    private void TrimFinalEntries()
    {
        foreach(var pair in ledger.ToArray())
        {
            if(pair.Value.Status is not (RemoteTransactionStatus.Committed
                or RemoteTransactionStatus.Rejected))continue;
            if(tombstones.Count>=MaxRejectedTombstones)break;
            tombstones.Add(pair.Key,new Tombstone(pair.Value.Status,pair.Value.RequestHash,
                pair.Value.Authorization.Actor));
            ledger.Remove(pair.Key);
        }
        foreach(var pair in fieldLedger.ToArray())
        {
            if(pair.Value.Status is not (RemoteTransactionStatus.Committed
                or RemoteTransactionStatus.Rejected)||tombstones.Count>=MaxRejectedTombstones)continue;
            tombstones.Add(pair.Key,new Tombstone(pair.Value.Status,pair.Value.RequestHash,
                pair.Value.Authorization.Actor));
            fieldLedger.Remove(pair.Key);
        }
    }

    /// <summary>授权槽位前后态数量守恒：仅允许拆分（总量不变），不引入凭空增减。</summary>
    private static bool Conservation(HostInventoryAuthorization authorization)
    {
        long before=0,after=0;
        foreach(var slot in authorization.Before)before+=slot.Quantity;
        foreach(var slot in authorization.After)after+=slot.Quantity;
        return before==after;
    }

    private int SlotIndex(InventoryAddress address,string container)
    {
        if(address==null||address.AdapterId!=adapterId||address.ContainerId!=container)return -1;
        return int.TryParse(address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out int index)&&
            index>=0&&index<RemoteInventoryView.MaxSlots?index:-1;
    }
}
