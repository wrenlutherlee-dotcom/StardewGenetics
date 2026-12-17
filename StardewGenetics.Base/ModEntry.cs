using StardewGenetics.Host;
using StardewModdingAPI;
using StardewModdingAPI.Events;

namespace StardewGenetics.Base;

/// <summary>官方玩法层独立 SMAPI 模组入口；B0.1 仅建立运行基础、依赖检查与生命周期接入。</summary>
public sealed class ModEntry : Mod
{
    private IGeneticsHostApi? hostApi;
    private bool initializationFailed;
    private bool saveLevelReady;

    /// <summary>订阅最小生命周期事件，不在加载阶段修改游戏或遗传状态。</summary>
    public override void Entry(IModHelper helper)
    {
        Monitor.Log($"Stardew Genetics Base {ModManifest.Version} entry loaded.",LogLevel.Info);
        helper.Events.GameLoop.GameLaunched+=OnGameLaunched;
        helper.Events.GameLoop.SaveLoaded+=OnSaveLoaded;
        helper.Events.GameLoop.ReturnedToTitle+=OnReturnedToTitle;
    }

    private void OnGameLaunched(object? sender,GameLaunchedEventArgs e)
    {
        if(hostApi!=null||initializationFailed)return;
        try
        {
            var api=Helper.ModRegistry.GetApi<IGeneticsHostApi>(BaseHostApiContract.HostModId);
            var check=BaseHostApiContract.Evaluate(api);
            if(!check.Success||api==null)
            {
                initializationFailed=true;
                hostApi=null;
                Monitor.Log($"Base initialization failed: {check.Failure}: {check.Message}",LogLevel.Error);
                return;
            }
            hostApi=api;
            var status=check.Status!;
            Monitor.Log(
                $"Host API acquired: version={status.ApiVersion}, capabilities={status.Capabilities}, hostInitialized={status.IsInitialized}, saveAvailable={status.IsSaveSessionAvailable}, role={status.Role}, remoteWrites={status.RemoteWritesEnabled}.",
                LogLevel.Info);
            api.SaveSessionChanged+=OnHostSaveSessionChanged;
            if(status.IsInitialized)
                Monitor.Log("Base runtime foundation initialized (Host API and runtime ready).",LogLevel.Info);
            else
            {
                api.RegistrationCompleted+=OnHostRegistrationCompleted;
                Monitor.Log("Host runtime initialization pending; waiting for Host registration completion before save-level features.",LogLevel.Trace);
            }
        }
        catch(Exception ex)
        {
            initializationFailed=true;
            hostApi=null;
            Monitor.Log($"Base initialization failed while acquiring Host API: {ex}",LogLevel.Error);
        }
    }

    private void OnHostRegistrationCompleted()
    {
        if(initializationFailed||hostApi==null)return;
        try
        {
            hostApi.RegistrationCompleted-=OnHostRegistrationCompleted;
            var check=BaseHostApiContract.Evaluate(hostApi);
            if(!check.Success)
            {
                initializationFailed=true;
                Monitor.Log($"Base initialization failed after Host startup: {check.Failure}: {check.Message}",LogLevel.Error);
                return;
            }
            var status=check.Status!;
            if(!status.IsInitialized)
            {
                initializationFailed=true;
                Monitor.Log("Base initialization failed: Host registration completed but Host reports not initialized.",LogLevel.Error);
                return;
            }
            Monitor.Log("Base runtime foundation initialized (Host registration completed).",LogLevel.Info);
        }
        catch(Exception ex)
        {
            initializationFailed=true;
            Monitor.Log($"Base initialization failed while validating Host startup completion: {ex}",LogLevel.Error);
        }
    }

    private void OnHostSaveSessionChanged(HostSaveSessionState state)
    {
        if(initializationFailed)return;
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
            if(!check.Success)
            {
                initializationFailed=true;
                Monitor.Log($"Base save-level initialization stopped: {check.Failure}: {check.Message}",LogLevel.Error);
                return;
            }
            var status=check.Status!;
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
            initializationFailed=true;
            Monitor.Log($"Base save-level initialization failed: {ex}",LogLevel.Error);
        }
    }

    private void OnReturnedToTitle(object? sender,ReturnedToTitleEventArgs e)
    {
        if(saveLevelReady)
            Monitor.Log("Base save-level foundation released on return to title.",LogLevel.Trace);
        saveLevelReady=false;
    }
}
