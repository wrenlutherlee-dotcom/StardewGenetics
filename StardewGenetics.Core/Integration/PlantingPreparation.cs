using StardewGenetics.Core.Events;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Transactions;
using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Core.Integration;

/// <summary>种植是材料位置及批次变化，不是繁殖。植株槽位属于联合观察范围。</summary>
public sealed class PlantingPreparation
{
    private readonly ICoreTransactionStore store;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private readonly SpeciesBindings bindings;
    private readonly DevelopmentRules development;
    public PlantingPreparation(ICoreTransactionStore store,Func<CoreSaveSnapshot,CoreSaveState?> restore,
        SpeciesBindings bindings,DevelopmentRules development)
    {
        this.store=store??throw new ArgumentNullException(nameof(store));
        this.restore=restore??throw new ArgumentNullException(nameof(restore));
        this.bindings=bindings??throw new ArgumentNullException(nameof(bindings));
        this.development=development??throw new ArgumentNullException(nameof(development));
    }
    public JointInventoryIntent? Prepare(string id,string rulesRevision,long coreRevision,
        GeneticInventorySnapshot inventory,InventoryAddress seed,InventoryAddress plant,
        string seedObjectId,string plantObjectId,string adapterId,string plantId,GeneticTime time)
    {
        if(!GeneticInventoryValidation.Valid(inventory)||seed==plant||time==null||
            string.IsNullOrWhiteSpace(rulesRevision)||inventory.Slots.Any(x=>x.Address==plant))return null;
        var seedMapping=bindings.Find(adapterId,seedObjectId,MaterialRoles.Seed);
        var plantMapping=bindings.Find(adapterId,plantObjectId,MaterialRoles.Plant);
        if(seedMapping==null||plantMapping==null||seedMapping.CarrierDefinitionId!=null||
            plantMapping.CarrierDefinitionId!=null||seedMapping.SpeciesId!=plantMapping.SpeciesId)return null;
        var slot=inventory.Slots.SingleOrDefault(x=>x.Address==seed);
        if(slot==null)return null;
        var current=store.Read();
        if(current.Revision!=coreRevision)return null;
        // 单粒种子直接延续身份；堆叠种子拆出独立身份。
        if(slot.Quantity==1&&plantId!=slot.MaterialId)return null;
        var plan=slot.Quantity==1
            ?new GeneticInventoryPlan(id,inventory.AdapterId,inventory.Revision,new[]{
                new InventorySlotChange(seed,slot,null),
                new InventorySlotChange(plant,null,slot with {Address=plant})})
            :BatchInventoryPlan.Split(id,inventory,seed,plant,plantId,1);
        if(plan==null||!GeneticInventoryValidation.TryProject(inventory,plan,out _))return null;
        var payload=JsonSerializer.Serialize(new {rulesRevision,plan,seedObjectId,plantObjectId,adapterId,time});
        var fingerprint=Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(payload)));
        var result=new CoreTransactions(store,restore).Prepare(id,fingerprint,coreRevision,state=>{
            var material=state.Lifecycle.Find(slot.MaterialId);
            if(material==null||material.State!="core.active"||material.Record.Material.Kind!=GeneticMaterialKind.Individual||
                material.Record.Material.Identity.SpeciesId!=seedMapping.SpeciesId||
                !development.Evaluate(material.Record).Viable||
                !GeneticInventoryValidation.MatchesLifecycle(inventory,state.Lifecycle))return false;
            if(slot.Quantity>1&&state.Lifecycle.SplitBatch(slot.MaterialId,plantId,1,time,id+":split",id+":created")==null)return false;
            return state.Lifecycle.ChangeState(plantId,"core.active",time,id+":planted","core.planting",plant.ContainerId+":"+plant.SlotId);
        },out var prepared,new[]{new GeneticEventDraft("core.planting",plantId,payload)});
        return result.Status==TransactionStatus.Prepared&&prepared!=null&&
            InventoryTransactionValidation.TryValidate(current,prepared,inventory,plan,restore,out _)
            ?new(prepared,plan):null;
    }
}
