using StardewModdingAPI;
using StardewGenetics.Core.Content;

namespace StardewGenetics.Host;

/// <summary>读取 Host 自有 SMAPI 内容包与 SMAPI 内容管线中的最终遗传内容资产，核心负责声明验证。</summary>
internal static class SmapiContentDiscovery
{
    internal static IReadOnlyList<ContentPackSource> Read(IModHelper helper,IMonitor monitor)
    {
        var sources=new List<ContentPackSource>();
        var owned=helper.ContentPacks.GetOwned()
            .OrderBy(p=>p.Manifest.UniqueID,StringComparer.Ordinal).ToArray();
        foreach(var pack in owned)
        {
            var path=Path.Combine(pack.DirectoryPath,"genetics.json");
            if(!File.Exists(path))throw new InvalidDataException($"Missing genetics.json: {pack.Manifest.UniqueID}");
            sources.Add(new(pack.Manifest.UniqueID,File.ReadAllText(path)));
        }
        var final=helper.GameContent.Load<Dictionary<string,GeneticContentPack>>(GeneticsContentAsset.Name);
        var finalSources=GeneticContentAssetMapping.ToSources(final,helper.ModRegistry.IsLoaded);
        if(finalSources.Count==0)
            monitor.Log($"Final genetic content asset '{GeneticsContentAsset.Name}' has no content packs.",LogLevel.Trace);
        else
            monitor.Log(
                $"Final genetic content asset '{GeneticsContentAsset.Name}' provided {finalSources.Count} content pack(s): {string.Join(", ",finalSources.Select(source=>source.OwnerId))}.",
                LogLevel.Info);
        sources.AddRange(finalSources);
        return sources.AsReadOnly();
    }
}
