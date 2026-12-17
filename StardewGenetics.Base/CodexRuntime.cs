using StardewGenetics.Core.Api;
using StardewGenetics.Host;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;

namespace StardewGenetics.Base;

/// <summary>
/// Base 遗传信息与图鉴的 SMAPI 运行时：主机权威读取/持久化/同步、客机只读快照、
/// 自动发现、难度切换、悬停提示与材料详情数据构建。不修改受保护游戏实体。
/// </summary>
internal sealed class CodexRuntime
{
    internal const string SaveDataKey="genetics-codex-v1";
    internal const string SyncMessageType="StardewGenetics.Base/codex.sync";
    internal const string SyncRequestType="StardewGenetics.Base/codex.request";
    private const int MaximumPendingItems=64;

    private readonly IModHelper helper;
    private readonly IMonitor monitor;
    private readonly BaseConfig config;
    private readonly CodexSession session=new();
    private readonly Dictionary<object,TooltipCacheEntry> tooltipCache=new(ReferenceEqualityComparer.Instance);
    private readonly List<Item> pendingItems=new();
    private IGeneticsHostApi? hostApi;
    private IGeneticsHostEntityInspection? inspection;
    private GeneticsCatalog? catalog;
    private IGeneticsQuery? query;
    private bool saveLoaded;
    private bool awaitingHostSave;
    private bool sharedDirty;
    private bool pendingUiRefresh;
    private bool guestRequestLogged;
    private bool writeFailureLogged;
    private long cacheVersion;
    private long tickCounter;
    private long nextGuestSyncRequestTick;
    private int pendingDelayTicks;

    private sealed record TooltipCacheEntry(int Stack,long Version,string? Suffix);

    internal CodexRuntime(IModHelper helper,IMonitor monitor,BaseConfig config)
    {
        this.helper=helper;
        this.monitor=monitor;
        this.config=config;
    }

    internal HoverTracker Hover {get;}=new();
    internal event Action? StateChanged;
    internal CodexSession Session=>session;
    private GeneticsBrowserText Text=>new(key=>helper.Translation.Get(key));

    internal void AttachHost(IGeneticsHostApi api,IGeneticsHostEntityInspection inspectionApi)
    {
        hostApi=api;
        inspection=inspectionApi;
        query=api.GetQuery();
        catalog=query?.GetCatalog();
    }

    internal void OnSaveLoaded()
    {
        if(hostApi==null||inspection==null||catalog==null||query==null)return;
        saveLoaded=true;
        awaitingHostSave=false;
        sharedDirty=false;
        pendingUiRefresh=false;
        guestRequestLogged=false;
        writeFailureLogged=false;
        pendingDelayTicks=0;
        pendingItems.Clear();
        Hover.Clear();
        ClearCaches();
        session.Close();
        if(!Context.IsMainPlayer)
        {
            StartGuestSession();
            return;
        }
        awaitingHostSave=true;
        TryAttachHostSave();
    }

    internal void OnHostSaveSessionChanged(HostSaveSessionState state)
    {
        if(!saveLoaded)return;
        if(state is HostSaveSessionState.Available or HostSaveSessionState.Saved)
        {
            if(awaitingHostSave)TryAttachHostSave();
        }
    }

    internal void OnReturnedToTitle()
    {
        session.Close();
        saveLoaded=false;
        awaitingHostSave=false;
        sharedDirty=false;
        pendingUiRefresh=false;
        pendingDelayTicks=0;
        pendingItems.Clear();
        Hover.Clear();
        tooltipCache.Clear();
        cacheVersion++;
    }

    internal void OnDayStarted()
    {
        if(!saveLoaded||session.Role!=CodexSessionRole.Host||!session.CanWriteSharedState)return;
        ObserveInventoryEncounter();
    }

    internal void OnInventoryChanged(InventoryChangedEventArgs e)
    {
        if(e==null||!e.IsLocalPlayer||!ReferenceEquals(e.Player,Game1.player))return;
        ClearCaches();
        if(!saveLoaded||session.Role!=CodexSessionRole.Host||!session.CanWriteSharedState)return;
        if(e.Added!=null)
        {
            foreach(var item in e.Added)
            {
                if(item==null||pendingItems.Count>=MaximumPendingItems)continue;
                if(!pendingItems.Any(existing=>ReferenceEquals(existing,item)))pendingItems.Add(item);
            }
        }
        if(pendingItems.Count>0)pendingDelayTicks=1;
    }

    internal void OnUpdateTicked()
    {
        tickCounter++;
        if(saveLoaded&&session.Role==CodexSessionRole.Host&&session.CanWriteSharedState)
        {
            if(pendingDelayTicks>0)
            {
                pendingDelayTicks--;
                if(pendingDelayTicks==0)ProcessPendingItems();
            }
            if(sharedDirty)FlushSharedState();
        }
        if(saveLoaded&&awaitingHostSave&&session.Role==CodexSessionRole.None&&tickCounter%60==0)
            TryAttachHostSave();
        if(saveLoaded&&session.Role==CodexSessionRole.Guest&&!session.IsSynchronized&&
            Context.IsWorldReady&&tickCounter>=nextGuestSyncRequestTick)
        {
            RequestHostSnapshot();
            nextGuestSyncRequestTick=tickCounter+600;
        }
        if(pendingUiRefresh)
        {
            pendingUiRefresh=false;
            StateChanged?.Invoke();
        }
    }

    internal void OnPeerConnected(PeerConnectedEventArgs e)
    {
        if(!saveLoaded||session.Role!=CodexSessionRole.Host||!session.HasState)return;
        if(!Context.IsMultiplayer)return;
        SendHostSnapshot();
    }

    internal void OnModMessageReceived(ModMessageReceivedEventArgs e)
    {
        if(e.FromModID!=BaseOfficialContent.OwnerId)return;
        if(e.Type==SyncRequestType)
        {
            if(saveLoaded&&session.Role==CodexSessionRole.Host&&session.HasState&&Context.IsMultiplayer)
                SendHostSnapshot();
            return;
        }
        if(e.Type!=SyncMessageType)return;
        if(session.Role!=CodexSessionRole.Guest)return;
        bool fromHost=false;
        try
        {
            if(Game1.MasterPlayer!=null&&e.FromPlayerID==Game1.MasterPlayer.UniqueMultiplayerID)
                fromHost=true;
            else
                fromHost=helper.Multiplayer.GetConnectedPlayers()
                    .Any(player=>player.PlayerID==e.FromPlayerID&&player.IsHost);
        }
        catch(Exception){return;}
        if(!fromHost)
        {
            monitor.Log("Base codex ignored a shared-state message that was not sent by the host.",LogLevel.Trace);
            return;
        }
        CodexSyncMessage? message;
        try{message=e.ReadAs<CodexSyncMessage>();}
        catch(Exception ex)
        {
            monitor.Log($"Base codex shared-state message could not be decoded: {ex.GetType().Name}",LogLevel.Warn);
            return;
        }
        var result=session.ApplyGuestSnapshot(message);
        if(result==CodexMutationResult.Applied)
        {
            ClearCaches();
            pendingUiRefresh=true;
            monitor.Log("Base codex shared state synchronized from host.",LogLevel.Trace);
        }
    }

    internal CodexViewModel? CreateCodexViewModel(out string message)
    {
        message=string.Empty;
        if(hostApi==null||inspection==null||catalog==null||query==null)
        {
            message="Base runtime is not ready.";
            return null;
        }
        if(!saveLoaded||session.Role==CodexSessionRole.None)
        {
            message="Open the genetics codex after a save has been loaded and initialized.";
            return null;
        }
        var viewModel=new CodexViewModel(session,catalog,query,config,Text,MarkSharedDirty,PersistConfig);
        message="Genetics codex view model created.";
        return viewModel;
    }

    internal MaterialDetailViewModel? BuildMaterialDetail(object? entity,out string message)
    {
        message=string.Empty;
        if(hostApi==null||inspection==null||catalog==null||query==null)
        {
            message="Base runtime is not ready.";
            return null;
        }
        if(!saveLoaded||session.Role==CodexSessionRole.None)
        {
            message="Material details require a loaded save.";
            return null;
        }
        HostMaterialEntityLookup lookup;
        try{lookup=inspection.InspectEntity(BaseOfficialContent.OwnerId,entity);}
        catch(Exception ex)
        {
            monitor.Log($"Base material detail inspection failed: {ex.GetType().Name}",LogLevel.Trace);
            lookup=new(HostMaterialLookupStatus.Unavailable);
        }
        if(lookup.Status==HostMaterialLookupStatus.Available&&lookup.Material!=null&&
            session.Role==CodexSessionRole.Host&&session.CanWriteSharedState)
        {
            var observe=session.ObserveMaterial(lookup.Material,ObserveMode.Observe,catalog,query);
            if(observe==CodexMutationResult.Applied)MarkSharedDirty();
        }
        var displayName=entity is Item item?item.DisplayName:null;
        var difficulty=session.State?.Difficulty??ResearchDifficulty.Normal;
        var presentation=CodexPresentation.BuildMaterial(lookup,displayName,catalog,query,session.State,
            difficulty,Text,null);
        message=presentation.Available?"Material detail ready.":presentation.Detail.Note;
        return presentation.Detail;
    }

    internal object? ResolveInspectTarget()
    {
        if(!saveLoaded||!Context.IsWorldReady||Game1.player==null)return null;
        var recent=Hover.Recent(800);
        if(recent!=null)return recent;
        var location=Game1.currentLocation;
        if(location!=null)
        {
            var tile=Game1.currentCursorTile;
            if(location.terrainFeatures.TryGetValue(tile,out var feature)&&feature is HoeDirt dirt&&dirt.crop!=null)
                return dirt.crop;
            if(location.Objects.TryGetValue(tile,out var value)&&value is IndoorPot pot&&
                pot.hoeDirt?.Value?.crop is Crop potCrop)
                return potCrop;
        }
        return Game1.player.CurrentItem;
    }

    internal string? BuildTooltipSuffix(Item item)
    {
        if(!saveLoaded||session.Role!=CodexSessionRole.Host||!session.HasState||catalog==null||query==null||
            inspection==null||!config.ShowGeneticTooltips||!Context.IsWorldReady)return null;
        if(tooltipCache.TryGetValue(item,out var cached)&&cached.Version==cacheVersion&&cached.Stack==item.Stack)
            return cached.Suffix;
        string? suffix=null;
        try
        {
            var lookup=inspection.InspectEntity(BaseOfficialContent.OwnerId,item);
            if(lookup.Resolved&&lookup.Material!=null)
            {
                if(session.CanWriteSharedState)
                {
                    var observe=session.ObserveMaterial(lookup.Material,ObserveMode.Observe,catalog,query);
                    if(observe==CodexMutationResult.Applied)MarkSharedDirty();
                }
                var difficulty=session.State?.Difficulty??ResearchDifficulty.Normal;
                var hint=config.ShowInspectHints?config.InspectKey:null;
                var presentation=CodexPresentation.BuildMaterial(lookup,item.DisplayName,catalog,query,session.State,
                    difficulty,Text,hint);
                suffix=presentation.TooltipSuffix;
            }
        }
        catch(Exception ex)
        {
            monitor.Log($"Base genetic tooltip evaluation failed: {ex.GetType().Name}",LogLevel.Trace);
            suffix=null;
        }
        tooltipCache[item]=new TooltipCacheEntry(item.Stack,cacheVersion,suffix);
        return suffix;
    }

    private void StartGuestSession()
    {
        session.LoadGuest();
        guestRequestLogged=false;
        nextGuestSyncRequestTick=tickCounter+60;
        ClearCaches();
        monitor.Log("Base codex guest session started; shared knowledge is read-only and awaits host synchronization.",LogLevel.Trace);
    }

    private void TryAttachHostSave()
    {
        if(!saveLoaded||hostApi==null||inspection==null||catalog==null||query==null)return;
        if(session.Role==CodexSessionRole.Host&&session.HasState)return;
        if(!Context.IsMainPlayer)
        {
            if(session.Role!=CodexSessionRole.Guest)StartGuestSession();
            return;
        }
        var status=hostApi.GetStatus();
        if(!status.IsSaveSessionAvailable)return;
        CodexSaveState state;
        bool writable=true;
        try
        {
            var raw=helper.Data.ReadSaveData<string>(SaveDataKey);
            if(string.IsNullOrWhiteSpace(raw))
            {
                state=new CodexSaveState();
            }
            else if(CodexSaveStateCodec.TryDecode(raw,out var decoded)&&decoded!=null)
            {
                state=decoded;
            }
            else
            {
                monitor.Log("Base codex save data is invalid or unsupported; original data is preserved and codex writes are disabled for this save.",LogLevel.Error);
                state=new CodexSaveState();
                writable=false;
            }
        }
        catch(Exception ex)
        {
            monitor.Log($"Base codex save data could not be read: {ex.GetType().Name}: {ex.Message}",LogLevel.Warn);
            state=new CodexSaveState();
            writable=false;
        }
        session.LoadHost(state,writable,Guid.NewGuid().ToString("N"));
        awaitingHostSave=false;
        ClearCaches();
        ObserveInventoryEncounter();
        if(Context.IsMultiplayer&&status.Role==HostMultiplayerRole.Host)SendHostSnapshot();
        monitor.Log($"Base codex session loaded (writable={writable}).",LogLevel.Info);
    }

    private void ObserveInventoryEncounter()
    {
        if(session.Role!=CodexSessionRole.Host||!session.CanWriteSharedState||session.State==null||
            inspection==null||catalog==null||query==null||!Context.IsWorldReady||Game1.player?.Items==null)return;
        bool changed=false;
        int count=Math.Min(Game1.player.Items.Count,64);
        for(int index=0;index<count;index++)
        {
            var item=Game1.player.Items[index];
            if(item==null)continue;
            var lookup=SafeInspect(item);
            if(!lookup.Resolved||lookup.Material==null)continue;
            if(session.ObserveMaterial(lookup.Material,ObserveMode.Encounter,catalog,query)==CodexMutationResult.Applied)
                changed=true;
        }
        if(changed)MarkSharedDirty();
    }

    private void ProcessPendingItems()
    {
        if(pendingItems.Count==0)return;
        var items=pendingItems.ToArray();
        pendingItems.Clear();
        if(session.Role!=CodexSessionRole.Host||!session.CanWriteSharedState||session.State==null||
            inspection==null||catalog==null||query==null)return;
        bool changed=false;
        foreach(var item in items)
        {
            if(item==null)continue;
            var lookup=SafeInspect(item);
            if(!lookup.Resolved||lookup.Material==null)continue;
            if(session.ObserveMaterial(lookup.Material,ObserveMode.Encounter,catalog,query)==CodexMutationResult.Applied)
                changed=true;
        }
        if(changed)MarkSharedDirty();
    }

    private HostMaterialEntityLookup SafeInspect(object entity)
    {
        if(inspection==null)return new(HostMaterialLookupStatus.Unavailable);
        try{return inspection.InspectEntity(BaseOfficialContent.OwnerId,entity)??new(HostMaterialLookupStatus.Unavailable);}
        catch(Exception ex)
        {
            monitor.Log($"Base material inspection failed: {ex.GetType().Name}",LogLevel.Trace);
            return new(HostMaterialLookupStatus.Unavailable);
        }
    }

    private void MarkSharedDirty()
    {
        sharedDirty=true;
        pendingUiRefresh=true;
        ClearCaches();
    }

    private void ClearCaches()
    {
        tooltipCache.Clear();
        cacheVersion++;
    }

    private void FlushSharedState()
    {
        if(!sharedDirty||session.Role!=CodexSessionRole.Host||session.State==null)return;
        sharedDirty=false;
        if(session.IsWritable)
        {
            try
            {
                var encoded=CodexSaveStateCodec.Encode(session.State);
                helper.Data.WriteSaveData(SaveDataKey,encoded);
                writeFailureLogged=false;
            }
            catch(Exception ex)
            {
                if(!writeFailureLogged)
                {
                    monitor.Log($"Base codex save data could not be written: {ex.GetType().Name}: {ex.Message}",LogLevel.Warn);
                    writeFailureLogged=true;
                }
            }
        }
        if(Context.IsMultiplayer&&session.Role==CodexSessionRole.Host)SendHostSnapshot();
    }

    private void PersistConfig()
    {
        try{helper.WriteConfig(config);}
        catch(Exception ex){monitor.Log($"Base local config could not be saved: {ex.GetType().Name}",LogLevel.Warn);}
        ClearCaches();
    }

    private void SendHostSnapshot()
    {
        if(session.Role!=CodexSessionRole.Host||!session.HasState)return;
        var message=session.CreateHostSnapshot();
        if(message==null)return;
        try{helper.Multiplayer.SendMessage(message,SyncMessageType,new[]{BaseOfficialContent.OwnerId});}
        catch(Exception ex){monitor.Log($"Base codex host snapshot could not be sent: {ex.GetType().Name}",LogLevel.Warn);}
    }

    private void RequestHostSnapshot()
    {
        try
        {
            helper.Multiplayer.SendMessage(new CodexSyncRequest(),SyncRequestType,new[]{BaseOfficialContent.OwnerId});
            if(!guestRequestLogged)
            {
                guestRequestLogged=true;
                monitor.Log("Base codex requested shared knowledge from the host.",LogLevel.Trace);
            }
        }
        catch(Exception ex)
        {
            monitor.Log($"Base codex sync request failed: {ex.GetType().Name}",LogLevel.Trace);
        }
    }
}
