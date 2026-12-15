using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>只回滚可证明属于未提交收获事务的部分产物；任何不确定状态均保留日志并隔离。</summary>
internal static class SmapiHarvestPartialOutputRecovery
{
    private sealed record VerifiedOutput(int Slot,Item Item,string Fingerprint);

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
            out int tileX,out int tileY))return false;
        var location=Game1.locations.FirstOrDefault(candidateLocation=>
            candidateLocation!=null&&candidateLocation.NameOrUniqueName==locationName);
        if(location==null&&player.currentLocation?.NameOrUniqueName==locationName)
            location=player.currentLocation;
        var tile=new Microsoft.Xna.Framework.Vector2(tileX,tileY);
        if(location==null||!location.terrainFeatures.TryGetValue(tile,out var feature)||
            feature is not StardewValley.TerrainFeatures.HoeDirt dirt||
            dirt.crop is not StardewValley.Crop crop||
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
        foreach(var output in plan.Outputs)
        {
            if(output.PlayerSlot>=player.Items.Count)return false;
            var expectedSlot=output.Change.After!;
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
                material.Record.Material.Identity.SpeciesId!=source.Record.Material.Identity.SpeciesId)
                return false;

            var resolved=SmapiMaterialBinding.Resolve(actual,saveId,candidate,
                source.Record.Material.Identity.SpeciesId,GeneticMaterialKind.Individual);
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
        var removals=verified.Select(output=>new HostPartialHarvestOutputRollback(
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
