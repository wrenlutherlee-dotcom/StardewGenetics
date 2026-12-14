using StardewValley;
using StardewGenetics.Core.Integration;
using System.Globalization;

namespace StardewGenetics.Host;

/// <summary>背包、箱子等物品列表的通用只读容器适配器。</summary>
internal sealed class SmapiItemContainer : IInventoryContainer
{
    private readonly Func<IEnumerable<Item?>> read;
    private readonly SpeciesBindings? bindings;
    public string Id {get;}
    internal SmapiItemContainer(string id,Func<IEnumerable<Item?>> read,SpeciesBindings? bindings=null)
    {Id=id;this.read=read;this.bindings=bindings;}
    public IReadOnlyList<ObservedInventorySlot> Read()
    {
        var slots=new List<ObservedInventorySlot>();
        int index=0;
        foreach(var item in read())
        {
            var slot=(index++).ToString(CultureInfo.InvariantCulture);
            if(item==null)continue;
            var raw=item.modData.TryGetValue(SmapiMaterialBinding.Key,out var value)?value:null;
            var mapping=bindings?.Find("stardew",item.QualifiedItemId,"item");
            slots.Add(new(new(SmapiInventoryScanner.AdapterId,Id,slot),raw,item.Stack,SpeciesId:mapping?.CarrierDefinitionId==null?mapping?.SpeciesId:null,PhysicalFingerprint:SmapiItemFingerprint.Compute(item),RequireSpeciesMapping:bindings!=null,CarrierDefinitionId:mapping?.CarrierDefinitionId));
        }
        return slots.AsReadOnly();
    }
    internal static SmapiItemContainer Player(Farmer player,SpeciesBindings? bindings=null)=>new(
        "player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture),()=>player.Items,bindings);
}
