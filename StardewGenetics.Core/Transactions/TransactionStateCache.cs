using System.Runtime.CompilerServices;
using StardewGenetics.Core.Persistence;

namespace StardewGenetics.Core.Transactions;

internal sealed record CachedTransactionCandidate(CoreSaveSnapshot Snapshot,CoreSaveState State);

/// <summary>
/// 仅用于只读验证的弱引用缓存：同一快照/已准备候选的完整恢复结果（包含生命周期与引用校验）
/// 可在同一冻结规则集下复用。缓存值为只读验证用途，任何提交路径都不得在其上执行候选变更；
/// 可变的 <see cref="CoreTransactions.Prepare"/> 候选始终由调用方 restore 新构造。
/// </summary>
internal static class TransactionStateCache
{
    private static readonly ConditionalWeakTable<CoreSaveSnapshot,CoreSaveState> snapshotStates=new();
    private static readonly ConditionalWeakTable<PreparedTransaction,CachedTransactionCandidate> candidates=new();

    internal static CoreSaveState? ReadOnlyState(CoreSaveSnapshot? snapshot,
        Func<CoreSaveSnapshot,CoreSaveState?>? restore)
    {
        if(snapshot==null||restore==null)return null;
        if(snapshotStates.TryGetValue(snapshot,out var cached))return cached;
        var restored=restore(snapshot);
        if(restored==null)return null;
        return snapshotStates.GetValue(snapshot,_=>restored);
    }

    internal static void RegisterCandidate(PreparedTransaction prepared,CoreSaveSnapshot snapshot,CoreSaveState state)
    {
        if(prepared==null||snapshot==null||state==null)return;
        snapshotStates.GetValue(snapshot,_=>state);
        candidates.GetValue(prepared,_=>new(snapshot,state));
    }

    internal static bool TryGetCandidate(PreparedTransaction? prepared,
        Func<CoreSaveSnapshot,CoreSaveState?>? restore,out CoreSaveSnapshot? snapshot,out CoreSaveState? state)
    {
        snapshot=null;state=null;
        if(prepared==null||restore==null)return false;
        if(candidates.TryGetValue(prepared,out var cached))
        {
            snapshot=cached.Snapshot;state=cached.State;return true;
        }
        if(!CoreSaveCodec.TryDecode(prepared.CandidateJson,out var decoded)||decoded==null)return false;
        var restored=ReadOnlyState(decoded,restore);
        if(restored==null)return false;
        cached=candidates.GetValue(prepared,_=>new(decoded,restored));
        snapshot=cached.Snapshot;state=cached.State;
        return true;
    }
}
