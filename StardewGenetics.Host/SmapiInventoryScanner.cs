using StardewValley;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using System.Globalization;

namespace StardewGenetics.Host;

/// <summary>仅观察指定玩家背包；不声称覆盖箱子、机器或其他玩家。</summary>
internal static class SmapiInventoryScanner
{
    internal const string AdapterId="stardew.inventory";
    internal static InventoryScanResult ScanPlayer(Farmer player,string saveId,long revision,
        Func<string,TrackedMaterial?> find)
    {
        var observed=new List<ObservedInventorySlot>();
        var container="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
        for(int i=0;i<player.Items.Count;i++)
        {
            var item=player.Items[i];
            if(item==null)continue;
            var raw=item.modData.TryGetValue(SmapiMaterialBinding.Key,out var value)?value:null;
            observed.Add(new(new(AdapterId,container,i.ToString(CultureInfo.InvariantCulture)),raw,item.Stack));
        }
        return InventoryScan.Scan(AdapterId,revision,saveId,observed,find);
    }
}
