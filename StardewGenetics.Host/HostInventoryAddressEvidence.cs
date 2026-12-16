using System.Globalization;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>确保物理槽位中的实体与联合遗传库存扫描结果一致。</summary>
internal static class HostInventoryAddressEvidence
{
    /// <summary>普通地图箱子的规范地址，不接受共享库存或临时菜单别名。</summary>
    internal static InventoryAddress ChestSlot(string location,int x,int y,int slot,bool shipping=false)
    {
        if(string.IsNullOrWhiteSpace(location)||x<0||y<0||slot<0)
            throw new ArgumentException("Invalid chest slot.");
        return new("stardew.inventory",(shipping?"mini-shipping:":"chest:")+Uri.EscapeDataString(location)+":"+
            x.ToString(CultureInfo.InvariantCulture)+","+y.ToString(CultureInfo.InvariantCulture),
            slot.ToString(CultureInfo.InvariantCulture));
    }

    internal static bool TryChestSlot(InventoryAddress? address,out string location,out int x,out int y,out int slot,bool shipping=false)
    {
        location=string.Empty;x=y=slot=0;
        if(address==null||address.AdapterId!="stardew.inventory"||
            address.ContainerId==null||address.SlotId==null||
            !address.ContainerId.StartsWith(shipping?"mini-shipping:":"chest:",StringComparison.Ordinal))return false;
        var parts=address.ContainerId.Split(':');
        if(parts.Length!=3)return false;
        var tile=parts[2].Split(',');
        if(tile.Length!=2||!int.TryParse(tile[0],NumberStyles.None,CultureInfo.InvariantCulture,out x)||
            !int.TryParse(tile[1],NumberStyles.None,CultureInfo.InvariantCulture,out y)||
            !int.TryParse(address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out slot))return false;
        try
        {
            location=Uri.UnescapeDataString(parts[1]);
            return ChestSlot(location,x,y,slot,shipping)==address;
        }
        catch{return false;}
    }

    /// <summary>商店实际库存、临时回购托管或主出货箱的规范地址。</summary>
    internal static InventoryAddress StockSlot(string kind,string owner,int slot)
    {
        if(kind is not ("shop-today" or "shop-tomorrow" or "shop-buyback" or "shipping")||
            string.IsNullOrWhiteSpace(owner)||slot<0||
            (kind=="shop-buyback"&&(!Guid.TryParseExact(owner,"N",out var id)||id.ToString("N")!=owner))||
            (kind=="shipping"&&(!long.TryParse(owner,NumberStyles.Integer,CultureInfo.InvariantCulture,out var player)||
                player.ToString(CultureInfo.InvariantCulture)!=owner)))
            throw new ArgumentException("Invalid stock slot.");
        return new("stardew.inventory","stock:"+kind+":"+Uri.EscapeDataString(owner),
            slot.ToString(CultureInfo.InvariantCulture));
    }

    internal static bool TryStockSlot(InventoryAddress? address,out string kind,out string owner,out int slot)
    {
        kind=owner=string.Empty;slot=0;
        if(address==null||address.AdapterId!="stardew.inventory"||address.ContainerId==null||
            address.SlotId==null)return false;
        var parts=address.ContainerId.Split(':');
        if(parts.Length!=3||parts[0]!="stock"||
            !int.TryParse(address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out slot))return false;
        try
        {
            kind=parts[1];owner=Uri.UnescapeDataString(parts[2]);
            return StockSlot(kind,owner,slot)==address;
        }
        catch{return false;}
    }

    internal static bool IsPersistentStorage(InventoryAddress address)
        =>TryChestSlot(address,out _,out _,out _,out _)||TryChestSlot(address,out _,out _,out _,out _,true)||
            TryStockSlot(address,out var kind,out _,out _)&&kind is ("shop-today" or "shop-tomorrow");

    /// <summary>
    /// 空槽必须没有实体绑定且未出现在扫描结果中；非空槽必须具有遗传绑定并出现在扫描结果中。
    /// 未绑定物品/作物不得被当成空槽，否则恢复可能错误确认事务回滚或提交。
    /// </summary>
    internal static bool IsConsistent(bool containerExists,bool hasPhysicalItem,
        bool hasBinding,bool isObserved)
    {
        if(!containerExists)return false;
        if(!hasPhysicalItem)return !hasBinding&&!isObserved;
        return hasBinding&&isObserved;
    }
}
