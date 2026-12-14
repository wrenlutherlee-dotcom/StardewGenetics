using StardewModdingAPI;
using StardewGenetics.Core.Content;

namespace StardewGenetics.Host;

/// <summary>读取 SMAPI 已发现的本宿主内容包，核心负责声明验证。</summary>
internal static class SmapiContentDiscovery
{
    internal static IReadOnlyList<ContentPackSource> Read(IModHelper helper)
    {
        var sources=new List<ContentPackSource>();
        foreach(var pack in helper.ContentPacks.GetOwned().OrderBy(p=>p.Manifest.UniqueID,StringComparer.Ordinal))
        {
            var path=Path.Combine(pack.DirectoryPath,"genetics.json");
            if(!File.Exists(path))throw new InvalidDataException($"Missing genetics.json: {pack.Manifest.UniqueID}");
            sources.Add(new(pack.Manifest.UniqueID,File.ReadAllText(path)));
        }
        return sources.AsReadOnly();
    }
}
