using StardewValley;
using StardewGenetics.Core.Contracts;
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
        var carrierRaw=item.modData.TryGetValue(SmapiInheritanceCarrierBinding.Key,out var carrierValue)?carrierValue:null;
        var mapping=bindings?.Find("stardew",item.QualifiedItemId,"item");
        var gameteMapping=mapping==null
            ?bindings?.Find("stardew",item.QualifiedItemId,MaterialRoles.Gamete):null;
        string? speciesId=carrierRaw!=null
            ?null
            :mapping?.CarrierDefinitionId==null
                ?mapping?.SpeciesId
                :null;
        // 实验植株等显式映射物品可能只有 seed/seedling 角色而没有 item 角色；扫描时仍须解析其显式物种映射。
        if(carrierRaw==null&&string.IsNullOrWhiteSpace(speciesId))
            speciesId=HostMaterialEntityLookupLogic.ResolvePhysicalItemSpecies(bindings,item.QualifiedItemId);
        return new(address,raw,item.Stack,
            SpeciesId:speciesId,
            Kind:gameteMapping!=null&&gameteMapping.CarrierDefinitionId==null
                ?GeneticMaterialKind.Gamete:null,
            PhysicalFingerprint:SmapiItemFingerprint.Compute(item),
            RequireSpeciesMapping:bindings!=null&&carrierRaw==null,CarrierDefinitionId:mapping?.CarrierDefinitionId)
        {
            InheritanceCarrierBinding=carrierRaw,
            CarrierResourceId=carrierRaw!=null?item.QualifiedItemId:null
        };
    }

    // 游标是同一玩家的临时槽，不混入普通背包索引或始祖发现。
    internal const int CursorIndex=-1;
    internal const string CursorSlotId="cursor";
    internal static bool IsValidPlayerIndex(Farmer player,int index)
        =>index==CursorIndex||index>=0&&index<player.Items.Count;
    internal static string PlayerSlotId(int index)
        =>index==CursorIndex?CursorSlotId:index.ToString(CultureInfo.InvariantCulture);
    internal static bool TryPlayerIndex(Farmer player,string slotId,out int index)
    {
        if(slotId==CursorSlotId){index=CursorIndex;return true;}
        return int.TryParse(slotId,NumberStyles.None,CultureInfo.InvariantCulture,out index)&&
            index>=0&&index<player.Items.Count&&PlayerSlotId(index)==slotId;
    }
    internal static Item? ReadPlayerSlot(Farmer player,int index)
        =>index==CursorIndex?player.CursorSlotItem:player.Items[index];
    internal static void WritePlayerSlot(Farmer player,int index,Item? item)
    {
        if(index==CursorIndex)player.CursorSlotItem=item;
        else player.Items[index]=item;
    }
    internal static InventoryAddress CursorAddress(Farmer player)
        =>new(SmapiInventoryScanner.AdapterId,"player:"+player.UniqueMultiplayerID.ToString(
            CultureInfo.InvariantCulture),CursorSlotId);

    internal static SmapiItemContainer Player(Farmer player,SpeciesBindings? bindings=null)=>new(
        "player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture),()=>player.Items,bindings);
}


/// <summary>同一会话内精确物理槽；动态容器的末尾写入失败时恢复原长度。</summary>
internal sealed record SmapiPhysicalItemSlot(InventoryAddress Address,Func<bool> Available,
    Func<Item?> Read,Action<Item?> Write)
{
    internal static SmapiPhysicalItemSlot Player(Farmer player,int index,Func<bool>? allowed=null)
    {
        bool Available()=>StardewModdingAPI.Context.IsMainPlayer&&
            SmapiItemContainer.IsValidPlayerIndex(player,index)&&(allowed==null||allowed());
        return new(new(SmapiInventoryScanner.AdapterId,SmapiItemContainer.Player(player).Id,
            SmapiItemContainer.PlayerSlotId(index)),Available,()=>SmapiItemContainer.ReadPlayerSlot(player,index),
            value=>SmapiItemContainer.WritePlayerSlot(player,index,value));
    }

    internal static SmapiPhysicalItemSlot? List(InventoryAddress address,IList<Item> items,int index,
        bool allowAppend,Func<bool> available)
    {
        int originalCount=items.Count;
        if(index<0||index>originalCount&&!allowAppend)return null;
        bool attempted=false;
        bool append=index>=originalCount;
        int expectedAfter=append?index+1:originalCount;
        bool Available()=>available()&&(items.Count==originalCount||attempted&&items.Count==expectedAfter);
        Item? Read()=>index<items.Count?items[index]:null;
        void Write(Item? item)
        {
            if(!Available())throw new InvalidOperationException("Physical inventory slot unavailable.");
            if(!append)
            {
                items[index]=item!;
                attempted=true;
                return;
            }
            if(item!=null)
            {
                while(items.Count<index)items.Add(null!);
                if(items.Count==index)items.Add(item);
                else if(items.Count==index+1)items[index]=item;
                else throw new InvalidOperationException("Invalid appended slot write.");
                attempted=true;
                return;
            }
            if(items.Count>index)items.RemoveAt(index);
            while(items.Count>originalCount)items.RemoveAt(items.Count-1);
            attempted=true;
        }
        return new(address,Available,Read,Write);
    }
}
