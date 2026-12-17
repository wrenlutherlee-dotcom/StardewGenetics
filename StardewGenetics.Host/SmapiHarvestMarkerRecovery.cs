using System.Text.Json;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>在加载存档时将持久化 Crop 标记与唯一联合事务日志对账。</summary>
internal static class SmapiHarvestMarkerRecovery
{
    private sealed record LocatedMarker(GameLocation Location,Vector2 Tile,
        HoeDirt Dirt,Crop Crop,string Raw);
    private sealed record LocatedRemovalMarker(GameLocation Location,Vector2 Tile,
        HoeDirt Dirt,string Raw);

    /// <summary>没有残留标记时允许继续；存在标记时必须由同一事务和检查点证明恢复方向。</summary>
    internal static bool TryReconcile(string saveId,JointInventoryIntent? intent,
        bool checkpointCommitted,SpeciesBindings bindings,
        Func<string,TrackedMaterial?> find,HostJointRecoveryJournal? journal=null)
    {
        if(!Context.IsMainPlayer||Game1.player==null||
            string.IsNullOrWhiteSpace(saveId)||bindings==null||find==null)return false;

        var removalMarkers=FindRemovalMarkers();
        var markers=FindMarkers();
        if(removalMarkers.Count>0)
        {
            if(removalMarkers.Count!=1||markers.Count!=0||
                intent?.Core==null||intent.Inventory==null||
                intent.Core.Id!=intent.Inventory.TransactionId||
                !(intent.Core.Id.StartsWith("core.harvest:",StringComparison.Ordinal)||
                  intent.Core.Id.StartsWith("core.harvest.flower:",StringComparison.Ordinal)))
                return false;

            var locatedRemoval=removalMarkers[0];
            if(!HarvestCropMutationMarkerCodec.TryDecode(locatedRemoval.Raw,saveId,
                intent.Core.Id,intent.Core.Events?.SingleOrDefault(item=>
                    item!=null&&item.Type=="core.harvest")?.SubjectId??string.Empty,
                ReadHarvestCycle(intent),out var removalMarker)||removalMarker==null)
                return false;
            if(!HostPlantSite.Matches(locatedRemoval.Location,locatedRemoval.Tile,
                locatedRemoval.Dirt,HostPlantSite.IsPotDirt(locatedRemoval.Location,locatedRemoval.Tile,
                    locatedRemoval.Dirt))||
                !locatedRemoval.Dirt.modData.TryGetValue(
                    HarvestCropMutationMarkerCodec.RemovalKey,out var currentRemovalRaw)||
                currentRemovalRaw!=locatedRemoval.Raw)return false;

            if(checkpointCommitted)
            {
                if(removalMarker.Phase!="applied"||locatedRemoval.Dirt.crop!=null)
                    return false;
                try
                {
                    locatedRemoval.Dirt.modData.Remove(HarvestCropMutationMarkerCodec.RemovalKey);
                    return !locatedRemoval.Dirt.modData.ContainsKey(
                        HarvestCropMutationMarkerCodec.RemovalKey);
                }
                catch{return false;}
            }

            var remainingCrop=locatedRemoval.Dirt.crop;
            if(remainingCrop==null||
                !remainingCrop.modData.TryGetValue(SmapiMaterialBinding.Key,out var remainingBinding))
                return false;
            var resolved=PlantBinding.Resolve(remainingBinding,saveId,"stardew",
                remainingCrop.netSeedIndex.Value,bindings,find);
            if(resolved.Status!=PlantBindingStatus.Resolved||
                resolved.Binding?.Material?.Record.MaterialId!=removalMarker.MaterialId||
                !SmapiMaturityCycleStateCodec.IsCurrent(
                    remainingCrop.modData.TryGetValue(SmapiMaturityCycleStateCodec.Key,out var remainingCycleRaw)
                        ?remainingCycleRaw:null,saveId,removalMarker.MaterialId,removalMarker.Cycle))
                return false;
            HarvestCropStateSnapshot remainingState;
            try
            {
                remainingState=HarvestCropMutationMarkerCodec.Capture(
                    remainingCrop.fullyGrown.Value,remainingCrop.dayOfCurrentPhase.Value,
                    remainingCrop.currentPhase.Value,remainingCrop.modData.Pairs);
            }
            catch(ArgumentException){return false;}
            if(!HarvestCropMutationMarkerCodec.MatchesBefore(removalMarker,remainingState))
                return false;
            try
            {
                locatedRemoval.Dirt.modData.Remove(HarvestCropMutationMarkerCodec.RemovalKey);
                return !locatedRemoval.Dirt.modData.ContainsKey(
                    HarvestCropMutationMarkerCodec.RemovalKey)&&
                    ReferenceEquals(locatedRemoval.Dirt.crop,remainingCrop);
            }
            catch{return false;}
        }

        if(markers.Count==0)
            return TryReconcileWithoutPhysicalMarker(saveId,intent,checkpointCommitted,
                bindings,find,journal);
        if(markers.Count!=1||intent?.Core==null||intent.Inventory==null||
            intent.Core.Id!=intent.Inventory.TransactionId||
            !(intent.Core.Id.StartsWith("core.harvest:",StringComparison.Ordinal)||
              intent.Core.Id.StartsWith("core.harvest.flower:",StringComparison.Ordinal)))
            return false;

        var located=markers[0];
        HarvestCropMutationMarker? marker;
        try{marker=JsonSerializer.Deserialize<HarvestCropMutationMarker>(located.Raw);}
        catch(JsonException){return false;}
        if(!HarvestCropMutationMarkerCodec.IsValid(marker)||marker==null||
            !HarvestCropMutationMarkerCodec.TryDecode(located.Raw,saveId,
                intent.Core.Id,marker.MaterialId,marker.Cycle,out marker))
            return false;

        var crop=located.Crop;
        var dirt=located.Dirt;
        bool pot=HostPlantSite.IsPotDirt(located.Location,located.Tile,dirt);
        if(!HostPlantSite.Matches(located.Location,located.Tile,dirt,pot)||
            !ReferenceEquals(dirt.crop,crop)||
            !crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var bindingRaw))
            return false;

        var plant=PlantBinding.Resolve(bindingRaw,saveId,"stardew",
            crop.netSeedIndex.Value,bindings,find);
        if(plant.Status!=PlantBindingStatus.Resolved||
            plant.Binding?.Material?.Record.MaterialId!=marker.MaterialId||
            !SmapiMaturityCycleStateCodec.IsCurrent(
                crop.modData.TryGetValue(SmapiMaturityCycleStateCodec.Key,out var cycleRaw)
                    ?cycleRaw:null,saveId,marker.MaterialId,marker.Cycle))
            return false;

        var fullModData=SmapiCropMaterialBinding.ReadModData(crop);
        if(!fullModData.TryGetValue(HarvestCropMutationMarkerCodec.Key,out var currentRaw)||
            currentRaw!=located.Raw)return false;
        var withoutMarker=fullModData.Where(pair=>
            pair.Key!=HarvestCropMutationMarkerCodec.Key);
        HarvestCropStateSnapshot actual;
        try
        {
            actual=HarvestCropMutationMarkerCodec.Capture(
                crop.fullyGrown.Value,crop.dayOfCurrentPhase.Value,
                crop.currentPhase.Value,withoutMarker);
        }
        catch(ArgumentException){return false;}

        if(!HarvestCropMutationRecovery.TryClassify(marker,saveId,intent.Core.Id,
            marker.MaterialId,marker.Cycle,checkpointCommitted,actual,
            fullModData,currentRaw,out var action))return false;

        try
        {
            if(action==HarvestCropRecoveryAction.RollbackUncommitted)
            {
                crop.fullyGrown.Value=marker.Before.FullyGrown;
                crop.dayOfCurrentPhase.Value=marker.Before.DayOfCurrentPhase;
                crop.currentPhase.Value=marker.Before.CurrentPhase;
            }

            if(!ReferenceEquals(dirt.crop,crop)||
                !HostPlantSite.Matches(located.Location,located.Tile,dirt,pot))return false;

            crop.modData.Remove(HarvestCropMutationMarkerCodec.Key);
            var restored=HarvestCropMutationMarkerCodec.Capture(
                crop.fullyGrown.Value,crop.dayOfCurrentPhase.Value,
                crop.currentPhase.Value,crop.modData.Pairs);
            return !crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key)&&
                ReferenceEquals(dirt.crop,crop)&&
                (action==HarvestCropRecoveryAction.CompleteCommitted
                    ?HarvestCropMutationMarkerCodec.MatchesTarget(marker,
                        crop.fullyGrown.Value,crop.dayOfCurrentPhase.Value,
                        crop.currentPhase.Value)
                    :HarvestCropMutationMarkerCodec.MatchesBefore(
                        marker with {Phase="prepared"},restored));
        }
        catch{return false;}
    }

    /// <summary>
    /// 实体标记可能已在内存中清理、但尚未随游戏存档持久化。
    /// 此时必须使用独立日志中的前态重新证明实体状态，不能把“没有标记”直接当作已回滚。
    /// </summary>
    private static bool TryReconcileWithoutPhysicalMarker(string saveId,
        JointInventoryIntent? intent,bool checkpointCommitted,SpeciesBindings bindings,
        Func<string,TrackedMaterial?> find,HostJointRecoveryJournal? journal)
    {
        if(intent?.Core==null||intent.Inventory==null||
            !(intent.Core.Id.StartsWith("core.harvest:",StringComparison.Ordinal)||
              intent.Core.Id.StartsWith("core.harvest.flower:",StringComparison.Ordinal)))
            return true;

        // 实体凭证先于任何 Crop 写入持久化；没有凭证就证明物理修改尚未开始。
        var evidence=journal?.GetHarvestMutationEvidence(intent.Core.Id);
        if(evidence==null)return true;
        var eventEntry=intent.Core.Events?.SingleOrDefault(item=>
            item!=null&&item.Type=="core.harvest");
        if(evidence.TransactionId!=intent.Core.Id||eventEntry?.SubjectId==null||
            !HarvestCropMutationMarkerCodec.TryDecode(evidence.MarkerRaw,saveId,
                intent.Core.Id,eventEntry.SubjectId,ReadHarvestCycle(intent),out var marker)||
            marker==null)return false;

        if(evidence.Regrows)
        {
            if(checkpointCommitted)
                return TryInspectAppliedRegrowthMarker(saveId,intent,bindings,find,
                    journal!,out _);
        }
        else if(checkpointCommitted)
        {
            return TryInspectRemovedCropMarker(saveId,intent,bindings,find,
                journal!,out _);
        }

        if(!TryFindDirt(evidence,out _,out _,out var dirt)||dirt?.crop is not Crop crop)
            return false;
        string plantObjectId;
        bool eventRegrows;
        try
        {
            using var payload=JsonDocument.Parse(eventEntry.Payload);
            plantObjectId=payload.RootElement.GetProperty("plantObjectId").GetString()??string.Empty;
            eventRegrows=payload.RootElement.GetProperty("regrows").GetBoolean();
        }
        catch{return false;}
        if(string.IsNullOrWhiteSpace(plantObjectId)||eventRegrows!=evidence.Regrows||
            crop.netSeedIndex.Value!=plantObjectId||
            !crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var bindingRaw))
            return false;

        var resolved=PlantBinding.Resolve(bindingRaw,saveId,"stardew",
            plantObjectId,bindings,find);
        if(resolved.Status!=PlantBindingStatus.Resolved||
            resolved.Binding?.Material?.Record.MaterialId!=marker.MaterialId||
            !SmapiMaturityCycleStateCodec.IsCurrent(
                crop.modData.TryGetValue(SmapiMaturityCycleStateCodec.Key,out var cycleRaw)
                    ?cycleRaw:null,saveId,marker.MaterialId,marker.Cycle))
            return false;

        HarvestCropStateSnapshot actual;
        try
        {
            actual=HarvestCropMutationMarkerCodec.Capture(
                crop.fullyGrown.Value,crop.dayOfCurrentPhase.Value,
                crop.currentPhase.Value,SmapiCropMaterialBinding.ReadModData(crop));
        }
        catch(ArgumentException){return false;}

        if(!evidence.Regrows)
            return !checkpointCommitted&&
                HarvestCropMutationMarkerCodec.MatchesBefore(marker,actual);

        if(!HarvestCropMutationRecovery.TryClassifyWithoutPhysicalMarker(
            marker,checkpointCommitted:false,actual,out var action)||
            action!=HarvestCropRecoveryAction.RollbackUncommitted)return false;

        try
        {
            // 未提交检查点只能回到凭证中的原态；绝不覆盖非本事务 ModData。
            crop.fullyGrown.Value=marker.Before.FullyGrown;
            crop.dayOfCurrentPhase.Value=marker.Before.DayOfCurrentPhase;
            crop.currentPhase.Value=marker.Before.CurrentPhase;
            var restored=HarvestCropMutationMarkerCodec.Capture(
                crop.fullyGrown.Value,crop.dayOfCurrentPhase.Value,
                crop.currentPhase.Value,SmapiCropMaterialBinding.ReadModData(crop));
            return ReferenceEquals(dirt.crop,crop)&&
                HarvestCropMutationMarkerCodec.MatchesBefore(marker,restored);
        }
        catch{return false;}
    }

    /// <summary>使用独立日志中的前态证明，验证非再生 Crop 已由当前事务移除。</summary>
    internal static bool TryInspectRemovedCropMarker(string saveId,JointInventoryIntent intent,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,
        HostJointRecoveryJournal journal,out HarvestCropMutationMarker? marker)
    {
        marker=null;
        if(!Context.IsMainPlayer||string.IsNullOrWhiteSpace(saveId)||intent?.Core==null||
            intent.Inventory==null||bindings==null||find==null||journal==null||
            intent.Core.Id!=intent.Inventory.TransactionId)return false;
        var evidence=journal.GetHarvestMutationEvidence(intent.Core.Id);
        return evidence!=null&&TryInspectRemovedCropMarker(saveId,intent,bindings,find,evidence,out marker);
    }

    private static bool TryInspectRemovedCropMarker(string saveId,JointInventoryIntent intent,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,
        HostHarvestMutationEvidence evidence,out HarvestCropMutationMarker? marker,bool jointMarkersValidated=false)
    {
        marker=null;
        var eventEntry=intent.Core.Events?.SingleOrDefault(item=>
            item!=null&&item.Type=="core.harvest");
        if(evidence==null||evidence.Regrows||eventEntry?.SubjectId==null||
            evidence.TransactionId!=intent.Core.Id)return false;
        long cycle=ReadHarvestCycle(intent);
        string plantObjectId;
        bool regrows;
        try
        {
            using var payload=JsonDocument.Parse(eventEntry.Payload);
            plantObjectId=payload.RootElement.GetProperty("plantObjectId").GetString()??string.Empty;
            regrows=payload.RootElement.GetProperty("regrows").GetBoolean();
        }
        catch{return false;}
        if(regrows||string.IsNullOrWhiteSpace(plantObjectId)||cycle<0||
            !HarvestCropMutationMarkerCodec.TryDecode(evidence.MarkerRaw,saveId,
                intent.Core.Id,eventEntry.SubjectId,cycle,out marker)||marker==null)
            return false;
        if((!jointMarkersValidated&&!HasOnlyExpectedPhysicalMarker(evidence,marker))||
            !TryFindDirt(evidence,out var location,out var tile,out var dirt)||dirt==null)
            return false;
        if(dirt.crop!=null||
            !ValidateOptionalPhysicalMarker(dirt.modData.Pairs,
                HarvestCropMutationMarkerCodec.RemovalKey,marker,saveId,intent.Core.Id))
            return false;

        var beforeBinding=marker.Before.ModData.SingleOrDefault(entry=>
            entry.Key==SmapiMaterialBinding.Key)?.Value;
        var beforeCycle=marker.Before.ModData.SingleOrDefault(entry=>
            entry.Key==SmapiMaturityCycleStateCodec.Key)?.Value;
        if(string.IsNullOrWhiteSpace(beforeBinding)||string.IsNullOrWhiteSpace(beforeCycle))
            return false;
        var resolvedBefore=PlantBinding.Resolve(beforeBinding,saveId,"stardew",
            plantObjectId,bindings,find);
        if(resolvedBefore.Status!=PlantBindingStatus.Resolved||
            resolvedBefore.Binding?.Material?.Record.MaterialId!=marker.MaterialId||
            !SmapiMaturityCycleStateCodec.IsCurrent(beforeCycle,saveId,
                marker.MaterialId,marker.Cycle))return false;
        var sourceChange=intent.Inventory.Changes.SingleOrDefault(change=>
            change.Before!=null&&change.After==null&&
            HostPlantSlotAddress.TryParse(change.Address,out _,out _,out _));
        if(sourceChange==null||sourceChange.Before!.MaterialId!=marker.MaterialId||
            !HostPlantSlotAddress.TryParse(sourceChange.Address,out var locationName,
                out int tileX,out int tileY,out _)||
            locationName!=evidence.LocationName||tileX!=evidence.TileX||tileY!=evidence.TileY||
            location!.NameOrUniqueName!=locationName||(int)tile.X!=tileX||(int)tile.Y!=tileY)
        {
            marker=null;
            return false;
        }
        return marker.Phase is "prepared" or "applied";
    }

    /// <summary>使用独立日志中的前态证明，验证再生 Crop 已应用目标状态。</summary>
    internal static bool TryInspectAppliedRegrowthMarker(string saveId,JointInventoryIntent intent,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,
        HostJointRecoveryJournal journal,out HarvestCropMutationMarker? marker)
    {
        marker=null;
        if(!Context.IsMainPlayer||string.IsNullOrWhiteSpace(saveId)||intent?.Core==null||
            intent.Inventory==null||bindings==null||find==null||journal==null||
            intent.Core.Id!=intent.Inventory.TransactionId)return false;
        var evidence=journal.GetHarvestMutationEvidence(intent.Core.Id);
        var eventEntry=intent.Core.Events?.SingleOrDefault(item=>
            item!=null&&item.Type=="core.harvest");
        if(evidence==null||!evidence.Regrows||eventEntry?.SubjectId==null||
            evidence.TransactionId!=intent.Core.Id)return false;
        long cycle=ReadHarvestCycle(intent);
        string plantObjectId;
        bool regrows;
        try
        {
            using var payload=JsonDocument.Parse(eventEntry.Payload);
            plantObjectId=payload.RootElement.GetProperty("plantObjectId").GetString()??string.Empty;
            regrows=payload.RootElement.GetProperty("regrows").GetBoolean();
        }
        catch{return false;}
        if(!regrows||string.IsNullOrWhiteSpace(plantObjectId)||cycle<0||
            !HarvestCropMutationMarkerCodec.TryDecode(evidence.MarkerRaw,saveId,
                intent.Core.Id,eventEntry.SubjectId,cycle,out marker)||marker==null||
            !HasOnlyExpectedPhysicalMarker(evidence,marker)||
            !TryFindDirt(evidence,out _,out _,out var dirt)||dirt?.crop is not Crop crop)
            return false;
        if(crop.netSeedIndex.Value!=plantObjectId||
            !ValidateOptionalPhysicalMarker(crop.modData.Pairs,
                HarvestCropMutationMarkerCodec.Key,marker,saveId,intent.Core.Id)||
            !crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var bindingRaw))
            return false;
        var resolved=PlantBinding.Resolve(bindingRaw,saveId,"stardew",
            plantObjectId,bindings,find);
        if(resolved.Status!=PlantBindingStatus.Resolved||
            resolved.Binding?.Material?.Record.MaterialId!=marker.MaterialId||
            !SmapiMaturityCycleStateCodec.IsCurrent(
                crop.modData.TryGetValue(SmapiMaturityCycleStateCodec.Key,out var cycleRaw)
                    ?cycleRaw:null,saveId,marker.MaterialId,marker.Cycle))
            return false;
        var fullData=SmapiCropMaterialBinding.ReadModData(crop);
        HarvestCropStateSnapshot actual;
        try
        {
            actual=HarvestCropMutationMarkerCodec.Capture(marker.Before.FullyGrown,
                marker.Before.DayOfCurrentPhase,marker.Before.CurrentPhase,
                fullData.Where(pair=>pair.Key!=HarvestCropMutationMarkerCodec.Key));
        }
        catch(ArgumentException){return false;}
        var appliedMarker=marker with {Phase="applied"};
        return HarvestCropMutationMarkerCodec.MatchesBefore(marker,actual)&&
            HarvestCropMutationMarkerCodec.MatchesTarget(appliedMarker,
                crop.fullyGrown.Value,crop.dayOfCurrentPhase.Value,
                crop.currentPhase.Value);
    }

    /// <summary>历史收获实体只读核验；调用方须提供对应事务前的权威材料查询。</summary>
    /// <summary>只读核验历史收获事务，使用该事务提交前的独立生命周期。</summary>
    internal static HostHarvestEntityState InspectHistory(string saveId,string savedCheckpoint,
        int index,string transactionId,StardewGenetics.Core.Runtime.GeneticsCore core,
        SpeciesBindings bindings,HostJointRecoveryJournal journal)
    {
        if(!Context.IsMainPlayer||journal==null||core==null||bindings==null||
            !journal.TryOpenHistoricalEntity(core,savedCheckpoint,index,transactionId,
                out var evidence,out var intent,out var find)||
            evidence?.HarvestMutation==null||intent==null||find==null)
            return HostHarvestEntityState.Unknown;
        return InspectHistory(saveId,intent,bindings,find,evidence.HarvestMutation);
    }

    internal static HostHarvestEntityState InspectHistory(string saveId,JointInventoryIntent intent,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,HostJointRecoveryJournal journal)
    {
        if(!Context.IsMainPlayer||intent?.Core==null||bindings==null||find==null||journal==null)
            return HostHarvestEntityState.Unknown;
        var evidence=journal.GetHarvestMutationEvidence(intent.Core.Id);
        return evidence==null?HostHarvestEntityState.Unknown:
            InspectHistory(saveId,intent,bindings,find,evidence);
    }

    /// <summary>仅在完整历史标记集合通过验证后执行只读多事务检查。</summary>
    internal static HostHarvestEntityState InspectJointHistory(string saveId,string savedCheckpoint,
        int index,string transactionId,StardewGenetics.Core.Runtime.GeneticsCore core,
        SpeciesBindings bindings,HostJointRecoveryJournal journal,
        IReadOnlyList<HostTransactionHistoryEvidence> history)
    {
        if(!Context.IsMainPlayer||journal==null||core==null||bindings==null||
            !ValidateHistoricalPhysicalMarkers(saveId,history)||
            !journal.TryOpenHistoricalEntity(core,savedCheckpoint,index,transactionId,
                out var evidence,out var intent,out var find)||
            evidence?.HarvestMutation==null||intent==null||find==null||
            index<0||index>=history.Count||JsonSerializer.Serialize(history[index])!=JsonSerializer.Serialize(evidence))
            return HostHarvestEntityState.Unknown;
        return InspectHistory(saveId,intent,bindings,find,evidence.HarvestMutation,true);
    }

    private static HostHarvestEntityState InspectHistory(string saveId,JointInventoryIntent intent,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,HostHarvestMutationEvidence evidence,bool jointMarkersValidated=false)
    {
        var evt=intent.Core.Events?.SingleOrDefault(x=>x!=null&&x.Type=="core.harvest");
        if(evt==null||!HarvestCropMutationMarkerCodec.TryDecode(evidence.MarkerRaw,saveId,
            intent.Core.Id,evt.SubjectId,ReadHarvestCycle(intent),out var marker)||marker==null||
            (!jointMarkersValidated&&!HasOnlyExpectedPhysicalMarker(evidence,marker))||
            !TryFindDirt(evidence,out _,out _,out var dirt)||dirt==null)
            return HostHarvestEntityState.Unknown;
        if(dirt.crop is not Crop crop)
            return TryInspectRemovedCropMarker(saveId,intent,bindings,find,evidence,out _,jointMarkersValidated)
                ?HostHarvestEntityState.RemovedCandidate:HostHarvestEntityState.Unknown;
        string plantObjectId;
        try
        {
            using var payload=JsonDocument.Parse(evt.Payload);
            plantObjectId=payload.RootElement.GetProperty("plantObjectId").GetString()??string.Empty;
        }
        catch{return HostHarvestEntityState.Unknown;}
        if(crop.netSeedIndex.Value!=plantObjectId||
            !crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
            !SmapiMaturityCycleStateCodec.IsCurrent(
                crop.modData.TryGetValue(SmapiMaturityCycleStateCodec.Key,out var cycle)?cycle:null,
                saveId,marker.MaterialId,marker.Cycle))return HostHarvestEntityState.Unknown;
        var resolved=PlantBinding.Resolve(raw,saveId,"stardew",plantObjectId,bindings,find);
        if(resolved.Status!=PlantBindingStatus.Resolved||
            resolved.Binding?.Material?.Record.MaterialId!=marker.MaterialId)
            return HostHarvestEntityState.Unknown;
        try
        {
            var actual=HarvestCropMutationMarkerCodec.Capture(crop.fullyGrown.Value,
                crop.dayOfCurrentPhase.Value,crop.currentPhase.Value,
                crop.modData.Pairs.Where(x=>x.Key!=HarvestCropMutationMarkerCodec.Key));
            return HostHarvestEntityInspector.Classify(marker,evidence.Regrows,true,actual);
        }
        catch(ArgumentException){return HostHarvestEntityState.Unknown;}
    }

    /// <summary>
    /// 为历史再生作物构造可重放的前态补偿步骤。非再生收获会移除 Crop，
    /// 必须由专门的实体重建适配器处理，因此这里明确拒绝。
    /// </summary>
    internal static HostJointCompensationBatch.Step? CreateHistoricalRegrowthCompensationStep(
        string saveId,string savedCheckpoint,int index,string transactionId,
        StardewGenetics.Core.Runtime.GeneticsCore core,SpeciesBindings bindings,
        HostJointRecoveryJournal journal,
        IReadOnlyList<HostTransactionHistoryEvidence> history)
    {
        if(!Context.IsMainPlayer||string.IsNullOrWhiteSpace(saveId)||core==null||
            bindings==null||journal==null||history==null||
            index<0||index>=history.Count||
            !journal.TryOpenHistoricalEntity(core,savedCheckpoint,index,transactionId,
                out var evidence,out var intent,out var find)||
            evidence?.HarvestMutation is not {Regrows:true} proof||intent==null||find==null||
            JsonSerializer.Serialize(history[index])!=JsonSerializer.Serialize(evidence))
            return null;
        HarvestCropMutationMarker? marker;
        try{marker=JsonSerializer.Deserialize<HarvestCropMutationMarker>(proof.MarkerRaw);}
        catch(JsonException){return null;}
        var evt=intent.Core.Events?.SingleOrDefault(x=>x!=null&&x.Type=="core.harvest");
        if(evt?.SubjectId==null||!HarvestCropMutationMarkerCodec.TryDecode(
            proof.MarkerRaw,saveId,transactionId,evt.SubjectId,ReadHarvestCycle(intent),
            out marker)||marker==null)return null;
        if(!TryFindDirt(proof,out var location,out var tile,out var dirt)||
            location==null||dirt?.crop is not Crop crop||
            crop.netSeedIndex.Value!=ReadPlantObjectId(evt.Payload))return null;
        string? ReadBinding()=>crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)?raw:null;
        bool IdentityMatches(bool requirePhysicalMarker)
        {
            if(!ReferenceEquals(dirt.crop,crop)||
                !HostPlantSite.Matches(location,tile,dirt,
                    HostPlantSite.IsPotDirt(location,tile,dirt))||
                (requirePhysicalMarker&&!HasOnlyExpectedPhysicalMarker(proof,marker)))return false;
            var raw=ReadBinding();
            if(raw==null)return false;
            var resolved=PlantBinding.Resolve(raw,saveId,"stardew",
                crop.netSeedIndex.Value,bindings,find);
            return resolved.Status==PlantBindingStatus.Resolved&&
                resolved.Binding?.Material?.Record.MaterialId==marker.MaterialId&&
                SmapiMaturityCycleStateCodec.IsCurrent(
                    crop.modData.TryGetValue(SmapiMaturityCycleStateCodec.Key,out var cycle)?cycle:null,
                    saveId,marker.MaterialId,marker.Cycle);
        }
        bool IsBefore()
        {
            // 前态只有在本事务物理标记已被移除后才算补偿完成；
            // 否则不能因 Crop 字段碰巧匹配快照而跳过清理。
            if(crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key)||
                !IdentityMatches(requirePhysicalMarker:false))return false;
            try{return HarvestCropMutationMarkerCodec.MatchesBefore(marker,
                HarvestCropMutationMarkerCodec.Capture(crop.fullyGrown.Value,
                    crop.dayOfCurrentPhase.Value,crop.currentPhase.Value,
                    crop.modData.Pairs.Where(x=>x.Key!=HarvestCropMutationMarkerCodec.Key)));}
            catch(ArgumentException){return false;}
        }
        bool IsAfter()
        {
            if(!IdentityMatches(requirePhysicalMarker:true))return false;
            try
            {
                var actual=HarvestCropMutationMarkerCodec.Capture(crop.fullyGrown.Value,
                    crop.dayOfCurrentPhase.Value,crop.currentPhase.Value,
                    crop.modData.Pairs.Where(x=>x.Key!=HarvestCropMutationMarkerCodec.Key));
                return marker.Phase=="applied"&&
                    HarvestCropMutationMarkerCodec.MatchesTarget(marker,crop.fullyGrown.Value,
                        crop.dayOfCurrentPhase.Value,crop.currentPhase.Value)&&
                    marker.Before.ModData.SequenceEqual(actual.ModData);
            }
            catch(ArgumentException){return false;}
        }
        return new HostJointCompensationBatch.Step(
            ()=>IsBefore()||IsAfter(),
            ()=>{
                if(IsBefore())return true;
                if(!IsAfter())return false;
                try
                {
                    // 只逆转本事务实际修改的 Crop 字段与恢复标记；
                    // Before.ModData 已在 IsAfter 中逐项验证，不能清空并重写其他 Mod 的数据。
                    crop.fullyGrown.Value=marker.Before.FullyGrown;
                    crop.dayOfCurrentPhase.Value=marker.Before.DayOfCurrentPhase;
                    crop.currentPhase.Value=marker.Before.CurrentPhase;
                    crop.modData.Remove(HarvestCropMutationMarkerCodec.Key);
                    return IsBefore()&&
                        !crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key);
                }
                catch{return false;}
            });
    }

    internal static string ReadPlantObjectId(string payload)
    {
        try{using var document=JsonDocument.Parse(payload);
            return document.RootElement.GetProperty("plantObjectId").GetString()??string.Empty;}
        catch{return string.Empty;}
    }

    /// <summary>只读核验全部物理收获标记是否各自对应唯一历史证明。</summary>
    /// <summary>日志截断前必须确认没有任何遗留收获标记。</summary>
    internal static bool HasNoPhysicalMarkers()
        =>Context.IsMainPlayer&&Game1.player!=null&&
            FindMarkers().Count==0&&FindRemovalMarkers().Count==0;

    internal static bool ValidateHistoricalPhysicalMarkers(string saveId,
        IReadOnlyList<HostTransactionHistoryEvidence> history)
    {
        if(!Context.IsMainPlayer||string.IsNullOrWhiteSpace(saveId)||history==null)return false;
        var proofs=history.Where(x=>x.HarvestMutation!=null)
            .Select(x=>x.HarvestMutation!).ToArray();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        bool Matches(string location,Vector2 tile,string raw,bool regrows)
        {
            var candidates=proofs.Where(x=>x.LocationName==location&&
                x.TileX==(int)tile.X&&x.TileY==(int)tile.Y&&x.Regrows==regrows)
                .Where(x=>{
                    HarvestCropMutationMarker? expected;
                    try{expected=JsonSerializer.Deserialize<HarvestCropMutationMarker>(x.MarkerRaw);}
                    catch(JsonException){return false;}
                    return expected!=null&&HarvestCropMutationMarkerCodec.IsValid(expected)&&
                        HarvestCropMutationMarkerCodec.TryDecode(raw,saveId,x.TransactionId,
                            expected.MaterialId,expected.Cycle,out var actual)&&actual!=null&&
                        HarvestCropMutationMarkerCodec.MatchesBefore(actual,expected.Before)&&
                        actual.TargetFullyGrown==expected.TargetFullyGrown&&
                        actual.TargetDayOfCurrentPhase==expected.TargetDayOfCurrentPhase&&
                        actual.TargetCurrentPhase==expected.TargetCurrentPhase;
                }).ToArray();
            return candidates.Length==1&&seen.Add(candidates[0].TransactionId);
        }
        return FindMarkers().All(x=>Matches(x.Location.NameOrUniqueName,x.Tile,x.Raw,true))&&
            FindRemovalMarkers().All(x=>Matches(x.Location.NameOrUniqueName,x.Tile,x.Raw,false));
    }

    private static bool HasOnlyExpectedPhysicalMarker(
        HostHarvestMutationEvidence evidence,HarvestCropMutationMarker expected)
    {
        var cropMarkers=FindMarkers();
        var removalMarkers=FindRemovalMarkers();
        if(cropMarkers.Count+removalMarkers.Count>1)return false;
        if(cropMarkers.Count==0&&removalMarkers.Count==0)return true;
        string raw;
        string locationName;
        Vector2 tile;
        if(evidence.Regrows&&cropMarkers.Count==1&&removalMarkers.Count==0)
        {
            var found=cropMarkers[0];
            raw=found.Raw;
            locationName=found.Location.NameOrUniqueName;
            tile=found.Tile;
        }
        else if(!evidence.Regrows&&removalMarkers.Count==1&&cropMarkers.Count==0)
        {
            var found=removalMarkers[0];
            raw=found.Raw;
            locationName=found.Location.NameOrUniqueName;
            tile=found.Tile;
        }
        else return false;
        if(locationName!=evidence.LocationName||
            (int)tile.X!=evidence.TileX||(int)tile.Y!=evidence.TileY||
            !HarvestCropMutationMarkerCodec.TryDecode(raw,expected.SaveId,
                expected.TransactionId,expected.MaterialId,expected.Cycle,out var actual)||
            actual==null)return false;
        return HarvestCropMutationMarkerCodec.MatchesBefore(actual,expected.Before)&&
            actual.TargetFullyGrown==expected.TargetFullyGrown&&
            actual.TargetDayOfCurrentPhase==expected.TargetDayOfCurrentPhase&&
            actual.TargetCurrentPhase==expected.TargetCurrentPhase;
    }

    private static bool TryFindDirt(HostHarvestMutationEvidence evidence,
        out GameLocation? location,out Vector2 tile,out HoeDirt? dirt)
    {
        location=null;
        tile=new Vector2(evidence.TileX,evidence.TileY);
        dirt=null;
        var found=HostPlantSite.FindUniqueLoaded(evidence.LocationName);
        if(found==null)return false;
        var candidates=new List<HoeDirt>();
        if(HostPlantSite.TryGetDirt(found,evidence.TileX,evidence.TileY,false,out var field)&&
            field!=null)candidates.Add(field);
        if(HostPlantSite.TryGetDirt(found,evidence.TileX,evidence.TileY,true,out var potDirt)&&
            potDirt!=null)candidates.Add(potDirt);
        if(candidates.Count==0)return false;
        HoeDirt? chosen=null;
        if(candidates.Count==1)chosen=candidates[0];
        else
        {
            var marked=candidates.Where(candidate=>
                candidate.modData.ContainsKey(HarvestCropMutationMarkerCodec.RemovalKey)||
                candidate.crop?.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key)==true).ToArray();
            if(marked.Length==1)chosen=marked[0];
            else
            {
                var crops=candidates.Where(candidate=>candidate.crop!=null).ToArray();
                if(crops.Length==1)chosen=crops[0];
            }
        }
        if(chosen==null)return false;
        location=found;dirt=chosen;
        return true;
    }

    private static bool ValidateOptionalPhysicalMarker(
        IEnumerable<KeyValuePair<string,string>> data,string key,
        HarvestCropMutationMarker expected,string saveId,string transactionId)
    {
        string? raw=null;
        foreach(var pair in data)
        {
            if(pair.Key!=key)continue;
            if(raw!=null)return false;
            raw=pair.Value;
        }
        if(raw==null)return true;
        if(!HarvestCropMutationMarkerCodec.TryDecode(raw,saveId,transactionId,
            expected.MaterialId,expected.Cycle,out var actual)||actual==null)
            return false;
        return HarvestCropMutationMarkerCodec.MatchesBefore(expected,actual.Before)&&
            actual.TargetFullyGrown==expected.TargetFullyGrown&&
            actual.TargetDayOfCurrentPhase==expected.TargetDayOfCurrentPhase&&
            actual.TargetCurrentPhase==expected.TargetCurrentPhase;
    }

    /// <summary>只读判断当前已加载存档是否存在任何未协调的收获 Crop 标记。</summary>
    internal static bool HasMarkers()=>FindMarkers().Count!=0||FindRemovalMarkers().Count!=0;

    internal static long ReadHarvestCycle(JointInventoryIntent intent)
    {
        try
        {
            var payload=intent.Core.Events.Single(item=>item!=null&&item.Type=="core.harvest").Payload;
            using var document=JsonDocument.Parse(payload);
            return document.RootElement.GetProperty("cycle").GetInt64();
        }
        catch{return -1;}
    }

    private static IEnumerable<(GameLocation Location,Vector2 Tile,HoeDirt Dirt)> AllDirt()
    {
        foreach(var location in HostPlantSite.LoadedLocations())
        {
            foreach(var pair in location.terrainFeatures.Pairs)
                if(pair.Value is HoeDirt field)
                    yield return (location,pair.Key,field);
            foreach(var pair in location.Objects.Pairs)
                if(pair.Value is StardewValley.Objects.IndoorPot pot&&
                    pot.hoeDirt?.Value is HoeDirt potDirt)
                    yield return (location,pair.Key,potDirt);
        }
    }

    private static IReadOnlyList<LocatedRemovalMarker> FindRemovalMarkers()
    {
        var result=new List<LocatedRemovalMarker>();
        foreach(var (location,tile,dirt) in AllDirt())
            if(dirt.modData.TryGetValue(HarvestCropMutationMarkerCodec.RemovalKey,out var raw))
                result.Add(new(location,tile,dirt,raw));
        return result.AsReadOnly();
    }

    private static IReadOnlyList<LocatedMarker> FindMarkers()
    {
        var result=new List<LocatedMarker>();
        foreach(var (location,tile,dirt) in AllDirt())
        {
            if(dirt.crop is not Crop crop||
                !crop.modData.TryGetValue(HarvestCropMutationMarkerCodec.Key,out var raw))
                continue;
            result.Add(new(location,tile,dirt,crop,raw));
        }
        return result.AsReadOnly();
    }
}
