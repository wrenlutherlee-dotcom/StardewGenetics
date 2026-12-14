using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Core.Api;

/// <summary>每次查询恢复最新已提交快照，不缓存可变状态。</summary>
public sealed class CommittedResourceReader
{
    private readonly ICoreTransactionStore store;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private readonly string saveId;
    public CommittedResourceReader(ICoreTransactionStore store,Func<CoreSaveSnapshot,CoreSaveState?> restore)
    {
        this.store=store??throw new ArgumentNullException(nameof(store));
        this.restore=restore??throw new ArgumentNullException(nameof(restore));
        saveId=store.Read().SaveId;
    }
    public CoreSaveState Read()
    {
        var snapshot=store.Read();
        if(snapshot.SaveId!=saveId)throw new InvalidOperationException("Save changed.");
        return restore(snapshot)??throw new InvalidOperationException("Committed state cannot be restored.");
    }
}
