using StardewGenetics.Core.Api;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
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
    internal const string SaveDataKey=CodexSaveMigration.CurrentSaveDataKey;
    internal const string SyncMessageType="StardewGenetics.Base/codex.sync";
    internal const string SyncRequestType="StardewGenetics.Base/codex.request";
    private const int MaximumPendingItems=64;
    private const int MaximumPendingKnowledgeEvents=128;
    private const int MaximumPendingKnowledgePayloadChars=2_000_000;

    private sealed record KnowledgeEvent(string Type,string SubjectId,string Payload);

    private readonly IModHelper helper;
    private readonly IMonitor monitor;
    private readonly BaseConfig config;
    private readonly CodexSession session=new();
    private readonly InspectCache<Item> tooltipCache=new();
    private readonly List<Item> pendingItems=new();
    private readonly Queue<KnowledgeEvent> pendingKnowledgeEvents=new();
    private readonly List<string> knowledgeEventSubscriptions=new();
    private readonly SaveRetryGate saveRetry=new(300);
    private IGeneticsEvents? knowledgeEventSource;
    private int pendingKnowledgePayloadChars;
    private bool knowledgeEventOverflowLogged;
    private IGeneticsHostApi? hostApi;
    private IGeneticsHostEntityInspection? inspection;
    private GeneticsCatalog? catalog;
    private IGeneticsQuery? query;
    private bool saveLoaded;
    private bool awaitingHostSave;
    private bool pendingUiRefresh;
    private bool guestRequestLogged;
    private long cacheVersion;
    private long tickCounter;
    private long nextGuestSyncRequestTick;
    private int pendingDelayTicks;

    internal CodexRuntime(IModHelper helper,IMonitor monitor,BaseConfig config)
    {
        this.helper=helper;
        this.monitor=monitor;
        this.config=config;
        Hover=new HoverTracker(()=>tickCounter);
    }

    internal HoverTracker Hover {get;}
    internal Action? OpenGeneBankRequested;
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
        saveRetry.Abandon();
        pendingUiRefresh=false;
        guestRequestLogged=false;
        pendingDelayTicks=0;
        pendingItems.Clear();
        Hover.Clear();
        ClearCaches();
        DetachKnowledgeEvents();
        knowledgeEventOverflowLogged=false;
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
        ClearCaches();
        if(state is HostSaveSessionState.Available or HostSaveSessionState.Saved)
        {
            if(awaitingHostSave)TryAttachHostSave();
        }
    }

    internal void OnReturnedToTitle()
    {
        DetachKnowledgeEvents();
        session.Close();
        saveLoaded=false;
        awaitingHostSave=false;
        saveRetry.Abandon();
        pendingUiRefresh=false;
        pendingDelayTicks=0;
        pendingItems.Clear();
        Hover.Clear();
        ClearCaches();
    }

    internal void OnDayStarted()
    {
        if(!saveLoaded||session.Role!=CodexSessionRole.Host||!session.CanWriteSharedState)return;
        ObserveInventoryEncounter();
        if(saveRetry.Dirty)saveRetry.ForceAttempt();
    }

    /// <summary>SMAPI 保存生命周期节点：先消费待处理知识事件，再对尚未落盘的共享状态尝试一次受节流重试。</summary>
    internal void OnSaving()
    {
        if(!saveLoaded||session.Role!=CodexSessionRole.Host||!session.CanWriteSharedState)return;
        ProcessPendingKnowledgeEvents();
        if(saveRetry.Dirty)FlushSharedState(forceAttempt:true);
    }

    internal void OnInventoryChanged(InventoryChangedEventArgs e)
    {
        if(e==null||!e.IsLocalPlayer||!ReferenceEquals(e.Player,Game1.player))return;
        Hover.Clear();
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
            if(pendingKnowledgeEvents.Count>0)ProcessPendingKnowledgeEvents();
            if(saveRetry.Dirty&&saveRetry.ShouldAttempt(tickCounter))FlushSharedState();
        }
        if(saveLoaded&&awaitingHostSave&&session.Role==CodexSessionRole.None&&tickCounter%60==0)
            TryAttachHostSave();
        if(saveLoaded&&session.Role==CodexSessionRole.Host&&session.CanWriteSharedState&&
            knowledgeEventSource==null&&tickCounter%60==0)
            SubscribeKnowledgeEvents();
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
            Hover.Clear();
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
        var viewModel=new CodexViewModel(session,catalog,query,config,Text,MarkSharedDirty,PersistConfig,
            ()=>OpenGeneBankRequested?.Invoke());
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

    /// <summary>玩家查看种质库材料时按 B2 规则记录可观察知识；不新增 B5 基因检测或未掌握信息。</summary>
    internal bool ObserveBankMaterial(TrackedMaterial? material)
    {
        if(!saveLoaded||session.Role!=CodexSessionRole.Host||!session.CanWriteSharedState||
            material?.Record?.Material==null||catalog==null||query==null||!Context.IsWorldReady)
            return false;
        try
        {
            var observe=session.ObserveMaterial(material,ObserveMode.Observe,catalog,query);
            if(observe==CodexMutationResult.Applied)
            {
                MarkSharedDirty();
                return true;
            }
        }
        catch(Exception)
        {
        }
        return false;
    }

    internal object? ResolveInspectTarget()
    {
        if(!saveLoaded||!Context.IsWorldReady||Game1.player==null)return null;
        var recent=Hover.Recent(60);
        if(recent is Item recentItem)
        {
            if(IsLiveInspectedItem(recentItem))return recentItem;
            Hover.Clear();
        }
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

    private static bool IsLiveInspectedItem(Item item)
    {
        var player=Game1.player;
        if(player==null||!ReferenceEquals(Game1.player,player))return false;
        var menu=Game1.activeClickableMenu;
        IEnumerable<IEnumerable<Item?>?>? extra=null;
        if(menu is StardewValley.Menus.ItemGrabMenu grab)
            extra=new[]{grab.inventory?.actualInventory,grab.ItemsToGrabMenu?.actualInventory};
        return LiveInspectTarget.IsLiveItem(item,player.Items,player.CursorSlotItem,player.CurrentItem,extra);
    }

    private static string TooltipSignature(Item item)
    {
        int quality=item is StardewValley.Object obj?obj.Quality:0;
        uint? color=item is StardewValley.Objects.ColoredObject colored?colored.color.Value.PackedValue:null;
        return InspectItemSignature.Compute(item.QualifiedItemId,item.Stack,quality,color,item.modData.Pairs);
    }

    internal string? BuildTooltipSuffix(Item item)
    {
        if(!saveLoaded||session.Role!=CodexSessionRole.Host||!session.HasState||catalog==null||query==null||
            inspection==null||!config.ShowGeneticTooltips||!Context.IsWorldReady)return null;
        string signature=TooltipSignature(item);
        long hostRevision=inspection.InspectionRevision;
        if(tooltipCache.TryGet(item,signature,hostRevision,cacheVersion,out var cached))return cached;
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
        tooltipCache.Set(item,signature,hostRevision,cacheVersion,suffix);
        return suffix;
    }

    private void SubscribeKnowledgeEvents()
    {
        DetachKnowledgeEvents();
        if(!saveLoaded||session.Role!=CodexSessionRole.Host||hostApi==null)return;
        IGeneticsEvents? events;
        try{events=hostApi.GetEvents(BaseOfficialContent.OwnerId);}
        catch(Exception ex)
        {
            monitor.Log($"Base codex event subscription failed: {ex.GetType().Name}",LogLevel.Trace);
            return;
        }
        if(events==null)return;
        knowledgeEventSource=events;
        var subscriptions=new[]
        {
            ("sg.codex.planting",GeneticEventTypes.Planting),
            ("sg.codex.maturity",GeneticEventTypes.Maturity),
            ("sg.codex.harvest",GeneticEventTypes.Harvest),
            ("sg.codex.clonal",GeneticEventTypes.ClonalPropagated),
            ("sg.codex.batch.split",GeneticEventTypes.BatchSplit),
            ("sg.codex.batch.merge",GeneticEventTypes.BatchMerge),
            ("sg.codex.bank.deposit",CodexKnowledgeEvents.GeneBankDepositEventType),
            ("sg.codex.bank.withdraw",CodexKnowledgeEvents.GeneBankWithdrawEventType),
            ("sg.codex.bank.merge",CodexKnowledgeEvents.GeneBankMergeEventType),
            ("sg.codex.breeding.nursery",CodexKnowledgeEvents.NurseryEventType),
            ("sg.codex.breeding.start",CodexKnowledgeEvents.BreedingStartEventType)
        };
        foreach(var (id,type) in subscriptions)
        {
            try
            {
                if(events.Subscribe(id,type,OnKnowledgeEvent))knowledgeEventSubscriptions.Add(id);
            }
            catch(Exception ex)
            {
                monitor.Log($"Base codex event subscription '{type}' failed: {ex.GetType().Name}",LogLevel.Trace);
            }
        }
    }

    private void DetachKnowledgeEvents()
    {
        var source=knowledgeEventSource;
        if(source!=null)
        {
            foreach(var id in knowledgeEventSubscriptions)
            {
                try{source.Unsubscribe(id);}catch(Exception){}
            }
        }
        knowledgeEventSource=null;
        knowledgeEventSubscriptions.Clear();
        pendingKnowledgeEvents.Clear();
        pendingKnowledgePayloadChars=0;
    }

    /// <summary>宿主提交事件仅入有界队列，主线程稍后按权威只读资源解析材料，避免在事务回调内重入。</summary>
    private void OnKnowledgeEvent(GeneticEvent e)
    {
        if(e==null||!saveLoaded||session.Role!=CodexSessionRole.Host||!session.CanWriteSharedState)return;
        if(e.Payload==null||e.Payload.Length>CodexKnowledgeEvents.MaximumPayloadLength)return;
        if(pendingKnowledgeEvents.Count>=MaximumPendingKnowledgeEvents||
            pendingKnowledgePayloadChars+e.Payload.Length>MaximumPendingKnowledgePayloadChars)
        {
            if(!knowledgeEventOverflowLogged)
            {
                knowledgeEventOverflowLogged=true;
                monitor.Log("Base codex knowledge event queue reached its bounded limit; later events are ignored until space is available.",LogLevel.Warn);
            }
            return;
        }
        pendingKnowledgeEvents.Enqueue(new KnowledgeEvent(e.Type,e.SubjectId??string.Empty,e.Payload));
        pendingKnowledgePayloadChars+=e.Payload.Length;
    }

    private void ProcessPendingKnowledgeEvents()
    {
        if(pendingKnowledgeEvents.Count==0)return;
        if(!saveLoaded||session.Role!=CodexSessionRole.Host||!session.CanWriteSharedState||
            session.State==null||catalog==null||query==null||hostApi==null||!Context.IsWorldReady)
        {
            if(session.Role==CodexSessionRole.Guest||saveLoaded&&!session.CanWriteSharedState)
            {
                pendingKnowledgeEvents.Clear();
                pendingKnowledgePayloadChars=0;
            }
            return;
        }
        IGeneticsResources? resources;
        try{resources=hostApi.GetResources(BaseOfficialContent.OwnerId);}
        catch(Exception){resources=null;}
        if(resources==null)return;
        bool changed=false;
        int processed=0;
        while(pendingKnowledgeEvents.Count>0&&processed<32)
        {
            var item=pendingKnowledgeEvents.Dequeue();
            pendingKnowledgePayloadChars=Math.Max(0,pendingKnowledgePayloadChars-item.Payload.Length);
            processed++;
            bool outcome=CodexKnowledgeEvents.Process(session,catalog,query,id=>
            {
                if(string.IsNullOrWhiteSpace(id))return null;
                try{return resources.FindMaterial(id);}
                catch(Exception){return null;}
            },item.Type,item.SubjectId,item.Payload);
            if(outcome)changed=true;
        }
        if(changed)MarkSharedDirty();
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
            var loaded=CodexSaveMigration.Load(
                ()=>helper.Data.ReadSaveData<string>(CodexSaveMigration.CurrentSaveDataKey),
                ()=>helper.Data.ReadSaveData<string>(CodexSaveMigration.LegacySaveDataKey),
                encoded=>helper.Data.WriteSaveData(CodexSaveMigration.CurrentSaveDataKey,encoded),
                ()=>helper.Data.ReadSaveData<string>(CodexSaveMigration.CurrentSaveDataKey));
            state=loaded.State;
            writable=loaded.Writable;
            if(loaded.Status is CodexLoadStatus.CurrentInvalid or CodexLoadStatus.LegacyInvalid or
                CodexLoadStatus.StorageReadFailed or CodexLoadStatus.MigrationVerificationFailed)
                monitor.Log(loaded.Diagnostic,LogLevel.Error);
            else if(loaded.Status==CodexLoadStatus.MigrationWriteFailed)
                monitor.Log(loaded.Diagnostic,LogLevel.Warn);
            else if(loaded.Status==CodexLoadStatus.Migrated)
                monitor.Log(loaded.Diagnostic,LogLevel.Info);
            else if(loaded.Status==CodexLoadStatus.Fresh)
                monitor.Log(loaded.Diagnostic,LogLevel.Trace);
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
        SubscribeKnowledgeEvents();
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
        saveRetry.MarkDirty(tickCounter);
        pendingUiRefresh=true;
        ClearCaches();
    }

    private void ClearCaches()
    {
        tooltipCache.Clear();
        cacheVersion++;
    }

    private void FlushSharedState(bool forceAttempt=false)
    {
        if(session.Role!=CodexSessionRole.Host||session.State==null)return;
        if(!saveRetry.Dirty)return;
        if(!session.IsWritable)
        {
            saveRetry.Abandon();
            if(Context.IsMultiplayer)SendHostSnapshot();
            return;
        }
        if(forceAttempt)saveRetry.ForceAttempt();
        if(!saveRetry.ShouldAttempt(tickCounter))return;
        try
        {
            var encoded=CodexSaveStateCodec.Encode(session.State);
            helper.Data.WriteSaveData(CodexSaveMigration.CurrentSaveDataKey,encoded);
            if(saveRetry.MarkSuccess())
                monitor.Log("Base codex save data retry succeeded; pending shared state persisted.",LogLevel.Info);
        }
        catch(Exception ex)
        {
            bool log=saveRetry.MarkFailure(tickCounter);
            if(log)
                monitor.Log($"Base codex save data could not be written; pending state retained for bounded retry: {ex.GetType().Name}: {ex.Message}",LogLevel.Warn);
            return;
        }
        if(Context.IsMultiplayer)SendHostSnapshot();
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
