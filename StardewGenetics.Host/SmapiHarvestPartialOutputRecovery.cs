using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>只回滚可证明属于未提交收获事务的部分产物；任何不确定状态均保留日志并隔离。</summary>
internal static class SmapiHarvestPartialOutputRecovery
{
    private sealed record VerifiedOutput(int Slot,Item Item,string Fingerprint,bool Merge=false,
        int BeforeQuantity=0,string? BeforeBinding=null,int AfterQuantity=0,string? AfterBinding=null);

    internal static bool TryRollback(Farmer player,string saveId,string savedCheckpoint,
        JointInventoryIntent intent,GeneticInventorySnapshot snapshot,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> current,
        Func<string,TrackedMaterial?> candidate,HostJointRecoveryJournal journal,
        Func<InventoryAddress,GeneticInventorySnapshot,bool> addressExists,
        out GeneticInventorySnapshot? restored)
    {
        restored=null;
        if(!Context.IsMainPlayer||player==null||!ReferenceEquals(player,Game1.player)||
            string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(savedCheckpoint)||
            intent?.Core==null||bindings==null||current==null||candidate==null||
            journal==null||addressExists==null||
            !journal.MatchesBeforeCheckpoint(savedCheckpoint)||
            journal.Read()?.Core.Id!=intent.Core.Id||
            SmapiHarvestMarkerRecovery.HasMarkers())return false;

        string playerContainer="player:"+player.UniqueMultiplayerID.ToString(
            System.Globalization.CultureInfo.InvariantCulture);
        bool Exists(InventoryAddress address)=>addressExists(address,snapshot);
        var evidence=journal.InspectCurrentIntentChanges(snapshot,Exists);
        if(!HostPartialHarvestRecoveryPlanner.TryCreate(intent,snapshot,evidence,
            playerContainer,Exists,out var plan)||plan==null)return false;

        var source=current(plan.SourceMaterialId);
        var plantMapping=bindings.Find("stardew",plan.PlantObjectId,MaterialRoles.Plant);
        if(source==null||source.State!="core.active"||source.Quantity!=1||
            source.Record.Material.Kind!=GeneticMaterialKind.Individual||
            plantMapping==null||plantMapping.CarrierDefinitionId!=null||
            plantMapping.SpeciesId!=source.Record.Material.Identity.SpeciesId||
            string.IsNullOrWhiteSpace(plan.PlantObjectId))return false;
        string seedIndex=plan.PlantObjectId;

        var sourceSlot=snapshot.Slots.Single(slot=>slot.MaterialId==plan.SourceMaterialId);
        if(!HostPlantSlotAddress.TryParse(sourceSlot.Address,out var locationName,
            out int tileX,out int tileY,out bool pot))return false;
        var location=HostPlantSite.FindUniqueLoaded(locationName);
        if(location==null||!HostPlantSite.TryGetDirt(location,tileX,tileY,pot,out var dirt)||
            dirt?.crop is not StardewValley.Crop crop||
            crop.netSeedIndex.Value!=seedIndex||
            !crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var plantBindingRaw))
            return false;
        var resolvedPlant=PlantBinding.Resolve(plantBindingRaw,saveId,"stardew",
            seedIndex,bindings,current);
        if(resolvedPlant.Status!=PlantBindingStatus.Resolved||
            resolvedPlant.Binding?.Material?.Record.MaterialId!=plan.SourceMaterialId||
            !SmapiMaturityCycleStateCodec.IsCurrent(
                crop.modData.TryGetValue(SmapiMaturityCycleStateCodec.Key,out var cycleRaw)
                    ?cycleRaw:null,saveId,plan.SourceMaterialId,plan.MaturityCycle))return false;

        var harvestMapping=bindings.Find("stardew",plan.HarvestObjectId,MaterialRoles.Harvest);
        var itemMapping=bindings.Find("stardew",plan.HarvestObjectId,MaterialRoles.Item);
        if(harvestMapping==null||itemMapping==null||
            harvestMapping.CarrierDefinitionId!=null||itemMapping.CarrierDefinitionId!=null||
            harvestMapping.SpeciesId!=source.Record.Material.Identity.SpeciesId||
            itemMapping.SpeciesId!=source.Record.Material.Identity.SpeciesId)return false;

        var verified=new List<VerifiedOutput>();
        const string bindingKey=SmapiMaterialBinding.Key;
        string species=source.Record.Material.Identity.SpeciesId;
        foreach(var output in plan.Outputs)
        {
            if(output.PlayerSlot>=player.Items.Count)return false;
            var expectedSlot=output.Change.After!;
            if(output.Change.Before!=null)
            {
                var beforeSlot=output.Change.Before;
                if(output.Evidence==HostInventoryEvidence.Before)
                {
                    var beforeObserved=snapshot.Slots.SingleOrDefault(slot=>
                        slot.Address==output.Change.Address);
                    var beforeItem=player.Items[output.PlayerSlot];
                    if(beforeObserved!=beforeSlot||beforeItem==null||
                        beforeItem.Stack!=beforeSlot.Quantity||
                        !beforeItem.modData.TryGetValue(bindingKey,out var beforeRaw)||
                        !MaterialBindingCodec.TryDecode(beforeRaw,out var beforeBinding)||
                        beforeBinding==null||beforeBinding.SaveId!=saveId||
                        beforeBinding.MaterialId!=beforeSlot.MaterialId)return false;
                    continue;
                }
                var mergeObserved=snapshot.Slots.SingleOrDefault(slot=>
                    slot.Address==output.Change.Address);
                var mergeActual=player.Items[output.PlayerSlot];
                int mergeQuality=output.Change.OutputQuality!.Value;
                if(mergeObserved!=expectedSlot||mergeActual==null||
                    mergeActual.QualifiedItemId!=plan.HarvestObjectId||
                    mergeActual.Stack!=expectedSlot.Quantity||
                    (mergeActual is StardewValley.Object mergeObject?mergeObject.Quality:0)!=mergeQuality)
                    return false;
                var beforeMaterial=current(beforeSlot.MaterialId);
                var afterMaterial=candidate(expectedSlot.MaterialId);
                if(beforeMaterial==null||beforeMaterial.State!="core.active"||
                    beforeMaterial.Quantity!=beforeSlot.Quantity||
                    beforeMaterial.Record.MaterialId!=beforeSlot.MaterialId||
                    beforeMaterial.Record.Material.Kind!=GeneticMaterialKind.Individual||
                    beforeMaterial.Record.Material.Identity.SpeciesId!=species||
                    afterMaterial==null||afterMaterial.State!="core.active"||
                    afterMaterial.Quantity!=expectedSlot.Quantity||
                    afterMaterial.Record.MaterialId!=expectedSlot.MaterialId||
                    afterMaterial.Record.Material.Kind!=GeneticMaterialKind.Individual||
                    afterMaterial.Record.Material.Identity.SpeciesId!=species)return false;
                var mergeResolved=SmapiMaterialBinding.Resolve(mergeActual,saveId,candidate,
                    species,GeneticMaterialKind.Individual);
                if(mergeResolved.Status!=MaterialBindingStatus.Resolved||
                    mergeResolved.Material?.Record.MaterialId!=expectedSlot.MaterialId||
                    mergeResolved.Material.Quantity!=expectedSlot.Quantity||
                    !mergeActual.modData.TryGetValue(bindingKey,out var afterBindingRaw)||
                    string.IsNullOrWhiteSpace(afterBindingRaw))return false;
                var mergeExpected=SmapiGeneticItemFactory.Create(plan.HarvestObjectId,saveId,
                    expectedSlot,bindings,candidate,output.Change.OutputFlowerColor,mergeQuality);
                if(mergeExpected==null||
                    SmapiItemFingerprint.Compute(mergeExpected)!=SmapiItemFingerprint.Compute(mergeActual))
                    return false;
                string beforeBindingRaw=MaterialBindingCodec.Encode(new(1,saveId,beforeSlot.MaterialId));
                verified.Add(new(output.PlayerSlot,mergeActual,SmapiItemFingerprint.Compute(mergeActual),
                    true,beforeSlot.Quantity,beforeBindingRaw,expectedSlot.Quantity,afterBindingRaw));
                continue;
            }
            if(output.Evidence==HostInventoryEvidence.Before)
            {
                if(player.Items[output.PlayerSlot]!=null||
                    snapshot.Slots.Any(slot=>slot.Address==output.Change.Address))return false;
                continue;
            }

            var observed=snapshot.Slots.SingleOrDefault(slot=>
                slot.Address==output.Change.Address);
            var actual=player.Items[output.PlayerSlot];
            int quality=output.Change.OutputQuality!.Value;
            bool offspring=expectedSlot.MaterialId==PollinationOffspringRegistration.MaterialId(plan.SourceMaterialId,plan.MaturityCycle);
            string itemId=offspring?"(O)"+seedIndex:plan.HarvestObjectId;
            if(offspring&&(expectedSlot.Quantity!=1||quality!=0||output.Change.OutputFlowerColor!=null||
                bindings.Find("stardew",itemId,MaterialRoles.Seed)?.SpeciesId!=plantMapping.SpeciesId))return false;
            var material=candidate(expectedSlot.MaterialId);
            if(observed!=expectedSlot||actual==null||
                actual.QualifiedItemId!=itemId||
                actual.Stack!=expectedSlot.Quantity||
                (actual is StardewValley.Object obj?obj.Quality:0)!=quality||
                material==null||material.State!="core.active"||
                material.Quantity!=expectedSlot.Quantity||
                material.Record.Material.Kind!=GeneticMaterialKind.Individual||
                material.Record.Material.Identity.SpeciesId!=species)
                return false;

            var resolved=SmapiMaterialBinding.Resolve(actual,saveId,candidate,
                species,GeneticMaterialKind.Individual);
            if(resolved.Status!=MaterialBindingStatus.Resolved||
                resolved.Material?.Record.MaterialId!=expectedSlot.MaterialId||
                resolved.Material.Quantity!=expectedSlot.Quantity)return false;

            var expected=SmapiGeneticItemFactory.Create(itemId,saveId,
                expectedSlot,bindings,candidate,output.Change.OutputFlowerColor,quality);
            if(expected==null||
                SmapiItemFingerprint.Compute(expected)!=SmapiItemFingerprint.Compute(actual))
                return false;

            verified.Add(new(output.PlayerSlot,actual,
                SmapiItemFingerprint.Compute(actual)));
        }

        // 先完成所有槽位的只读身份验证，再通过可故障注入的逆序批次逐个移除。
        var removals=verified.Select(output=>output.Merge
            ?new HostPartialHarvestOutputRollback(
                ()=>output.Slot<player.Items.Count&&
                    ReferenceEquals(player.Items[output.Slot],output.Item)&&
                    output.Item.Stack==output.AfterQuantity&&
                    output.Item.modData.TryGetValue(bindingKey,out var afterRaw)&&
                    afterRaw==output.AfterBinding&&
                    SmapiItemFingerprint.Compute(output.Item)==output.Fingerprint,
                ()=>{
                    if(output.Slot>=player.Items.Count||
                        !ReferenceEquals(player.Items[output.Slot],output.Item)||
                        output.Item.Stack!=output.AfterQuantity||
                        !output.Item.modData.TryGetValue(bindingKey,out var raw)||
                        raw!=output.AfterBinding)return false;
                    output.Item.Stack=output.BeforeQuantity;
                    output.Item.modData[bindingKey]=output.BeforeBinding!;
                    return output.Item.Stack==output.BeforeQuantity&&
                        output.Item.modData.TryGetValue(bindingKey,out var restored)&&
                        restored==output.BeforeBinding;
                })
            :new HostPartialHarvestOutputRollback(
                ()=>output.Slot<player.Items.Count&&
                    ReferenceEquals(player.Items[output.Slot],output.Item)&&
                    SmapiItemFingerprint.Compute(output.Item)==output.Fingerprint,
                ()=>{
                    player.Items[output.Slot]=null;
                    return player.Items[output.Slot]==null;
                })).ToArray();
        if(!HostPartialHarvestOutputRollbackBatch.Apply(removals))return false;

        var rescanned=SmapiJointInventoryScanner.Scan(player,saveId,snapshot.Revision,
            bindings,current,out _);
        if(rescanned.Snapshot==null||rescanned.Issues.Count!=0||
            !GeneticInventoryValidation.Valid(rescanned.Snapshot)||
            !rescanned.Snapshot.Slots.Any(slot=>
                slot.MaterialId==plan.SourceMaterialId&&
                slot.Address==snapshot.Slots.Single(sourceSlot=>
                    sourceSlot.MaterialId==plan.SourceMaterialId).Address))return false;

        var afterEvidence=journal.InspectCurrentIntentChanges(rescanned.Snapshot,
            address=>addressExists(address,rescanned.Snapshot));
        if(afterEvidence==null||afterEvidence.Any(item=>
            item.State!=HostInventoryEvidence.Before))return false;

        restored=rescanned.Snapshot;
        return true;
    }
}
