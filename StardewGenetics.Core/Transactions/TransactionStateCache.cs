using System.Runtime.CompilerServices;
using StardewGenetics.Core.Persistence;

namespace StardewGenetics.Core.Transactions;

internal sealed record CachedTransactionCandidate(CoreSaveSnapshot Snapshot,CoreSaveState State);

/// <summary>
/// 只读验证缓存按恢复验证上下文隔离：上下文键为调用方传入的同一个 restore 委托实例。
/// 不同 Core 实例/规则集或不同 restore 委托（包括拒绝性委托）绝不共享缓存；同一委托在
/// 调用方生命周期内须保持稳定语义（Host 使用会话级稳定委托）。缓存仅用于只读验证，
/// 可变的 <see cref="CoreTransactions.Prepare"/> 候选始终由调用方 restore 新构造。
/// </summary>
internal static class TransactionStateCache
{
    private sealed class ValidationContext
    {
        internal readonly ConditionalWeakTable<CoreSaveSnapshot,CoreSaveState> SnapshotStates=new();
        internal readonly ConditionalWeakTable<PreparedTransaction,CachedTransactionCandidate> Candidates=new();
    }

    private static readonly ConditionalWeakTable<Func<CoreSaveSnapshot,CoreSaveState?>,ValidationContext> contexts=new();

    private static ValidationContext? ContextFor(Func<CoreSaveSnapshot,CoreSaveState?>? restore)=>
        restore==null?null:contexts.GetValue(restore,_=>new ValidationContext());

    internal static CoreSaveState? ReadOnlyState(CoreSaveSnapshot? snapshot,
        Func<CoreSaveSnapshot,CoreSaveState?>? restore)
    {
        if(snapshot==null||restore==null)return null;
        var context=ContextFor(restore);
        if(context==null)return null;
        if(context.SnapshotStates.TryGetValue(snapshot,out var cached))return cached;
        var restored=restore(snapshot);
        if(restored==null)return null;
        return context.SnapshotStates.GetValue(snapshot,_=>restored);
    }

    internal static void RegisterCandidate(PreparedTransaction prepared,CoreSaveSnapshot snapshot,CoreSaveState state,
        Func<CoreSaveSnapshot,CoreSaveState?>? restore)
    {
        if(prepared==null||snapshot==null||state==null)return;
        var context=ContextFor(restore);
        if(context==null)return;
        context.SnapshotStates.GetValue(snapshot,_=>state);
        context.Candidates.GetValue(prepared,_=>new(snapshot,state));
    }

    internal static bool TryGetCandidate(PreparedTransaction? prepared,
        Func<CoreSaveSnapshot,CoreSaveState?>? restore,out CoreSaveSnapshot? snapshot,out CoreSaveState? state)
    {
        snapshot=null;state=null;
        if(prepared==null)return false;
        var context=ContextFor(restore);
        if(context==null)return false;
        if(context.Candidates.TryGetValue(prepared,out var cached))
        {
            snapshot=cached.Snapshot;state=cached.State;return true;
        }
        if(!CoreSaveCodec.TryDecode(prepared.CandidateJson,out var decoded)||decoded==null)return false;
        var restored=ReadOnlyState(decoded,restore);
        if(restored==null)return false;
        cached=context.Candidates.GetValue(prepared,_=>new(decoded,restored));
        snapshot=cached.Snapshot;state=cached.State;
        return true;
    }
}
