using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>只读定位普通耕地植株，不自动生成或修复遗传绑定。</summary>
internal static class SmapiPlantBinding
{
    internal static PlantBindingResult Resolve(GameLocation location,Vector2 tile,string saveId,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,out Crop? crop)
    {
        crop=null;
        if(!HostPlantSite.TryGetDirt(location,(int)tile.X,(int)tile.Y,false,out var dirt)||
            dirt?.crop is not Crop current)
        {
            if(!HostPlantSite.TryGetDirt(location,(int)tile.X,(int)tile.Y,true,out dirt)||
                dirt?.crop is not Crop potCrop)return new(PlantBindingStatus.MissingEntity);
            current=potCrop;
        }
        crop=current;
        var raw=current.modData.TryGetValue(SmapiMaterialBinding.Key,out var value)?value:null;
        // 植株角色使用种子 ID 区分同一收获物对应的不同作物。
        return PlantBinding.Resolve(raw,saveId,"stardew",current.netSeedIndex.Value,bindings,find);
    }
}
