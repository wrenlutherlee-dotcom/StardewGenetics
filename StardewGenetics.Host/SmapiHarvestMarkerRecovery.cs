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

    /// <summary>没有残留标记时允许继续；存在标记时必须由同一事务和检查点证明恢复方向。</summary>
    internal static bool TryReconcile(string saveId,JointInventoryIntent? intent,
        bool checkpointCommitted,SpeciesBindings bindings,
        Func<string,TrackedMaterial?> find)
    {
        if(!Context.IsMainPlayer||Game1.player==null||
            string.IsNullOrWhiteSpace(saveId)||bindings==null||find==null)return false;

        var markers=FindMarkers();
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

    /// <summary>只读判断当前已加载存档是否存在任何未协调的收获 Crop 标记。</summary>
    internal static bool HasMarkers()=>FindMarkers().Count!=0;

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
