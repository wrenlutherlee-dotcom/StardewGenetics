using StardewValley;
using StardewGenetics.Core.Integration;
using System.Globalization;

namespace StardewGenetics.Host;

/// <summary>背包、箱子等物品列表的通用只读容器适配器。</summary>
internal sealed class SmapiItemContainer : IInventoryContainer
{
    private readonly Func<IEnumerable<Item?>> read;
    public string Id {get;}
    internal SmapiItemContainer(string id,Func<IEnumerable<Item?>> read)
    {Id=id;this.read=read;}
    public IReadOnlyList<ObservedInventorySlot> Read()
    {
        var slots=new List<ObservedInventorySlot>();
        int index=0;
        foreach(var item in read())
        {
            var slot=(index++).ToString(CultureInfo.InvariantCulture);
            if(item==null)continue;
            var raw=item.modData.TryGetValue(SmapiMaterialBinding.Key,out var value)?value:null;
            slots.Add(new(new(SmapiInventoryScanner.AdapterId,Id,slot),raw,item.Stack,PhysicalFingerprint:SmapiItemFingerprint.Compute(item)));
        }
        return slots.AsReadOnly();
    }
    internal static SmapiItemContainer Player(Farmer player)=>new(
        "player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture),()=>player.Items);
}
