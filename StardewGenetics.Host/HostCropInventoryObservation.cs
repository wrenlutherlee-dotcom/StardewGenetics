using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>将已定位的田间作物转换为统一库存观察；不创建或修复遗传绑定。</summary>
internal static class HostCropInventoryObservation
{
    internal static ObservedInventorySlot Create(string locationUniqueName,int tileX,int tileY,
        string seedObjectId,string? binding,string physicalFingerprint,SpeciesBindings bindings)
    {
        if(string.IsNullOrWhiteSpace(seedObjectId)||string.IsNullOrWhiteSpace(physicalFingerprint)||
            bindings==null)
            throw new ArgumentException("Invalid crop observation evidence.");

        var mapping=bindings.Find("stardew",seedObjectId,MaterialRoles.Plant);
        string? speciesId=mapping?.CarrierDefinitionId==null?mapping?.SpeciesId:null;
        return HostPlantSlotAddress.Observe(
            HostPlantSlotAddress.Create(locationUniqueName,tileX,tileY),
            binding??string.Empty,speciesId??string.Empty,physicalFingerprint);
    }
}