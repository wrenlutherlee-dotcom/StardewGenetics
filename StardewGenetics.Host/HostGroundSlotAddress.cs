using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>临时地面遗传物品地址；以地图及材料身份定位，不使用会变化的 Debris 集合下标。</summary>
internal static class HostGroundSlotAddress
{
    private const string AdapterId="stardew.inventory";
    private const string LocationPrefix="location:";
    private const string DebrisPrefix="debris:";

    internal static InventoryAddress Create(string locationUniqueName,string materialId)
    {
        if(string.IsNullOrWhiteSpace(locationUniqueName)||string.IsNullOrWhiteSpace(materialId))
            throw new ArgumentException("Invalid ground material address.");
        return new(AdapterId,LocationPrefix+Uri.EscapeDataString(locationUniqueName),
            DebrisPrefix+Uri.EscapeDataString(materialId));
    }

    internal static bool TryCreate(string locationUniqueName,string? rawBinding,out InventoryAddress? address)
    {
        address=null;
        if(string.IsNullOrWhiteSpace(locationUniqueName)||
            !MaterialBindingCodec.TryDecode(rawBinding,out var binding)||binding==null)return false;
        try{address=Create(locationUniqueName,binding.MaterialId);return true;}
        catch(ArgumentException){return false;}
        catch(UriFormatException){return false;}
    }

    internal static bool TryParse(InventoryAddress? address,out string locationUniqueName,out string materialId)
    {
        locationUniqueName=string.Empty;materialId=string.Empty;
        if(address==null||address.AdapterId!=AdapterId||
            address.ContainerId==null||address.SlotId==null||
            !address.ContainerId.StartsWith(LocationPrefix,StringComparison.Ordinal)||
            !address.SlotId.StartsWith(DebrisPrefix,StringComparison.Ordinal))return false;
        try
        {
            locationUniqueName=Uri.UnescapeDataString(address.ContainerId[LocationPrefix.Length..]);
            materialId=Uri.UnescapeDataString(address.SlotId[DebrisPrefix.Length..]);
            return Create(locationUniqueName,materialId)==address;
        }
        catch(ArgumentException){return false;}
        catch(UriFormatException){return false;}
    }

    /// <summary>临时地面物品不是已保存库存，任何含此类槽位的快照不得证明日志可清理。</summary>
    internal static bool ContainsTransientSlots(GeneticInventorySnapshot? snapshot)
        =>snapshot==null||snapshot.Slots==null||
            snapshot.Slots.Any(slot=>slot?.Address?.SlotId?.StartsWith(DebrisPrefix,StringComparison.Ordinal)==true&&
                slot.Address.AdapterId==AdapterId);
}
