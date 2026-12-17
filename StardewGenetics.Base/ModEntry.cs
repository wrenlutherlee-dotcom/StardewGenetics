using StardewGenetics.Core.Api;
using StardewGenetics.Host;
using StardewModdingAPI;
using StardewModdingAPI.Events;

namespace StardewGenetics.Base;

/// <summary>官方玩法层独立 SMAPI 模组入口：提供官方声明式遗传内容并接入 Host 启动注册生命周期。</summary>
public sealed class ModEntry : Mod
{
    private IGeneticsHostApi? hostApi;
    private GeneticsBrowserUi? browserUi;
    private bool browserUiInitialized;
    private bool initializationFailed;
    private bool saveLevelReady;
    private bool startupRegistrationRequested;
    private bool startupCallbackInvoked;
    private bool runtimeReady;

    /// <summary>注册生命周期事件、开发命令与官方遗传内容资产提供回调，不在加载阶段修改游戏或遗传状态。</summary>
    public override void Entry(IModHelper helper)
    {
        Monitor.Log($"Stardew Genetics Base {ModManifest.Version} entry loaded.",LogLevel.Info);
        helper.Events.Content.AssetRequested+=OnAssetRequested;
        helper.Events.GameLoop.GameLaunched+=OnGameLaunched;
        helper.Events.GameLoop.SaveLoaded+=OnSaveLoaded;
        helper.Events.GameLoop.ReturnedToTitle+=OnReturnedToTitle;
        helper.ConsoleCommands.Add("sg-genetics-browser",helper.Translation.Get("console.open-browser"),OnGeneticsBrowserCommand);
    }

    private void OnAssetRequested(object? sender,AssetRequestedEventArgs e)
    {
        if(!e.NameWithoutLocale.IsEquivalentTo(GeneticsContentAsset.Name))return;
        e.LoadFrom(()=>
        {
            try
            {
                return BaseOfficialContent.LoadAsset(Helper.DirectoryPath);
            }
            catch(Exception ex)
            {
                FailInitialization($"Base official genetic content asset failed to load: {ex}");
                throw;
            }
        },AssetLoadPriority.Medium);
    }

    private void OnGameLaunched(object? sender,GameLaunchedEventArgs e)
    {
        if(hostApi!=null||initializationFailed)return;
        if(!EnsureBrowserUiInitialized())
        {
            FailInitialization("Base initialization failed: StardewUI Continued UI could not be initialized.");
            return;
        }
        try
        {
            var api=Helper.ModRegistry.GetApi<IGeneticsHostApi>(BaseHostApiContract.HostModId);
            var check=BaseHostApiContract.Evaluate(api);
            if(!check.Success||api==null)
            {
                FailInitialization($"Base initialization failed: {check.Failure}: {check.Message}");
                return;
            }
            hostApi=api;
            var status=check.Status!;
            Monitor.Log(
                $"Host API acquired: version={status.ApiVersion}, capabilities={status.Capabilities}, hostInitialized={status.IsInitialized}, saveAvailable={status.IsSaveSessionAvailable}, role={status.Role}, remoteWrites={status.RemoteWritesEnabled}.",
                LogLevel.Info);
            api.SaveSessionChanged+=OnHostSaveSessionChanged;
            if(status.IsInitialized)
            {
                VerifyRuntimeReady("Host already initialized before Base GameLaunched.",requireStartupCallback:false);
                return;
            }
            if(!api.RegisterStartup(BaseOfficialContent.OwnerId,OnStartupRegistration))
            {
                FailInitialization("Base initialization failed: Host startup registration window is closed or rejected this owner.");
                return;
            }
            startupRegistrationRequested=true;
            api.RegistrationCompleted+=OnHostRegistrationCompleted;
            Monitor.Log("Base startup registration requested; official content is supplied through the final content asset and awaiting Host registration completion.",LogLevel.Trace);
        }
        catch(Exception ex)
        {
            FailInitialization($"Base initialization failed while acquiring Host API: {ex}");
        }
    }

    private void OnStartupRegistration(IGeneticsRegistry registry)
    {
        startupCallbackInvoked=true;
        Monitor.Log(
            $"Base startup registration callback entered before rule freeze; declarative official content is supplied through asset '{GeneticsContentAsset.Name}' and validated by Host/Core.",
            LogLevel.Trace);
    }

    private void OnHostRegistrationCompleted()
    {
        if(initializationFailed||hostApi==null)return;
        try
        {
            hostApi.RegistrationCompleted-=OnHostRegistrationCompleted;
        }
        catch(Exception ex)
        {
            FailInitialization($"Base initialization failed while detaching Host registration notification: {ex}");
            return;
        }
        VerifyRuntimeReady("Host registration completed.",requireStartupCallback:true);
    }

    private void VerifyRuntimeReady(string reason,bool requireStartupCallback)
    {
        if(initializationFailed||hostApi==null)return;
        var api=hostApi;
        try
        {
            var check=BaseHostApiContract.Evaluate(api);
            if(!check.Success||check.Status==null)
            {
                FailInitialization($"Base initialization failed after Host startup: {check.Failure}: {check.Message}");
                return;
            }
            var status=check.Status;
            if(!status.IsInitialized)
            {
                FailInitialization(requireStartupCallback
                    ?"Base initialization failed: Host registration completed but Host reports not initialized."
                    :"Base initialization failed: Host API reports not initialized.");
                return;
            }
            if(requireStartupCallback&&(!startupRegistrationRequested||!startupCallbackInvoked))
            {
                FailInitialization("Base initialization failed: startup registration callback was not invoked before Host registration completion.");
                return;
            }
            var catalog=api.GetQuery()?.GetCatalog();
            var missing=BaseOfficialContent.ValidateCatalog(catalog);
            if(missing!=null)
            {
                FailInitialization(requireStartupCallback
                    ?$"Base initialization failed after Host registration: {missing}"
                    :$"Base initialization failed after Host startup: {missing}");
                return;
            }
            runtimeReady=true;
            Monitor.Log(requireStartupCallback
                ?$"Base runtime foundation initialized with frozen official genetic content (rulesFingerprint={catalog!.EffectiveRuleFingerprint})."
                :$"Base runtime foundation initialized ({reason})",LogLevel.Info);
        }
        catch(Exception ex)
        {
            FailInitialization($"Base initialization failed while validating Host runtime: {ex}");
        }
    }

    private void OnHostSaveSessionChanged(HostSaveSessionState state)
    {
        if(initializationFailed||!runtimeReady||hostApi==null)
        {
            saveLevelReady=false;
            return;
        }
        saveLevelReady=state==HostSaveSessionState.Available;
        Monitor.Log(
            $"Host save session changed: {state}; Base save-level foundation {(saveLevelReady?"ready":"not ready")}.",
            saveLevelReady?LogLevel.Info:LogLevel.Trace);
    }

    private void OnSaveLoaded(object? sender,SaveLoadedEventArgs e)
    {
        saveLevelReady=false;
        if(initializationFailed||hostApi==null)
        {
            Monitor.Log("Base save-level features disabled: Host API unavailable or initialization failed.",LogLevel.Trace);
            return;
        }
        try
        {
            var check=BaseHostApiContract.Evaluate(hostApi);
            if(!check.Success||check.Status==null)
            {
                FailInitialization($"Base save-level initialization stopped: {check.Failure}: {check.Message}");
                return;
            }
            var status=check.Status;
            if(!runtimeReady)
            {
                Monitor.Log("Base save-level foundation not ready: startup registration is not confirmed.",LogLevel.Warn);
                return;
            }
            if(!BaseHostApiContract.IsSaveSessionReady(status))
            {
                Monitor.Log(
                    $"Base save-level foundation not ready (hostInitialized={status.IsInitialized}, saveAvailable={status.IsSaveSessionAvailable}).",
                    LogLevel.Warn);
                return;
            }
            saveLevelReady=true;
            Monitor.Log(
                $"Base save-level foundation ready (role={status.Role}, canWrite={status.CanWrite}, remoteWrites={status.RemoteWritesEnabled}).",
                LogLevel.Info);
        }
        catch(Exception ex)
        {
            FailInitialization($"Base save-level initialization failed: {ex}");
        }
    }

    private void FailInitialization(string message)
    {
        initializationFailed=true;
        runtimeReady=false;
        saveLevelReady=false;
        startupRegistrationRequested=false;
        startupCallbackInvoked=false;
        var api=hostApi;
        hostApi=null;
        if(api!=null)
        {
            try{api.RegistrationCompleted-=OnHostRegistrationCompleted;}catch{}
            try{api.SaveSessionChanged-=OnHostSaveSessionChanged;}catch{}
        }
        Monitor.Log(message,LogLevel.Error);
    }

    private bool EnsureBrowserUiInitialized()
    {
        if(browserUiInitialized)return browserUi?.IsReady==true;
        browserUiInitialized=true;
        browserUi=new GeneticsBrowserUi(Monitor);
        if(browserUi.Initialize(Helper))return true;
        return false;
    }

    private void OnGeneticsBrowserCommand(string command,string[] args)
    {
        try
        {
            if(browserUi==null)
            {
                Monitor.Log("Genetics browser unavailable: Base UI initialization has not run.",LogLevel.Warn);
                return;
            }
            var text=new GeneticsBrowserText(key=>Helper.Translation.Get(key));
            var result=browserUi.Open(hostApi,initializationFailed,runtimeReady,text);
            if(result.Success)
            {
                Monitor.Log(
                    $"Genetics browser opened with {result.SpeciesCount} registered species (rulesFingerprint={result.RuleFingerprint}).",
                    LogLevel.Info);
                return;
            }
            var level=result.Status==GeneticsBrowserAvailability.MenuAlreadyOpen?LogLevel.Warn:LogLevel.Error;
            Monitor.Log($"Genetics browser unavailable: {result.Message}",level);
        }
        catch(Exception ex)
        {
            Monitor.Log($"Genetics browser command failed: {ex}",LogLevel.Error);
        }
    }

    private void OnReturnedToTitle(object? sender,ReturnedToTitleEventArgs e)
    {
        browserUi?.CloseActiveMenu();
        if(saveLevelReady)
            Monitor.Log("Base save-level foundation released on return to title.",LogLevel.Trace);
        saveLevelReady=false;
    }
}
