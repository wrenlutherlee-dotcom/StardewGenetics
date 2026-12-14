using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Content;

namespace StardewGenetics.Host;

/// <summary>开发阶段宿主入口；当前只验证生命周期，不接管游戏存档或物品。</summary>
public sealed class ModEntry : Mod
{
    private GeneticsCore? core;
    private StartupApi? startup;
    private bool blocked;
    private string? activeSaveId;

    /// <summary>订阅游戏生命周期事件，不自动部署或修改游戏资源。</summary>
    public override void Entry(IModHelper helper)
    {
        startup=new StartupApi(id=>helper.ModRegistry.IsLoaded(id));
        helper.Events.GameLoop.GameLaunched+=OnGameLaunched;
        helper.Events.GameLoop.UpdateTicked+=OnFirstTick;
        helper.Events.GameLoop.SaveLoaded+=OnSaveLoaded;
        helper.Events.GameLoop.ReturnedToTitle+=OnReturnedToTitle;
    }

    /// <summary>返回启动能力，不暴露核心实例。</summary>
    public override object GetApi()=>startup??throw new InvalidOperationException("Host not initialized.");

    private void OnGameLaunched(object? sender,GameLaunchedEventArgs e) { }

    private void OnFirstTick(object? sender,UpdateTickedEventArgs e)
    {
        Helper.Events.GameLoop.UpdateTicked-=OnFirstTick;
        // 旧预览版使用此 ID。开发宿主禁止同时启用，避免两个引擎竞争。
        if(Helper.ModRegistry.IsLoaded("StardewGenetics.Core"))
        {
            blocked=true;
            startup?.Abort();
            Monitor.Log("Legacy preview detected. Development host disabled.",LogLevel.Warn);
            return;
        }
        try
        {
            var candidate=new GeneticsCore();
            // 后续阶段在此加载内容包及注册处理器；当前没有 Base 内容。
            candidate.FreezeRules();
            core=candidate;
            Monitor.Log($"Independent genetics host initialized. Content revision: {loaded.ContentRevision}",LogLevel.Info);
        }
        catch(Exception ex)
        {
            blocked=true;
            Monitor.Log($"Genetics host initialization failed: {ex}",LogLevel.Error);
        }
    }

    private void OnSaveLoaded(object? sender,SaveLoadedEventArgs e)
    {
        if(blocked||core==null||!Context.IsMainPlayer)return;
        activeSaveId=Constants.SaveFolderName;
        Monitor.Log($"Host lifecycle entered: {activeSaveId}. No genetic save or inventory writes enabled.",LogLevel.Trace);
    }

    private void OnReturnedToTitle(object? sender,ReturnedToTitleEventArgs e)
    {
        if(!Context.IsMainPlayer && Context.IsSplitScreen)return;
        activeSaveId=null;
    }
}
