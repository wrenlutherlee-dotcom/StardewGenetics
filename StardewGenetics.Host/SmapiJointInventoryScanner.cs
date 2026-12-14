using StardewValley;
using StardewModdingAPI;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>
/// 将玩家背包与当前已加载地图中的田间作物合并为同一只读遗传库存视图。
/// 该扫描不代表覆盖未加载容器，也不授权田间植株写入。
/// </summary>
internal static class SmapiJointInventoryScanner
{
    internal static InventoryScanResult Scan(Farmer player,string saveId,long revision,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,
        out IReadOnlyList<ObservedInventorySlot> observations)
    {
        observations=Array.Empty<ObservedInventorySlot>();
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))
            return new(null,new[]{new InventoryScanIssue(
                new(SmapiInventoryScanner.AdapterId,"player:unavailable","0"),"not-main-player")});

        ArgumentNullException.ThrowIfNull(bindings);
        ArgumentNullException.ThrowIfNull(find);

        var loaded=Game1.locations.Where(location=>location!=null).ToList();
        if(player.currentLocation!=null&&
            !loaded.Any(location=>ReferenceEquals(location,player.currentLocation)))
            loaded.Add(player.currentLocation);

        var observed=new List<ObservedInventorySlot>();
        observed.AddRange(SmapiItemContainer.Player(player,bindings).Read());
        observed.AddRange(SmapiCropInventoryScanner.ReadLoadedLocations(loaded,bindings));
        observations=Array.AsReadOnly(observed
            .OrderBy(slot=>slot.Address.ContainerId,StringComparer.Ordinal)
            .ThenBy(slot=>slot.Address.SlotId,StringComparer.Ordinal)
            .ToArray());

        return InventoryScan.Scan(SmapiInventoryScanner.AdapterId,revision,saveId,
            observations,find);
    }
}