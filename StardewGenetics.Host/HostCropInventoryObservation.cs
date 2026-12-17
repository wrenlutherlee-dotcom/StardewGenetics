using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>将已定位的田间作物转换为统一库存观察；不创建或修复遗传绑定。</summary>
internal static class HostCropInventoryObservation
{
    internal static ObservedInventorySlot Create(string locationUniqueName,int tileX,int tileY,
        string seedObjectId,string? binding,string physicalFingerprint,SpeciesBindings bindings,
        bool pot=false)
    {
        if(string.IsNullOrWhiteSpace(locationUniqueName)||tileX<0||tileY<0||
            string.IsNullOrWhiteSpace(seedObjectId)||string.IsNullOrWhiteSpace(physicalFingerprint)||
            bindings==null)
            throw new ArgumentException("Invalid crop observation evidence.");

        var address=pot
            ?HostPlantSlotAddress.CreatePot(locationUniqueName,tileX,tileY)
            :HostPlantSlotAddress.Create(locationUniqueName,tileX,tileY);
        if(!HostPlantSlotAddress.TryParse(address,out _,out _,out _))
            throw new ArgumentException("Invalid crop slot address.");
        var mapping=bindings.Find("stardew",seedObjectId,MaterialRoles.Plant);
        string? speciesId=mapping?.CarrierDefinitionId==null?mapping?.SpeciesId:null;
        return new ObservedInventorySlot(address,binding,1,speciesId,
            GeneticMaterialKind.Individual,physicalFingerprint,RequireSpeciesMapping:true);
    }
}