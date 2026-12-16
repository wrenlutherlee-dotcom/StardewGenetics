using StardewGenetics.Core.History;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.Events;
using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Core.Integration;

/// <summary>宿主专用批次联合候选准备，不提交任何状态。</summary>
public sealed class BatchJointPreparation
{
    private readonly ICoreTransactionStore store;
    private readonly CoreTransactions transactions;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private readonly MaterialMergeService merge;
    public BatchJointPreparation(ICoreTransactionStore store,Func<CoreSaveSnapshot,CoreSaveState?> restore,MaterialMergeService merge)
    {this.store=store;this.restore=restore;this.merge=merge;transactions=new(store,restore);}
    public JointInventoryIntent? Prepare(string id,string rulesRevision,long coreRevision,
        GeneticInventorySnapshot inventory,InventoryAddress source,InventoryAddress target,
        string outputId,GeneticTime time,int? splitQuantity,int maximumStack,
        MergePolicy policy=MergePolicy.SameGenotype,string? mixedFamilyId=null,int? mergeQuantity=null)
    {
        if(string.IsNullOrWhiteSpace(rulesRevision)||time==null||maximumStack<=0||
            splitQuantity.HasValue&&mergeQuantity.HasValue)return null;
        var plan=splitQuantity.HasValue
            ?BatchInventoryPlan.Split(id,inventory,source,target,outputId,splitQuantity.Value)
            :mergeQuantity.HasValue
                ?BatchInventoryPlan.Merge(id,inventory,source,target,outputId,maximumStack,mergeQuantity.Value)
                :BatchInventoryPlan.Merge(id,inventory,source,target,outputId,maximumStack);
        if(plan==null||plan.Changes.Any(c=>c.After!=null&&c.After.Quantity>maximumStack))return null;
        var current=store.Read();
        if(current.Revision!=coreRevision)return null;
        var first=plan.Changes[0].Before!;
        var second=plan.Changes[1].Before;
        // 保持旧完整合并及拆分请求的指纹格式不变。
        var payload=mergeQuantity.HasValue
            ?JsonSerializer.Serialize(new {rulesRevision,plan,time,policy,mixedFamilyId,splitQuantity,maximumStack,mergeQuantity})
            :JsonSerializer.Serialize(new {rulesRevision,plan,time,policy,mixedFamilyId,splitQuantity,maximumStack});
        var fingerprint=Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(payload)));
        var result=transactions.Prepare(id,fingerprint,coreRevision,state=>
            GeneticInventoryValidation.MatchesLifecycle(inventory,state.Lifecycle)&&
            (splitQuantity.HasValue
                ?state.Lifecycle.SplitBatch(first.MaterialId,outputId,splitQuantity.Value,time,id+":0",id+":1")!=null
                :state.Lifecycle.MergeBatches(first.MaterialId,second!.MaterialId,outputId,
                    mergeQuantity??first.Quantity,merge,policy,time,
                    id+":0",id+":1",id+":2",mixedFamilyId)!=null),
            out var prepared,new[]{new GeneticEventDraft(splitQuantity.HasValue?"core.batch.split":"core.batch.merge",outputId,payload)});
        if(result.Status!=TransactionStatus.Prepared||prepared==null||
            !InventoryTransactionValidation.TryValidate(current,prepared,inventory,plan,restore,out _))return null;
        return new(prepared,plan);
    }
}
