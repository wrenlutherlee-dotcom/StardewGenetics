using System.Globalization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.TerrainFeatures;

namespace StardewGenetics.Base;

/// <summary>
/// Base 育种工作台运行时：主机权威读取与受限操作，客机只读共享批次摘要，
/// 字段取苗请求路由与工作台视图模型创建；不直接修改受保护实体或遗传状态。
/// </summary>
internal sealed class BreedingRuntime : IBreedingOperations
{
    internal const string SyncMessageType="StardewGenetics.Base/breeding.sync";
    internal const string SyncRequestType="StardewGenetics.Base/breeding.request";

    private readonly IModHelper helper;
    private readonly IMonitor monitor;
    private readonly BaseConfig localConfig;
    private readonly CodexRuntime codexRuntime;
    private readonly BaseFinalContentProvider finalContent;
    private readonly Func<int,int>? batchCapacityResolver;
    private readonly Func<int?>? skillLevelProvider;
    private readonly BreedingGuestSession guestSession=new();
    private IGeneticsHostApi? hostApi;
    private IGeneticsHostBreeding? breedingApi;
    private IGeneticsHostEntityInspection? inspection;
    private IGeneticsHostMaterialEligibility? materialEligibility;
    private IGeneticsHostGameplayPolicies? gameplayPolicies;
    private GeneticsCatalog? catalog;
    private IGeneticsQuery? query;
    private bool saveLoaded;
    private bool hostReady;
    private bool awaitingHostSave;
    private bool pendingUiRefresh;
    private bool guestRequestLogged;
    private long tickCounter;
    private long nextGuestRequestTick;
    private long saveGeneration;
    private string? guestSaveId;
    private string? hostSyncSessionId;
    private long hostSyncRevision;
    private long nextHostAttachTick;
    private long nextRecipeUnlockCheckTick;
    private int? lastObservedSkillLevel;
    private bool hasObservedSkillLevel;
    private TechnologyPolicySnapshot? lastPolicySnapshot;

    internal BreedingRuntime(IModHelper helper,IMonitor monitor,BaseConfig localConfig,CodexRuntime codexRuntime,
        BaseFinalContentProvider finalContent,Func<int,int>? batchCapacityResolver=null,
        Func<int?>? skillLevelProvider=null)
    {
        this.helper=helper??throw new ArgumentNullException(nameof(helper));
        this.monitor=monitor??throw new ArgumentNullException(nameof(monitor));
        this.localConfig=localConfig??throw new ArgumentNullException(nameof(localConfig));
        this.codexRuntime=codexRuntime??throw new ArgumentNullException(nameof(codexRuntime));
        this.finalContent=finalContent??throw new ArgumentNullException(nameof(finalContent));
        this.batchCapacityResolver=batchCapacityResolver;
        this.skillLevelProvider=skillLevelProvider;
    }

    internal event Action? StateChanged;
    internal Action? OpenGeneBankRequested;
    private GeneticsBrowserText Text=>new(key=>helper.Translation.Get(key));
    internal BreedingContentPack Config=>finalContent.GetBreedingConfig();

    internal void AttachHost(IGeneticsHostApi api,IGeneticsHostBreeding breedingApi,
        IGeneticsHostEntityInspection inspectionApi,IGeneticsHostGameplayPolicies? gameplayPoliciesApi=null)
    {
        hostApi=api;
        this.breedingApi=breedingApi;
        inspection=inspectionApi;
        gameplayPolicies=gameplayPoliciesApi;
        query=api.GetQuery();
        catalog=query?.GetCatalog();
    }

    internal void AttachMaterialEligibility(IGeneticsHostMaterialEligibility? api)=>materialEligibility=api;

    internal void OnSaveLoaded()
    {
        saveGeneration++;
        saveLoaded=true;
        hostReady=false;
        awaitingHostSave=false;
        pendingUiRefresh=false;
        guestRequestLogged=false;
        guestSession.Reset();
        guestSaveId=Constants.SaveFolderName;
        hostSyncSessionId=Guid.NewGuid().ToString("N");
        hostSyncRevision=0;
        nextGuestRequestTick=tickCounter+60;
        nextHostAttachTick=tickCounter+60;
        lastObservedSkillLevel=null;
        hasObservedSkillLevel=false;
        lastPolicySnapshot=null;
        // 统一从共享最终内容入口读取配置；较早加载失败时在此重试，成功后使用同一缓存。
        _=finalContent.GetBreedingConfig();
        nextRecipeUnlockCheckTick=tickCounter+60;
        EnsureWorkbenchRecipeUnlocked();
        if(!Context.IsMainPlayer)
        {
            monitor.Log("Base breeding workbench guest session started read-only; awaiting host summary.",LogLevel.Trace);
            return;
        }
        awaitingHostSave=true;
        TryAttachHostSave();
    }

    internal void OnHostSaveSessionChanged(HostSaveSessionState state)
    {
        if(!saveLoaded)return;
        pendingUiRefresh=true;
        if(Context.IsMainPlayer)
        {
            bool supported=AlphaRuntimePolicy.IsSinglePlayerStatus(SafeHostStatus(),Context.IsMultiplayer,
                Context.ScreenId!=0,requireSaveAvailable:false);
            hostReady=supported&&(state is HostSaveSessionState.Available or HostSaveSessionState.Saved);
            if(awaitingHostSave&&hostReady)TryAttachHostSave(force:true);
            if(!hostReady)guestSession.Reset();
        }
    }

    internal void OnReturnedToTitle()
    {
        saveGeneration++;
        saveLoaded=false;
        hostReady=false;
        awaitingHostSave=false;
        pendingUiRefresh=false;
        guestSession.Reset();
        guestSaveId=null;
        hostSyncSessionId=null;
        hostSyncRevision=0;
        lastObservedSkillLevel=null;
        hasObservedSkillLevel=false;
        lastPolicySnapshot=null;
    }

    internal void OnDayStarted()
    {
        if(!saveLoaded)return;
        EnsureWorkbenchRecipeUnlocked();
        if(Context.IsMainPlayer)
        {
            if(hostReady&&Context.IsMultiplayer)SendHostSnapshot();
        }
        else if(guestSession.IsSynchronized)MaintainGuestSession();
        pendingUiRefresh=true;
    }

    internal void OnSaving()
    {
        if(!saveLoaded||!Context.IsMainPlayer||!hostReady||!Context.IsMultiplayer)return;
        SendHostSnapshot();
    }

    internal void OnUpdateTicked()
    {
        tickCounter++;
        if(pendingUiRefresh)
        {
            pendingUiRefresh=false;
            if(HasOpenView?.Invoke()!=false)StateChanged?.Invoke();
        }
        if(saveLoaded&&Context.IsWorldReady&&tickCounter>=nextRecipeUnlockCheckTick)
        {
            nextRecipeUnlockCheckTick=tickCounter+60;
            EnsureWorkbenchRecipeUnlocked();
        }
        if(saveLoaded&&Context.IsMainPlayer&&!hostReady&&awaitingHostSave&&tickCounter>=nextHostAttachTick)
        {
            nextHostAttachTick=tickCounter+60;
            TryAttachHostSave();
        }
        if(saveLoaded&&!Context.IsMainPlayer&&Context.IsWorldReady&&
            (!guestSession.IsSynchronized||NeedsGuestResync())&&tickCounter>=nextGuestRequestTick)
        {
            RequestHostSnapshot();
            nextGuestRequestTick=tickCounter+600;
        }
    }

    private bool NeedsGuestResync()
    {
        var state=codexRuntime.Session.State;
        return guestSession.IsSynchronized&&(state==null||!codexRuntime.Session.IsSynchronized||
            !guestSession.MatchesCodexState(state.Difficulty,codexRuntime.Session.Revision));
    }

    internal void OnInventoryChanged(InventoryChangedEventArgs e)
    {
        if(e==null||!e.IsLocalPlayer||!ReferenceEquals(e.Player,Game1.player))return;
        pendingUiRefresh=true;
    }

    /// <summary>仅在对应界面已打开时派发刷新；未打开时丢弃待刷新标记，打开动作本身会读取最新状态。</summary>
    internal Func<bool>? HasOpenView {get;set;}

    internal void OnCodexStateChanged()
    {
        pendingUiRefresh=true;
        if(!saveLoaded)return;
        if(Context.IsMainPlayer)
        {
            if(hostReady&&Context.IsMultiplayer&&Context.IsWorldReady)SendHostSnapshot();
            return;
        }
        guestSession.Reset();
        nextGuestRequestTick=tickCounter;
    }

    internal void OnPeerConnected(PeerConnectedEventArgs e)
    {
        if(!saveLoaded||!Context.IsMainPlayer||!Context.IsMultiplayer||!hostReady)return;
        SendHostSnapshot();
    }

    internal void OnModMessageReceived(ModMessageReceivedEventArgs e)
    {
        if(Context.IsMultiplayer)return;
        if(e.FromModID!=BaseOfficialContent.OwnerId)return;
        if(e.Type==SyncRequestType)
        {
            if(saveLoaded&&Context.IsMainPlayer&&hostReady&&Context.IsMultiplayer)SendHostSnapshot();
            return;
        }
        if(e.Type!=SyncMessageType||Context.IsMainPlayer)return;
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
            monitor.Log("Base breeding ignored a shared snapshot that was not sent by the host.",LogLevel.Trace);
            return;
        }
        BreedingGuestSyncMessage? message;
        try{message=e.ReadAs<BreedingGuestSyncMessage>();}
        catch(Exception ex)
        {
            monitor.Log($"Base breeding shared snapshot could not be decoded: {ex.GetType().Name}",LogLevel.Trace);
            return;
        }
        var codexState=codexRuntime.Session.State;
        if(codexState==null||!codexRuntime.Session.IsSynchronized||
            !guestSession.Apply(message,codexState.Difficulty,codexRuntime.Session.Revision))
            return;
        pendingUiRefresh=true;
        monitor.Log("Base breeding shared snapshot synchronized from host.",LogLevel.Trace);
    }

    private void MaintainGuestSession()
    {
        var state=codexRuntime.Session.State;
        if(state==null||!codexRuntime.Session.IsSynchronized||
            !guestSession.MatchesCodexState(state.Difficulty,codexRuntime.Session.Revision))
        {
            guestSession.Reset();
            nextGuestRequestTick=tickCounter;
        }
    }

    private HostApiStatus? SafeHostStatus()
    {
        if(hostApi==null)return null;
        try{return hostApi.GetStatus();}
        catch(Exception){return null;}
    }

    private void TryAttachHostSave(bool force=false)
    {
        if(!saveLoaded||!Context.IsMainPlayer||hostApi==null||breedingApi==null||catalog==null||query==null)
            return;
        if(hostReady&&!force)return;
        var status=SafeHostStatus();
        if(status==null||!status.IsSaveSessionAvailable)
        {
            awaitingHostSave=true;
            nextHostAttachTick=tickCounter+60;
            return;
        }
        if(AlphaRuntimePolicy.IsMultiplayerUnsupported(status,Context.IsMultiplayer,Context.ScreenId!=0)||
            !AlphaRuntimePolicy.IsSinglePlayerStatus(status,Context.IsMultiplayer,Context.ScreenId!=0))
        {
            hostReady=false;
            awaitingHostSave=false;
            pendingUiRefresh=true;
            monitor.Log("Base breeding workbench is read-only: Stardew Genetics Alpha supports single-player only.",LogLevel.Trace);
            return;
        }
        hostReady=true;
        awaitingHostSave=false;
        pendingUiRefresh=true;
        if(Context.IsMultiplayer&&status.Role==HostMultiplayerRole.Host)SendHostSnapshot();
        monitor.Log("Base breeding workbench host session ready.",LogLevel.Trace);
    }

    private HostMaterialEntityLookup SafeInspect(Item item)
    {
        if(inspection==null)return new(HostMaterialLookupStatus.Unavailable);
        try{return inspection.InspectEntity(BaseOfficialContent.OwnerId,item)??new(HostMaterialLookupStatus.Unavailable);}
        catch(Exception){return new(HostMaterialLookupStatus.Unavailable);}
    }

    private HostMaterialEligibility SafeEligibility(Item item,HostMaterialUse use)
    {
        if(materialEligibility==null)
            return MaterialEligibilityRules.UnavailableResult("host.material.unsupported");
        try
        {
            return materialEligibility.QueryMaterialEligibility(BaseOfficialContent.OwnerId,item,use)??
                MaterialEligibilityRules.UnavailableResult("host.material.unavailable");
        }
        catch(Exception)
        {
            return MaterialEligibilityRules.UnavailableResult("host.material.unavailable");
        }
    }

    private IReadOnlyList<BreedingInventoryItem> BuildInventory()
    {
        if(!Context.IsMainPlayer||!Context.IsWorldReady||Game1.player?.Items==null)
            return Array.Empty<BreedingInventoryItem>();
        var text=Text;
        var result=new List<BreedingInventoryItem>();
        for(int slot=0;slot<Game1.player.Items.Count;slot++)
        {
            var item=Game1.player.Items[slot];
            if(item==null)continue;
            var nursery=SafeEligibility(item,HostMaterialUse.BreedingNursery);
            var parent=nursery.Relevant?SafeEligibility(item,HostMaterialUse.BreedingParent):nursery;
            var eligibility=MaterialEligibilityRules.EvaluateBreedingItem(nursery,parent);
            if(!eligibility.Relevant)continue;
            var lookup=nursery.Lookup.Status==HostMaterialLookupStatus.Available?nursery.Lookup:parent.Lookup;
            if(lookup.Status!=HostMaterialLookupStatus.Available)lookup=nursery.Lookup;
            if(!GeneticEntityIdentity.Classify(lookup,catalog,item.QualifiedItemId).IsRecognized)continue;
            bool resolved=lookup.Resolved&&lookup.Material!=null&&
                lookup.Material.State=="core.active"&&
                lookup.Material.Record.Material.Kind==GeneticMaterialKind.Individual;
            string? species=lookup.SpeciesId;
            string speciesName=string.IsNullOrWhiteSpace(species)?text.Text("species.unknown"):
                text.DisplaySpeciesName(species);
            string detail=string.IsNullOrWhiteSpace(lookup.Role)
                ?speciesName
                :string.Concat(speciesName," · ",text.RoleName(lookup.Role));
            if(eligibility.CanParent)
                detail=string.Concat(detail," · ",text.Text("workbench.item.experimental"));
            result.Add(new BreedingInventoryItem(slot,item.DisplayName,item.Stack,detail,
                eligibility.CanNursery,eligibility.CanParent,
                eligibility.CanParent||eligibility.CanNursery?lookup.MaterialId:null,
                species,resolved?lookup.Material:null,item.QualifiedItemId,
                true,eligibility.NurseryReasonKey,eligibility.ParentReasonKey));
        }
        return result.AsReadOnly();
    }

    internal BreedingViewSource BuildViewSource()
    {
        if(!saveLoaded)return BreedingViewSource.Unavailable();
        var codexState=codexRuntime.Session.State;
        var difficulty=codexState?.Difficulty??ResearchDifficulty.Normal;
        long codexRevision=codexRuntime.Session.Revision;
        var localStatus=SafeHostStatus();
        if(AlphaRuntimePolicy.IsMultiplayerUnsupported(localStatus,Context.IsMultiplayer,Context.ScreenId!=0))
            return new BreedingViewSource(HostBreedingReadStatus.Available,null,0,0,Game1.stats.DaysPlayed,false,
                !Context.IsMainPlayer,Text.Text("workbench.readonly.multiplayer"),
                Array.Empty<HostBreedingBatchView>(),Array.Empty<BreedingInventoryItem>(),codexState,difficulty,
                saveGeneration,codexRevision);
        if(!Context.IsMainPlayer)
        {
            if(guestSession.IsSynchronized&&(codexState==null||!codexRuntime.Session.IsSynchronized||
                !guestSession.MatchesCodexState(difficulty,codexRevision)))
            {
                guestSession.Reset();
                nextGuestRequestTick=tickCounter;
            }
            var batches=guestSession.IsSynchronized?BreedingSharedSync.ToBatches(guestSession.Batches):
                Array.Empty<HostBreedingBatchView>();
            return new BreedingViewSource(HostBreedingReadStatus.Available,null,0,
                guestSession.Revision,Game1.stats.DaysPlayed,false,true,Text.Text("workbench.readonly.guest"),
                batches,Array.Empty<BreedingInventoryItem>(),codexState,difficulty,saveGeneration,codexRevision);
        }
        if(hostApi==null||breedingApi==null||catalog==null||query==null||inspection==null)
            return BreedingViewSource.Unavailable("host.breeding.unsupported");
        var status=hostApi.GetStatus();
        if(!status.IsInitialized||!status.IsSaveSessionAvailable)
            return BreedingViewSource.Unavailable("host.save.unavailable");
        var snapshot=breedingApi.GetBreeding(BaseOfficialContent.OwnerId);
        if(snapshot.Status!=HostBreedingReadStatus.Available)
            return new BreedingViewSource(snapshot.Status,snapshot.ErrorCode,snapshot.CoreRevision,
                snapshot.BreedingRevision,Game1.stats.DaysPlayed,false,false,Text.Text("workbench.readonly.unavailable"),
                Array.Empty<HostBreedingBatchView>(),Array.Empty<BreedingInventoryItem>(),codexState,difficulty,
                saveGeneration,codexRevision);
        bool canWrite=AlphaRuntimePolicy.CanWriteLocalSinglePlayer(status,Context.IsMultiplayer,Context.ScreenId!=0,
            saveLoaded,Context.IsWorldReady,Context.IsMainPlayer,Game1.player!=null);
        string? readOnlyReason=null;
        if(!canWrite)
        {
            if(status.Role==HostMultiplayerRole.Guest)
                readOnlyReason=Text.Text("workbench.readonly.guest");
            else if(!status.CanWrite)
                readOnlyReason=Text.Text("workbench.error.host.write.unavailable");
            else
                readOnlyReason=Text.Text("workbench.readonly.default");
        }
        return new BreedingViewSource(HostBreedingReadStatus.Available,null,snapshot.CoreRevision,
            snapshot.BreedingRevision,snapshot.CurrentDay,canWrite,false,
            readOnlyReason,
            snapshot.Batches??Array.Empty<HostBreedingBatchView>(),BuildInventory(),codexState,difficulty,
            saveGeneration,codexRevision);
    }

    internal EvaluationService? EvaluationService {get;set;}
    internal Func<EvaluationRuleSet?>? EvaluationRuleSetProvider {get;set;}
    internal Func<GeneticRecord,string?>? VarietyNameResolver {get;set;}

    internal void OnEvaluationRulesChanged()
    {
        StateChanged?.Invoke();
    }

    internal void OnVarietyStateChanged()
    {
        pendingUiRefresh=true;
    }

    internal BreedingWorkbenchViewModel CreateViewModel()
    {
        var text=Text;
        return new BreedingWorkbenchViewModel(BuildViewSource,query,catalog,Config,text,this,
            deferMonteCarlo:true,batchCapacityResolver:batchCapacityResolver,
            policyQuoteProvider:PreviewGameplayOperation,
            evaluationService:EvaluationService,
            evaluationRuleSetProvider:EvaluationRuleSetProvider,
            saveScopeProvider:()=>Context.IsWorldReady?Constants.SaveFolderName??"default":"default",
            varietyNameResolver:VarietyNameResolver,
            skillLevelProvider:CurrentSkillLevel,
            liveConfigProvider:()=>Config);
    }

    /// <summary>读取当前权威遗传学等级；SpaceCore 未注册或档案未就绪时返回 null，由技术权限按 fail-closed 拒绝。</summary>
    private int? CurrentSkillLevel()
    {
        try{return skillLevelProvider?.Invoke();}
        catch(Exception){return null;}
    }

    /// <summary>通过 Host 权威策略 API 无副作用预览当前槽位/数量；失败返回 null 由界面降级显示。</summary>
    private HostGameplayQuoteResult? PreviewGameplayOperation(HostGameplayPreviewRequest request)
    {
        if(gameplayPolicies==null)return null;
        try
        {
            return gameplayPolicies.PreviewGameplayOperation(BaseOfficialContent.OwnerId,request);
        }
        catch(Exception ex)
        {
            monitor.Log($"Base gameplay policy preview failed: {ex.GetType().Name}",LogLevel.Trace);
            return null;
        }
    }

    /// <summary>工作台界面初始化/打开前按当前等级与技术配置同步配方（仅在状态变化或配方不一致时实际修改）。</summary>
    internal void EnsureRecipeStateSynchronized()=>EnsureWorkbenchRecipeUnlocked();

    private void EnsureWorkbenchRecipeUnlocked()
    {
        if(!saveLoaded||!Context.IsWorldReady||Game1.player==null)return;
        try
        {
            int? level=CurrentSkillLevel();
            var progression=Config.Progression;
            var policy=TechnologyUnlockResolver.PolicySnapshot(progression);
            bool stateChanged=!hasObservedSkillLevel||level!=lastObservedSkillLevel||lastPolicySnapshot!=policy;
            if(stateChanged)
            {
                hasObservedSkillLevel=true;
                lastObservedSkillLevel=level;
                lastPolicySnapshot=policy;
                pendingUiRefresh=true;
            }
            bool settlementEnabled=progression!=null&&progression.RealExperienceSettlementEnabled;
            bool unlocked=TechnologyUnlockResolver.IsWorkbenchUnlocked(progression,level);
            bool alreadyKnown=WorkbenchContent.IsRecipeKnown(Game1.player);
            bool shouldLearn=TechnologyUnlockResolver.ShouldLearnWorkbenchRecipe(alreadyKnown,progression,
                level??0,settlementEnabled);
            if(unlocked)
            {
                if(!alreadyKnown&&shouldLearn)WorkbenchContent.EnsureRecipeKnown(Game1.player);
            }
            else if(alreadyKnown)
            {
                WorkbenchContent.RemoveRecipeKnown(Game1.player,BaseOfficialContent.WorkbenchRecipeId);
            }
            // 等级/配置变化或实际配方不一致才记录，便于定位普通读档及 QuickSave 的同步时序。
            if(stateChanged||alreadyKnown!=unlocked)
            {
                bool known=WorkbenchContent.IsRecipeKnown(Game1.player);
                int required=TechnologyUnlockResolver.EffectiveWorkbenchUnlockLevel(progression);
                monitor.Log($"Base breeding recipe sync: level={level?.ToString()??"unknown"}, required={required}, known={alreadyKnown}->{known}.",
                    known&&!alreadyKnown?LogLevel.Info:LogLevel.Trace);
            }
        }
        catch(Exception ex)
        {
            monitor.Log($"Base workbench recipe unlock check failed: {ex.GetType().Name}",LogLevel.Trace);
        }
    }

    /// <summary>育种操作对应的统一技术键：基础植株育种/取苗归基础育种工作台，人工自交/杂交/领取归人工杂交。</summary>
    internal static TechnologyKey RequiredTechnology(HostBreedingAction action)=>action switch
    {
        HostBreedingAction.Nursery or HostBreedingAction.UprootPlant=>TechnologyKey.BreedingWorkbench,
        _=>TechnologyKey.ArtificialHybridization
    };

    internal bool IsTechnologyUnlocked(HostBreedingAction action,out string condition)
    {
        int? level=CurrentSkillLevel();
        var progression=Config.Progression;
        var key=RequiredTechnology(action);
        condition=TechnologyUnlockResolver.DescribeRequirement(Text,progression,level,key);
        return TechnologyUnlockResolver.IsUnlocked(progression,level,key);
    }

    public HostBreedingOperationResult Submit(HostBreedingRequest request)
    {
        if(!saveLoaded||hostApi==null||breedingApi==null)
            return new(HostOperationStatus.Unavailable,"host.save.unavailable");
        if(!Context.IsMainPlayer||!Context.IsWorldReady)
            return new(HostOperationStatus.Unauthorized,"host.main_player_required");
        var status=hostApi.GetStatus();
        if(AlphaRuntimePolicy.IsMultiplayerUnsupported(status,Context.IsMultiplayer,Context.ScreenId!=0))
            return new(HostOperationStatus.Unauthorized,AlphaRuntimePolicy.SinglePlayerOnlyError);
        if(!status.IsInitialized||!status.IsSaveSessionAvailable)
            return new(HostOperationStatus.Unavailable,"host.save.unavailable");
        if(status.Role==HostMultiplayerRole.Guest)
            return new(HostOperationStatus.Unauthorized,"host.main_player_required");
        if(!status.CanWrite)
            return new(HostOperationStatus.Unavailable,"host.write.unavailable");
        if(request==null||!Enum.IsDefined(typeof(HostBreedingAction),request.Action)||
            !IsTechnologyUnlocked(request.Action,out _))
            return new(HostOperationStatus.Rejected,"host.breeding.technology_locked");
        try
        {
            var result=breedingApi.SubmitBreedingOperation(BaseOfficialContent.OwnerId,request);
            pendingUiRefresh=true;
            if(result.Status is (HostOperationStatus.Completed or HostOperationStatus.Reused)&&
                status.Role==HostMultiplayerRole.Host&&Context.IsMultiplayer)
                SendHostSnapshot();
            return result;
        }
        catch(Exception ex)
        {
            monitor.Log($"Base breeding operation failed: {ex.GetType().Name}",LogLevel.Trace);
            return new(HostOperationStatus.Unavailable,"host.operation.failed");
        }
    }

    public void OpenGeneBank()=>OpenGeneBankRequested?.Invoke();

    internal string ErrorText(string? code)
    {
        string fallback=helper.Translation.Get("workbench.error.failed").ToString();
        if(string.IsNullOrWhiteSpace(fallback)||string.Equals(fallback,"workbench.error.failed",StringComparison.Ordinal)||
            fallback.StartsWith("(no translation:",StringComparison.Ordinal))
            fallback="Operation failed.";
        if(string.IsNullOrWhiteSpace(code))return fallback;
        if(string.Equals(code,AlphaRuntimePolicy.SinglePlayerOnlyError,StringComparison.Ordinal)||
            string.Equals(code,"host.main_player_required",StringComparison.Ordinal)&&Context.IsMultiplayer)
            return helper.Translation.Get("workbench.readonly.multiplayer");
        string trimmed=code.Trim();
        string normalized=trimmed.Replace("host.breeding.","",StringComparison.Ordinal)
            .Replace("host.gameplay_policy.","",StringComparison.Ordinal);
        string? Localized(string key)
        {
            string value=helper.Translation.Get(key).ToString();
            return string.IsNullOrWhiteSpace(value)||string.Equals(value,key,StringComparison.Ordinal)||
                value.StartsWith("(no translation:",StringComparison.Ordinal)?null:value;
        }
        string alternate=normalized.Contains('-')?normalized.Replace('-','_'):normalized.Replace('_','-');
        return Localized("workbench.error."+normalized)
            ??(string.Equals(alternate,normalized,StringComparison.Ordinal)?null:Localized("workbench.error."+alternate))
            ??Localized("workbench.error."+trimmed)
            ??fallback;
    }

    /// <summary>处理 Shift+右键相邻未成熟健康植株取苗；返回是否已接管输入。</summary>
    internal bool TryHandleUproot(ButtonPressedEventArgs e,out string message)
    {
        message=string.Empty;
        if(!Context.IsWorldReady||Game1.player==null)return false;
        if(!WorkbenchContent.TryGetTargetCrop(e,Game1.player,out var location,out var tile,out bool pot))
            return false;
        if(!Context.IsMainPlayer)
        {
            message=helper.Translation.Get(Context.IsMultiplayer
                ?"workbench.readonly.multiplayer":"workbench.readonly.guest");
            return true;
        }
        var dirt=location.terrainFeatures.TryGetValue(tile,out var feature)&&feature is HoeDirt field
            ?field:pot&&location.Objects.TryGetValue(tile,out var potObject)&&
                potObject is StardewValley.Objects.IndoorPot indoor?indoor.hoeDirt?.Value:null;
        if(dirt?.crop is not Crop crop)
        {
            message=helper.Translation.Get("workbench.error.crop_unavailable");
            return true;
        }
        if(hostApi==null||breedingApi==null||inspection==null)
        {
            message=helper.Translation.Get("workbench.error.unavailable");
            return true;
        }
        if(!IsTechnologyUnlocked(HostBreedingAction.UprootPlant,out var technologyCondition))
        {
            message=string.Format(System.Globalization.CultureInfo.InvariantCulture,
                helper.Translation.Get("workbench.error.uproot_locked").ToString(),technologyCondition);
            return true;
        }
        var status=hostApi.GetStatus();
        if(AlphaRuntimePolicy.IsMultiplayerUnsupported(status,Context.IsMultiplayer,Context.ScreenId!=0))
        {
            message=helper.Translation.Get("workbench.readonly.multiplayer");
            return true;
        }
        if(!status.IsInitialized||!status.IsSaveSessionAvailable)
        {
            message=helper.Translation.Get("workbench.error.host.save.unavailable");
            return true;
        }
        if(status.Role==HostMultiplayerRole.Guest)
        {
            message=helper.Translation.Get("workbench.readonly.guest");
            return true;
        }
        if(!status.CanWrite)
        {
            message=helper.Translation.Get("workbench.error.host.write.unavailable");
            return true;
        }
        var lookup=inspection.InspectEntity(BaseOfficialContent.OwnerId,crop);
        if(!lookup.Resolved||string.IsNullOrWhiteSpace(lookup.MaterialId)||
            lookup.Material?.State!="core.active")
        {
            message=helper.Translation.Get("workbench.error.crop_unavailable");
            return true;
        }
        var snapshot=breedingApi.GetBreeding(BaseOfficialContent.OwnerId);
        if(snapshot.Status!=HostBreedingReadStatus.Available)
        {
            message=ErrorText(snapshot.ErrorCode??"host.breeding.unavailable");
            return true;
        }
        try
        {
            var breedingConfig=Config;
            var request=new HostBreedingRequest(
                RequestId:Guid.NewGuid().ToString("N"),
                Action:HostBreedingAction.UprootPlant,
                ExpectedCoreRevision:snapshot.CoreRevision,
                ExpectedBreedingRevision:snapshot.BreedingRevision,
                Quantity:1,
                ExpectedMaterialId:lookup.MaterialId,
                LocationName:location.NameOrUniqueName,
                TileX:(int)tile.X,
                TileY:(int)tile.Y,
                Pot:pot,
                DurationDays:breedingConfig.BreedingDurationDays,
                TransplantReductionDays:breedingConfig.TransplantGrowthReductionDays);
            var result=Submit(request);
            if(result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused)
            {
                message=helper.Translation.Get("workbench.action.uproot.success");
                return true;
            }
            message=ErrorText(result.ErrorCode);
            return true;
        }
        catch(Exception ex)
        {
            monitor.Log($"Base field uproot failed: {ex.GetType().Name}",LogLevel.Trace);
            message=helper.Translation.Get("workbench.error.failed");
            return true;
        }
    }

    private void SendHostSnapshot()
    {
        if(Context.IsMultiplayer)return;
        if(!saveLoaded||!Context.IsMainPlayer||!hostReady||hostApi==null||breedingApi==null||
            catalog==null||query==null||!Context.IsMultiplayer)return;
        var status=hostApi.GetStatus();
        if(!status.IsSaveSessionAvailable)return;
        var snapshot=breedingApi.GetBreeding(BaseOfficialContent.OwnerId);
        if(snapshot.Status!=HostBreedingReadStatus.Available)return;
        try
        {
            var codexState=codexRuntime.Session.State;
            hostSyncRevision=checked(hostSyncRevision+1);
            string session=hostSyncSessionId??=Guid.NewGuid().ToString("N");
            var message=new BreedingGuestSyncMessage
            {
                SessionId=session,
                Revision=hostSyncRevision,
                Difficulty=codexState?.Difficulty??ResearchDifficulty.Normal,
                CodexRevision=codexRuntime.Session.Revision,
                Batches=BreedingSharedSync.FromBatches(snapshot.Batches)
            };
            helper.Multiplayer.SendMessage(message,SyncMessageType,new[]{BaseOfficialContent.OwnerId});
        }
        catch(Exception ex)
        {
            monitor.Log($"Base breeding host snapshot could not be sent: {ex.GetType().Name}",LogLevel.Trace);
        }
    }

    private void RequestHostSnapshot()
    {
        if(Context.IsMultiplayer)return;
        try
        {
            helper.Multiplayer.SendMessage(new BreedingGuestSyncRequest(),SyncRequestType,
                new[]{BaseOfficialContent.OwnerId});
            if(!guestRequestLogged)
            {
                guestRequestLogged=true;
                monitor.Log("Base breeding requested shared summary from the host.",LogLevel.Trace);
            }
        }
        catch(Exception ex)
        {
            monitor.Log($"Base breeding sync request failed: {ex.GetType().Name}",LogLevel.Trace);
        }
    }
}
