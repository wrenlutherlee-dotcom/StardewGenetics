using StardewGenetics.Host;
using StardewModdingAPI;
using StardewUI.Framework;
using StardewValley;

namespace StardewGenetics.Base;

/// <summary>遗传资源浏览器打开结果；包含诊断状态与查询到的物种数量。</summary>
internal sealed record GeneticsBrowserOpenResult(GeneticsBrowserAvailability Status,string Message,int SpeciesCount,string? RuleFingerprint)
{
    /// <summary>界面是否成功创建并显示。</summary>
    public bool Success=>Status==GeneticsBrowserAvailability.Ready;
}

/// <summary>StardewUI Continued 菜单适配：获取正式 API、注册视图、创建菜单并在关闭/返回标题时释放状态。</summary>
internal sealed class GeneticsBrowserUi
{
    /// <summary>StardewUI Continued 的正式 SMAPI Mod ID（与原版 StardewUI 共用，需同时校验版本）。</summary>
    internal const string StardewUiModId="focustense.StardewUI";
    /// <summary>StardewUI 视图资产前缀。</summary>
    internal const string ViewAssetPrefix="Mods/StardewGenetics.Base/Views";
    /// <summary>遗传资源浏览器视图资产名。</summary>
    internal const string ViewAssetName=ViewAssetPrefix+"/GeneticsBrowser";
    /// <summary>模组内相对视图目录。</summary>
    internal const string ViewDirectory="assets/views";

    private readonly IMonitor monitor;
    private IViewEngine? viewEngine;
    private IMenuController? activeController;

    /// <summary>创建浏览器 UI 适配器。</summary>
    internal GeneticsBrowserUi(IMonitor monitor)=>this.monitor=monitor;

    /// <summary>正式 UI API 是否已成功获取并完成视图注册。</summary>
    internal bool IsReady=>viewEngine!=null;

    /// <summary>在 GameLaunched 获取 StardewUI Continued API 并注册视图目录；失败时记录诊断并返回 false。</summary>
    internal bool Initialize(IModHelper helper)
    {
        if(viewEngine!=null)return true;
        try
        {
            var api=helper.ModRegistry.GetApi<IViewEngine>(StardewUiModId);
            if(api==null)
            {
                monitor.Log(
                    $"Base UI initialization failed: StardewUI Continued API '{StardewUiModId}' is unavailable. Install StardewUI Continued (Nexus Mods 43861, minimum version 0.6.4-unofficial-mushymato.1) and restart the game.",
                    LogLevel.Error);
                return false;
            }
            api.RegisterViews(ViewAssetPrefix,ViewDirectory);
            api.PreloadAssets();
            viewEngine=api;
            monitor.Log(
                $"StardewUI Continued API acquired; view prefix '{ViewAssetPrefix}' registered from '{ViewDirectory}'.",
                LogLevel.Info);
            return true;
        }
        catch(Exception ex)
        {
            viewEngine=null;
            monitor.Log($"Base UI initialization failed while acquiring StardewUI Continued API: {ex}",LogLevel.Error);
            return false;
        }
    }

    /// <summary>校验打开门禁后从冻结目录创建只读浏览器菜单；失败时返回明确状态且不修改游戏或遗传状态。</summary>
    internal GeneticsBrowserOpenResult Open(
        IGeneticsHostApi? hostApi,
        bool initializationFailed,
        bool runtimeReady,
        GeneticsBrowserText text)
    {
        var menuAlreadyOpen=activeController!=null||Game1.activeClickableMenu!=null;
        var access=GeneticsBrowserAccess.EvaluateOpen(
            hostApi,initializationFailed,runtimeReady,IsReady,Context.IsWorldReady,menuAlreadyOpen);
        if(!access.Ready)
            return new(access.Status,access.Message,0,null);
        GeneticsBrowserViewModel viewModel;
        try
        {
            viewModel=GeneticsBrowserViewModel.FromCatalog(access.Catalog!,text);
        }
        catch(Exception ex)
        {
            return new(GeneticsBrowserAvailability.QueryFailed,
                $"Building the genetics browser view model failed: {ex.GetType().Name}: {ex.Message}",0,null);
        }
        IMenuController? controller=null;
        try
        {
            controller=viewEngine!.CreateMenuControllerFromAsset(ViewAssetName,viewModel);
            controller.EnableCloseButton();
            var created=controller;
            created.Closed+=()=>OnControllerClosed(created);
            activeController=created;
            Game1.activeClickableMenu=created.Menu;
            return new(GeneticsBrowserAvailability.Ready,
                "Genetics browser menu created.",viewModel.Species.Count,viewModel.RuleFingerprint);
        }
        catch(Exception ex)
        {
            if(controller!=null)
            {
                try{controller.Dispose();}
                catch(Exception disposeEx){monitor.Log($"Base genetics browser cleanup failed: {disposeEx}",LogLevel.Warn);}
            }
            if(ReferenceEquals(activeController,controller))activeController=null;
            return new(GeneticsBrowserAvailability.UiUnavailable,
                $"Opening the genetics browser menu failed: {ex.GetType().Name}: {ex.Message}",0,null);
        }
    }

    /// <summary>返回标题或关闭浏览器时释放当前菜单控制器，避免保留失效菜单。</summary>
    internal void CloseActiveMenu()
    {
        var controller=activeController;
        if(controller==null)return;
        try
        {
            controller.Close();
        }
        catch(Exception ex)
        {
            monitor.Log($"Base genetics browser close failed: {ex}",LogLevel.Warn);
        }
        if(ReferenceEquals(activeController,controller))
        {
            activeController=null;
            try{controller.Dispose();}
            catch(Exception ex){monitor.Log($"Base genetics browser cleanup failed: {ex}",LogLevel.Warn);}
        }
    }

    private void OnControllerClosed(IMenuController controller)
    {
        if(!ReferenceEquals(activeController,controller))return;
        activeController=null;
        try{controller.Dispose();}
        catch(Exception ex){monitor.Log($"Base genetics browser cleanup failed: {ex}",LogLevel.Warn);}
    }
}
