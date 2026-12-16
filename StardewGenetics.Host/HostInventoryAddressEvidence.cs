using System.Globalization;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>确保物理槽位中的实体与联合遗传库存扫描结果一致。</summary>
internal static class HostInventoryAddressEvidence
{
    /// <summary>普通地图箱子的规范地址，不接受共享库存或临时菜单别名。</summary>
    internal static InventoryAddress ChestSlot(string location,int x,int y,int slot)
    {
        if(string.IsNullOrWhiteSpace(location)||x<0||y<0||slot<0)
            throw new ArgumentException("Invalid chest slot.");
        return new("stardew.inventory","chest:"+Uri.EscapeDataString(location)+":"+
            x.ToString(CultureInfo.InvariantCulture)+","+y.ToString(CultureInfo.InvariantCulture),
            slot.ToString(CultureInfo.InvariantCulture));
    }

    internal static bool TryChestSlot(InventoryAddress? address,out string location,out int x,out int y,out int slot)
    {
        location=string.Empty;x=y=slot=0;
        if(address==null||address.AdapterId!="stardew.inventory"||
            address.ContainerId==null||address.SlotId==null||
            !address.ContainerId.StartsWith("chest:",StringComparison.Ordinal))return false;
        var parts=address.ContainerId.Split(':');
        if(parts.Length!=3)return false;
        var tile=parts[2].Split(',');
        if(tile.Length!=2||!int.TryParse(tile[0],NumberStyles.None,CultureInfo.InvariantCulture,out x)||
            !int.TryParse(tile[1],NumberStyles.None,CultureInfo.InvariantCulture,out y)||
            !int.TryParse(address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out slot))return false;
        try
        {
            location=Uri.UnescapeDataString(parts[1]);
            return ChestSlot(location,x,y,slot)==address;
        }
        catch{return false;}
    }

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
