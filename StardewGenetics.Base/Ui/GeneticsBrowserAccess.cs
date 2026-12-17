using StardewGenetics.Core.Api;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>打开遗传资源浏览器前的可用性状态。</summary>
internal enum GeneticsBrowserAvailability
{
    Ready,
    BaseInitializationFailed,
    BaseNotReady,
    HostUnavailable,
    HostIncompatible,
    UiUnavailable,
    WorldNotReady,
    MenuAlreadyOpen,
    HostNotInitialized,
    QueryUnavailable,
    CatalogUnavailable,
    CatalogNotFrozen,
    QueryFailed
}

/// <summary>遗传资源浏览器打开前检查结果；仅 Ready 状态携带冻结目录快照。</summary>
internal sealed record GeneticsBrowserAccessResult(GeneticsBrowserAvailability Status,string Message,GeneticsCatalog? Catalog)
{
    /// <summary>当前是否允许打开只读浏览器。</summary>
    public bool Ready=>Status==GeneticsBrowserAvailability.Ready&&Catalog!=null;
}

/// <summary>遗传资源浏览器只读打开门禁；不要求存档会话，但要求 Base/UI 生命周期与冻结目录就绪。</summary>
internal static class GeneticsBrowserAccess
{
    /// <summary>校验 UI 初始化、游戏界面生命周期、Host 初始化及冻结目录；不写任何游戏或遗传状态。</summary>
    internal static GeneticsBrowserAccessResult EvaluateOpen(
        IGeneticsHostApi? hostApi,
        bool initializationFailed,
        bool runtimeReady,
        bool uiInitialized,
        bool worldReady,
        bool menuAlreadyOpen)
    {
        if(initializationFailed)
            return new(GeneticsBrowserAvailability.BaseInitializationFailed,
                "Base initialization failed; the genetics browser is disabled.",null);
        if(!runtimeReady)
            return new(GeneticsBrowserAvailability.BaseNotReady,
                "Base runtime initialization is not complete.",null);
        if(hostApi==null)
            return new(GeneticsBrowserAvailability.HostUnavailable,
                $"Host API '{BaseHostApiContract.HostModId}' is unavailable.",null);
        if(!uiInitialized)
            return new(GeneticsBrowserAvailability.UiUnavailable,
                "StardewUI Continued UI is not initialized; the genetics browser is unavailable.",null);
        if(!worldReady)
            return new(GeneticsBrowserAvailability.WorldNotReady,
                "Open the genetics browser after a save has been loaded.",null);
        if(menuAlreadyOpen)
            return new(GeneticsBrowserAvailability.MenuAlreadyOpen,
                "Another menu is already open.",null);
        var check=BaseHostApiContract.Evaluate(hostApi);
        if(!check.Success||check.Status==null)
            return new(GeneticsBrowserAvailability.HostIncompatible,check.Message,null);
        if(!check.Status.IsInitialized)
            return new(GeneticsBrowserAvailability.HostNotInitialized,
                "Host startup registration has not completed; genetics resources are not frozen yet.",null);
        try
        {
            var query=hostApi.GetQuery();
            if(query==null)
                return new(GeneticsBrowserAvailability.QueryUnavailable,
                    "Host query interface is not available yet.",null);
            var catalog=query.GetCatalog();
            if(catalog==null)
                return new(GeneticsBrowserAvailability.CatalogUnavailable,
                    "Host query returned no catalog snapshot.",null);
            if(!catalog.RulesFrozen||string.IsNullOrWhiteSpace(catalog.EffectiveRuleFingerprint))
                return new(GeneticsBrowserAvailability.CatalogNotFrozen,
                    "Genetic resources are not frozen with an effective rule fingerprint yet.",null);
            return new(GeneticsBrowserAvailability.Ready,"Frozen genetics catalog is ready.",catalog);
        }
        catch(Exception ex)
        {
            return new(GeneticsBrowserAvailability.QueryFailed,
                $"Reading the frozen genetics catalog failed: {ex.GetType().Name}: {ex.Message}",null);
        }
    }
}
