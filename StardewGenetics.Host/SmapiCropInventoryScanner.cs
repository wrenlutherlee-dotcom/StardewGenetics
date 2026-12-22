using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Diagnostics;

namespace StardewGenetics.Host;

/// <summary>只读扫描传入的已加载地图中的普通耕地作物；不登记、迁移或修改植株。</summary>
internal static class SmapiCropInventoryScanner
{
    internal static IReadOnlyList<ObservedInventorySlot> ReadLoadedLocations(
        IEnumerable<GameLocation> locations,SpeciesBindings bindings,HostCropFingerprintCache? fingerprints=null)
    {
        ArgumentNullException.ThrowIfNull(locations);
        ArgumentNullException.ThrowIfNull(bindings);
        var observed=new List<ObservedInventorySlot>();
        foreach(var location in locations)
        {
            if(location==null)continue;
            foreach(var plant in HostPlantSite.Enumerate(location))
            {
                // 野种/采集作物（如姜、野山葵等）没有普通种子索引，不属于受管理耕地作物。
                if(!HostPlantSite.TryGetRegularSeedId(plant.Crop,out var seedId))continue;
                var raw=plant.Crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var value)?value:null;
                var modData=plant.Crop.modData.Pairs.Select(pair=>new[]{pair.Key,pair.Value});
                string fingerprint;
                if(fingerprints==null)
                    fingerprint=HostCropFingerprintCache.Compute(location.NameOrUniqueName,(int)plant.Tile.X,
                        (int)plant.Tile.Y,seedId,modData);
                else
                {
                    fingerprint=fingerprints.Read(plant.Crop,location.NameOrUniqueName,(int)plant.Tile.X,
                        (int)plant.Tile.Y,seedId,modData,out bool hit);
                    PerformanceDiagnostics.Increment(hit?"host.planting.crop_fingerprint.hit":"host.planting.crop_fingerprint.miss");
                }
                observed.Add(HostCropInventoryObservation.Create(location.NameOrUniqueName,
                    (int)plant.Tile.X,(int)plant.Tile.Y,seedId,raw,fingerprint,bindings,plant.IsPot));
            }
        }
        return observed.AsReadOnly();
    }

    internal static string Fingerprint(GameLocation location,int x,int y,string seedId,Crop crop)
        =>HostCropFingerprintCache.Compute(location.NameOrUniqueName,x,y,seedId,
            CropModData(crop));

    internal static IReadOnlyList<string[]> CropModData(Crop crop)
        =>crop.modData.Pairs.Select(pair=>new[]{pair.Key,pair.Value}).ToArray();
}