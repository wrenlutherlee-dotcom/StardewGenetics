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
        Func<string,TrackedMaterial?> find)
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
            if(!locatedRemoval.Location.terrainFeatures.TryGetValue(
                locatedRemoval.Tile,out var removalFeature)||
                !ReferenceEquals(removalFeature,locatedRemoval.Dirt)||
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

        if(markers.Count==0)return true;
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
        if(!located.Location.terrainFeatures.TryGetValue(located.Tile,out var initialFeature)||
            !ReferenceEquals(initialFeature,dirt)||!ReferenceEquals(dirt.crop,crop)||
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
                !located.Location.terrainFeatures.TryGetValue(located.Tile,out var feature)||
                !ReferenceEquals(feature,dirt))return false;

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

    /// <summary>验证非再生 Crop 已被当前收获事务移除，且土壤仍保留其持久化凭证。</summary>
    internal static bool TryInspectRemovedCropMarker(string saveId,JointInventoryIntent intent,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,
        out HarvestCropMutationMarker? marker)
    {
        marker=null;
        if(!Context.IsMainPlayer||string.IsNullOrWhiteSpace(saveId)||intent?.Core==null||
            intent.Inventory==null||bindings==null||find==null||
            intent.Core.Id!=intent.Inventory.TransactionId)return false;
        var removals=FindRemovalMarkers();
        if(removals.Count!=1||FindMarkers().Count!=0)return false;
        var eventEntry=intent.Core.Events?.SingleOrDefault(item=>
            item!=null&&item.Type=="core.harvest");
        if(eventEntry==null||eventEntry.SubjectId==null)return false;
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
            !HarvestCropMutationMarkerCodec.TryDecode(removals[0].Raw,
                saveId,intent.Core.Id,eventEntry.SubjectId,cycle,out marker)||marker==null)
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
        var located=removals[0];
        if(!located.Location.terrainFeatures.TryGetValue(located.Tile,out var feature)||
            !ReferenceEquals(feature,located.Dirt)||located.Dirt.crop!=null||
            !located.Dirt.modData.TryGetValue(HarvestCropMutationMarkerCodec.RemovalKey,
                out var raw)||raw!=located.Raw)
        {
            marker=null;
            return false;
        }
        var sourceChange=intent.Inventory.Changes.SingleOrDefault(change=>
            change.Before!=null&&change.After==null&&
            HostPlantSlotAddress.TryParse(change.Address,out _,out _,out _));
        if(sourceChange==null||sourceChange.Before!.MaterialId!=marker.MaterialId||
            !HostPlantSlotAddress.TryParse(sourceChange.Address,out var locationName,
                out int tileX,out int tileY)||
            locationName!=located.Location.NameOrUniqueName||
            tileX!=(int)located.Tile.X||tileY!=(int)located.Tile.Y)
        {
            marker=null;
            return false;
        }
        if(marker.Phase is not ("prepared" or "applied"))
        {
            marker=null;
            return false;
        }
        return true;
    }

    /// <summary>验证再生 Crop 已应用目标状态，且仍保留当前收获事务的持久化凭证。</summary>
    internal static bool TryInspectAppliedRegrowthMarker(string saveId,JointInventoryIntent intent,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,
        out HarvestCropMutationMarker? marker)
    {
        marker=null;
        if(!Context.IsMainPlayer||string.IsNullOrWhiteSpace(saveId)||intent?.Core==null||
            intent.Inventory==null||bindings==null||find==null||
            intent.Core.Id!=intent.Inventory.TransactionId)return false;
        var markers=FindMarkers();
        if(markers.Count!=1||FindRemovalMarkers().Count!=0)return false;
        var eventEntry=intent.Core.Events?.SingleOrDefault(item=>
            item!=null&&item.Type=="core.harvest");
        if(eventEntry==null||eventEntry.SubjectId==null)return false;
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
            !HarvestCropMutationMarkerCodec.TryDecode(markers[0].Raw,saveId,
                intent.Core.Id,eventEntry.SubjectId,cycle,out marker)||marker==null||
            marker.Phase!="applied")return false;

        var located=markers[0];
        var crop=located.Crop;
        if(crop.netSeedIndex.Value!=plantObjectId||
            !located.Location.terrainFeatures.TryGetValue(located.Tile,out var feature)||
            !ReferenceEquals(feature,located.Dirt)||!ReferenceEquals(located.Dirt.crop,crop)||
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
        if(!fullData.TryGetValue(HarvestCropMutationMarkerCodec.Key,out var raw)||raw!=located.Raw)
            return false;
        HarvestCropStateSnapshot actual;
        try
        {
            actual=HarvestCropMutationMarkerCodec.Capture(marker.Before.FullyGrown,
                marker.Before.DayOfCurrentPhase,marker.Before.CurrentPhase,
                fullData.Where(pair=>pair.Key!=HarvestCropMutationMarkerCodec.Key));
        }
        catch(ArgumentException){return false;}
        return HarvestCropMutationMarkerCodec.MatchesBefore(marker,actual)&&
            HarvestCropMutationMarkerCodec.MatchesTarget(marker,crop.fullyGrown.Value,
                crop.dayOfCurrentPhase.Value,crop.currentPhase.Value);
    }

    /// <summary>只读判断当前已加载存档是否存在任何未协调的收获 Crop 标记。</summary>
    internal static bool HasMarkers()=>FindMarkers().Count!=0||FindRemovalMarkers().Count!=0;

    private static long ReadHarvestCycle(JointInventoryIntent intent)
    {
        try
        {
            var payload=intent.Core.Events.Single(item=>item!=null&&item.Type=="core.harvest").Payload;
            using var document=JsonDocument.Parse(payload);
            return document.RootElement.GetProperty("cycle").GetInt64();
        }
        catch{return -1;}
    }

    private static IReadOnlyList<LocatedRemovalMarker> FindRemovalMarkers()
    {
        var locations=Game1.locations.Where(location=>location!=null).ToList();
        var current=Game1.player?.currentLocation;
        if(current!=null&&!locations.Any(location=>ReferenceEquals(location,current)))
            locations.Add(current);
        var result=new List<LocatedRemovalMarker>();
        foreach(var location in locations)
        foreach(var pair in location.terrainFeatures.Pairs)
        {
            if(pair.Value is HoeDirt dirt&&
                dirt.modData.TryGetValue(HarvestCropMutationMarkerCodec.RemovalKey,out var raw))
                result.Add(new(location,pair.Key,dirt,raw));
        }
        return result.AsReadOnly();
    }

    private static IReadOnlyList<LocatedMarker> FindMarkers()
    {
        var locations=Game1.locations.Where(location=>location!=null).ToList();
        var current=Game1.player?.currentLocation;
        if(current!=null&&!locations.Any(location=>ReferenceEquals(location,current)))
            locations.Add(current);

        var result=new List<LocatedMarker>();
        foreach(var location in locations)
        foreach(var pair in location.terrainFeatures.Pairs)
        {
            if(pair.Value is not HoeDirt dirt||dirt.crop is not Crop crop||
                !crop.modData.TryGetValue(HarvestCropMutationMarkerCodec.Key,out var raw))
                continue;
            result.Add(new(location,pair.Key,dirt,crop,raw));
        }
        return result.AsReadOnly();
    }
}
