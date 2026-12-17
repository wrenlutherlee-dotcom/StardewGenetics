using StardewModdingAPI;

namespace StardewGenetics.Base;

/// <summary>Base 育种配置运行时加载：优先最终游戏资产以支持 Content Patcher，再回退官方 JSON 文件。</summary>
internal static class BaseBreedingConfigRuntime
{
    internal static BreedingContentPack LoadFinal(IModHelper helper,string modDirectory,IMonitor? monitor=null)
    {
        try
        {
            var asset=helper.GameContent.Load<Dictionary<string,BreedingContentPack>>(
                BaseOfficialContent.BreedingContentAssetName);
            if(asset!=null&&asset.TryGetValue(BaseOfficialContent.BreedingContentKey,out var pack)&&
                pack!=null&&pack.Valid())return pack.Clone();
            monitor?.Log("Base breeding content asset is missing or invalid; falling back to the official file.",
                LogLevel.Warn);
        }
        catch(Exception ex)
        {
            monitor?.Log($"Base breeding content asset could not be loaded ({ex.GetType().Name}); falling back to the official file.",
                LogLevel.Warn);
        }
        try
        {
            return BaseBreedingConfig.LoadAsset(modDirectory)[BaseOfficialContent.OwnerId];
        }
        catch(Exception ex)
        {
            monitor?.Log($"Base breeding content file could not be loaded ({ex.GetType().Name}); defaults used.",
                LogLevel.Warn);
            return BaseBreedingConfig.Default();
        }
    }
}
