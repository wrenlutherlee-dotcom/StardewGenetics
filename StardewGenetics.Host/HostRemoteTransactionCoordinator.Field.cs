using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

internal sealed partial class HostRemoteTransactionCoordinator
{
    private readonly Dictionary<string,FieldEntry> fieldLedger=new(StringComparer.Ordinal);

    private sealed class FieldEntry
    {
        internal IRemoteManagedAuthorization Authorization=null!;
        internal PreparedTransaction? Core;
        internal RemoteTransactionStatus Status=RemoteTransactionStatus.Authorized;
        internal RemoteExecutionEvidence? Evidence;
        internal TransactionReceipt? Receipt;
        internal long ExpiresAt;
        internal string RequestHash="";
        internal IRemoteFieldDriver Driver=null!;
    }

    internal sealed record FieldIssueResult(RemoteTransactionStatus Status,HostFieldAuthorization? Authorization);

    /// <summary>为普通田间操作签发受控授权；先统一检查串行、墓碑与 Core 候选，
    /// 再应用 Host 权威田间实体变更。无法证明的状态进入隔离或拒绝，不签发授权。</summary>
    internal FieldIssueResult IssueField(HostFieldAuthorization? authorization,PreparedTransaction? core,
        IRemoteFieldDriver? driver,long now)
    {
        var result=IssueManaged(authorization,core,driver,now);
        return new(result.Status,result.Authorization as HostFieldAuthorization);
    }

    /// <summary>为共享账本上的受控操作签发授权（字段、容器、商店、出货与消耗共用）：
    /// 先统一检查串行、墓碑与 Core 候选，再应用 Host 权威变更；无法证明的状态进入隔离或拒绝。</summary>
    internal (RemoteTransactionStatus Status,IRemoteManagedAuthorization? Authorization) IssueManaged(
        IRemoteManagedAuthorization? authorization,PreparedTransaction? core,
        IRemoteFieldDriver? driver,long now)
    {
        if(authorization==null||driver==null||!authorization.Valid()||
            authorization.TransactionId!=HostInventoryAuthorization.TransactionIdOf(authorization.Actor,authorization.RequestId))
            return new(RemoteTransactionStatus.Rejected,null);
        if(!FieldPreconditions(authorization.TransactionId,authorization.Actor,authorization.RequestId,
            authorization.RequestHash,core,now,out _))
            return new(RemoteTransactionStatus.Rejected,null);
        var apply=ApplyHostFieldSafe(driver);
        if(apply==RemoteFieldMutationStatus.Rejected)return new(RemoteTransactionStatus.Rejected,null);
        if(apply==RemoteFieldMutationStatus.RecoveryRequired)
        {
            // 授权前 Host 实体变更无法证明回滚：仍以既有账本登记隔离裁决，
            // 保留事务/请求摘要/行动者及驱动证据，参与查询、重复拒绝与保存未收敛检查。
            var quarantined=new FieldEntry
            {
                Authorization=authorization,
                Core=core,
                ExpiresAt=now+leaseMs,
                RequestHash=authorization.RequestHash,
                Driver=driver
            };
            fieldLedger.Add(authorization.TransactionId,quarantined);
            QuarantineField(quarantined);
            return new(RemoteTransactionStatus.Quarantined,null);
        }
        var entry=new FieldEntry
        {
            Authorization=authorization,
            Core=core,
            ExpiresAt=now+leaseMs,
            RequestHash=authorization.RequestHash,
            Driver=driver
        };
        fieldLedger.Add(authorization.TransactionId,entry);
        return new(RemoteTransactionStatus.Authorized,authorization);
    }

    /// <summary>执行不需客机库存变更的 Host 权威田间操作（移除、镰刀收获、明确销毁）：
    /// 同一串行与隔离门禁下应用实体变更、独立复核后再提交 Core；物理-only 不制造虚假事务。</summary>
    internal RemoteTransactionStatus ExecuteHostOnlyField(HostFieldAuthorization? authorization,
        PreparedTransaction? core,IRemoteFieldDriver? driver,long now)
        =>ExecuteHostOnlyManaged(authorization,core,driver,now);

    /// <summary>共享账本上的 Host-only 受控操作：应用 Host 权威变更、独立复核后提交 Core，
    /// 物理-only 不制造虚假 Core 事务；隔离复用既有账本与保存冻结。</summary>
    internal RemoteTransactionStatus ExecuteHostOnlyManaged(IRemoteManagedAuthorization? authorization,
        PreparedTransaction? core,IRemoteFieldDriver? driver,long now)
    {
        if(authorization==null||driver==null||!authorization.Valid()||
            authorization.Before.Count!=0||authorization.After.Count!=0||
            authorization.TransactionId!=HostInventoryAuthorization.TransactionIdOf(authorization.Actor,authorization.RequestId)||
            !FieldPreconditions(authorization.TransactionId,authorization.Actor,authorization.RequestId,
                authorization.RequestHash,core,now,out _))
            return RemoteTransactionStatus.Rejected;
        var entry=new FieldEntry
        {
            Authorization=authorization,
            Core=core,
            ExpiresAt=now+leaseMs,
            RequestHash=authorization.RequestHash,
            Driver=driver
        };
        fieldLedger.Add(authorization.TransactionId,entry);
        var apply=ApplyHostFieldSafe(driver);
        if(apply==RemoteFieldMutationStatus.Rejected)
        {
            fieldLedger.Remove(authorization.TransactionId);
            return RemoteTransactionStatus.Rejected;
        }
        if(apply==RemoteFieldMutationStatus.RecoveryRequired)
        {
            QuarantineField(entry);
            return RemoteTransactionStatus.Quarantined;
        }
        if(!VerifyHostAfterSafe(driver))
        {
            if(TryRollbackHostSafe(driver))
            {
                fieldLedger.Remove(authorization.TransactionId);
                return RemoteTransactionStatus.Rejected;
            }
            QuarantineField(entry);
            return RemoteTransactionStatus.Quarantined;
        }
        var status=CommitField(entry);
        if(status==RemoteTransactionStatus.PendingConfirmation)entry.Status=status;
        return status;
    }

    /// <summary>按行动者、请求标识、操作与规范化摘要查询普通田间事务；
    /// 查询不创建候选、材料身份或授权，未命中只返回拒绝。</summary>
    internal (RemoteTransactionStatus? Status,HostFieldAuthorization? Authorization) LookupField(
        long actor,string requestId,string operation,string requestHash,long now)
    {
        var managed=LookupManaged(actor,requestId,operation,requestHash,now);
        return (managed.Status,managed.Authorization as HostFieldAuthorization);
    }

    /// <summary>共享账本查询：字段、容器、商店、出货与消耗事务复用同一身份/摘要/墓碑/隔离语义。</summary>
    internal (RemoteTransactionStatus? Status,IRemoteManagedAuthorization? Authorization) LookupManaged(
        long actor,string requestId,string operation,string requestHash,long now)
    {
        if(actor<=0||!HostNetworkWire.Token(requestId)||
            !HostRemoteFieldOperations.Allowed(operation)&&
            !HostRemoteStorageOperations.Allowed(operation)&&
            !HostRemoteStorageOperations.HostOnly(operation)||
            !RemoteSlotExpectation.IsFingerprint(requestHash))
            return (RemoteTransactionStatus.Rejected,null);
        string id=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        if(fieldLedger.TryGetValue(id,out var entry))
        {
            if(entry.Authorization.Actor!=actor||entry.Authorization.RequestId!=requestId||
                entry.Authorization.Operation!=operation||entry.RequestHash!=requestHash)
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
        if(ledger.TryGetValue(id,out _))return (RemoteTransactionStatus.Rejected,null);
        if(tombstones.TryGetValue(id,out var tombstone))
        {
            if(tombstone.RequestHash!=requestHash)return (RemoteTransactionStatus.Rejected,null);
            if(tombstone.Isolated)return (RemoteTransactionStatus.Quarantined,null);
            return (tombstone.Status==RemoteTransactionStatus.Committed
                ?RemoteTransactionStatus.Committed:RemoteTransactionStatus.Rejected,null);
        }
        return (null,null);
    }

    /// <summary>接收所属客机普通田间执行证据并裁决；冲突、不确定与非法证据进入隔离，
    /// 终态不重开，迟到证据沿用既有保存边界隔离语义。</summary>
    internal RemoteTransactionStatus ReportFieldEvidence(long actor,string requestId,
        RemoteExecutionEvidence? evidence,long now)
    {
        if(evidence==null||actor<=0||!HostNetworkWire.Token(requestId)||!evidence.Valid()||
            evidence.Actor!=actor||
            !HostRemoteFieldOperations.Allowed(evidence.Operation)&&
            !HostRemoteStorageOperations.Allowed(evidence.Operation)&&
            !HostRemoteStorageOperations.HostOnly(evidence.Operation)||
            evidence.TransactionId!=HostInventoryAuthorization.TransactionIdOf(actor,requestId))
            return RemoteTransactionStatus.Rejected;
        if(!fieldLedger.TryGetValue(evidence.TransactionId,out var entry))
        {
            if(tombstones.TryGetValue(evidence.TransactionId,out var tombstone))
            {
                if(tombstone.Status==RemoteTransactionStatus.Committed)
                    return RemoteTransactionStatus.Committed;
                if(tombstone.Isolated)return RemoteTransactionStatus.Quarantined;
                if(evidence.Applied||evidence.Uncertain)
                {
                    tombstone.Isolated=true;
                    try{quarantine();}catch{}
                    return RemoteTransactionStatus.Quarantined;
                }
                return RemoteTransactionStatus.Rejected;
            }
            return RemoteTransactionStatus.Rejected;
        }
        if(actor!=entry.Authorization.Actor||evidence.Actor!=actor||
            requestId!=entry.Authorization.RequestId||
            evidence.Operation!=entry.Authorization.Operation)return RemoteTransactionStatus.Rejected;
        if(entry.Status is RemoteTransactionStatus.Committed or RemoteTransactionStatus.Rejected
            or RemoteTransactionStatus.Quarantined)
        {
            if(entry.Status==RemoteTransactionStatus.Rejected&&
                (evidence.Applied||evidence.Uncertain)&&
                (entry.Evidence==null||!SameEvidence(entry.Evidence,evidence)))
            {
                entry.Evidence=evidence;
                QuarantineField(entry);
                return entry.Status;
            }
            return entry.Status;
        }
        if(entry.Evidence!=null)
        {
            if(SameEvidence(entry.Evidence,evidence))return entry.Status;
            if(evidence.Uncertain)entry.Evidence=evidence;
            QuarantineField(entry);
            return entry.Status;
        }
        if(evidence.Uncertain)
        {
            entry.Evidence=evidence;
            QuarantineField(entry);
            return entry.Status;
        }
        if(evidence.Applied&&
            (!RemoteFieldSlotRules.MatchesBefore(entry.Authorization.Before,evidence.Observed)||
             !RemoteFieldSlotRules.MatchesAfter(entry.Authorization.After,evidence.Result)))
        {
            entry.Evidence=evidence;
            QuarantineField(entry);
            return entry.Status;
        }
        if(now>entry.ExpiresAt)
        {
            entry.Evidence=evidence;
            entry.Status=RemoteTransactionStatus.PendingConfirmation;
            return entry.Status;
        }
        if(!evidence.Applied)
        {
            entry.Evidence=evidence;
            return VerifyFieldEntry(entry,now);
        }
        entry.Evidence=evidence;
        entry.Status=RemoteTransactionStatus.Executed;
        return entry.Status;
    }

    private bool FieldPreconditions(string transactionId,long actor,string requestId,string requestHash,
        PreparedTransaction? core,long now,out CoreSaveSnapshot? current)
    {
        current=null;
        if(actor<=0||!HostNetworkWire.Token(requestId)||
            !RemoteSlotExpectation.IsFingerprint(requestHash)||!Available())return false;
        TrimFinalEntries();
        if(OpenCount()>=MaxPending)return false;
        if(tombstones.Count>=MaxRejectedTombstones)return false;
        if(ledger.ContainsKey(transactionId)||fieldLedger.ContainsKey(transactionId)||
            tombstones.ContainsKey(transactionId))return false;
        if(HasOpenTransaction)return false;
        try
        {
            current=store.Read();
            if(store.Find(transactionId)!=null)return false;
            if(core==null)return true;
            if(core.ExpectedRevision!=current.Revision||store.Find(core.Id)!=null||
                !CoreSaveCodec.TryDecode(core.CandidateJson,out var next)||next==null||
                next.SaveId!=current.SaveId||next.Revision!=current.Revision+1||
                restore(next)==null)
                return false;
            return true;
        }
        catch
        {
            return false;
        }
    }

    private RemoteTransactionStatus VerifyFieldEntry(FieldEntry entry,long now)
    {
        if(entry.Status is RemoteTransactionStatus.Committed or RemoteTransactionStatus.Rejected
            or RemoteTransactionStatus.Quarantined)return entry.Status;
        if(!Available())
        {
            entry.Status=RemoteTransactionStatus.PendingConfirmation;
            return entry.Status;
        }
        var authorization=entry.Authorization;
        bool hasInventory=authorization.Before.Count>0||authorization.After.Count>0;
        IReadOnlyList<RemoteSlotExpectation>? observed=null;
        if(hasInventory)
        {
            try{observed=observeSlots(authorization.Actor);}catch{observed=null;}
            if(observed==null||!ValidObservation(observed))
            {
                entry.Status=RemoteTransactionStatus.PendingConfirmation;
                return entry.Status;
            }
        }
        if(entry.Evidence is {Uncertain:true})
        {
            QuarantineField(entry);
            return entry.Status;
        }
        if(entry.Evidence is {Applied:true} evidence)
        {
            bool afterObserved=!hasInventory||
                ObservationMatches(authorization.After,evidence.Result,observed!);
            if(afterObserved)
            {
                if(VerifyHostAfterSafe(entry.Driver))return CommitField(entry);
                QuarantineField(entry);
                return entry.Status;
            }
            if(!hasInventory||ObservationMatches(authorization.Before,null,observed!))
            {
                entry.Status=RemoteTransactionStatus.PendingConfirmation;
                return entry.Status;
            }
            if(ObservationMatches(authorization.After,null,observed!,verifyStable:false))
            {
                QuarantineField(entry);
                return entry.Status;
            }
            entry.Status=RemoteTransactionStatus.PendingConfirmation;
            return entry.Status;
        }
        if(entry.Evidence!=null)
        {
            if(!hasInventory||ObservationMatches(authorization.Before,null,observed!))
            {
                if(TryRollbackHostSafe(entry.Driver))return RejectField(entry);
                QuarantineField(entry);
                return entry.Status;
            }
            if(ObservationMatches(authorization.After,null,observed!))
            {
                if(VerifyHostAfterSafe(entry.Driver))return CommitField(entry);
                QuarantineField(entry);
                return entry.Status;
            }
            entry.Status=RemoteTransactionStatus.PendingConfirmation;
            return entry.Status;
        }
        if(!hasInventory)
        {
            entry.Status=RemoteTransactionStatus.PendingConfirmation;
            return entry.Status;
        }
        if(ObservationMatches(authorization.Before,null,observed!))
        {
            // 证据缺失且仅观察到前态：迟到同步仍可能到达，不能凭固定超时拒绝。
            entry.Status=RemoteTransactionStatus.PendingConfirmation;
            return entry.Status;
        }
        if(ObservationMatches(authorization.After,null,observed!))
        {
            if(VerifyHostAfterSafe(entry.Driver))return CommitField(entry);
            QuarantineField(entry);
            return entry.Status;
        }
        if(ObservationMatches(authorization.After,null,observed!,verifyStable:false))
        {
            QuarantineField(entry);
            return entry.Status;
        }
        entry.Status=RemoteTransactionStatus.PendingConfirmation;
        return entry.Status;
    }

    private RemoteTransactionStatus CommitField(FieldEntry entry)
    {
        if(!Available())
        {
            entry.Status=RemoteTransactionStatus.PendingConfirmation;
            return entry.Status;
        }
        if(entry.Core!=null)
        {
            try
            {
                if(store.Read().Revision!=entry.Core.ExpectedRevision)
                {
                    QuarantineField(entry);
                    return entry.Status;
                }
                var result=transactions.Commit(entry.Core);
                if(result.Status is not (TransactionStatus.Committed or TransactionStatus.Reused))
                {
                    QuarantineField(entry);
                    return entry.Status;
                }
                entry.Receipt=result.Receipt;
                entry.Core=null;
            }
            catch
            {
                QuarantineField(entry);
                return entry.Status;
            }
        }
        bool completed;
        try{completed=entry.Driver.Complete();}
        catch{completed=false;}
        if(!completed)
        {
            QuarantineField(entry);
            return entry.Status;
        }
        entry.Status=RemoteTransactionStatus.Committed;
        return entry.Status;
    }

    private static RemoteFieldMutationStatus ApplyHostFieldSafe(IRemoteFieldDriver driver)
    {
        try{return driver.ApplyHostField();}
        catch{return RemoteFieldMutationStatus.RecoveryRequired;}
    }

    private static bool VerifyHostAfterSafe(IRemoteFieldDriver driver)
    {
        try{return driver.VerifyHostAfter();}
        catch{return false;}
    }

    private static bool TryRollbackHostSafe(IRemoteFieldDriver driver)
    {
        try{return driver.TryRollbackHost();}
        catch{return false;}
    }

    private void QuarantineField(FieldEntry entry)
    {
        entry.Core=null;
        entry.Status=RemoteTransactionStatus.Quarantined;
        try{quarantine();}catch{}
    }

    private static RemoteTransactionStatus RejectField(FieldEntry entry)
    {
        entry.Core=null;
        entry.Status=RemoteTransactionStatus.Rejected;
        return entry.Status;
    }
}
