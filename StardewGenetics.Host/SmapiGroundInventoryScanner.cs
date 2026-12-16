using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>只读观察真实 Item 型遗传掉落；不创建始祖、不拾取、不修改原版 Debris。</summary>
internal static class SmapiGroundInventoryScanner
{
    internal static IReadOnlyList<ObservedInventorySlot> ReadLoadedLocations(
        IEnumerable<GameLocation> locations,SpeciesBindings bindings,
        out IReadOnlyList<InventoryScanIssue> issues)
    {
        ArgumentNullException.ThrowIfNull(locations);
        ArgumentNullException.ThrowIfNull(bindings);
        var observed=new List<ObservedInventorySlot>();
        var rejected=new List<InventoryScanIssue>();
        var seen=new HashSet<GameLocation>(ReferenceEqualityComparer.Instance);
        var loaded=locations.Where(location=>location!=null&&seen.Add(location)).ToArray();
        foreach(var location in loaded)
        {
            foreach(var debris in location.debris)
            {
                if(debris?.item is not Item item||
                    !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw))continue;
                if(!HostGroundSlotAddress.TryCreate(location.NameOrUniqueName,raw,out var address)||
                    address==null||loaded.Count(candidate=>candidate.NameOrUniqueName==location.NameOrUniqueName)!=1)
                {
                    rejected.Add(new(address??new(SmapiInventoryScanner.AdapterId,
                        "ground:unavailable","invalid"),"invalid-ground-identity"));
                    continue;
                }
                // 不去重同一材料或 Item 引用；重复物理实体须由统一 InventoryScan 拒绝。
                observed.Add(SmapiItemContainer.ObserveItem(address,item,bindings));
            }
        }
        issues=Array.AsReadOnly(rejected.ToArray());
        return Array.AsReadOnly(observed.ToArray());
    }

    /// <summary>正常无遗传掉落的保存无需额外扫描整个遗传库存。</summary>
    internal static bool HasBoundGroundItems(Farmer player)
    {
        if(player==null||!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))return false;
        var seen=new HashSet<GameLocation>(ReferenceEqualityComparer.Instance);
        return Game1.locations.Append(player.currentLocation)
            .Where(location=>location!=null&&seen.Add(location))
            .Any(location=>location.debris.Any(debris=>debris?.item is Item item&&
                item.modData.ContainsKey(SmapiMaterialBinding.Key)));
    }

    /// <summary>只有普通非重要 Item 型掉落才允许形成保存省略证明。
    /// 原版重要物品可能实际进入持久化容器，不属于本入口。</summary>
    internal static bool CanOmitFromSave(Farmer player,HostGroundSaveOmissions proof)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))return false;
        var actual=new List<GeneticInventorySlot>();
        var seen=new HashSet<GameLocation>(ReferenceEqualityComparer.Instance);
        foreach(var map in Game1.locations.Append(player.currentLocation)
            .Where(location=>location!=null&&seen.Add(location)))
            foreach(var debris in map.debris)
            {
                if(debris?.item is not Item item||
                    !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw))continue;
                if(debris.isEssentialItem()||
                    !HostGroundSlotAddress.TryCreate(map.NameOrUniqueName,raw,out var address)||address==null||
                    !HostGroundSlotAddress.TryParse(address,out _,out var materialId))return false;
                actual.Add(new(address,materialId,item.Stack));
            }
        return actual.Count==proof.Slots.Length&&actual.ToHashSet().SetEquals(proof.Slots);
    }

    /// <summary>确认地图确实已加载、地址唯一，且真实掉落存在性与联合观察一致。</summary>
    internal static bool MatchesAddress(InventoryAddress address,bool observed,Farmer player)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !HostGroundSlotAddress.TryParse(address,out var name,out _))return false;
        var seen=new HashSet<GameLocation>(ReferenceEqualityComparer.Instance);
        var locations=Game1.locations.Append(player.currentLocation)
            .Where(location=>location!=null&&seen.Add(location)&&location.NameOrUniqueName==name)
            .ToArray();
        if(locations.Length!=1)return false;
        int matches=0;
        foreach(var debris in locations[0].debris)
        {
            if(debris?.item is not Item item||
                !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw))continue;
            if(!HostGroundSlotAddress.TryCreate(name,raw,out var actual))return false;
            if(actual==address)matches++;
        }
        return matches==(observed?1:0);
    }
}
