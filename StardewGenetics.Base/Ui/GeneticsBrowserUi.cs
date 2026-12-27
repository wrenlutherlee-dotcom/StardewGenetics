using Microsoft.Xna.Framework;
using StardewGenetics.Host;
using StardewGenetics.Core.Diagnostics;
using StardewModdingAPI;
using StardewModdingAPI.Utilities;
using StardewUI.Framework;
using StardewValley;
using StardewValley.Menus;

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
    /// <summary>正式遗传图鉴视图资产名。</summary>
    internal const string CodexViewAssetName=ViewAssetPrefix+"/Codex";
    /// <summary>遗传材料详情视图资产名。</summary>
    internal const string MaterialDetailViewAssetName=ViewAssetPrefix+"/MaterialDetail";
    /// <summary>官方种质资源库视图资产名。</summary>
    internal const string GeneBankViewAssetName=ViewAssetPrefix+"/GeneBank";
    /// <summary>正式传统育种工作台视图资产名。</summary>
    internal const string BreedingWorkbenchViewAssetName=ViewAssetPrefix+"/BreedingWorkbench";
    /// <summary>正式基因工程工作台视图资产名。</summary>
    internal const string EngineeringWorkbenchViewAssetName=ViewAssetPrefix+"/EngineeringWorkbench";
    /// <summary>完整配子工程工作台视图资产名。</summary>
    internal const string GameteEngineeringWorkbenchViewAssetName=ViewAssetPrefix+"/GameteEngineeringWorkbench";
    /// <summary>模组内相对视图目录。</summary>
    internal const string ViewDirectory="assets/views";
    /// <summary>关闭按钮相对根视图左上角的偏移：固定在菜单面板右上角内侧，避免与主体界面分离。</summary>
    internal static readonly Vector2 MenuCloseButtonOffset=new(-56f,8f);
    /// <summary>Base 原创像素精灵资产前缀。</summary>
    internal const string SpriteAssetPrefix="Mods/StardewGenetics.Base/Sprites";
    /// <summary>模组内相对精灵目录。</summary>
    internal const string SpriteDirectory="assets/sprites";

    private sealed class ScreenState
    {
        internal IMenuController? Controller;
        internal CodexViewModel? Codex;
        internal MaterialDetailViewModel? Detail;
        internal GeneBankViewModel? GeneBank;
        internal BreedingWorkbenchViewModel? Workbench;
        internal EngineeringWorkbenchViewModel? EngineeringWorkbench;
        internal GameteEngineeringViewModel? GameteWorkbench;
        internal IClickableMenu? ReturnMenu;
        internal bool ReturnMenuDependency;
    }

    private readonly IMonitor monitor;
    private readonly PerScreen<ScreenState?> screens=new();
    private IViewEngine? viewEngine;

    /// <summary>创建浏览器 UI 适配器。</summary>
    internal GeneticsBrowserUi(IMonitor monitor)=>this.monitor=monitor;

    /// <summary>正式 UI API 是否已成功获取并完成视图注册。</summary>
    internal bool IsReady=>viewEngine!=null;

    /// <summary>当前屏幕是否已有打开的图鉴视图；仅用于避免后台无意义刷新。</summary>
    internal bool HasCodexOpen=>screens.Value?.Codex!=null;
    /// <summary>当前屏幕是否已有打开的种质库视图。</summary>
    internal bool HasGeneBankOpen=>screens.Value?.GeneBank!=null;
    /// <summary>当前屏幕是否已有打开的育种工作台视图。</summary>
    internal bool HasBreedingWorkbenchOpen=>screens.Value?.Workbench!=null;
    /// <summary>当前屏幕是否已有打开的基因工程工作台视图。</summary>
    internal bool HasEngineeringWorkbenchOpen=>screens.Value?.EngineeringWorkbench!=null||
        screens.Value?.GameteWorkbench!=null;
    /// <summary>当前屏幕是否存在任一需要遗传状态刷新的界面。</summary>
    internal bool HasAnyGeneticsViewOpen=>HasCodexOpen||HasGeneBankOpen||HasBreedingWorkbenchOpen||
        HasEngineeringWorkbenchOpen;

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
            api.RegisterSprites(SpriteAssetPrefix,SpriteDirectory);
            api.PreloadAssets();
            viewEngine=api;
            monitor.Log(
                $"StardewUI Continued API acquired; view prefix '{ViewAssetPrefix}' registered from '{ViewDirectory}', sprite prefix '{SpriteAssetPrefix}' from '{SpriteDirectory}'.",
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
            ConfigureMenuChrome(controller);
            var created=controller;
            created.Closed+=()=>OnControllerClosed(screen,created);
            screen.Controller=created;
            screen.Codex=null;
            screen.Detail=null;
            screen.GeneBank=null;
            screen.Workbench=null;
            screen.EngineeringWorkbench=null;
            screen.GameteWorkbench=null;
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
        var menu=controller.Menu;
        var returnMenu=screen?.ReturnMenu;
        bool returnDependency=screen?.ReturnMenuDependency==true;
        if(screen!=null)
        {
            screen.ReturnMenu=null;
            screen.ReturnMenuDependency=false;
        }
        try
        {
            controller.Close();
        }
        catch(Exception ex)
        {
            monitor.Log($"Base genetics browser close failed: {ex}",LogLevel.Warn);
        }
        if(ReferenceEquals(Game1.activeClickableMenu,menu))Game1.activeClickableMenu=null;
        if(returnMenu!=null&&returnDependency)
        {
            try{returnMenu.RemoveDependency();}catch(Exception){}
        }
        if(screen!=null&&ReferenceEquals(screen.Controller,controller))
        {
            screen.Controller=null;
            screen.Codex=null;
            screen.Detail=null;
            screen.GeneBank=null;
            screen.Workbench=null;
            ReleaseEngineeringWorkbench(screen);
            try{controller.Dispose();}
            catch(Exception ex){monitor.Log($"Base genetics browser cleanup failed: {ex}",LogLevel.Warn);}
        }
    }

    /// <summary>打开正式玩家遗传图鉴菜单；仅在 UI 就绪、世界可用且当前屏幕无其他菜单时打开。</summary>
    internal (bool Success,string Message) OpenCodex(CodexViewModel viewModel,bool worldReady)
    {
        if(!IsReady)return (false,"StardewUI Continued UI is not initialized.");
        if(!worldReady)return (false,"Open the genetics codex after a save has been loaded.");
        var screen=CurrentScreen();
        if(screen.Controller!=null||Game1.activeClickableMenu!=null)
            return (false,"Another menu is already open.");
        IMenuController? controller=null;
        try
        {
            controller=viewEngine!.CreateMenuControllerFromAsset(CodexViewAssetName,viewModel);
            ConfigureMenuChrome(controller);
            var created=controller;
            created.Closed+=()=>OnControllerClosed(screen,created);
            screen.Controller=created;
            screen.Codex=viewModel;
            screen.Detail=null;
            screen.GeneBank=null;
            screen.Workbench=null;
            screen.EngineeringWorkbench=null;
            screen.GameteWorkbench=null;
            Game1.activeClickableMenu=created.Menu;
            return (true,"Genetics codex menu created.");
        }
        catch(Exception ex)
        {
            DisposeFailedController(controller,screen);
            return (false,$"Opening the genetics codex menu failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>打开遗传材料详情面板；默认仅当前屏幕无其他菜单时打开，可按调用方要求安全替换当前菜单。</summary>
    internal (bool Success,string Message) OpenMaterialDetail(MaterialDetailViewModel viewModel,bool worldReady,
        bool replaceExistingMenu,IClickableMenu? returnMenu=null)
    {
        if(!IsReady)return (false,"StardewUI Continued UI is not initialized.");
        if(!worldReady)return (false,"Open material details after a save has been loaded.");
        var screen=CurrentScreen();
        if(screen.Controller!=null)return (false,"Another genetics menu is already open.");
        IClickableMenu? detached=null;
        if(Game1.activeClickableMenu!=null)
        {
            if(!replaceExistingMenu)return (false,"Another menu is already open.");
            if(returnMenu!=null&&ReferenceEquals(Game1.activeClickableMenu,returnMenu))
            {
                // 背包详情：保留原版背包实例，增加依赖计数避免被 activeClickableMenu setter 释放。
                try{returnMenu.AddDependency();}
                catch(Exception ex)
                {
                    monitor.Log($"Base material detail could not retain the inventory menu: {ex.GetType().Name}",LogLevel.Warn);
                    return (false,"The previous menu could not be retained.");
                }
                detached=returnMenu;
            }
            else
            {
                try{Game1.activeClickableMenu.exitThisMenu(false);}
                catch(Exception ex)
                {
                    monitor.Log($"Base material detail could not close the previous menu: {ex.GetType().Name}",LogLevel.Warn);
                    return (false,"The previous menu could not be closed.");
                }
                if(Game1.activeClickableMenu!=null)
                    return (false,"Another menu is already open.");
            }
        }
        IMenuController? controller=null;
        try
        {
            controller=viewEngine!.CreateMenuControllerFromAsset(MaterialDetailViewAssetName,viewModel);
            ConfigureMenuChrome(controller);
            var created=controller;
            created.Closed+=()=>OnControllerClosed(screen,created);
            screen.Controller=created;
            screen.Detail=viewModel;
            screen.Codex=null;
            screen.GeneBank=null;
            screen.Workbench=null;
            screen.EngineeringWorkbench=null;
            screen.GameteWorkbench=null;
            screen.ReturnMenu=detached;
            screen.ReturnMenuDependency=detached!=null;
            Game1.activeClickableMenu=created.Menu;
            return (true,"Material detail menu created.");
        }
        catch(Exception ex)
        {
            if(detached!=null)
            {
                screen.ReturnMenu=null;
                screen.ReturnMenuDependency=false;
                try{detached.RemoveDependency();}catch(Exception){}
            }
            DisposeFailedController(controller,screen);
            return (false,$"Opening the material detail menu failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>刷新当前屏幕打开的正式图鉴视图模型；不重建菜单控制器。</summary>
    internal void RefreshActiveCodex()
    {
        try
        {
            var view=screens.Value?.Codex;
            if(view==null)return;
            if(!PerformanceDiagnostics.Enabled){view.Refresh();return;}
            long started=PerformanceDiagnostics.Start();
            try{view.Refresh();}
            finally{PerformanceDiagnostics.Stop("base.ui.refresh.codex.ms",started);}
        }
        catch(Exception ex){monitor.Log($"Base genetics codex refresh failed: {ex.GetType().Name}",LogLevel.Warn);}
    }

    /// <summary>打开正式玩家种质资源库菜单；仅在 UI 就绪、世界可用且当前屏幕无其他菜单时打开。</summary>
    internal (bool Success,string Message) OpenGeneBank(GeneBankViewModel viewModel,bool worldReady)
    {
        if(!IsReady)return (false,"StardewUI Continued UI is not initialized.");
        if(!worldReady)return (false,"Open the germplasm bank after a save has been loaded.");
        var screen=CurrentScreen();
        if(screen.Controller!=null||Game1.activeClickableMenu!=null)
            return (false,"Another menu is already open.");
        IMenuController? controller=null;
        try
        {
            controller=viewEngine!.CreateMenuControllerFromAsset(GeneBankViewAssetName,viewModel);
            ConfigureMenuChrome(controller);
            var created=controller;
            created.Closed+=()=>OnControllerClosed(screen,created);
            screen.Controller=created;
            screen.GeneBank=viewModel;
            screen.Codex=null;
            screen.Detail=null;
            screen.Workbench=null;
            screen.EngineeringWorkbench=null;
            screen.GameteWorkbench=null;
            Game1.activeClickableMenu=created.Menu;
            return (true,"Germplasm bank menu created.");
        }
        catch(Exception ex)
        {
            DisposeFailedController(controller,screen);
            return (false,$"Opening the germplasm bank menu failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>刷新当前屏幕打开的种质资源库视图模型；不重建菜单控制器。</summary>
    internal void RefreshActiveGeneBank()
    {
        try
        {
            var view=screens.Value?.GeneBank;
            if(view==null)return;
            if(!PerformanceDiagnostics.Enabled){view.Refresh();return;}
            long started=PerformanceDiagnostics.Start();
            try{view.Refresh();}
            finally{PerformanceDiagnostics.Stop("base.ui.refresh.genebank.ms",started);}
        }
        catch(Exception ex){monitor.Log($"Base germplasm bank refresh failed: {ex.GetType().Name}",LogLevel.Warn);}
    }

    /// <summary>打开正式传统育种工作台菜单；仅在 UI 就绪、世界可用且当前屏幕无其他菜单时打开。</summary>
    internal (bool Success,string Message) OpenBreedingWorkbench(BreedingWorkbenchViewModel viewModel,bool worldReady)
    {
        if(!IsReady)return (false,"StardewUI Continued UI is not initialized.");
        if(!worldReady)return (false,"Open the breeding workbench after a save has been loaded.");
        var screen=CurrentScreen();
        if(screen.Controller!=null||Game1.activeClickableMenu!=null)
            return (false,"Another menu is already open.");
        IMenuController? controller=null;
        try
        {
            controller=viewEngine!.CreateMenuControllerFromAsset(BreedingWorkbenchViewAssetName,viewModel);
            ConfigureMenuChrome(controller);
            var created=controller;
            created.Closed+=()=>OnControllerClosed(screen,created);
            screen.Controller=created;
            screen.Workbench=viewModel;
            screen.Codex=null;
            screen.Detail=null;
            screen.GeneBank=null;
            screen.EngineeringWorkbench=null;
            screen.GameteWorkbench=null;
            Game1.activeClickableMenu=created.Menu;
            return (true,"Breeding workbench menu created.");
        }
        catch(Exception ex)
        {
            DisposeFailedController(controller,screen);
            return (false,$"Opening the breeding workbench menu failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>刷新当前屏幕打开的育种工作台视图模型；不重建菜单控制器。</summary>
    internal void RefreshActiveBreedingWorkbench()
    {
        try
        {
            var view=screens.Value?.Workbench;
            if(view==null)return;
            if(!PerformanceDiagnostics.Enabled){view.Refresh();return;}
            long started=PerformanceDiagnostics.Start();
            try{view.Refresh();}
            finally{PerformanceDiagnostics.Stop("base.ui.refresh.breeding.ms",started);}
        }
        catch(Exception ex){monitor.Log($"Base breeding workbench refresh failed: {ex.GetType().Name}",LogLevel.Warn);}
    }

    /// <summary>按有限样本批次推进当前屏幕育种预测计算。</summary>
    internal void AdvanceBreedingWorkbenchWork()
    {
        try{screens.Value?.Workbench?.AdvancePredictionWork();}
        catch(Exception ex){monitor.Log($"Base breeding prediction step failed: {ex.GetType().Name}",LogLevel.Warn);}
    }

    /// <summary>打开正式基因工程工作台菜单；仅在 UI 就绪、世界可用且当前屏幕无其他菜单时打开。</summary>
    internal (bool Success,string Message) OpenEngineeringWorkbench(EngineeringWorkbenchViewModel viewModel,bool worldReady)
    {
        if(!IsReady)return (false,"StardewUI Continued UI is not initialized.");
        if(!worldReady)return (false,"Open the gene engineering workbench after a save has been loaded.");
        var screen=CurrentScreen();
        if(screen.Controller!=null||Game1.activeClickableMenu!=null)
            return (false,"Another menu is already open.");
        IMenuController? controller=null;
        try
        {
            controller=viewEngine!.CreateMenuControllerFromAsset(EngineeringWorkbenchViewAssetName,viewModel);
            ConfigureMenuChrome(controller);
            var created=controller;
            created.Closed+=()=>OnControllerClosed(screen,created);
            screen.Controller=created;
            screen.EngineeringWorkbench=viewModel;
            screen.Codex=null;
            screen.Detail=null;
            screen.GeneBank=null;
            screen.Workbench=null;
            Game1.activeClickableMenu=created.Menu;
            return (true,"Gene engineering workbench menu created.");
        }
        catch(Exception ex)
        {
            DisposeFailedController(controller,screen);
            return (false,$"Opening the gene engineering workbench menu failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>打开完整配子工程工作台；复用 Lv5 已解锁的基因工程工作台入口与 StardewUI 菜单框架。</summary>
    internal (bool Success,string Message) OpenGameteEngineeringWorkbench(GameteEngineeringViewModel viewModel,bool worldReady)
    {
        if(!IsReady)return (false,"StardewUI Continued UI is not initialized.");
        if(!worldReady)return (false,"Open the gene engineering workbench after a save has been loaded.");
        var screen=CurrentScreen();
        if(screen.Controller!=null||Game1.activeClickableMenu!=null)
            return (false,"Another menu is already open.");
        IMenuController? controller=null;
        try
        {
            controller=viewEngine!.CreateMenuControllerFromAsset(GameteEngineeringWorkbenchViewAssetName,viewModel);
            ConfigureMenuChrome(controller);
            var created=controller;
            created.Closed+=()=>OnControllerClosed(screen,created);
            screen.Controller=created;
            screen.Codex=null;
            screen.Detail=null;
            screen.GeneBank=null;
            screen.Workbench=null;
            ReleaseEngineeringWorkbench(screen);
            screen.GameteWorkbench=viewModel;
            Game1.activeClickableMenu=created.Menu;
            return (true,"Gamete engineering workbench menu created.");
        }
        catch(Exception ex)
        {
            DisposeFailedController(controller,screen);
            return (false,$"Opening the gamete engineering workbench menu failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    /// <summary>刷新当前屏幕打开的基因工程工作台视图模型；不重建菜单控制器。</summary>
    internal void RefreshActiveEngineeringWorkbench()
    {
        try
        {
            var view=screens.Value?.EngineeringWorkbench;
            if(view!=null)
            {
                if(!PerformanceDiagnostics.Enabled)view.Refresh();
                else
                {
                    long started=PerformanceDiagnostics.Start();
                    try{view.Refresh();}
                    finally{PerformanceDiagnostics.Stop("base.ui.refresh.engineering.ms",started);}
                }
            }
            var gamete=screens.Value?.GameteWorkbench;
            if(gamete!=null)
            {
                if(!PerformanceDiagnostics.Enabled)gamete.Refresh();
                else
                {
                    long started=PerformanceDiagnostics.Start();
                    try{gamete.Refresh();}
                    finally{PerformanceDiagnostics.Stop("base.ui.refresh.gamete-engineering.ms",started);}
                }
            }
        }
        catch(Exception ex){monitor.Log($"Base gene engineering workbench refresh failed: {ex.GetType().Name}",LogLevel.Warn);}
    }

    /// <summary>推进当前屏幕基因工程工作台的短成功动画；不阻塞事务或引入等待。</summary>
    internal void AdvanceEngineeringWorkbenchWork()
    {
        try{screens.Value?.EngineeringWorkbench?.AdvanceAnimation();}
        catch(Exception ex){monitor.Log($"Base gene engineering workbench animation failed: {ex.GetType().Name}",LogLevel.Warn);}
    }

    private static void ConfigureMenuChrome(IMenuController controller)
    {
        controller.EnableCloseButton();
        controller.CloseButtonOffset=MenuCloseButtonOffset;
    }

    private static void ReleaseEngineeringWorkbench(ScreenState? screen)
    {
        if(screen==null)return;
        if(screen.EngineeringWorkbench!=null)
        {
            try{screen.EngineeringWorkbench.OnClosed();}
            catch(Exception){}
            screen.EngineeringWorkbench=null;
        }
        if(screen.GameteWorkbench!=null)
        {
            try{screen.GameteWorkbench.OnClosed();}
            catch(Exception){}
            screen.GameteWorkbench=null;
        }
    }

    private void DisposeFailedController(IMenuController? controller,ScreenState screen)
    {
        if(controller!=null)
        {
            try{controller.Dispose();}
            catch(Exception disposeEx){monitor.Log($"Base genetics menu cleanup failed: {disposeEx}",LogLevel.Warn);}
        }
        if(ReferenceEquals(screen.Controller,controller))
        {
            screen.Controller=null;
            screen.Codex=null;
            screen.Detail=null;
            screen.GeneBank=null;
            screen.Workbench=null;
            ReleaseEngineeringWorkbench(screen);
        }
    }

    private void OnControllerClosed(ScreenState screen,IMenuController controller)
    {
        if(!ReferenceEquals(screen.Controller,controller))return;
        var returnMenu=screen.ReturnMenu;
        bool returnDependency=screen.ReturnMenuDependency;
        var closedMenu=controller.Menu;
        screen.ReturnMenu=null;
        screen.ReturnMenuDependency=false;
        screen.Controller=null;
        screen.Codex=null;
        screen.Detail=null;
        screen.GeneBank=null;
        screen.Workbench=null;
        ReleaseEngineeringWorkbench(screen);
        try{controller.Dispose();}
        catch(Exception ex){monitor.Log($"Base genetics browser cleanup failed: {ex}",LogLevel.Warn);}
        if(returnMenu==null)return;
        try
        {
            // 详情关闭后返回打开详情前的原版背包实例；仅在当前没有其他菜单或仍是详情菜单时恢复。
            if(Game1.activeClickableMenu==null||ReferenceEquals(Game1.activeClickableMenu,closedMenu))
                Game1.activeClickableMenu=returnMenu;
            if(returnDependency)returnMenu.RemoveDependency();
        }
        catch(Exception ex){monitor.Log($"Base material detail could not restore the inventory menu: {ex.GetType().Name}",LogLevel.Warn);}
    }
}
