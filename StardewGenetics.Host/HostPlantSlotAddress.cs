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

    /// <summary>按地图唯一名称和瓦片坐标生成规范地址。</summary>
    internal static InventoryAddress Create(string locationUniqueName,int tileX,int tileY)
    {
        if(string.IsNullOrWhiteSpace(locationUniqueName)||tileX<0||tileY<0)
            throw new ArgumentException("Invalid crop slot identity.");
        return new(AdapterId,LocationPrefix+Uri.EscapeDataString(locationUniqueName),
            CropPrefix+tileX.ToString(CultureInfo.InvariantCulture)+","+
            tileY.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>仅接受由 Create 生成的规范地址，拒绝别名及非规范坐标。</summary>
    internal static bool TryParse(InventoryAddress? address,out string locationUniqueName,
        out int tileX,out int tileY)
    {
        locationUniqueName=string.Empty;tileX=0;tileY=0;
        if(address==null||address.AdapterId!=AdapterId||
            !address.ContainerId.StartsWith(LocationPrefix,StringComparison.Ordinal)||
            !address.SlotId.StartsWith(CropPrefix,StringComparison.Ordinal))return false;
        try{locationUniqueName=Uri.UnescapeDataString(address.ContainerId[LocationPrefix.Length..]);}
        catch{return false;}
        var coordinates=address.SlotId[CropPrefix.Length..].Split(',');
        if(string.IsNullOrWhiteSpace(locationUniqueName)||coordinates.Length!=2||
            !int.TryParse(coordinates[0],NumberStyles.None,CultureInfo.InvariantCulture,out tileX)||
            !int.TryParse(coordinates[1],NumberStyles.None,CultureInfo.InvariantCulture,out tileY)||
            tileX<0||tileY<0)return false;
        try{return Create(locationUniqueName,tileX,tileY)==address;}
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
