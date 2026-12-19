using StardewModdingAPI;
using StardewValley;
using StardewValley.TokenizableStrings;

namespace StardewGenetics.Base;

/// <summary>
/// 向游戏 TokenParser 注册 Base 的延迟本地化标记；标记在物品或配方显示名真正被消费时
/// 才通过 SMAPI 当前语言解析，因此不依赖资产编辑或启动时机的语言状态。
/// </summary>
internal static class LocalizedGameText
{
    private static bool registered;

    /// <summary>仅注册一次标记解析器；注册冲突只记录跟踪日志，不阻断模组初始化。</summary>
    internal static void RegisterOnce(IModHelper helper,IMonitor monitor)
    {
        if(registered)return;
        registered=true;
        try
        {
            TokenParser.RegisterParser(LocalizedRecipeText.TokenName,
                (string[] query,out string replacement,Random random,Farmer player)=>
                {
                    return LocalizedRecipeText.TryResolve(query,key=>
                    {
                        try
                        {
                            if(!helper.Translation.ContainsKey(key))return null;
                            string value=helper.Translation.Get(key).UsePlaceholder(false).ToString();
                            return string.IsNullOrWhiteSpace(value)?null:value;
                        }
                        catch(Exception)
                        {
                            return null;
                        }
                    },out replacement);
                });
        }
        catch(ArgumentException ex)
        {
            monitor.Log(
                $"Base localized text token '{LocalizedRecipeText.TokenName}' could not be registered; stable fallbacks remain active: {ex.Message}",
                LogLevel.Trace);
        }
        catch(Exception ex)
        {
            monitor.Log(
                $"Base localized text token registration failed; stable fallbacks remain active: {ex.GetType().Name}: {ex.Message}",
                LogLevel.Warn);
        }
    }
}
