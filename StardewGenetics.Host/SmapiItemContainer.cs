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
            slots.Add(ObserveItem(new(SmapiInventoryScanner.AdapterId,Id,slot),item,bindings));
        }
        return slots.AsReadOnly();
    }
    /// <summary>不同物理容器复用同一物品绑定、数量、物种映射及指纹观察。</summary>
    internal static ObservedInventorySlot ObserveItem(InventoryAddress address,Item item,SpeciesBindings? bindings)
    {
        var raw=item.modData.TryGetValue(SmapiMaterialBinding.Key,out var value)?value:null;
        var mapping=bindings?.Find("stardew",item.QualifiedItemId,"item");
        return new(address,raw,item.Stack,
            SpeciesId:mapping?.CarrierDefinitionId==null?mapping?.SpeciesId:null,
            PhysicalFingerprint:SmapiItemFingerprint.Compute(item),
            RequireSpeciesMapping:bindings!=null,CarrierDefinitionId:mapping?.CarrierDefinitionId);
    }

    internal static SmapiItemContainer Player(Farmer player,SpeciesBindings? bindings=null)=>new(
        "player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture),()=>player.Items,bindings);
}
