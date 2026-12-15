using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Lineage;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Core.Integration;

/// <summary>在收获候选状态内登记子代；不得独立提交或直接发放游戏物品。</summary>
public static class PollinationOffspringRegistration
{
    /// <summary>使用周期派生的固定材料身份，已登记的子代不得再次登记。</summary>
    public static string MaterialId(string plantId,long cycle)=>
        PollinationCycleIdentity.Create(plantId,cycle)+":seed";

    /// <summary>校验持久受精结果并登记双亲家系与子代材料。</summary>
    public static bool TryRegister(ICoreTransactionStore store,CoreSaveState state,string plantId,
        long cycle,GeneticTime time)
    {
        if(state==null||time==null||!PollinationOffspringReceipt.TryRead(store,plantId,cycle,out var outcome)||
            outcome?.Status!=ReproductionStatus.Formed||outcome.Offspring==null)return false;
        var child=outcome.Offspring;
        var origin=child.Annotations.Origin;
        if(origin==null)return false;
        // 亲本身份来自持久花粉传递凭证，而非调用者提供的任意材料。
        var transfer=store.Find(PollinationCycleIdentity.Create(plantId,cycle));
        if(transfer==null)return false;
        var id=MaterialId(plantId,cycle);
        if(state.Lifecycle.Find(id)!=null)return false;
        // 亲本快照尚未接入持久凭证时拒绝登记，避免用收获时已突变的亲本重建家系。
        return false;
    }
}
