using StardewGenetics.Host;
using StardewModdingAPI;
using StardewModdingAPI.Utilities;
using StardewUI.Framework;
using StardewValley;

namespace StardewGenetics.Base;

/// <summary>遗传资源浏览器打开结果；包含诊断状态与查询到的物种数量。</summary>
internal sealed record GeneticsBrowserOpenResult(GeneticsBrowserAvailability Status,string Message,int SpeciesCount,string? RuleFingerprint)
{
    /// <summary>界面是否成功创建并显示。</summary>
    public bool Success=>Status==GeneticsBrowserAvailability.Ready;
}

/// <summary>
/// StardewUI Continued 菜单适配：获取正式 API、注册视图、创建菜单并在关闭/返回标题时释放状态。
/// 实际使用的 API 能力为 IViewEngine.RegisterViews/PreloadAssets/CreateMenuControllerFromAsset
/// 以及 IMenuController.EnableCloseButton/Closed/Close/Dispose/Menu；菜单控制器按 SMAPI 屏幕隔离。
/// </summary>
internal sealed class GeneticsBrowserUi
{
    /// <summary>StardewUI Continued 的正式 SMAPI Mod ID（与原版 StardewUI 共用，需同时校验版本）。</summary>
    internal const string StardewUiModId="focustense.StardewUI";
    /// <summary>StardewUI Continued 最低兼容版本要求（用于区分共用 Mod ID 的原版 StardewUI）。</summary>
    internal const string StardewUiMinimumVersion="0.6.4-unofficial-mushymato.1";
    /// <summary>StardewUI 视图资产前缀。</summary>
    internal const string ViewAssetPrefix="Mods/StardewGenetics.Base/Views";
    /// <summary>遗传资源浏览器视图资产名。</summary>
    internal const string ViewAssetName=ViewAssetPrefix+"/GeneticsBrowser";
    /// <summary>模组内相对视图目录。</summary>
    internal const string ViewDirectory="assets/views";

    private sealed class ScreenState
    {
        internal IMenuController? Controller;
    }

    private readonly IMonitor monitor;
    private readonly PerScreen<ScreenState?> screens=new();
    private IViewEngine? viewEngine;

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
                    $"Base UI initialization failed: StardewUI Continued API '{StardewUiModId}' is unavailable ({DescribeLoadedStardewUi(helper)}). "+
                    $"The genetics browser requires StardewUI Continued (Nexus Mods 43861, minimum version {StardewUiMinimumVersion}); "+
                    "original StardewUI shares the same Mod ID but is not a supported substitute. Install a compatible StardewUI Continued version and restart the game.",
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
            monitor.Log(
                $"Base UI initialization failed while acquiring StardewUI Continued API '{StardewUiModId}' ({DescribeLoadedStardewUi(helper)}): {ex.GetType().Name}: {ex.Message}",
                LogLevel.Error);
            return false;
        }
    }

    private static string DescribeLoadedStardewUi(IModHelper helper)
    {
        try
        {
            var info=helper.ModRegistry.Get(StardewUiModId);
            if(info==null)return $"no mod with ID '{StardewUiModId}' is loaded";
            var name=info.Manifest.Name;
            var version=info.Manifest.Version?.ToString()??"<unknown>";
            return $"loaded mod '{name}' version {version}";
        }
        catch(Exception ex)
        {
            return $"loaded mod metadata unavailable: {ex.GetType().Name}: {ex.Message}";
        }
    }

    private ScreenState CurrentScreen()=>screens.Value??=new ScreenState();

    /// <summary>校验打开门禁后从冻结目录创建只读浏览器菜单；失败时返回明确状态且不修改游戏或遗传状态。</summary>
    internal GeneticsBrowserOpenResult Open(
        IGeneticsHostApi? hostApi,
        bool initializationFailed,
        bool runtimeReady,
        GeneticsBrowserText text)
    {
        var screen=CurrentScreen();
        var menuAlreadyOpen=screen.Controller!=null||Game1.activeClickableMenu!=null;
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
            created.Closed+=()=>OnControllerClosed(screen,created);
            screen.Controller=created;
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
            if(ReferenceEquals(screen.Controller,controller))screen.Controller=null;
            return new(GeneticsBrowserAvailability.UiUnavailable,
                $"Opening the genetics browser menu failed: {ex.GetType().Name}: {ex.Message}",0,null);
        }
    }

    /// <summary>返回标题或关闭浏览器时释放当前屏幕的菜单控制器，避免跨屏幕关闭或释放其他屏幕的菜单。</summary>
    internal void CloseActiveMenu()
    {
        var screen=screens.Value;
        var controller=screen?.Controller;
        if(controller==null)return;
        try
        {
            controller.Close();
        }
        catch(Exception ex)
        {
            monitor.Log($"Base genetics browser close failed: {ex}",LogLevel.Warn);
        }
        if(screen!=null&&ReferenceEquals(screen.Controller,controller))
        {
            screen.Controller=null;
            try{controller.Dispose();}
            catch(Exception ex){monitor.Log($"Base genetics browser cleanup failed: {ex}",LogLevel.Warn);}
        }
    }

    private void OnControllerClosed(ScreenState screen,IMenuController controller)
    {
        if(!ReferenceEquals(screen.Controller,controller))return;
        screen.Controller=null;
        try{controller.Dispose();}
        catch(Exception ex){monitor.Log($"Base genetics browser cleanup failed: {ex}",LogLevel.Warn);}
    }
}
