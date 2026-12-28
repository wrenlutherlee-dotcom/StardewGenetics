using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.Diagnostics;

namespace StardewGenetics.Core.Integration;

/// <summary>验证联合候选状态，不执行两个独立存储的非原子提交。</summary>
public static class InventoryTransactionValidation
{
    public static bool TryValidate(CoreSaveSnapshot current,PreparedTransaction transaction,
        GeneticInventorySnapshot inventory,GeneticInventoryPlan plan,
        Func<CoreSaveSnapshot,CoreSaveState?> restore,out GeneticInventorySnapshot? projected)
    {
        projected=null;
        bool perf=PerformanceDiagnostics.Enabled;
        if(perf)PerformanceDiagnostics.Increment("inventory.validate");
        if(current==null||transaction==null||plan==null||restore==null||
            transaction.Id!=plan.TransactionId||transaction.ExpectedRevision!=current.Revision||
            current.Revision<0||current.Revision==long.MaxValue||
            !TransactionStateCache.TryGetCandidate(transaction,restore,out var next,out var after)||
            next==null||after==null||
            next.SaveId!=current.SaveId||next.Revision!=current.Revision+1||
            !GeneticInventoryValidation.TryProject(inventory,plan,out var candidate))return false;
        // 仅做只读比对：当前快照与同一已准备候选的恢复结果在冻结规则集内可复用。
        var before=TransactionStateCache.ReadOnlyState(current,restore);
        if(before==null||
            !GeneticInventoryValidation.MatchesLifecycleValidated(inventory,before.Lifecycle)||
            !GeneticInventoryValidation.MatchesLifecycleValidated(candidate!,after.Lifecycle))return false;
        // 从库存移除的批次不得仍处于可用状态，除非由宿主另行提供跨容器联合视图。
        var retained=candidate!.Slots.Select(x=>x.MaterialId).ToHashSet(StringComparer.Ordinal);
        foreach(var slot in inventory.Slots)
        {
            if(retained.Contains(slot.MaterialId))continue;
            var material=after.Lifecycle.Find(slot.MaterialId);
            var carrier=material==null?after.Lifecycle.FindCarrier(slot.MaterialId):null;
            if(material==null&&carrier==null)return false;
            string state=material?.State??carrier!.State;
            if(state=="core.active"||state=="core.stored")return false;
        }
        projected=candidate;return true;
    }
}
