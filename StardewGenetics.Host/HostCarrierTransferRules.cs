using System.Globalization;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>
/// B6.3-E 主机背包/普通箱载体批次转移边界：仅允许当前主机玩家背包（含游标）
/// 与合法普通箱（非迷你/主出货箱、冰箱、共享、机器、商店或第三方容器）。
/// 普通遗传材料路径不受此边界影响。
/// </summary>
internal static class HostCarrierTransferRules
{
    internal static bool IsAllowedAddress(InventoryAddress? address,string? mainPlayerContainerId)
    {
        if(address==null||address.AdapterId!="stardew.inventory"||
            string.IsNullOrWhiteSpace(address.SlotId))return false;
        if(!string.IsNullOrWhiteSpace(mainPlayerContainerId)&&
            address.ContainerId==mainPlayerContainerId)
        {
            if(address.SlotId=="cursor")return true;
            return int.TryParse(address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out int slot)&&
                slot>=0&&slot.ToString(CultureInfo.InvariantCulture)==address.SlotId;
        }
        return HostInventoryAddressEvidence.TryChestSlot(address,out _,out _,out _,out _)&&
            address.ContainerId.StartsWith("chest:",StringComparison.Ordinal);
    }

    internal static bool IsOrdinaryChestAddress(InventoryAddress? address)=>
        HostInventoryAddressEvidence.TryChestSlot(address,out _,out _,out _,out _);

    internal static bool ValidateTransfer(InventoryAddress? source,InventoryAddress? target,
        string? mainPlayerContainerId,bool sourceCarrier,bool targetCarrier)
    {
        if(!sourceCarrier&&!targetCarrier)return true;
        return IsAllowedAddress(source,mainPlayerContainerId)&&IsAllowedAddress(target,mainPlayerContainerId);
    }
}
