using System.Globalization;
using System.Diagnostics;
using Microsoft.Xna.Framework.Graphics;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Diagnostics;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Host;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;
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
    private const int ExperienceFeedbackAggregationTicks=60;

    private sealed record KnowledgeEvent(string Type,string SubjectId,string Payload,string TransactionId,int Index,
        string? CandidateOwnerId,int EventDay);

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
    private int dayPracticeExperience;
    private int pendingExperienceFeedback;
    private long experienceFeedbackDueTick=long.MaxValue;
    private int? lastObservedSkillLevel;
    private readonly HashSet<string> announcedTechnologyNotices=new(StringComparer.Ordinal);
    private string? lastProgressionWarning;
    private long nextSkillObservationTick;
    private long nextProgressionBackfillTick=long.MaxValue;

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
    internal EvaluationService? EvaluationService {get;set;}
    internal Func<EvaluationRuleSet?>? EvaluationRuleSetProvider {get;set;}
    internal Func<TastingSaveState?>? TastingStateProvider {get;set;}
    private IReadOnlyDictionary<string,TastingEffectRange> effectRanges=
        new Dictionary<string,TastingEffectRange>(StringComparer.Ordinal);
    internal CodexSession Session=>session;
    internal long CacheVersion=>cacheVersion;
    internal Func<ProgressionConfig> ProgressionConfigProvider {get;set;}=()=>ProgressionConfig.Default();
    internal GeneticsSkillConfig SkillConfig {get;set;}=GeneticsSkillConfig.Default();
    internal ISkillExperienceGateway? SkillGateway {get;set;}
    internal Func<ProgressionOverview>? OverviewProvider {get;set;}
    internal Func<SkillProgressSnapshot?>? SkillProgressProvider {get;set;}
    internal Func<Texture2D?>? SkillIconTextureProvider {get;set;}
    internal Func<string,IReadOnlyList<string>?>? BatchOutputsResolver {get;set;}
    internal VarietyGenotypeLookup? VarietyLookup {get;set;}
    internal Func<object?,string,VarietyMutationResult>? RegisterVarietyFromEntity {get;set;}
    internal Func<object?,bool>? IsVarietyRegistrationTarget {get;set;}
    internal Func<VarietyPageViewModel?>? VarietyPageProvider {get;set;}
    internal Func<NpcPreferencePageViewModel?>? NpcPreferencePageProvider {get;set;}
    internal string? CurrentPlayerId=>Context.IsWorldReady&&Game1.player!=null
        ?Game1.player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture)
        :null;
    private GeneticsBrowserText Text=>new(key=>helper.Translation.Get(key));

    internal void AttachHost(IGeneticsHostApi api,IGeneticsHostEntityInspection inspectionApi)
    {
        hostApi=api;
        inspection=inspectionApi;
        query=api.GetQuery();
        catalog=query?.GetCatalog();
        effectRanges=TastingEffectRanges.FromCatalog(catalog);
    }

    internal void OnEvaluationRulesChanged()
    {
        ClearCaches();
        pendingUiRefresh=true;
    }

    internal void OnVarietyStateChanged()
    {
        // 品种状态变化已由 ModEntry 同步刷新活动界面；仅清理悬停缓存，避免经 pendingUiRefresh 与品种运行时形成每 tick 循环。
        ClearCaches();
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
        dayPracticeExperience=0;
        pendingExperienceFeedback=0;
        experienceFeedbackDueTick=long.MaxValue;
        lastObservedSkillLevel=null;
        announcedTechnologyNotices.Clear();
        lastProgressionWarning=null;
        nextSkillObservationTick=tickCounter+60;
        nextProgressionBackfillTick=tickCounter;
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
        RefreshRuntimeMode();
        pendingUiRefresh=true;
        if(awaitingHostSave)TryAttachHostSave();
    }

    private HostApiStatus? SafeHostStatus()
    {
        if(hostApi==null)return null;
        try{return hostApi.GetStatus();}
        catch(Exception){return null;}
    }

    private bool LocalKnowledgeWritable()
    {
        if(!saveLoaded)return false;
        var status=SafeHostStatus();
        bool allowed=AlphaRuntimePolicy.CanWriteLocalKnowledge(status,Context.IsMultiplayer,saveLoaded,
            Context.IsWorldReady,Context.IsMainPlayer,Game1.player!=null);
        session.SetRuntimeWriteSuspended(!allowed&&session.Role==CodexSessionRole.Host);
        return allowed&&session.CanWriteSharedState;
    }

    private void RefreshRuntimeMode()
    {
        if(!saveLoaded)return;
        var status=SafeHostStatus();
        bool singlePlayer=AlphaRuntimePolicy.IsSinglePlayerStatus(status,Context.IsMultiplayer,
            Context.ScreenId!=0,requireSaveAvailable:false);
        session.SetRuntimeWriteSuspended(!singlePlayer);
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
        dayPracticeExperience=0;
        pendingExperienceFeedback=0;
        experienceFeedbackDueTick=long.MaxValue;
        lastObservedSkillLevel=null;
        announcedTechnologyNotices.Clear();
        lastProgressionWarning=null;
        nextProgressionBackfillTick=long.MaxValue;
    }

    internal void OnDayStarted()
    {
        if(!saveLoaded||session.Role!=CodexSessionRole.Host||!session.CanWriteSharedState)return;
        ObserveInventoryEncounter();
        ShowDailyPracticeSummary();
        PruneExpiredProgression();
        if(saveRetry.Dirty)saveRetry.ForceAttempt();
    }

    /// <summary>SMAPI 保存生命周期节点：先消费待处理知识事件，再对尚未落盘的共享状态尝试一次受节流重试。</summary>
    internal void OnSaving()
    {
        if(!saveLoaded||session.Role!=CodexSessionRole.Host||!session.CanWriteSharedState)return;
        ProcessPendingKnowledgeEvents(drainAll:true);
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
        if(saveLoaded&&tickCounter%30==0)RefreshRuntimeMode();
        bool localWritable=saveLoaded&&LocalKnowledgeWritable();
        if(localWritable)
        {
            if(pendingDelayTicks>0)
            {
                pendingDelayTicks--;
                if(pendingDelayTicks==0)ProcessPendingItems();
            }
            if(pendingKnowledgeEvents.Count>0)ProcessPendingKnowledgeEvents();
            if(tickCounter>=nextProgressionBackfillTick)ProcessProgressionBackfill();
            if(saveRetry.Dirty&&saveRetry.ShouldAttempt(tickCounter))FlushSharedState();
        }
        if(saveLoaded&&awaitingHostSave&&session.Role==CodexSessionRole.None&&tickCounter%60==0)
            TryAttachHostSave();
        if(saveLoaded&&localWritable&&knowledgeEventSource==null&&tickCounter%60==0)
            SubscribeKnowledgeEvents();
        if(saveLoaded&&tickCounter>=nextSkillObservationTick)
        {
            nextSkillObservationTick=tickCounter+60;
            ObserveSkillProgress();
        }
        if(saveLoaded&&session.Role==CodexSessionRole.Guest&&!session.IsSynchronized&&
            !Context.IsMultiplayer&&Context.IsWorldReady&&tickCounter>=nextGuestSyncRequestTick)
        {
            RequestHostSnapshot();
            nextGuestSyncRequestTick=tickCounter+600;
        }
        if(pendingExperienceFeedback>0)
        {
            if(!config.ShowExperienceFeedback)
            {
                pendingExperienceFeedback=0;
                experienceFeedbackDueTick=long.MaxValue;
            }
            else if(tickCounter>=experienceFeedbackDueTick)
            {
                FlushExperienceFeedback();
            }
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
        if(Context.IsMultiplayer)return;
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
        RefreshRuntimeMode();
        VarietyPageViewModel? varietyPage=null;
        try{varietyPage=VarietyPageProvider?.Invoke();}
        catch(Exception ex){monitor.Log($"Base variety page view model creation failed: {ex.GetType().Name}",LogLevel.Trace);}
        NpcPreferencePageViewModel? npcPreferencePage=null;
        try{npcPreferencePage=NpcPreferencePageProvider?.Invoke();}
        catch(Exception ex){monitor.Log($"Base NPC preference page view model creation failed: {ex.GetType().Name}",LogLevel.Trace);}
        var viewModel=new CodexViewModel(session,catalog,query,config,Text,MarkSharedDirty,null,
            ()=>OpenGeneBankRequested?.Invoke(),OverviewProvider,EvaluationService,
            EvaluationRuleSetProvider,
            session.Role==CodexSessionRole.Guest
                ?EvaluationAuthority.GuestUnverified
                :EvaluationAuthority.HostAuthoritative,
            ()=>Context.IsWorldReady?Constants.SaveFolderName??"default":"default",
            effectRanges,varietyPage:varietyPage,
            showDifficultyControls:!GmcmConfigIntegration.IsRegistered,
            npcPreferencePage:npcPreferencePage);
        message="Genetics codex view model created.";
        return viewModel;
    }

    /// <summary>GMCM 难度选项读取当前存档共享难度；未加载/客机使用默认显示值，修改仍由主机权威门禁拒绝。</summary>
    internal ResearchDifficulty CurrentDifficultyForMenu=>session.State?.Difficulty??ResearchDifficulty.Normal;

    /// <summary>记录成功送礼确认的 NPC 偏好发现；复用主机权威知识状态与有界持久化重试。</summary>
    internal NpcPreferenceDiscoveryCommitResult RecordNpcPreferenceDiscoveries(
        IReadOnlyList<NpcPreferenceDiscoveryEntry>? entries)
    {
        if(!saveLoaded)return new(CodexMutationResult.DeniedUnavailable,Array.Empty<NpcPreferenceDiscoveryEntry>());
        if(LocalKnowledgeWritable()&&session.Role==CodexSessionRole.Host&&session.State!=null)
        {
            var status=session.RecordNpcPreferenceDiscoveries(entries,out var added);
            if(status==CodexMutationResult.Applied)MarkSharedDirty();
            return new(status,added);
        }
        var denied=session.Role==CodexSessionRole.Guest
            ?CodexMutationResult.DeniedGuestReadOnly
            :CodexMutationResult.DeniedUnavailable;
        return new(denied,Array.Empty<NpcPreferenceDiscoveryEntry>());
    }

    /// <summary>读取当前共享 NPC 偏好发现快照；无存档时返回空集合。</summary>
    internal IReadOnlyList<NpcPreferenceDiscoveryEntry> CurrentNpcPreferenceDiscoveries=>
        session.State is { NpcPreferenceDiscoveries: { } entries }
            ?entries
            :Array.Empty<NpcPreferenceDiscoveryEntry>();

    /// <summary>GMCM 难度选项复用既有存档级主机权威变更与延迟持久化路径；未加载存档或非主机一律拒绝。</summary>
    internal CodexMutationResult TryChangeDifficulty(ResearchDifficulty difficulty)
    {
        if(!saveLoaded)return CodexMutationResult.DeniedUnavailable;
        if(!LocalKnowledgeWritable())return CodexMutationResult.DeniedUnavailable;
        if(session.Role==CodexSessionRole.Guest)return CodexMutationResult.DeniedGuestReadOnly;
        if(session.Role!=CodexSessionRole.Host||session.State==null||!session.IsWritable)
            return CodexMutationResult.DeniedUnavailable;
        var result=session.SetDifficulty(difficulty);
        if(result==CodexMutationResult.Applied)MarkSharedDirty();
        return result;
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
        if(entity==null)
        {
            message=Text.Text(MaterialInspectDecision.NoTargetMessageKey);
            return null;
        }
        HostMaterialEntityLookup lookup;
        try{lookup=inspection.InspectEntity(BaseOfficialContent.OwnerId,entity);}
        catch(Exception ex)
        {
            monitor.Log($"Base material detail inspection failed: {ex.GetType().Name}",LogLevel.Trace);
            lookup=new(HostMaterialLookupStatus.Unavailable);
        }
        // 详情入口仅检视 Host 已解析的合法已绑定材料；不把育种/工程/种质库资格当作检视资格，也不因难度可见性限制拒绝合法检视。
        var decision=MaterialInspectEntry.Evaluate(lookup);
        if(!decision.Allowed)
        {
            message=Text.Text(decision.MessageKey);
            return null;
        }
        if(lookup.Status==HostMaterialLookupStatus.Available&&lookup.Material!=null&&
            session.Role==CodexSessionRole.Host&&LocalKnowledgeWritable())
        {
            var observe=session.ObserveMaterial(lookup.Material,ObserveMode.Observe,catalog,query);
            if(observe==CodexMutationResult.Applied)MarkSharedDirty();
        }
        var displayName=entity is Item item?item.DisplayName:null;
        var difficulty=session.State?.Difficulty??ResearchDifficulty.Normal;
        MaterialEvaluationPresentationOptions? evaluationOptions=null;
        EvaluationRuleSet? ruleSet=null;
        try{ruleSet=EvaluationRuleSetProvider?.Invoke();}
        catch(Exception){ruleSet=null;}
        if(EvaluationService!=null&&ruleSet!=null&&ruleSet.IsTrusted)
        {
            string? category=entity is Item categoryItem
                ?TrustedItemCategoryResolver.FromItem(categoryItem)
                :null;
            evaluationOptions=new MaterialEvaluationPresentationOptions(EvaluationService,ruleSet,
                session.Role==CodexSessionRole.Guest
                    ?EvaluationAuthority.GuestUnverified
                    :EvaluationAuthority.HostAuthoritative,
                Context.IsWorldReady?Constants.SaveFolderName??"default":"default",category,effectRanges);
        }
        bool includeTasting=entity is Item&&lookup.Resolved&&
            lookup.Material?.Record?.Material?.Kind==GeneticMaterialKind.Individual;
        TastingKnowledgeView? tasting=includeTasting?ResolveTastingKnowledge(entity,lookup):null;
        MaterialVarietyPresentation? varietyPresentation=null;
        VarietyMaterialPanel? varietyPanel=null;
        if(lookup.Resolved&&lookup.Material?.Record?.Material!=null)
        {
            try
            {
                varietyPresentation=VarietyPresentation.ForMaterial(lookup.MaterialId,lookup.Material.Record,
                    session.State,catalog,query,difficulty,VarietyLookup);
            }
            catch(Exception ex)
            {
                monitor.Log($"Base material variety lookup failed: {ex.GetType().Name}",LogLevel.Trace);
            }
            bool canRegister=false;
            var registerVariety=RegisterVarietyFromEntity;
            if(registerVariety!=null&&
                lookup.Material.Record.Material.Kind==GeneticMaterialKind.Individual)
            {
                try{canRegister=IsVarietyRegistrationTarget?.Invoke(entity)??true;}
                catch(Exception){canRegister=false;}
            }
            if(canRegister&&registerVariety!=null)
            {
                var registrationTarget=entity;
                varietyPanel=new VarietyMaterialPanel(Text,name=>registerVariety(registrationTarget,name),
                    varietyPresentation);
            }
        }
        var presentation=CodexPresentation.BuildMaterial(lookup,displayName,catalog,query,session.State,
            difficulty,Text,null,evaluationOptions,tasting,includeTasting,variety:varietyPresentation,
            varietyPanel:varietyPanel);
        message=presentation.Available?"Material detail ready.":presentation.Detail.Note;
        return presentation.Detail;
    }

    private TastingKnowledgeView? ResolveTastingKnowledge(object? entity,HostMaterialEntityLookup lookup)
    {
        if(entity is not Item item||lookup.Material?.Record?.Material==null||catalog==null||query==null)
            return null;
        TastingSaveState? state;
        try{state=TastingStateProvider?.Invoke();}
        catch(Exception){state=null;}
        string? playerId=CurrentPlayerId;
        if(state==null||string.IsNullOrWhiteSpace(playerId))return null;
        var record=lookup.Material.Record;
        var genetic=record.Material;
        if(genetic.Kind!=GeneticMaterialKind.Individual)return null;
        var schema=catalog.Schemas.FirstOrDefault(candidate=>
            string.Equals(candidate.Identity.Id,genetic.Identity.Schema.Id,StringComparison.Ordinal)&&
            candidate.Identity.Version==genetic.Identity.Schema.Version);
        if(schema==null)return null;
        try
        {
            var validation=query.Validate(record);
            if(validation==null||validation.Count!=0)return null;
            var view=SmapiTastingRuntimeProbe.BuildItemView(item);
            if(!TastingStackFingerprint.TryCreate(new TastingStackInput(view,record,schema,true),
                out var identity,out _)||identity==null)return null;
            return TastingReadOnlyQuery.Find(state,playerId,identity);
        }
        catch(Exception)
        {
            return null;
        }
    }

    /// <summary>玩家查看种质库材料时按 B2 规则记录可观察知识；不新增 B5 基因检测或未掌握信息。</summary>
    internal bool ObserveBankMaterial(TrackedMaterial? material)
    {
        if(!saveLoaded||session.Role!=CodexSessionRole.Host||!LocalKnowledgeWritable()||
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

    /// <summary>当前活动菜单是否为原版背包页（独立 InventoryPage 或 GameMenu 背包标签页）。</summary>
    internal static bool IsVanillaInventoryOpen()
    {
        var menu=Game1.activeClickableMenu;
        if(menu is InventoryPage)return true;
        return menu is GameMenu gameMenu&&gameMenu.currentTab==GameMenu.inventoryTab&&
            gameMenu.GetCurrentPage() is InventoryPage;
    }

    internal static bool IsVanillaInspectMenuOpen()=>
        IsVanillaInventoryOpen()||Game1.activeClickableMenu is ItemGrabMenu;

    private static InventoryPage? ActiveVanillaInventoryPage()
    {
        var menu=Game1.activeClickableMenu;
        if(menu is InventoryPage page)return page;
        if(menu is GameMenu gameMenu&&gameMenu.currentTab==GameMenu.inventoryTab)
            return gameMenu.GetCurrentPage() as InventoryPage;
        return null;
    }

    /// <summary>
    /// 原版背包或箱子检视仅读取鼠标悬停槽中的当前存活物品；空槽返回 null，
    /// 不回退到手持/游标物品、世界作物或过期的悬停缓存，也不修改物品或绑定。
    /// </summary>
    internal Item? ResolveOpenInventoryHoveredItem()
    {
        if(!saveLoaded||!Context.IsWorldReady||Game1.player==null)return null;
        if(Game1.activeClickableMenu is ItemGrabMenu grab)
        {
            // Resolve only the two displayed inventories, never the held/cursor or previous hover item.
            return ResolveHoveredContainerItem(grab.ItemsToGrabMenu)??
                ResolveHoveredContainerItem(grab.inventory);
        }
        var page=ActiveVanillaInventoryPage();
        if(page?.inventory==null)return null;
        var hovered=page.inventory.getItemAt(Game1.getMouseX(),Game1.getMouseY());
        var player=Game1.player;
        return InventoryInspectTarget.Select(InventoryInspectTarget.IsInventoryMenu(
                Game1.activeClickableMenu is InventoryPage,
                Game1.activeClickableMenu is GameMenu,PageTab(),GameMenu.inventoryTab),
            hovered,item=>player.Items.Any(slot=>ReferenceEquals(slot,item)));
    }

    private static Item? ResolveHoveredContainerItem(InventoryMenu? menu)
    {
        if(menu?.actualInventory==null)return null;
        var hovered=menu.getItemAt(Game1.getMouseX(),Game1.getMouseY());
        return InventoryInspectTarget.Select(true,hovered,
            item=>menu.actualInventory.Any(slot=>ReferenceEquals(slot,item)));
    }

    private static int PageTab()=>Game1.activeClickableMenu is GameMenu gameMenu?gameMenu.currentTab:-1;

    internal object? ResolveInspectTarget()
    {
        if(!saveLoaded||!Context.IsWorldReady||Game1.player==null)return null;
        // 背包或箱子打开时仅解析当前悬停槽物品；空槽/普通物/工具绝不回退到手持物品或世界植株。
        if(IsVanillaInspectMenuOpen())return ResolveOpenInventoryHoveredItem();
        if(Game1.activeClickableMenu!=null)return null;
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
        if(!saveLoaded||!config.ShowGeneticTooltips||!Context.IsWorldReady)return null;
        // 普通物品悬停每帧仅在 Shift 按住时进入；无遗传/载体绑定键时直接返回，避免无意义排序与 SHA-256。
        if(item==null||(!item.modData.ContainsKey(TastingContract.MaterialBindingKey)&&
            !item.modData.ContainsKey(TastingContract.CarrierBindingKey)))return null;
        if(session.Role==CodexSessionRole.Guest)
            return Text.Text(GeneticTooltipRules.HostOnlyKey);
        if(session.Role!=CodexSessionRole.Host||!session.HasState||catalog==null||query==null||
            inspection==null)return null;
        string signature=TooltipSignature(item);
        long hostRevision=inspection.InspectionRevision;
        if(tooltipCache.TryGet(item,signature,hostRevision,cacheVersion,out var cached))return cached;
        string? suffix=null;
        try
        {
            var lookup=inspection.InspectEntity(BaseOfficialContent.OwnerId,item);
            var identity=GeneticEntityIdentity.Classify(lookup,catalog,item.QualifiedItemId);
            if(lookup.Resolved&&lookup.Material!=null)
            {
                // 摘要求值保持只读，不因悬停写入图鉴知识或触发持久化。
                var difficulty=session.State?.Difficulty??ResearchDifficulty.Normal;
                var hint=config.ShowInspectHints?config.InspectKey:null;
                MaterialVarietyPresentation? varietyPresentation=null;
                try
                {
                    varietyPresentation=VarietyPresentation.ForMaterial(lookup.MaterialId,lookup.Material.Record,
                        session.State,catalog,query,difficulty,VarietyLookup);
                }
                catch(Exception ex)
                {
                    monitor.Log($"Base tooltip variety lookup failed: {ex.GetType().Name}",LogLevel.Trace);
                }
                MaterialPresentation presentation;
                try
                {
                    presentation=CodexPresentation.BuildMaterial(lookup,item.DisplayName,catalog,query,session.State,
                        difficulty,Text,hint,variety:varietyPresentation);
                }
                catch(Exception ex)
                {
                    monitor.Log($"Base genetic tooltip presentation failed: {ex.GetType().Name}",LogLevel.Trace);
                    var failed=GeneticTooltipRules.RenderFailed(Text);
                    tooltipCache.Set(item,signature,hostRevision,cacheVersion,failed.Suffix);
                    return failed.Suffix;
                }
                bool restricted=!string.IsNullOrWhiteSpace(presentation.Detail.Note)&&
                    string.Equals(presentation.Detail.Note,Text.Text("material.note.restricted"),
                        StringComparison.Ordinal);
                suffix=GeneticTooltipRules.ForResolved(presentation.Available,presentation.TooltipSuffix,
                    restricted,Text).Suffix;
            }
            else
            {
                var outcome=GeneticTooltipRules.ForUnresolved(lookup.Status,identity,Text);
                suffix=outcome.Suffix;
            }
        }
        catch(Exception ex)
        {
            monitor.Log($"Base genetic tooltip evaluation failed: {ex.GetType().Name}",LogLevel.Trace);
            suffix=GeneticTooltipRules.QueryFailed(Text).Suffix;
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
        if(e==null||!saveLoaded||session.Role!=CodexSessionRole.Host||!LocalKnowledgeWritable())return;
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
        string? candidateOwner=Context.IsMainPlayer&&Context.IsWorldReady&&Game1.player!=null
            ?Game1.player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture)
            :null;
        int eventDay=Context.IsWorldReady
            ?(int)Math.Min(int.MaxValue,(long)Game1.stats.DaysPlayed)
            :0;
        pendingKnowledgeEvents.Enqueue(new KnowledgeEvent(e.Type,e.SubjectId??string.Empty,e.Payload,
            e.TransactionId??string.Empty,e.Index,candidateOwner,eventDay));
        pendingKnowledgePayloadChars+=e.Payload.Length;
    }

    private sealed record PlannedKnowledgeEvent(
        KnowledgeEvent Item,KnowledgeEventResult Knowledge,ProgressionPlan? Plan,bool Registered);

    private const int KnowledgeEventBudgetMilliseconds=4;

    /// <summary>
    /// 有界批处理：每个 tick 最多 32 条且默认约 4ms 预算；保存阶段可一次性排空当前有界队列。
    /// 合法事件留在队列中等待下一批，不会因时间预算被丢弃。
    /// </summary>
    private void ProcessPendingKnowledgeEvents(bool drainAll=false)
    {
        if(pendingKnowledgeEvents.Count==0)return;
        if(!saveLoaded||session.Role!=CodexSessionRole.Host||!LocalKnowledgeWritable()||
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
        var progressionConfig=ProgressionConfigProvider?.Invoke();
        if(progressionConfig==null||!progressionConfig.Valid())
        {
            progressionConfig=ProgressionConfig.Default();
            LogProgressionIssue("Base progression configuration is missing or invalid; safe default progression settings are used.");
        }
        bool settlementEnabled=progressionConfig.RealExperienceSettlementEnabled;
        var gateway=SkillGateway;
        bool gatewayAvailable=gateway!=null&&SafeGatewayAvailable(gateway);
        int currentDay=(int)Math.Min(int.MaxValue,(long)Game1.stats.DaysPlayed);
        string? currentPlayerId=CurrentPlayerId;
        var batch=new List<KnowledgeEvent>();
        long budgetStart=Stopwatch.GetTimestamp();
        double budgetTicks=KnowledgeEventBudgetMilliseconds*Stopwatch.Frequency/1000.0;
        while(pendingKnowledgeEvents.Count>0&&batch.Count<32)
        {
            var item=pendingKnowledgeEvents.Dequeue();
            pendingKnowledgePayloadChars=Math.Max(0,pendingKnowledgePayloadChars-item.Payload.Length);
            batch.Add(item);
            // 队列接近上限时放弃本帧时间预算，避免正常高峰事件因积压而触及有界丢弃。
            if(!drainAll&&pendingKnowledgeEvents.Count<MaximumPendingKnowledgeEvents-32&&
                Stopwatch.GetTimestamp()-budgetStart>=budgetTicks)break;
        }
        if(PerformanceDiagnostics.Enabled)
        {
            PerformanceDiagnostics.Increment("base.knowledge.batch");
            PerformanceDiagnostics.Increment("base.knowledge.event",batch.Count);
        }
        long handleStart=PerformanceDiagnostics.Enabled?Stopwatch.GetTimestamp():0;
        bool changed=ProcessKnowledgeEventBatch(batch,resources,progressionConfig,settlementEnabled,
            gateway,gatewayAvailable,currentDay,currentPlayerId);
        if(handleStart!=0)PerformanceDiagnostics.Stop("base.knowledge.handle.ms",handleStart);
        if(changed)MarkSharedDirty();
    }

    /// <summary>
    /// 先在独立临时会话中顺序规划整批事件，最后一次规范编码/登记/落盘后再逐项调用技能接口；
    /// 任何临时规划失败或容量边界拒绝时回退到逐事件原路径，确保经验数量、职业加成与防重复语义不变。
    /// </summary>
    private bool ProcessKnowledgeEventBatch(IReadOnlyList<KnowledgeEvent> batch,IGeneticsResources resources,
        ProgressionConfig progressionConfig,bool settlementEnabled,ISkillExperienceGateway? gateway,
        bool gatewayAvailable,int currentDay,string? currentPlayerId)
    {
        var working=new CodexSession();
        bool planningFailed=false;
        bool adoptedWithoutEncode=false;
        var planned=new List<PlannedKnowledgeEvent>(batch.Count);
        CodexSaveState? normalized=null;
        string? encodedJson=null;
        try
        {
            working.LoadHost(CodexSaveStateCodec.Normalize(session.State!),true,"progression-batch");
            foreach(var item in batch)
            {
                TrackedMaterial? FindMaterial(string? id)
                {
                    if(string.IsNullOrWhiteSpace(id))return null;
                    try{return resources.FindMaterial(id);}
                    catch(Exception){return null;}
                }
                var knowledge=CodexKnowledgeEvents.ProcessDetailed(working,catalog,query,FindMaterial,item.Type,
                    item.SubjectId,item.Payload);
                ProgressionPlan? plan=null;
                bool registered=false;
                try
                {
                    var input=ProgressionEventReader.Read(item.Type,item.SubjectId,item.Payload,item.TransactionId,
                        item.Index,item.CandidateOwnerId,item.EventDay,currentDay,knowledge,FindMaterial,catalog,query,
                        BatchOutputsResolver);
                    if(input!=null&&currentPlayerId!=null&&
                        string.Equals(input.OwnerPlayerId,currentPlayerId,StringComparison.Ordinal))
                    {
                        bool hasResearcher=false;
                        if(gatewayAvailable&&gateway!=null)
                        {
                            try{hasResearcher=gateway.HasProfession("researcher");}
                            catch(Exception){hasResearcher=false;}
                        }
                        plan=ProgressionEngine.Plan(working.State,progressionConfig,SkillConfig.Effects,
                            settlementEnabled,gatewayAvailable,input,hasResearcher);
                        if(plan.Status==ProgressionPlanStatus.Prepared&&plan.CandidateState!=null)
                        {
                            if(working.TryStageProgressionCandidate(plan.CandidateState)!=
                                CodexMutationResult.Applied)
                            {
                                planningFailed=true;
                                break;
                            }
                            registered=true;
                        }
                    }
                }
                catch(Exception)
                {
                    // 临时工作会话可能已有部分知识变更；回退到逐事件原路径会从真实会话重新处理整批。
                    planningFailed=true;
                    break;
                }
                planned.Add(new(item,knowledge,plan,registered));
            }
            if(!planningFailed)
            {
                bool anyChange=planned.Any(entry=>entry.Knowledge.Changed||entry.Registered);
                if(!anyChange)return false;
                if(planned.Any(entry=>entry.Registered))
                {
                    normalized=CodexSaveStateCodec.Normalize(working.State!);
                    if(session.TryApplyNormalizedProgression(normalized,out encodedJson)!=
                        CodexMutationResult.Applied)
                    {
                        planningFailed=true;
                        normalized=null;
                    }
                }
                else
                {
                    // 仅知识变更沿用原先的实时写入语义：此处不额外强制整份编码，保存/刷新阶段仍按既有路径校验落盘。
                    if(session.TryStageProgressionCandidate(working.State)!=
                        CodexMutationResult.Applied)planningFailed=true;
                    else adoptedWithoutEncode=true;
                }
            }
        }
        catch(Exception ex)
        {
            planningFailed=true;
            LogProgressionIssue($"Base progression batch planning failed safely: {ex.GetType().Name}.");
        }
        if(planningFailed||(!adoptedWithoutEncode&&normalized==null))
        {
            if(PerformanceDiagnostics.Enabled)PerformanceDiagnostics.Increment("base.knowledge.batch_fallback");
            return ProcessKnowledgeEventsLegacy(batch,resources,progressionConfig,settlementEnabled,gateway,
                gatewayAvailable,currentDay,currentPlayerId);
        }

        bool needsStaging=planned.Any(entry=>entry.Registered&&entry.Plan?.ShouldCallSkill==true);
        bool persisted=true;
        if(needsStaging)
            persisted=TryPersistProgressionStaging("event batch",encodedJson);
        bool changed=false;
        foreach(var entry in planned)
        {
            var plan=entry.Plan;
            if(entry.Knowledge.Changed)changed=true;
            if(plan==null)continue;
            if(plan.Status is ProgressionPlanStatus.LimitReached or ProgressionPlanStatus.Unavailable)
            {
                LogProgressionIssue($"Base progression event was not settled ({plan.Status}:{plan.Error}); no experience was granted.");
                continue;
            }
            if(!entry.Registered)continue;
            changed=true;
            if(!string.IsNullOrEmpty(plan.Error))
                LogProgressionIssue($"Base progression practice settlement was skipped ({plan.Error}); permanent research facts in the same event remain eligible.");
            ProgressionExecutionResult execution;
            if(plan.ShouldCallSkill&&!persisted)
                execution=new(CodexMutationResult.Applied,true,false,null,false,"pre_settlement_persistence_failed");
            else if(plan.ShouldCallSkill)
            {
                ExperienceApplyResult callResult;
                if(gateway==null)callResult=ExperienceApplyResult.Unavailable;
                else
                {
                    try{callResult=gateway.TryAddExperienceOnce(plan.TotalExperience);}
                    catch(Exception){callResult=ExperienceApplyResult.Uncertain;}
                }
                bool marked=callResult==ExperienceApplyResult.Applied&&
                    session.MarkResearchSettlementOutcome(plan.AwardIdsToGrant,true);
                execution=new(CodexMutationResult.Applied,true,true,callResult,marked,string.Empty);
            }
            else execution=new(CodexMutationResult.Applied,true,false,null,false,string.Empty);
            bool callSucceeded=execution.Called&&execution.CallResult==ExperienceApplyResult.Applied;
            if(execution.Called&&!callSucceeded)
                LogProgressionIssue($"Base progression experience settlement was not confirmed ({execution.CallResult}); registered state is retained and no automatic retry or compensation will be attempted.");
            else if(!execution.Called)
                LogProgressionIssue($"Base progression experience settlement was not called ({execution.Error}); registered state is retained without automatic retry.");
            if(execution.Called&&callSucceeded&&!execution.MarkedGranted)
                LogProgressionIssue("Base progression settlement result could not be marked as granted; reward remains consumed at-most-once.");
            if(plan.PracticeExperience>0&&execution.Called&&callSucceeded)
                dayPracticeExperience=(int)Math.Min(int.MaxValue,(long)dayPracticeExperience+plan.PracticeExperience);
            DeliverProgressionFeedback(plan,execution,settlementEnabled);
            pendingUiRefresh=true;
        }
        return changed;
    }

    /// <summary>原逐事件结算路径（容量边界与临时规划失败时的保守回退）。</summary>
    private bool ProcessKnowledgeEventsLegacy(IReadOnlyList<KnowledgeEvent> batch,IGeneticsResources resources,
        ProgressionConfig progressionConfig,bool settlementEnabled,ISkillExperienceGateway? gateway,
        bool gatewayAvailable,int currentDay,string? currentPlayerId)
    {
        bool changed=false;
        foreach(var item in batch)
        {
            TrackedMaterial? FindMaterial(string? id)
            {
                if(string.IsNullOrWhiteSpace(id))return null;
                try{return resources.FindMaterial(id);}
                catch(Exception){return null;}
            }
            var knowledge=CodexKnowledgeEvents.ProcessDetailed(session,catalog,query,FindMaterial,item.Type,
                item.SubjectId,item.Payload);
            bool outcome=knowledge.Changed;
            try
            {
                var input=ProgressionEventReader.Read(item.Type,item.SubjectId,item.Payload,item.TransactionId,
                    item.Index,item.CandidateOwnerId,item.EventDay,currentDay,knowledge,FindMaterial,catalog,query,
                    BatchOutputsResolver);
                if(input!=null&&currentPlayerId!=null&&
                    string.Equals(input.OwnerPlayerId,currentPlayerId,StringComparison.Ordinal))
                {
                    bool hasResearcher=false;
                    if(gatewayAvailable&&gateway!=null)
                    {
                        try{hasResearcher=gateway.HasProfession("researcher");}
                        catch(Exception){hasResearcher=false;}
                    }
                    var plan=ProgressionEngine.Plan(session.State,progressionConfig,SkillConfig.Effects,
                        settlementEnabled,gatewayAvailable,input,hasResearcher);
                    if(plan.Status==ProgressionPlanStatus.Prepared&&plan.CandidateState!=null)
                    {
                        if(!string.IsNullOrEmpty(plan.Error))
                            LogProgressionIssue($"Base progression practice settlement was skipped ({plan.Error}); permanent research facts in the same event remain eligible.");
                        var execution=ProgressionSettlementCoordinator.Execute(session,plan,gateway,
                            ()=>TryPersistProgressionStaging("event "+item.Type));
                        if(execution.Registered)
                        {
                            outcome=true;
                            bool callSucceeded=execution.Called&&execution.CallResult==ExperienceApplyResult.Applied;
                            if(execution.Called&&!callSucceeded)
                                LogProgressionIssue($"Base progression experience settlement was not confirmed ({execution.CallResult}); registered state is retained and no automatic retry or compensation will be attempted.");
                            else if(!execution.Called)
                                LogProgressionIssue($"Base progression experience settlement was not called ({execution.Error}); registered state is retained without automatic retry.");
                            if(execution.Called&&callSucceeded&&!execution.MarkedGranted)
                                LogProgressionIssue("Base progression settlement result could not be marked as granted; reward remains consumed at-most-once.");
                            if(plan.PracticeExperience>0&&execution.Called&&callSucceeded)
                                dayPracticeExperience=(int)Math.Min(int.MaxValue,(long)dayPracticeExperience+plan.PracticeExperience);
                            DeliverProgressionFeedback(plan,execution,settlementEnabled);
                            pendingUiRefresh=true;
                        }
                        else
                        {
                            LogProgressionIssue($"Base progression registration was not applied ({execution.Registration}); experience settlement was skipped from this event.");
                        }
                    }
                    else if(plan.Status is ProgressionPlanStatus.LimitReached or ProgressionPlanStatus.Unavailable)
                    {
                        LogProgressionIssue($"Base progression event was not settled ({plan.Status}:{plan.Error}); no experience was granted.");
                    }
                }
            }
            catch(Exception ex)
            {
                LogProgressionIssue($"Base progression event processing failed safely: {ex.GetType().Name}.");
            }
            if(outcome)changed=true;
        }
        return changed;
    }

    /// <summary>当前单人主机 Base 本地奖励结算上下文是否可尝试写入 Commission 经验；不要求 Host 事务门禁开启。</summary>
    internal bool CanSettleCommissionReward()=>
        saveLoaded&&session.Role==CodexSessionRole.Host&&LocalKnowledgeWritable()&&
        session.State!=null&&catalog!=null&&query!=null&&hostApi!=null&&Context.IsWorldReady&&
        CurrentPlayerId!=null;

    /// <summary>
    /// 检查稳定 Commission 事实键是否已在既有科研奖励记录中登记（含 Unsettled/Attempted/Granted）；
    /// 仅用于避免对同一任务实例重复调用结算，不用于推断材料消耗或任务完成状态。
    /// </summary>
    internal bool CommissionRewardRecorded(string factKey)
    {
        if(!ContributionIdentity.ValidToken(factKey)||factKey.Length>512)return false;
        if(!saveLoaded||session.Role!=CodexSessionRole.Host||session.State==null)return false;
        string? playerId=CurrentPlayerId;
        if(playerId==null)return false;
        return session.State.ResearchAwards.Any(award=>award!=null&&
            award.Kind==ResearchKind.Commission&&
            string.Equals(award.FactKey,factKey,StringComparison.Ordinal)&&
            string.Equals(award.PlayerId,playerId,StringComparison.Ordinal));
    }

    /// <summary>
    /// Alpha R6 育种委托经验结算：复用既有 Commission 科研事实、固定基础值范围校验、
    /// 不可重复领取登记与 SpaceCore 至多一次调用契约；稳定事实键确保保存恢复/重复触发不重复发放。
    /// </summary>
    internal bool SettleCommissionReward(string factKey,int baseExperience)
    {
        if(!CanSettleCommissionReward())return false;
        if(!ContributionIdentity.ValidToken(factKey)||factKey.Length>512||baseExperience<=0)return false;
        try
        {
            var progressionConfig=ProgressionConfigProvider?.Invoke();
            if(progressionConfig==null||!progressionConfig.Valid())
            {
                progressionConfig=ProgressionConfig.Default();
                LogProgressionIssue("Base progression configuration is missing or invalid; safe default progression settings are used for commission rewards.");
            }
            bool settlementEnabled=progressionConfig.RealExperienceSettlementEnabled;
            var gateway=SkillGateway;
            bool gatewayAvailable=gateway!=null&&SafeGatewayAvailable(gateway);
            int currentDay=(int)Math.Min(int.MaxValue,(long)Game1.stats.DaysPlayed);
            string? currentPlayerId=CurrentPlayerId;
            if(currentPlayerId==null)return false;
            bool hasResearcher=false;
            if(gatewayAvailable&&gateway!=null)
            {
                try{hasResearcher=gateway.HasProfession("researcher");}
                catch(Exception){hasResearcher=false;}
            }
            var input=new ProgressionEventInput(currentPlayerId,currentDay,currentDay,
                new[]{new ResearchFact(ResearchKind.Commission,factKey,baseExperience)},null);
            var plan=ProgressionEngine.Plan(session.State,progressionConfig,SkillConfig.Effects,
                settlementEnabled,gatewayAvailable,input,hasResearcher);
            if(plan.Status==ProgressionPlanStatus.NoChange)return true;
            if(plan.Status!=ProgressionPlanStatus.Prepared||plan.CandidateState==null)
            {
                LogProgressionIssue($"Base commission progression was not prepared ({plan.Status}:{plan.Error}); no experience was granted.");
                return false;
            }
            var execution=ProgressionSettlementCoordinator.Execute(session,plan,gateway,
                ()=>TryPersistProgressionStaging("commission "+factKey));
            if(!execution.Registered)
            {
                LogProgressionIssue($"Base commission progression registration was not applied ({execution.Registration}); experience settlement was skipped.");
                return false;
            }
            bool callSucceeded=execution.Called&&execution.CallResult==ExperienceApplyResult.Applied;
            if(execution.Called&&!callSucceeded)
                LogProgressionIssue($"Base commission experience settlement was not confirmed ({execution.CallResult}); registered state is retained and no automatic retry or compensation will be attempted.");
            else if(!execution.Called)
                LogProgressionIssue($"Base commission experience settlement was not called ({execution.Error}); registered state is retained without automatic retry.");
            if(execution.Called&&callSucceeded&&!execution.MarkedGranted)
                LogProgressionIssue("Base commission settlement result could not be marked as granted; reward remains consumed at-most-once.");
            DeliverProgressionFeedback(plan,execution,settlementEnabled);
            pendingUiRefresh=true;
            MarkSharedDirty();
            return true;
        }
        catch(Exception ex)
        {
            LogProgressionIssue($"Base commission progression settlement failed safely: {ex.GetType().Name}.");
            return false;
        }
    }

    private void LogProgressionIssue(string message)
    {
        if(string.Equals(lastProgressionWarning,message,StringComparison.Ordinal))return;
        lastProgressionWarning=message;
        monitor.Log(message,LogLevel.Warn);
    }

    private static bool SafeGatewayAvailable(ISkillExperienceGateway gateway)
    {
        try{return gateway.IsAvailable;}
        catch(Exception){return false;}
    }

    private void DeliverProgressionFeedback(ProgressionPlan plan,ProgressionExecutionResult execution,
        bool settlementEnabled)
    {
        if(plan==null||execution==null)return;
        try
        {
            bool success=execution.Called&&execution.CallResult==ExperienceApplyResult.Applied;
            if(plan.IsBackfill)
            {
                if(success)
                    QueueExperienceFeedback(plan.TotalExperience);
                else if(execution.Registered)
                    ShowHud(Text.Text(execution.Called
                        ?"progression.notice.settlement-pending"
                        :"progression.notice.settlement-deferred"));
                return;
            }
            if(!settlementEnabled)
            {
                if(plan.NewAwards.Count<=0)return;
                bool majorDisabled=plan.NewAwards.Any(award=>ProgressionEngine.IsMajorBreakthrough(award.Kind));
                string disabledKey=majorDisabled
                    ?"progression.notice.breakthrough-disabled":"progression.notice.research-disabled";
                ShowHud(Text.Format(disabledKey,plan.NewAwards.Count));
                return;
            }
            bool research=plan.ResearchExperience>0&&plan.NewAwards.Count>0;
            if(plan.ShouldCallSkill&&!success&&execution.Registered)
            {
                ShowHud(Text.Text(execution.Called
                    ?"progression.notice.settlement-pending"
                    :"progression.notice.settlement-deferred"));
                return;
            }
            if(research)
            {
                bool major=plan.NewAwards.Any(award=>ProgressionEngine.IsMajorBreakthrough(award.Kind));
                ShowHud(Text.Format(major
                    ?"progression.notice.research-xp-breakthrough"
                    :"progression.notice.research-xp",plan.ResearchExperience,plan.NewAwards.Count));
            }
            else if(plan.NewAwards.Count>0)
            {
                bool major=plan.NewAwards.Any(award=>ProgressionEngine.IsMajorBreakthrough(award.Kind));
                ShowHud(Text.Format(major
                    ?"progression.notice.breakthrough":"progression.notice.research",plan.NewAwards.Count));
            }
            if(success)
            {
                // 科研发现提示已展示实际科研经验时，仅对尚未展示的实践经验（或兜底剩余经验）排队独立增长提示。
                int alreadyNotified=research?plan.ResearchExperience:0;
                int independent=Math.Max(0,plan.TotalExperience-alreadyNotified);
                if(independent>0)QueueExperienceFeedback(independent);
            }
        }
        catch(Exception ex)
        {
            monitor.Log($"Base progression feedback failed: {ex.GetType().Name}.",LogLevel.Trace);
        }
    }

    /// <summary>将实际成功发放的经验加入约 1 秒内存聚合窗口；不写存档、不修改经验结算。</summary>
    private void QueueExperienceFeedback(int actualExperience)
    {
        if(actualExperience<=0||!config.ShowExperienceFeedback)return;
        if(pendingExperienceFeedback<=0)
            experienceFeedbackDueTick=tickCounter+ExperienceFeedbackAggregationTicks;
        pendingExperienceFeedback=(int)Math.Min(int.MaxValue,
            (long)pendingExperienceFeedback+actualExperience);
    }

    /// <summary>输出一条聚合后的技能图标经验增长 HUD；关闭配置时静默丢弃且不影响经验本身。</summary>
    private void FlushExperienceFeedback()
    {
        int amount=pendingExperienceFeedback;
        pendingExperienceFeedback=0;
        experienceFeedbackDueTick=long.MaxValue;
        if(amount<=0||!config.ShowExperienceFeedback)return;
        try
        {
            Texture2D? icon=null;
            try{icon=SkillIconTextureProvider?.Invoke();}catch(Exception){icon=null;}
            GeneticsExperienceHud.ShowGain(Text.Format("progression.notice.experience-gain",amount),icon);
        }
        catch(Exception ex)
        {
            monitor.Log($"Base experience feedback failed: {ex.GetType().Name}.",LogLevel.Trace);
        }
    }

    /// <summary>在调用 SpaceCore 前同步落盘候选结算状态，缩小异常窗口并保证不确定状态不被自动重试。</summary>
    private bool TryPersistProgressionStaging(string context,string? encoded=null)
    {
        if(session.Role!=CodexSessionRole.Host||session.State==null||!session.CanWriteSharedState)
            return false;
        try
        {
            encoded??=CodexSaveStateCodec.Encode(session.State);
            helper.Data.WriteSaveData(CodexSaveMigration.CurrentSaveDataKey,encoded);
            if(PerformanceDiagnostics.Enabled)PerformanceDiagnostics.Increment("base.progression.persist");
            saveRetry.MarkSuccess();
            return true;
        }
        catch(Exception ex)
        {
            saveRetry.MarkDirty(tickCounter);
            LogProgressionIssue($"Base progression staging state could not be persisted before settlement ({context}): {ex.GetType().Name}; experience call skipped and Attempted state retained without automatic retry.");
            return false;
        }
    }

    /// <summary>
    /// 对旧版已登记但未结算的科研事实执行受控补发：仅处理当前玩家、可确定基础值且仍为 Unsettled 的记录。
    /// 先持久化 Attempted 状态，再调用一次 SpaceCore；成功标记 Granted，失败/不确定不重试。
    /// </summary>
    private void ProcessProgressionBackfill()
    {
        if(session.Role!=CodexSessionRole.Host||session.State==null||!LocalKnowledgeWritable())
        {
            nextProgressionBackfillTick=tickCounter+60;
            return;
        }
        var progressionConfig=ProgressionConfigProvider?.Invoke();
        if(progressionConfig==null||!progressionConfig.Valid())
        {
            progressionConfig=ProgressionConfig.Default();
            LogProgressionIssue("Base progression configuration is missing or invalid; safe defaults are used for historical research settlement.");
        }
        if(!progressionConfig.RealExperienceSettlementEnabled)
        {
            nextProgressionBackfillTick=tickCounter+600;
            return;
        }
        var gateway=SkillGateway;
        if(gateway==null||!SafeGatewayAvailable(gateway))
        {
            LogProgressionIssue("Base progression backfill is waiting for the SpaceCore skill gateway to become available.");
            nextProgressionBackfillTick=tickCounter+60;
            return;
        }
        string? owner=CurrentPlayerId;
        if(!Context.IsWorldReady||string.IsNullOrWhiteSpace(owner))
        {
            nextProgressionBackfillTick=tickCounter+60;
            return;
        }
        bool hasResearcher=false;
        try{hasResearcher=gateway.HasProfession("researcher");}
        catch(Exception){hasResearcher=false;}
        var plan=ProgressionEngine.PlanResearchBackfill(session.State,progressionConfig,SkillConfig.Effects,
            true,true,owner,hasResearcher);
        if(plan.Status==ProgressionPlanStatus.NoChange)
        {
            if(plan.DeferredUnsettledCount>0||plan.UnresolvableUnsettledCount>0)
                LogProgressionIssue($"Base progression backfill left {plan.DeferredUnsettledCount} unsettled award(s) for other players and {plan.UnresolvableUnsettledCount} unresolvable award(s) unchanged.");
            int attempted=session.State.ResearchAwards.Count(award=>award!=null&&
                award.RewardState==ResearchRewardState.Attempted);
            if(attempted>0)
                LogProgressionIssue($"Base progression found {attempted} research award(s) in uncertain Attempted state; they are retained without automatic retry.");
            nextProgressionBackfillTick=long.MaxValue;
            return;
        }
        if(plan.Status!=ProgressionPlanStatus.Prepared||plan.CandidateState==null)
        {
            LogProgressionIssue($"Base progression backfill was not prepared ({plan.Status}:{plan.Error}); no experience was granted.");
            nextProgressionBackfillTick=long.MaxValue;
            return;
        }
        var execution=ProgressionSettlementCoordinator.Execute(session,plan,gateway,
            ()=>TryPersistProgressionStaging("historical backfill"));
        if(!execution.Registered)
        {
            LogProgressionIssue($"Base progression backfill registration was not applied ({execution.Registration}); no experience was granted.");
            nextProgressionBackfillTick=long.MaxValue;
            return;
        }
        bool callSucceeded=execution.Called&&execution.CallResult==ExperienceApplyResult.Applied;
        if(execution.Called&&!callSucceeded)
            LogProgressionIssue($"Base progression backfill settlement was not confirmed ({execution.CallResult}); registered state is retained and no automatic retry or duplicate grant will be attempted.");
        else if(!execution.Called)
            LogProgressionIssue($"Base progression backfill was not called ({execution.Error}); registered state is retained without automatic retry.");
        if(execution.Called&&callSucceeded&&!execution.MarkedGranted)
            LogProgressionIssue("Base progression backfill result could not be marked as granted; reward remains consumed at-most-once.");
        if(callSucceeded)
            monitor.Log($"Base progression backfilled {plan.BackfilledAwardCount} previous research award(s) for +{plan.ResearchExperience} research experience.",LogLevel.Info);
        DeliverProgressionFeedback(plan,execution,true);
        pendingUiRefresh=true;
        if(callSucceeded)MarkSharedDirty();
        // 继续处理下一批旧版未结算记录；下一轮若无剩余记录会自行停止并记录剩余不可解析状态。
        nextProgressionBackfillTick=tickCounter+1;
    }

    private void ShowDailyPracticeSummary()
    {
        int earned=dayPracticeExperience;
        dayPracticeExperience=0;
        if(earned<=0)return;
        try
        {
            var progressionConfig=ProgressionConfigProvider?.Invoke();
            if(progressionConfig!=null&&progressionConfig.Valid()&&
                progressionConfig.DailyPracticeSummaryEnabled)
                ShowHud(Text.Format("progression.notice.practice-summary",earned));
        }
        catch(Exception ex)
        {
            monitor.Log($"Base daily practice summary failed: {ex.GetType().Name}",LogLevel.Trace);
        }
    }

    private void PruneExpiredProgression()
    {
        try
        {
            int currentDay=(int)Math.Min(int.MaxValue,(long)Game1.stats.DaysPlayed);
            if(session.PruneProgression(currentDay)==CodexMutationResult.Applied)
            {
                pendingUiRefresh=true;
                MarkSharedDirty();
            }
        }
        catch(Exception ex)
        {
            monitor.Log($"Base progression cleanup failed: {ex.GetType().Name}",LogLevel.Trace);
        }
    }

    private void ObserveSkillProgress()
    {
        if(!saveLoaded||!Context.IsWorldReady||SkillProgressProvider==null)return;
        SkillProgressSnapshot? progress;
        try{progress=SkillProgressProvider();}
        catch(Exception){progress=null;}
        if(progress==null)return;
        if(lastObservedSkillLevel==null)
        {
            lastObservedSkillLevel=progress.Level;
            MarkUnlockedTechnologiesAnnounced(progress.Level);
            return;
        }
        if(progress.Level==lastObservedSkillLevel.Value)return;
        int previous=lastObservedSkillLevel.Value;
        lastObservedSkillLevel=progress.Level;
        pendingUiRefresh=true;
        if(progress.Level>previous&&session.Role==CodexSessionRole.Host&&session.CanWriteSharedState)
            ShowNewTechnologyNotices(previous,progress.Level);
    }

    private ProgressionConfig? SafeProgressionConfig()
    {
        try
        {
            var config=ProgressionConfigProvider?.Invoke();
            return config!=null&&config.Valid()?config:null;
        }
        catch(Exception){return null;}
    }

    private void MarkUnlockedTechnologiesAnnounced(int level)
    {
        var config=SafeProgressionConfig();
        if(config==null)return;
        foreach(var group in TechnologyUnlockResolver.NoticeGroups)
            if(TechnologyUnlockResolver.IsGroupUnlocked(config,level,group))
                announcedTechnologyNotices.Add(group.Key);
    }

    private void ShowNewTechnologyNotices(int previous,int current)
    {
        var config=SafeProgressionConfig();
        if(config==null)return;
        foreach(var group in TechnologyUnlockResolver.NoticeGroups)
        {
            int required=TechnologyUnlockResolver.GroupUnlockLevel(config,group);
            if(previous>=required)
            {
                announcedTechnologyNotices.Add(group.Key);
                continue;
            }
            if(current>=required&&announcedTechnologyNotices.Add(group.Key))
                ShowTechnologyHud(Text.Text(group.MessageKey));
        }
    }

    /// <summary>技术首次解锁提示复用遗传学技能图标；图标未加载时由 GeneticsExperienceHud 回退纯文本。</summary>
    private void ShowTechnologyHud(string message)
    {
        if(string.IsNullOrWhiteSpace(message))return;
        try
        {
            Texture2D? icon=null;
            try{icon=SkillIconTextureProvider?.Invoke();}
            catch(Exception){icon=null;}
            GeneticsExperienceHud.ShowGain(message,icon);
        }
        catch(Exception ex)
        {
            monitor.Log($"Base technology unlock HUD failed: {ex.GetType().Name}",LogLevel.Trace);
        }
    }

    private void ShowHud(string message)
    {
        if(string.IsNullOrWhiteSpace(message))return;
        try{Game1.addHUDMessage(new HUDMessage(message));}
        catch(Exception ex){monitor.Log($"Base HUD notification failed: {ex.GetType().Name}",LogLevel.Trace);}
    }

    private void StartGuestSession()
    {
        session.LoadGuest();
        session.SetRuntimeWriteSuspended(Context.IsMultiplayer||Context.ScreenId!=0);
        guestRequestLogged=false;
        nextGuestSyncRequestTick=tickCounter+60;
        ClearCaches();
        monitor.Log(Context.IsMultiplayer
            ?"Base codex guest session is read-only; Stardew Genetics Alpha supports single-player only and multiplayer sync is suspended."
            :"Base codex guest session started; shared knowledge is read-only and awaits host synchronization.",LogLevel.Trace);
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
        bool singlePlayer=AlphaRuntimePolicy.IsSinglePlayerStatus(status,Context.IsMultiplayer,
            Context.ScreenId!=0,requireSaveAvailable:false);
        bool unsupported=AlphaRuntimePolicy.IsMultiplayerUnsupported(status,Context.IsMultiplayer,
            Context.ScreenId!=0);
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
        session.LoadHost(state,writable&&singlePlayer,Guid.NewGuid().ToString("N"));
        session.SetRuntimeWriteSuspended(!singlePlayer);
        awaitingHostSave=false;
        ClearCaches();
        if(unsupported||!singlePlayer)
        {
            pendingUiRefresh=true;
            monitor.Log("Base codex session loaded read-only; Stardew Genetics Alpha supports single-player only and multiplayer writes/sync are suspended.",LogLevel.Warn);
            return;
        }
        SubscribeKnowledgeEvents();
        ObserveInventoryEncounter();
        nextProgressionBackfillTick=tickCounter;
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
        if(!saveLoaded||!LocalKnowledgeWritable())return;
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
        if(!session.CanWriteSharedState||!LocalKnowledgeWritable())
        {
            saveRetry.Abandon();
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

    private void SendHostSnapshot()
    {
        if(Context.IsMultiplayer)return;
        if(session.Role!=CodexSessionRole.Host||!session.HasState)return;
        var message=session.CreateHostSnapshot();
        if(message==null)return;
        try{helper.Multiplayer.SendMessage(message,SyncMessageType,new[]{BaseOfficialContent.OwnerId});}
        catch(Exception ex){monitor.Log($"Base codex host snapshot could not be sent: {ex.GetType().Name}",LogLevel.Warn);}
    }

    private void RequestHostSnapshot()
    {
        if(Context.IsMultiplayer)return;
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
