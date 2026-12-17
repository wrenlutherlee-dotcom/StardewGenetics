using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Content;

namespace StardewGenetics.Host;

/// <summary>将 SMAPI 最终遗传内容资产转换为现有 ContentPackSource，不建立第二套遗传资源模型。</summary>
internal static class GeneticContentAssetMapping
{
    private static readonly JsonSerializerOptions Options=new()
    {
        PropertyNameCaseInsensitive=true,
        Converters={new JsonStringEnumConverter(null,false)}
    };

    /// <summary>
    /// 按所有者 ID 排序转换最终资产条目；键必须与已安装模组或内容包对应，
    /// 条目内容仍由现有 <see cref="ContentPackLoader"/> 统一解析、校验与注册。
    /// </summary>
    internal static IReadOnlyList<ContentPackSource> ToSources(
        IReadOnlyDictionary<string,GeneticContentPack>? packs,Func<string,bool>? isInstalledOwner=null)
    {
        if(packs==null||packs.Count==0)return Array.Empty<ContentPackSource>();
        var sources=new List<ContentPackSource>(packs.Count);
        foreach(var pair in packs.OrderBy(p=>p.Key,StringComparer.Ordinal))
        {
            if(string.IsNullOrWhiteSpace(pair.Key))
                throw new InvalidDataException("Genetic content asset contains an empty owner key.");
            if(isInstalledOwner!=null&&!isInstalledOwner(pair.Key))
                throw new InvalidDataException(
                    $"Genetic content asset owner '{pair.Key}' is not an installed mod or content pack.");
            var json=pair.Value==null?"null":JsonSerializer.Serialize(pair.Value,Options);
            sources.Add(new ContentPackSource(pair.Key,json));
        }
        return sources.AsReadOnly();
    }
}
