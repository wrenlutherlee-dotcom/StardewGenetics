using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>验证新植株绑定只能引用候选核心中已登记的活跃单体材料。</summary>
internal static class HostCropBindingGuard
{
    internal static bool TryPrepareNewBinding(string? existingRaw,string saveId,string materialId,
        string speciesId,Func<string,TrackedMaterial?> find,out string encoded)
    {
        encoded=string.Empty;
        if(existingRaw!=null||string.IsNullOrWhiteSpace(saveId)||
            string.IsNullOrWhiteSpace(materialId)||string.IsNullOrWhiteSpace(speciesId)||find==null)
            return false;
        var material=find(materialId);
        if(material==null||material.Record.MaterialId!=materialId||
            material.State!="core.active"||material.Quantity!=1||
            material.Record.Material.Kind!=GeneticMaterialKind.Individual||
            material.Record.Material.Identity.SpeciesId!=speciesId)return false;
        try
        {
            encoded=MaterialBindingCodec.Encode(new(1,saveId,materialId));
            return MaterialBindingCodec.Resolve(encoded,saveId,1,find,speciesId,
                GeneticMaterialKind.Individual).Status==MaterialBindingStatus.Resolved;
        }
        catch(ArgumentException){encoded=string.Empty;return false;}
    }

    /// <summary>仅当当前 ModData 等于原始快照加本次新绑定时，才允许撤销。</summary>
    internal static bool MatchesNewBinding(IReadOnlyDictionary<string,string> original,
        IReadOnlyDictionary<string,string> current,string key,string encoded)
    {
        if(original==null||current==null||string.IsNullOrWhiteSpace(key)||
            string.IsNullOrWhiteSpace(encoded)||original.ContainsKey(key)||
            current.Count!=original.Count+1||!current.TryGetValue(key,out var actual)||actual!=encoded)
            return false;
        return original.All(pair=>current.TryGetValue(pair.Key,out var value)&&value==pair.Value);
    }

    internal static bool MatchesOriginal(IReadOnlyDictionary<string,string> original,
        IReadOnlyDictionary<string,string> current)
        =>original!=null&&current!=null&&original.Count==current.Count&&
            original.All(pair=>current.TryGetValue(pair.Key,out var value)&&value==pair.Value);

    internal static IReadOnlyDictionary<string,string> AddBinding(
        IReadOnlyDictionary<string,string> original,string key,string encoded)
    {
        var result=original.ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal);
        result.Add(key,encoded);
        return result;
    }
}
