using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Diagnostics;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>收获事务只观察玩家背包/游标、目标地块的作物与已映射地面掉落及目标祝尼魔屋输出箱；其他容器仍由全局恢复扫描覆盖。</summary>
internal static class SmapiHarvestScopeScanner
{
    internal static InventoryScanResult Scan(Farmer player,GameLocation? location,int tileX,int tileY,bool pot,
        string? junimoHutOwner,string saveId,long revision,SpeciesBindings bindings,
        Func<string,TrackedMaterial?> find,out IReadOnlyList<ObservedInventorySlot> observations,
        Func<string,TrackedCarrier?>? findCarrier=null,
        StardewGenetics.Core.Inheritance.InheritanceDefinitionRegistry? inheritance=null,
        HostCropFingerprintCache? cropFingerprints=null)
    {
        observations=Array.Empty<ObservedInventorySlot>();
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||location==null||
            !HostPlantSite.IsLoaded(location)||
            (junimoHutOwner==null&&(!ReferenceEquals(location,Game1.currentLocation)||
                !ReferenceEquals(player.currentLocation,location))))
            return new(null,new[]{new InventoryScanIssue(
                new(SmapiInventoryScanner.AdapterId,"player:unavailable","0"),"not-main-player")});

        var loaded=Game1.locations.Where(map=>map!=null).ToList();
        if(player.currentLocation!=null&&
            !loaded.Any(map=>ReferenceEquals(map,player.currentLocation)))
            loaded.Add(player.currentLocation);
        if(!loaded.Any(map=>ReferenceEquals(map,location)))
            return new(null,new[]{new InventoryScanIssue(
                new(SmapiInventoryScanner.AdapterId,"location:unavailable","0"),"location-unavailable")});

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
                    ?"host.harvest.crop_fingerprint.hit":"host.harvest.crop_fingerprint.miss");
            }
            observed.Add(HostCropInventoryObservation.Create(location.NameOrUniqueName,tileX,tileY,
                seedId,raw,fingerprint,bindings,pot));
        }

        // 目标地块全部已映射地面掉落仍须观察：既是产物地址冲突证据，也是局部快照的库存范围。
        if(loaded.Count(map=>map.NameOrUniqueName==location.NameOrUniqueName)!=1)
            return new(null,new[]{new InventoryScanIssue(
                new(SmapiInventoryScanner.AdapterId,"ground:unavailable","invalid"),"invalid-ground-identity")});
        foreach(var debris in location.debris)
        {
            if(debris?.item is not Item item||
                !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw))continue;
            if(!HostGroundSlotAddress.TryCreate(location.NameOrUniqueName,raw,out var address)||address==null)
                return new(null,new[]{new InventoryScanIssue(
                    new(SmapiInventoryScanner.AdapterId,"ground:unavailable","invalid"),"invalid-ground-identity")});
            observed.Add(SmapiItemContainer.ObserveItem(address,item,bindings));
        }

        if(junimoHutOwner!=null)
        {
            var target=SmapiContainerDiscovery.FindJunimoHutTarget(junimoHutOwner);
            if(target==null||!target.Available())
                return new(null,new[]{new InventoryScanIssue(
                    new(SmapiInventoryScanner.AdapterId,
                        "stock:junimo-hut:"+Uri.EscapeDataString(junimoHutOwner),"0"),"junimo-hut-unavailable")});
            for(int index=0;index<target.Items.Count;index++)
                if(target.Items[index] is Item item&&SmapiBatchHook.IsManaged(item))
                    observed.Add(SmapiItemContainer.ObserveItem(
                        HostInventoryAddressEvidence.StockSlot("junimo-hut",junimoHutOwner,index),item,bindings));
        }

        observations=Array.AsReadOnly(observed
            .OrderBy(slot=>slot.Address.ContainerId,StringComparer.Ordinal)
            .ThenBy(slot=>slot.Address.SlotId,StringComparer.Ordinal)
            .ToArray());
        return InventoryScan.Scan(SmapiInventoryScanner.AdapterId,revision,saveId,
            observations,find,null,findCarrier,inheritance);
    }
}
