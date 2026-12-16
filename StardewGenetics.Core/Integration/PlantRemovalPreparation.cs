using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Core.Integration;

public enum PlantRemovalReason { Death, Destruction, ConfirmedMissing }

/// <summary>仅准备宿主确认的植株移除；未加载或未扫描不构成移除证据。</summary>
public sealed class PlantRemovalPreparation
{
    private readonly ICoreTransactionStore store;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private readonly SpeciesBindings bindings;
    public PlantRemovalPreparation(ICoreTransactionStore store,Func<CoreSaveSnapshot,CoreSaveState?> restore,SpeciesBindings bindings)
    {this.store=store;this.restore=restore;this.bindings=bindings;}
    public JointInventoryIntent? Prepare(string eventId,string rulesRevision,long coreRevision,
        GeneticInventorySnapshot inventory,InventoryAddress plant,string adapterId,string plantObjectId,
        PlantRemovalReason reason,GeneticTime time)
    {
        if(!GeneticInventoryValidation.Valid(inventory)||time==null||
            string.IsNullOrWhiteSpace(eventId)||string.IsNullOrWhiteSpace(rulesRevision)||
            !Enum.IsDefined(typeof(PlantRemovalReason),reason))return null;
        var mapping=bindings.Find(adapterId,plantObjectId,MaterialRoles.Plant);
        var source=inventory.Slots.SingleOrDefault(x=>x.Address==plant);
        if(mapping==null||mapping.CarrierDefinitionId!=null||source==null||source.Quantity!=1)return null;
        var id="core.plant.removal:"+Hash(new {source.MaterialId,eventId});
        var nextState=reason switch {
            PlantRemovalReason.Death=>"core.dead",
            PlantRemovalReason.Destruction=>"core.destroyed",
            _=>"core.unknown"
        };
        var plan=new GeneticInventoryPlan(id,inventory.AdapterId,inventory.Revision,
            new[]{new InventorySlotChange(plant,source,null)});
        var current=store.Read();
        if(current.Revision!=coreRevision)return null;
        var payload=JsonSerializer.Serialize(new {rulesRevision,plan,adapterId,plantObjectId,reason,time,eventId});
        var result=new CoreTransactions(store,restore).Prepare(id,Hash(payload),coreRevision,state=>{
            var material=state.Lifecycle.Find(source.MaterialId);
            return material!=null&&material.State=="core.active"&&material.Quantity==1&&
                material.Record.Material.Kind==GeneticMaterialKind.Individual&&
                material.Record.Material.Identity.SpeciesId==mapping.SpeciesId&&
                GeneticInventoryValidation.MatchesLifecycle(inventory,state.Lifecycle)&&
                (reason!=PlantRemovalReason.Death||material.BiologicalStatus==BiologicalStatus.Dead||
                    state.Lifecycle.RecordDeath(source.MaterialId,time,id+":death","plant removal"))&&
                state.Lifecycle.ChangeState(source.MaterialId,nextState,time,id+":state","core.plant.removal",reason.ToString());
        },out var prepared,new[]{new GeneticEventDraft("core.plant.removal",source.MaterialId,payload)});
        return result.Status==TransactionStatus.Prepared&&prepared!=null&&
            InventoryTransactionValidation.TryValidate(current,prepared,inventory,plan,restore,out _)
            ?new(prepared,plan):null;
    }
    private static string Hash<T>(T value)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
}
