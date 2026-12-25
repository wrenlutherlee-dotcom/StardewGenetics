using System.Security.Cryptography;
using System.Text.Json;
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

/// <summary>
/// 只在一次主线程同步种植操作内复用作物指纹。每次仍重新观察全部参与指纹的字段，
/// 逐项完全相同时复用旧 SHA；位置、对象身份、种子、任意 modData 变化均重算。不跨事务持有游戏对象。
/// </summary>
internal sealed class HostCropFingerprintCache
{
    private sealed record Entry(string Location,int X,int Y,string SeedId,string[][] ModData,string Value);
    private readonly Dictionary<object,Entry> entries=new(ReferenceEqualityComparer.Instance);

    internal void Clear()=>entries.Clear();

    internal static string Compute(string location,int x,int y,string seedId,IEnumerable<string[]> modData)
        =>ComputeOrdered(location,x,y,seedId,modData.OrderBy(pair=>pair[0],StringComparer.Ordinal).ToArray());

    private static string ComputeOrdered(string location,int x,int y,string seedId,string[][] modData)
    {
        // 保持旧 SmapiCropInventoryScanner 的 JSON 字段名、顺序、排序及 SHA-256 格式完全一致。
        var payload=JsonSerializer.SerializeToUtf8Bytes(new {
            Location=location,TileX=x,TileY=y,SeedId=seedId,ModData=modData
        });
        return Convert.ToHexString(SHA256.HashData(payload));
    }

    internal string Read(object crop,string location,int x,int y,string seedId,
        IEnumerable<string[]> modData,out bool cacheHit)
    {
        var ordered=modData.OrderBy(pair=>pair[0],StringComparer.Ordinal).ToArray();
        if(entries.TryGetValue(crop,out var previous)&&previous.Location==location&&previous.X==x&&
            previous.Y==y&&previous.SeedId==seedId&&previous.ModData.Length==ordered.Length)
        {
            bool equal=true;
            for(int i=0;i<ordered.Length;i++)
                if(!previous.ModData[i].SequenceEqual(ordered[i],StringComparer.Ordinal))
                {equal=false;break;}
            if(equal){cacheHit=true;return previous.Value;}
        }
        cacheHit=false;
        string value=ComputeOrdered(location,x,y,seedId,ordered);
        // 独立副本，防止调用者随后原地修改数组让缓存把变化误作命中。
        entries[crop]=new(location,x,y,seedId,ordered.Select(pair=>pair.ToArray()).ToArray(),value);
        return value;
    }
}
