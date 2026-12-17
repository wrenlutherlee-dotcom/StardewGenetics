using System.Globalization;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>为地图中的单株作物生成稳定、无歧义的联合库存地址。</summary>
internal static class HostPlantSlotAddress
{
    private const string AdapterId="stardew.inventory";
    private const string LocationPrefix="location:";
    private const string CropPrefix="crop:";
    private const string PotCropPrefix="pot-crop:";

    /// <summary>按地图唯一名称和瓦片坐标生成规范地址。</summary>
    internal static InventoryAddress Create(string locationUniqueName,int tileX,int tileY)
        =>CreateCore(locationUniqueName,tileX,tileY,CropPrefix);

    /// <summary>按地图对象层及瓦片坐标生成花盆作物的独立规范地址。</summary>
    internal static InventoryAddress CreatePot(string locationUniqueName,int tileX,int tileY)
        =>CreateCore(locationUniqueName,tileX,tileY,PotCropPrefix);

    private static InventoryAddress CreateCore(string locationUniqueName,int tileX,int tileY,string prefix)
    {
        if(string.IsNullOrWhiteSpace(locationUniqueName)||tileX<0||tileY<0)
            throw new ArgumentException("Invalid crop slot identity.");
        return new(AdapterId,LocationPrefix+Uri.EscapeDataString(locationUniqueName),
            prefix+tileX.ToString(CultureInfo.InvariantCulture)+","+
            tileY.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>仅接受由 Create 生成的规范地址，拒绝别名及非规范坐标。</summary>
    internal static bool TryParse(InventoryAddress? address,out string locationUniqueName,
        out int tileX,out int tileY)
        =>TryParse(address,out locationUniqueName,out tileX,out tileY,out _);

    /// <summary>区分普通田间植株与花盆作物地址。</summary>
    internal static bool TryParse(InventoryAddress? address,out string locationUniqueName,
        out int tileX,out int tileY,out bool pot)
    {
        locationUniqueName=string.Empty;tileX=0;tileY=0;pot=false;
        if(address==null||address.AdapterId!=AdapterId||
            !address.ContainerId.StartsWith(LocationPrefix,StringComparison.Ordinal)||
            !(address.SlotId.StartsWith(CropPrefix,StringComparison.Ordinal)||
              address.SlotId.StartsWith(PotCropPrefix,StringComparison.Ordinal)))return false;
        pot=address.SlotId.StartsWith(PotCropPrefix,StringComparison.Ordinal);
        string prefix=pot?PotCropPrefix:CropPrefix;
        try{locationUniqueName=Uri.UnescapeDataString(address.ContainerId[LocationPrefix.Length..]);}
        catch{return false;}
        var coordinates=address.SlotId[prefix.Length..].Split(',');
        if(string.IsNullOrWhiteSpace(locationUniqueName)||coordinates.Length!=2||
            !int.TryParse(coordinates[0],NumberStyles.None,CultureInfo.InvariantCulture,out tileX)||
            !int.TryParse(coordinates[1],NumberStyles.None,CultureInfo.InvariantCulture,out tileY)||
            tileX<0||tileY<0)return false;
        try{return CreateCore(locationUniqueName,tileX,tileY,prefix)==address;}
        catch{return false;}
    }

    /// <summary>将已绑定植株转换为库存扫描观察；空植株槽不应伪装成材料。</summary>
    internal static ObservedInventorySlot Observe(InventoryAddress address,string binding,
        string speciesId,string physicalFingerprint)
    {
        if(!TryParse(address,out _,out _,out _)||string.IsNullOrWhiteSpace(binding)||
            string.IsNullOrWhiteSpace(speciesId)||string.IsNullOrWhiteSpace(physicalFingerprint))
            throw new ArgumentException("Invalid bound crop observation.");
        return new(address,binding,1,speciesId,GeneticMaterialKind.Individual,
            physicalFingerprint,RequireSpeciesMapping:true);
    }
}
