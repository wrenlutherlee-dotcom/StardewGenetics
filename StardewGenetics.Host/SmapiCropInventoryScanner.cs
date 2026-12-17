using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.Integration;
using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Host;

/// <summary>只读扫描传入的已加载地图中的普通耕地作物；不登记、迁移或修改植株。</summary>
internal static class SmapiCropInventoryScanner
{
    internal static IReadOnlyList<ObservedInventorySlot> ReadLoadedLocations(
        IEnumerable<GameLocation> locations,SpeciesBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(locations);
        ArgumentNullException.ThrowIfNull(bindings);
        var observed=new List<ObservedInventorySlot>();
        foreach(var location in locations)
        {
            if(location==null)continue;
            foreach(var entry in location.terrainFeatures.Pairs)
            {
                if(entry.Value is not HoeDirt dirt||dirt.crop is not Crop crop)continue;
                var seedId=crop.netSeedIndex.Value.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);
                var raw=crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var value)?value:null;
                var fingerprint=Fingerprint(location.NameOrUniqueName,(int)entry.Key.X,(int)entry.Key.Y,
                    seedId,crop.modData.Pairs.Select(pair=>new[]{pair.Key,pair.Value}));
                observed.Add(HostCropInventoryObservation.Create(location.NameOrUniqueName,
                    (int)entry.Key.X,(int)entry.Key.Y,seedId,raw,fingerprint,bindings));
            }
        }
        return observed.AsReadOnly();
    }

    internal static string Fingerprint(GameLocation location,int x,int y,string seedId,Crop crop)
        =>Fingerprint(location.NameOrUniqueName,x,y,seedId,
            CropModData(crop));

    internal static IReadOnlyList<string[]> CropModData(Crop crop)
        =>crop.modData.Pairs.Select(pair=>new[]{pair.Key,pair.Value}).ToArray();

    private static string Fingerprint(string location,int x,int y,string seedId,
        IEnumerable<string[]> modData)
    {
        var payload=JsonSerializer.SerializeToUtf8Bytes(new {
            Location=location,TileX=x,TileY=y,SeedId=seedId,
            ModData=modData.OrderBy(pair=>pair[0],StringComparer.Ordinal).ToArray()
        });
        return Convert.ToHexString(SHA256.HashData(payload));
    }
}