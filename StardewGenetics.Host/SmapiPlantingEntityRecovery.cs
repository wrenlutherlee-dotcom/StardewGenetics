using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>只读检查种植目标；不删除 Crop、不补发种子、不确认事务。</summary>
internal static class SmapiPlantingEntityRecovery
{
    internal static HostPlantingEntityState Inspect(HostPlantingMutationEvidence proof,
        string saveId,SpeciesBindings bindings,Func<string,TrackedMaterial?> find)
    {
        if(!Context.IsMainPlayer||proof==null||bindings==null||find==null||
            string.IsNullOrWhiteSpace(saveId)||
            !HostPlantSlotAddress.TryParse(proof.CropAddress,out var name,out int x,out int y))
            return HostPlantingEntityState.Unknown;
        var locations=Game1.locations.Append(Game1.currentLocation)
            .Where(location=>location!=null&&location.NameOrUniqueName==name).Distinct().ToArray();
        if(locations.Length!=1||!locations[0].terrainFeatures.TryGetValue(new Vector2(x,y),out var feature)||
            feature is not HoeDirt dirt)return HostPlantingEntityState.Unknown;
        var crop=dirt.crop;
        string? raw=crop!=null&&crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var value)?value:null;
        string? expected=null;
        if(crop!=null&&raw!=null)
        {
            var resolved=PlantBinding.Resolve(raw,saveId,"stardew",crop.netSeedIndex.Value,bindings,find);
            if(resolved.Status==PlantBindingStatus.Resolved&&
                resolved.Binding?.Material?.Record.MaterialId==proof.PlantMaterialId)
                expected=MaterialBindingCodec.Encode(new(1,saveId,proof.PlantMaterialId));
        }
        HarvestCropStateSnapshot? actual=null;
        if(crop!=null&&proof.After!=null)
        {
            try
            {
                actual=HarvestCropMutationMarkerCodec.Capture(crop.fullyGrown.Value,
                    crop.dayOfCurrentPhase.Value,crop.currentPhase.Value,crop.modData.Pairs);
            }
            catch(ArgumentException){return HostPlantingEntityState.Unknown;}
        }
        return HostPlantingEntityInspector.Classify(proof,proof.CropAddress,dirt.state.Value,
            dirt.fertilizer.Value,dirt.nearWaterForPaddy.Value,crop!=null,crop?.netSeedIndex.Value,
            raw,expected,dirt.modData.ContainsKey(HarvestCropMutationMarkerCodec.RemovalKey)||
            (crop!=null&&crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key)),actual);
    }
}
