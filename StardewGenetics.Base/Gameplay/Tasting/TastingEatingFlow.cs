namespace StardewGenetics.Base;

/// <summary>食用前捕获的不可变品鉴快照；用于食用最后一件物品后的记录与堆叠等价去重。</summary>
internal sealed record TastingPreEatSnapshot(
    string PlayerId,
    string SaveId,
    int Day,
    string ItemQualifiedItemId,
    string ItemDisplayName,
    string RuntimeType,
    int StackAtCapture,
    string StableItemFingerprint,
    string MaterialId,
    string SpeciesId,
    string? Category,
    TastingStackIdentity StackIdentity,
    EvaluationPhenotypeInput Phenotype);

/// <summary>原版食用后由运行时收集的成功证据；不依赖生命/体力变化，也不包含任何写入副作用。</summary>
internal sealed record TastingEatEvidence(
    string PlayerId,
    string SaveId,
    bool VanillaEatingAccepted,
    bool PayloadIdentityMatches,
    bool PayloadUnbound,
    int OriginalSlotStackAfter,
    bool? RemainingMaterialVerified);

/// <summary>待品鉴食用阶段。</summary>
internal enum TastingPendingPhase
{
    None=0,
    AwaitingConsumption=1,
    AwaitingCompletion=2
}

/// <summary>
/// B7.2 品鉴食用快照生命周期与成功证据验证（纯逻辑）：
/// 快照绑定玩家/存档/载荷指纹并设有界 TTL；取消、失败、过期、存档切换或新食用事件都会清理旧快照，
/// 只有原版接受食用且实际精确消耗 1 份（或移除最后 1 份）后才允许进入等待 doneEating 结算完成。
/// </summary>
internal sealed class TastingPendingTracker
{
    internal const int MaximumPendingTicks=1800;

    private sealed record Pending(
        TastingPendingPhase Phase,
        TastingPreEatSnapshot Snapshot,
        long StartedTick,
        long ExpiresAtTick,
        string? PayloadFingerprint=null);

    private Pending? pending;

    internal TastingPendingPhase Phase=>pending?.Phase??TastingPendingPhase.None;
    internal TastingPreEatSnapshot? Snapshot=>pending?.Snapshot;
    internal int BoundedSnapshotCount=>pending==null?0:1;

    /// <summary>开始一次食用尝试时捕获快照；旧快照先被清理，保证旧事件不会匹配新食用。</summary>
    internal bool BeginAttempt(TastingPreEatSnapshot? snapshot,long tick)
    {
        pending=null;
        if(snapshot==null||!ValidSnapshot(snapshot))return false;
        pending=new Pending(TastingPendingPhase.AwaitingConsumption,snapshot,tick,tick+MaximumPendingTicks);
        return true;
    }

    /// <summary>
    /// 校验原版食用被接受且精确消耗 1 份的信任证据；失败或取消立即清除快照。
    /// attemptSnapshot 非空时必须与当前待处理快照为同一实例，且载荷指纹必须等于该快照的食用前稳定指纹，
    /// 防止旧调用/旧快照被错误关联到新食用事件。
    /// </summary>
    internal bool ConfirmConsumption(TastingEatEvidence? evidence,string? payloadFingerprint,long tick,
        TastingPreEatSnapshot? attemptSnapshot=null)
    {
        if(pending==null||pending.Phase!=TastingPendingPhase.AwaitingConsumption)return false;
        if(attemptSnapshot!=null&&!ReferenceEquals(pending.Snapshot,attemptSnapshot))
        {
            pending=null;
            return false;
        }
        if(tick>pending.ExpiresAtTick||!ValidEvidence(pending.Snapshot,evidence)||
            string.IsNullOrWhiteSpace(payloadFingerprint)||
            !string.Equals(payloadFingerprint,pending.Snapshot.StableItemFingerprint,StringComparison.Ordinal))
        {
            pending=null;
            return false;
        }
        pending=new Pending(TastingPendingPhase.AwaitingCompletion,pending.Snapshot,pending.StartedTick,
            tick+MaximumPendingTicks,payloadFingerprint);
        return true;
    }

    /// <summary>完成原版 doneEating 结算后取出匹配快照；任何不匹配/过期/重复完成返回 null 并清理。</summary>
    internal TastingPreEatSnapshot? Complete(string? playerId,string? saveId,string? payloadFingerprint,long tick)
    {
        if(pending==null||pending.Phase!=TastingPendingPhase.AwaitingCompletion)return null;
        var current=pending;
        pending=null;
        if(tick>current.ExpiresAtTick||
            !string.Equals(current.Snapshot.PlayerId,playerId,StringComparison.Ordinal)||
            !string.Equals(current.Snapshot.SaveId,saveId,StringComparison.Ordinal)||
            !string.Equals(current.PayloadFingerprint,payloadFingerprint,StringComparison.Ordinal))
            return null;
        return current.Snapshot;
    }

    /// <summary>取消/失败/异常时清理快照。</summary>
    internal void Cancel()=>pending=null;

    /// <summary>节拍推进时清理过期、存档/玩家不匹配或已中止食用的失效快照。</summary>
    internal void OnTick(string? playerId,string? saveId,bool isEating,string? payloadFingerprint,long tick)
    {
        if(pending==null)return;
        if(tick>pending.ExpiresAtTick||
            !string.Equals(pending.Snapshot.PlayerId,playerId,StringComparison.Ordinal)||
            !string.Equals(pending.Snapshot.SaveId,saveId,StringComparison.Ordinal))
        {
            pending=null;
            return;
        }
        if(pending.Phase==TastingPendingPhase.AwaitingCompletion)
        {
            if(!isEating||!string.Equals(pending.PayloadFingerprint,payloadFingerprint,StringComparison.Ordinal))
                pending=null;
        }
        else if(tick>pending.StartedTick)
        {
            // 食用调用已返回但未在当帧确认消耗成功，视为失败/取消。
            pending=null;
        }
    }

    internal static bool ValidEvidence(TastingPreEatSnapshot? snapshot,TastingEatEvidence? evidence)
    {
        if(snapshot==null||evidence==null)return false;
        if(!string.Equals(snapshot.PlayerId,evidence.PlayerId,StringComparison.Ordinal)||
            !string.Equals(snapshot.SaveId,evidence.SaveId,StringComparison.Ordinal))
            return false;
        if(!evidence.VanillaEatingAccepted||!evidence.PayloadIdentityMatches||!evidence.PayloadUnbound)
            return false;
        int expectedAfter=snapshot.StackAtCapture>1?snapshot.StackAtCapture-1:0;
        if(evidence.OriginalSlotStackAfter!=expectedAfter)return false;
        if(snapshot.StackAtCapture>1&&evidence.RemainingMaterialVerified!=true)return false;
        return true;
    }

    private static bool ValidSnapshot(TastingPreEatSnapshot snapshot) =>
        TastingSaveStateCodec.ValidPlayerId(snapshot.PlayerId)&&
        !string.IsNullOrWhiteSpace(snapshot.SaveId)&&snapshot.SaveId.Length<=128&&
        snapshot.Day>=0&&snapshot.StackAtCapture>0&&
        !string.IsNullOrWhiteSpace(snapshot.ItemDisplayName)&&
        TastingSaveStateCodec.ValidSha256(snapshot.StableItemFingerprint)&&
        snapshot.StackIdentity.Version==TastingContract.StackFingerprintVersion&&
        TastingSaveStateCodec.ValidSha256(snapshot.StackIdentity.Fingerprint)&&
        snapshot.Phenotype.Status==EvaluationInputStatus.Trusted;
}
