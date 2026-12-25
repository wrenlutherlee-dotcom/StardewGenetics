using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Diagnostics;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>种植事务只观察玩家背包/游标与目标地块；其他箱子、机器、作物与地面仍由全局恢复扫描覆盖。</summary>
internal static class SmapiPlantingScopeScanner
{
    internal static InventoryScanResult Scan(Farmer player,GameLocation? location,int tileX,int tileY,bool pot,
        string saveId,long revision,SpeciesBindings bindings,Func<string,TrackedMaterial?> find,
        out IReadOnlyList<ObservedInventorySlot> observations,
        Func<string,TrackedCarrier?>? findCarrier=null,
        StardewGenetics.Core.Inheritance.InheritanceDefinitionRegistry? inheritance=null,
        HostCropFingerprintCache? cropFingerprints=null)
    {
        observations=Array.Empty<ObservedInventorySlot>();
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||location==null||
            !HostPlantSite.IsLoaded(location)||!ReferenceEquals(location,Game1.currentLocation))
            return new(null,new[]{new InventoryScanIssue(
                new(SmapiInventoryScanner.AdapterId,"player:unavailable","0"),"not-main-player")});

        var observed=new List<ObservedInventorySlot>();
        observed.AddRange(SmapiItemContainer.Player(player,bindings).Read());
        if(player.CursorSlotItem is Item cursor)
            observed.Add(SmapiItemContainer.ObserveItem(SmapiItemContainer.CursorAddress(player),cursor,bindings));
        if(HostPlantSite.TryGetCrop(location,tileX,tileY,pot,out _,out var crop)&&crop!=null&&
            HostPlantSite.TryGetRegularSeedId(crop,out string seedId))
        {
            string? raw=crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var value)?value:null;
            var modData=crop.modData.Pairs.Select(pair=>new[]{pair.Key,pair.Value});
            string fingerprint;
            if(cropFingerprints==null)
                fingerprint=HostCropFingerprintCache.Compute(location.NameOrUniqueName,tileX,tileY,seedId,modData);
            else
            {
                fingerprint=cropFingerprints.Read(crop,location.NameOrUniqueName,tileX,tileY,seedId,
                    modData,out bool hit);
                PerformanceDiagnostics.Increment(hit
                    ?"host.planting.crop_fingerprint.hit":"host.planting.crop_fingerprint.miss");
            }
            observed.Add(HostCropInventoryObservation.Create(location.NameOrUniqueName,tileX,tileY,
                seedId,raw,fingerprint,bindings,pot));
        }
        observations=Array.AsReadOnly(observed.ToArray());
        return InventoryScan.Scan(SmapiInventoryScanner.AdapterId,revision,saveId,
            observations,find,null,findCarrier,inheritance);
    }
}
