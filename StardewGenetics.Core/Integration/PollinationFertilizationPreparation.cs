using StardewGenetics.Core.Events;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Transactions;
using System.Text.Json;

namespace StardewGenetics.Core.Integration;

/// <summary>将受精结果与花粉消耗作为同一 Core 事务保存，供后续收获交付读取。</summary>
public sealed class PollinationFertilizationPreparation
{
    private readonly ICoreTransactionStore store;
    private readonly CoreTransactions transactions;
    public PollinationFertilizationPreparation(ICoreTransactionStore store,Func<CoreSaveSnapshot,CoreSaveState?> restore)
    {this.store=store;transactions=new(store,restore);}

    /// <summary>对已有授粉凭证的待处理花粉执行受精或过期终止。</summary>
    public TransactionResult Prepare(string materialId,long cycle,long revision,long now,out PreparedTransaction? prepared)
    {
        prepared=null;
        if(string.IsNullOrWhiteSpace(materialId)||cycle<0||now<0)return new(TransactionStatus.Rejected);
        var transferId=PollinationCycleIdentity.Create(materialId,cycle);
        var id=transferId+":fertilize";
        if(store.Find(transferId)==null)return new(TransactionStatus.Rejected);
        var events=new List<GeneticEventDraft>();
        return transactions.Prepare(id,id,revision,state=>{
            var plant=state.Lifecycle.Find(materialId);
            if(plant==null||plant.Quantity!=1||plant.State!="core.active"||plant.BiologicalStatus==StardewGenetics.Core.History.BiologicalStatus.Dead||
                state.Pollination==null)return false;
            // 已消耗但缺少受精回执属于不一致状态，不能补造终止结果。
            var before=state.Pollination.Export();
            if(before.Consumed.Contains(transferId,StringComparer.Ordinal)||
                !before.Pending.Any(x=>x.Id==transferId&&x.RecipientId==materialId))
                return false;
            var result=state.Pollination.TryExpire(transferId,materialId,now)
                ?new ReproductionOutcome(ReproductionStatus.Rejected)
                :state.Pollination.Fertilize(transferId,new ReproductionParent(materialId,plant.Record),now);
            // 只有实际消耗花粉的结果才能成为最终周期凭证。
            if(!state.Pollination.Export().Consumed.Contains(transferId,StringComparer.Ordinal))return false;
            events.Add(new("core.pollination.fertilized",materialId,JsonSerializer.Serialize(result)));
            events.Add(new("core.pollination.maternal",materialId,JsonSerializer.Serialize(plant.Record)));
            return true;
        },out prepared,events);
    }

    /// <summary>原子提交受精结果凭证和已消耗花粉快照。</summary>
    public TransactionResult Commit(PreparedTransaction prepared)=>transactions.Commit(prepared);
}
