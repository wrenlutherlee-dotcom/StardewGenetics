using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Core.Integration;

/// <summary>准备宿主明确证实的整份物品材料销毁；不因容器未扫描或材料缺失推定销毁。</summary>
public sealed class MaterialDestructionPreparation
{
    private readonly ICoreTransactionStore store;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private readonly SpeciesBindings bindings;
    public MaterialDestructionPreparation(ICoreTransactionStore store,
        Func<CoreSaveSnapshot,CoreSaveState?> restore,SpeciesBindings bindings)
    {this.store=store;this.restore=restore;this.bindings=bindings;}

    /// <summary>销毁精确库存源，保留原数量、基因记录及家系历史；不代表生物学死亡。</summary>
    public JointInventoryIntent? Prepare(string rulesRevision,long coreRevision,
        GeneticInventorySnapshot inventory,InventoryAddress address,string adapterId,
        string objectId,string reason,GeneticTime time)
    {
        if(!GeneticInventoryValidation.Valid(inventory)||address==null||time==null||
            string.IsNullOrWhiteSpace(rulesRevision)||string.IsNullOrWhiteSpace(reason)||
            string.IsNullOrWhiteSpace(adapterId)||string.IsNullOrWhiteSpace(objectId))return null;
        var source=inventory.Slots.SingleOrDefault(slot=>slot.Address==address);
        var mapping=bindings.Find(adapterId,objectId,MaterialRoles.Item);
        if(source==null||mapping==null||mapping.CarrierDefinitionId!=null)return null;
        string id="core.material.destroyed:"+Hash(source.MaterialId);
        if(store.Find(id)!=null)return null;
        var plan=new GeneticInventoryPlan(id,inventory.AdapterId,inventory.Revision,
            new[]{new InventorySlotChange(address,source,null)});
        var current=store.Read();
        if(current.Revision!=coreRevision)return null;
        var payload=JsonSerializer.Serialize(new {rulesRevision,plan,adapterId,objectId,reason,time});
        var result=new CoreTransactions(store,restore).Prepare(id,Hash(payload),coreRevision,state=>
        {
            var material=state.Lifecycle.Find(source.MaterialId);
            return material!=null&&material.State=="core.active"&&material.Quantity==source.Quantity&&
                material.Record.Material.Kind==GeneticMaterialKind.Individual&&
                material.Record.Material.Identity.SpeciesId==mapping.SpeciesId&&
                GeneticInventoryValidation.MatchesLifecycle(inventory,state.Lifecycle)&&
                state.Lifecycle.ChangeState(source.MaterialId,"core.destroyed",time,id+":state",
                    "core.material.destroyed",reason);
        },out var prepared,new[]{new GeneticEventDraft("core.material.destroyed",source.MaterialId,payload)});
        return result.Status==TransactionStatus.Prepared&&prepared!=null&&
            InventoryTransactionValidation.TryValidate(current,prepared,inventory,plan,restore,out _)
            ?new(prepared,plan):null;
    }
    private static string Hash<T>(T value)=>Convert.ToHexString(
        SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
}
