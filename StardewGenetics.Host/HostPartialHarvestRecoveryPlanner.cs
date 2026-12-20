using System.Text.Json;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>可安全回滚的部分收获产物及其逐槽证据。</summary>
internal sealed record HostPartialHarvestOutput(
    InventorySlotChange Change,HostInventoryEvidence Evidence,int PlayerSlot);

/// <summary>经过结构验证的部分收获回滚计划；不包含任何实体写入授权。</summary>
internal sealed record HostPartialHarvestRecoveryPlan(
    string SourceMaterialId,string PlantObjectId,string HarvestObjectId,long MaturityCycle,
    bool Regrows,bool RequiresFlowerColor,IReadOnlyList<HostPartialHarvestOutput> Outputs);

/// <summary>只识别输出优先收获事务中 Crop 仍未变更的严格部分写入状态。</summary>
internal static class HostPartialHarvestRecoveryPlanner
{
    private static GeneticInventoryPlan? TryReadPayloadPlan(string payload)
    {
        try
        {
            using var document=JsonDocument.Parse(payload);
            return document.RootElement.GetProperty("plan")
                .Deserialize<GeneticInventoryPlan>();
        }
        catch{return null;}
    }

    internal static bool TryCreate(JointInventoryIntent intent,
        GeneticInventorySnapshot snapshot,
        IReadOnlyList<HostInventoryChangeEvidence>? evidence,
        string playerContainer,Func<InventoryAddress,bool> addressExists,
        out HostPartialHarvestRecoveryPlan? plan)
    {
        plan=null;
        if(intent?.Core==null||intent.Inventory==null||
            intent.Core.Id!=intent.Inventory.TransactionId||
            !(intent.Core.Id.StartsWith("core.harvest:",StringComparison.Ordinal)||
              intent.Core.Id.StartsWith("core.harvest.flower:",StringComparison.Ordinal))||
            !GeneticInventoryValidation.Valid(snapshot)||
            snapshot.AdapterId!=intent.Inventory.AdapterId||
            intent.Inventory.AdapterId!="stardew.inventory"||
            intent.Inventory.Changes==null||intent.Inventory.Changes.Count<2||
            evidence==null||evidence.Count!=intent.Inventory.Changes.Count||
            string.IsNullOrWhiteSpace(playerContainer)||addressExists==null)
            return false;

        var events=intent.Core.Events;
        var harvestEvents=events?.Where(item=>item!=null&&item.Type=="core.harvest").ToArray();
        if(events==null||events.Count!=1||harvestEvents==null||harvestEvents.Length!=1||
            string.IsNullOrWhiteSpace(harvestEvents[0].SubjectId)||
            string.IsNullOrWhiteSpace(harvestEvents[0].Payload))return false;
        if(intent.Core.Fingerprint!=HarvestPreparation.ComputePayloadFingerprint(harvestEvents[0].Payload))
            return false;

        string plantObjectId,harvestObjectId;
        long maturityCycle;
        bool regrows,requiresFlowerColor;
        try
        {
            using var document=JsonDocument.Parse(harvestEvents[0].Payload);
            var root=document.RootElement;
            if(root.GetProperty("adapterId").GetString()!=HostHarvestPlanPreparation.BindingAdapterId)
                return false;
            plantObjectId=root.GetProperty("plantObjectId").GetString()??string.Empty;
            harvestObjectId=root.GetProperty("harvestObjectId").GetString()??string.Empty;
            maturityCycle=root.GetProperty("cycle").GetInt64();
            regrows=root.GetProperty("regrows").GetBoolean();
            requiresFlowerColor=root.GetProperty("requiresFlowerColor").GetBoolean();
        }
        catch{return false;}
        if(string.IsNullOrWhiteSpace(plantObjectId)||string.IsNullOrWhiteSpace(harvestObjectId)||
            maturityCycle<0)return false;
        var payloadPlan=TryReadPayloadPlan(harvestEvents[0].Payload);
        if(payloadPlan==null||payloadPlan.TransactionId!=intent.Inventory.TransactionId||
            payloadPlan.AdapterId!=intent.Inventory.AdapterId||
            payloadPlan.ExpectedRevision!=intent.Inventory.ExpectedRevision||
            !payloadPlan.Changes.Select(change=>change with {OutputFlowerColor=null})
                .SequenceEqual(intent.Inventory.Changes.Select(change=>change with {OutputFlowerColor=null}))||
            payloadPlan.Changes.Any(change=>change.OutputFlowerColor!=null))return false;

        var sourceMaterialId=harvestEvents[0].SubjectId;
        if(intent.Core.Id!=HarvestPreparation.CreateTransactionId(sourceMaterialId,maturityCycle,
            requiresFlowerColor))return false;
        var sourceSlots=snapshot.Slots.Where(slot=>slot.MaterialId==sourceMaterialId).ToArray();
        if(sourceSlots.Length!=1||sourceSlots[0].Quantity!=1||
            sourceSlots[0].Address.ContainerId==playerContainer||
            !HostPlantSlotAddress.TryParse(sourceSlots[0].Address,out _,out _,out _)||
            !addressExists(sourceSlots[0].Address))return false;

        var evidenceByAddress=new Dictionary<InventoryAddress,HostInventoryEvidence>();
        foreach(var item in evidence)
            if(item==null||item.Address==null||
                !evidenceByAddress.TryAdd(item.Address,item.State))return false;

        var changes=intent.Inventory.Changes;
        var outputChanges=changes.Where(change=>
            change!=null&&change.After!=null&&change.Address!=sourceSlots[0].Address).ToArray();
        var plantChanges=changes.Where(change=>
            change!=null&&change.Address==sourceSlots[0].Address).ToArray();
        if(outputChanges.Length<1||plantChanges.Length!=(regrows?0:1)||
            changes.Count!=outputChanges.Length+plantChanges.Length)return false;

        if(!regrows)
        {
            var plant=plantChanges[0];
            if(plant.Before!=sourceSlots[0]||plant.After!=null||
                !evidenceByAddress.TryGetValue(plant.Address,out var plantEvidence)||
                plantEvidence!=HostInventoryEvidence.Before)return false;
        }

        var outputs=new List<HostPartialHarvestOutput>(outputChanges.Length);
        int beforeCount=0,afterCount=0;
        var outputMaterials=new HashSet<string>(StringComparer.Ordinal);
        foreach(var change in outputChanges)
        {
            if(change.Address.ContainerId!=playerContainer||
                change.Address.AdapterId!=snapshot.AdapterId||
                !int.TryParse(change.Address.SlotId,
                    System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,out int slot)||
                slot<0||!addressExists(change.Address)||
                change.After==null||change.After.Address!=change.Address||
                change.After.Quantity<=0||string.IsNullOrWhiteSpace(change.After.MaterialId)||
                !outputMaterials.Add(change.After.MaterialId)||
                change.OutputQuality is not (0 or 1 or 2 or 4)||
                !evidenceByAddress.TryGetValue(change.Address,out var state)||
                state is not (HostInventoryEvidence.Before or HostInventoryEvidence.After))
                return false;
            if(change.Before!=null)
            {
                // 兼容堆叠合并：前态为已有目标槽，后态为数量增加的合并槽。
                if(change.Before.Address!=change.Address||
                    string.IsNullOrWhiteSpace(change.Before.MaterialId)||change.Before.Quantity<=0||
                    change.Before.MaterialId==change.After.MaterialId||
                    change.After.Quantity!=change.Before.Quantity+1||
                    change.After.MaterialId==PollinationOffspringRegistration.MaterialId(
                        sourceMaterialId,maturityCycle)||
                    (change.OutputFlowerColor!=null)!=requiresFlowerColor)return false;
            }
            else if(change.After.MaterialId==PollinationOffspringRegistration.MaterialId(
                        sourceMaterialId,maturityCycle)
                ?change.After.Quantity!=1||change.OutputQuality!=0||change.OutputFlowerColor!=null
                :(change.OutputFlowerColor!=null)!=requiresFlowerColor)
                return false;

            if(state==HostInventoryEvidence.Before)beforeCount++;
            else afterCount++;
            outputs.Add(new(change,state,slot));
        }

        if(afterCount==0)return false;
        plan=new(sourceMaterialId,plantObjectId,harvestObjectId,maturityCycle,
            regrows,requiresFlowerColor,Array.AsReadOnly(outputs.ToArray()));
        return true;
    }
}
