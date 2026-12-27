using System.Globalization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Host;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;

namespace StardewGenetics.Base;

/// <summary>
/// B9.1—B9.3 品种登记运行时：主机权威读写 genetics-varieties-v1 与有界重试保存，
/// 客机只读且不新增同步协议；查询按规范基因型索引动态匹配，不注册任何生命周期写入 Hook，
/// 不修改物品、遗传材料、库存、金币、科研经验或繁殖结果。
/// </summary>
internal sealed class VarietyRuntime : IVarietyPageOperations
{
    private readonly IModHelper helper;
    private readonly IMonitor monitor;
    private readonly VarietyPersistenceController controller=new(300);
    private IGeneticsHostApi? hostApi;
    private IGeneticsHostEntityInspection? inspection;
    private IGeneticsHostGeneBank? bankApi;
    private GeneticsCatalog? catalog;
    private IGeneticsQuery? query;
    private bool saveLoaded;
    private bool awaitingHostSave;
    private bool pendingUiRefresh;
    private long tickCounter;
    private string? activeSaveId;
    private string? cachedDetailKey;
    private VarietyDetailView? cachedDetail;

    internal VarietyRuntime(IModHelper helper,IMonitor monitor)
    {
        this.helper=helper;
        this.monitor=monitor;
    }

    internal event Action? StateChanged;
    internal Func<CodexSaveState?>? CodexStateProvider {get;set;}
    internal EvaluationService? EvaluationService {get;set;}
    internal Func<EvaluationRuleSet?>? EvaluationRuleSetProvider {get;set;}
    internal Func<string>? SaveScopeProvider {get;set;}
    internal VarietyPersistenceController Controller=>controller;
    internal VarietySaveState? State=>controller.State;
    internal string? ActiveSaveId=>activeSaveId;
    private GeneticsBrowserText Text=>new(key=>helper.Translation.Get(key));

    internal void AttachHost(IGeneticsHostApi api,IGeneticsHostEntityInspection inspectionApi,
        IGeneticsHostGeneBank geneBankApi)
    {
        hostApi=api;
        inspection=inspectionApi;
        bankApi=geneBankApi;
        query=api.GetQuery();
        catalog=query?.GetCatalog();
    }

    internal void OnSaveLoaded()
    {
        controller.Close();
        tickCounter=0;
        activeSaveId=Constants.SaveFolderName;
        awaitingHostSave=false;
        pendingUiRefresh=false;
        saveLoaded=true;
        ClearDetailCache();
        if(hostApi==null||inspection==null||query==null||catalog==null)
            return;
        if(!Context.IsMainPlayer)
        {
            controller.LoadGuest();
            MonitorLog("Base variety guest session started read-only; variety mutations are disabled for guests.",LogLevel.Trace);
            pendingUiRefresh=true;
            return;
        }
        awaitingHostSave=true;
        TryAttachHostSave();
    }

    internal void OnHostSaveSessionChanged(HostSaveSessionState state)
    {
        if(!saveLoaded)return;
        ClearDetailCache();
        if(awaitingHostSave&&Context.IsMainPlayer&&
            state is HostSaveSessionState.Available or HostSaveSessionState.Saved)
            TryAttachHostSave();
        pendingUiRefresh=true;
    }

    private HostApiStatus? SafeHostStatus()
    {
        if(hostApi==null)return null;
        try{return hostApi.GetStatus();}
        catch(Exception){return null;}
    }

    internal void OnReturnedToTitle()
    {
        controller.Close();
        saveLoaded=false;
        awaitingHostSave=false;
        pendingUiRefresh=false;
        activeSaveId=null;
        tickCounter=0;
        ClearDetailCache();
    }

    internal void DetachHost()
    {
        OnReturnedToTitle();
        hostApi=null;
        inspection=null;
        bankApi=null;
        query=null;
        catalog=null;
    }

    internal void OnDayStarted()
    {
        if(!saveLoaded||BaseDefinitionKeyMigrationCoordinator.WritesDeferred||
            BaseDefinitionKeyMigrationCoordinator.MigrationFailed)return;
        try{controller.OnDayStarted();}
        catch(Exception ex){MonitorLog($"Base variety day-start persistence failed safely: {ex.GetType().Name}.",LogLevel.Trace);}
    }

    internal void OnSaving()
    {
        if(!saveLoaded||BaseDefinitionKeyMigrationCoordinator.MigrationFailed)return;
        try{controller.OnSaving();}
        catch(Exception ex){MonitorLog($"Base variety saving persistence failed safely: {ex.GetType().Name}.",LogLevel.Trace);}
    }

    internal void OnUpdateTicked()
    {
        try
        {
            tickCounter++;
            if(!BaseDefinitionKeyMigrationCoordinator.WritesDeferred&&
                !BaseDefinitionKeyMigrationCoordinator.MigrationFailed)controller.OnUpdateTicked();
            if(saveLoaded&&awaitingHostSave&&Context.IsMainPlayer&&tickCounter%60==0)
                TryAttachHostSave();
            if(pendingUiRefresh)
            {
                pendingUiRefresh=false;
                if(HasOpenView?.Invoke()!=false)StateChanged?.Invoke();
            }
        }
        catch(Exception ex)
        {
            MonitorLog($"Base variety tick update failed safely: {ex.GetType().Name}.",LogLevel.Trace);
        }
    }

    internal void OnInventoryChanged(InventoryChangedEventArgs e)
    {
        if(e==null||!e.IsLocalPlayer||!ReferenceEquals(e.Player,Game1.player))return;
        ClearDetailCache();
        // 已打开的图鉴/种质库/育种工作台由各自运行时响应同一次库存事件并刷新；
        // 这里不再通过 StateChanged 二次级联刷新同一界面。
    }

    /// <summary>仅在图鉴/材料详情/品种页任一处可见时派发刷新；未打开时由打开动作读取最新状态。</summary>
    internal Func<bool>? HasOpenView {get;set;}

    internal void OnCodexStateChanged()
    {
        // 图鉴状态变化已由 CodexRuntime.StateChanged 刷新活动图鉴/品种页；只清详情缓存，避免与 OnVarietyStateChanged 形成每 tick 循环。
        ClearDetailCache();
    }

    internal void OnEvaluationRulesChanged()
    {
        ClearDetailCache();
        pendingUiRefresh=true;
    }

    private void TryAttachHostSave()
    {
        if(!saveLoaded||!awaitingHostSave||!Context.IsMainPlayer)return;
        if(hostApi==null||inspection==null||query==null||catalog==null)return;
        HostApiStatus? status;
        try{status=hostApi.GetStatus();}
        catch(Exception ex)
        {
            MonitorLog($"Base variety could not read Host status: {ex.GetType().Name}.",LogLevel.Trace);
            return;
        }
        if(status==null||!status.IsSaveSessionAvailable)return;
        bool unsupported=AlphaRuntimePolicy.IsMultiplayerUnsupported(status,Context.IsMultiplayer,
            Context.ScreenId!=0);
        if(unsupported||status.Role is HostMultiplayerRole.Guest or HostMultiplayerRole.Unknown)
        {
            awaitingHostSave=false;
            controller.LoadGuest();
            pendingUiRefresh=true;
            MonitorLog(unsupported
                ?"Base variety session kept read-only: Stardew Genetics Alpha supports single-player only."
                :"Base variety session kept read-only because Host role is not single-player or host.",LogLevel.Trace);
            return;
        }
        var load=controller.LoadHost(
            ()=>helper.Data.ReadSaveData<string>(VarietyContract.SaveDataKey),
            encoded=>helper.Data.WriteSaveData(VarietyContract.SaveDataKey,encoded),
            out var diagnostic);
        bool migrationSucceeded=load is VarietyLoadStatus.Loaded or VarietyLoadStatus.Fresh;
        bool migrationChanged=false;
        if(migrationSucceeded)
        {
            var migration=DefinitionKeyMigration.MigrateVariety(controller.State,catalog,out var migratedState);
            if(!migration.Success)
            {
                migrationSucceeded=false;
                monitor.Log(migration.Error??"Base variety key migration failed.",LogLevel.Error);
            }
            else if(migration.Changed)
            {
                if(!controller.TryReplaceStateForDefinitionMigration(migratedState))
                {
                    migrationSucceeded=false;
                    monitor.Log("Base variety key migration could not be installed safely; variety writes are disabled.",
                        LogLevel.Error);
                }
                else migrationChanged=true;
            }
        }
        if(!migrationSucceeded)controller.BlockDefinitionMigration();
        BaseDefinitionKeyMigrationCoordinator.ReportVariety(migrationSucceeded,migrationChanged);
        awaitingHostSave=false;
        pendingUiRefresh=true;
        ClearDetailCache();
        if(load is VarietyLoadStatus.Invalid or VarietyLoadStatus.ReadFailed)
            MonitorLog(diagnostic,LogLevel.Error);
        else
            MonitorLog(diagnostic,LogLevel.Trace);
    }

    internal VarietyRecord? FindByGenotype(string? speciesId,string? genotypeKey)=>
        controller.FindByGenotype(speciesId,genotypeKey);

    internal string? ResolvePredictionVarietyName(GeneticRecord? record)
    {
        var codexState=CodexStateProvider?.Invoke();
        var difficulty=codexState?.Difficulty??ResearchDifficulty.Normal;
        return VarietyPresentation.ResolvePredictionName(record,catalog,query,difficulty,
            (speciesId,genotypeKey)=>controller.FindByGenotype(speciesId,genotypeKey));
    }

    internal VarietyPageViewModel CreatePageViewModel()=>new(BuildPageSource,this,Text);

    internal bool IsRegistrationTarget(object? entity)
    {
        if(!saveLoaded||!controller.IsLoaded||controller.Role!=VarietySessionRole.Host||!controller.IsWritable)
            return false;
        if(AlphaRuntimePolicy.IsMultiplayerUnsupported(SafeHostStatus(),Context.IsMultiplayer,Context.ScreenId!=0)||
            !HostSaveAvailable())
            return false;
        if(entity==null||inspection==null||catalog==null||query==null||!Context.IsWorldReady)
            return false;
        if(entity is Item item&&!IsOwnedPlayerItem(item))return false;
        var lookup=SafeInspect(entity);
        if(!lookup.Resolved||lookup.Material?.Record.Material==null)return false;
        if(lookup.Material.Record.Material.Kind!=GeneticMaterialKind.Individual)return false;
        if(lookup.Material.State is not ("core.active" or "core.stored"))return false;
        return VarietyIdentityResolver.TryResolve(lookup.Material.Record,catalog,query,out _,out _);
    }

    internal VarietyMutationResult RegisterFromEntity(object? entity,string? name)
    {
        var gate=CheckWritable();
        if(gate!=null)return gate;
        if(entity==null||inspection==null||!HostSaveAvailable()||!Context.IsWorldReady)
            return new(VarietyMutationStatus.Unavailable);
        if(entity is Item item&&!IsOwnedPlayerItem(item))
            return new(VarietyMutationStatus.InvalidMaterial);
        var lookup=SafeInspect(entity);
        if(!lookup.Resolved||lookup.Material?.Record.Material==null)
            return new(VarietyMutationStatus.InvalidMaterial);
        return RegisterFromLookup(lookup,name);
    }

    internal VarietyMutationResult RegisterFromLookup(HostMaterialEntityLookup? lookup,string? name)
    {
        var gate=CheckWritable();
        if(gate!=null)return gate;
        if(!HostSaveAvailable())return new(VarietyMutationStatus.Unavailable);
        if(lookup==null||!lookup.Resolved||lookup.Material?.Record.Material==null)
            return new(VarietyMutationStatus.InvalidMaterial);
        if(lookup.Material.State is not ("core.active" or "core.stored"))
            return new(VarietyMutationStatus.InvalidMaterial);
        if(!VarietyIdentityResolver.TryResolve(lookup.Material.Record,catalog,query,out var identity,out var error)||
            identity==null)
            return new(VarietyIdentityResolver.ToMutationStatus(error));
        var codexState=CodexStateProvider?.Invoke();
        var difficulty=codexState?.Difficulty??ResearchDifficulty.Normal;
        var visibilityFailure=VarietyPresentation.RegistrationVisibilityFailure(lookup.Material.Record,codexState,
            catalog,query,difficulty);
        if(visibilityFailure!=null)return new(visibilityFailure.Value);
        var result=controller.Register(identity,name,CurrentGameDay());
        if(result.Changed)NotifyStateChanged();
        return result;
    }

    public VarietyMutationResult Register(string candidateId,string? name)
    {
        var gate=CheckWritable();
        if(gate!=null)return gate;
        if(!HostSaveAvailable()||!Context.IsWorldReady||!Context.IsMainPlayer||Game1.player?.Items==null)
            return new(VarietyMutationStatus.Unavailable);
        if(!TryParseSlotCandidate(candidateId,out int slot)||slot<0||slot>=Game1.player.Items.Count)
            return new(VarietyMutationStatus.InvalidMaterial);
        var item=Game1.player.Items[slot];
        if(item==null)return new(VarietyMutationStatus.InvalidMaterial);
        var lookup=SafeInspect(item);
        if(!lookup.Resolved||lookup.Material?.Record.Material==null)
            return new(VarietyMutationStatus.InvalidMaterial);
        return RegisterFromLookup(lookup,name);
    }

    public VarietyMutationResult Rename(string varietyId,string? name)
    {
        var gate=CheckWritable();
        if(gate!=null)return gate;
        if(!HostSaveAvailable())return new(VarietyMutationStatus.Unavailable);
        var result=controller.Rename(varietyId,name);
        if(result.Changed)NotifyStateChanged();
        return result;
    }

    public VarietyMutationResult Unregister(string varietyId)
    {
        var gate=CheckWritable();
        if(gate!=null)return gate;
        if(!HostSaveAvailable())return new(VarietyMutationStatus.Unavailable);
        var result=controller.Unregister(varietyId);
        if(result.Changed)NotifyStateChanged();
        return result;
    }

    private VarietyMutationResult? CheckWritable()
    {
        if(!saveLoaded||!controller.IsLoaded)return new(VarietyMutationStatus.Unavailable);
        if(AlphaRuntimePolicy.IsMultiplayerUnsupported(SafeHostStatus(),Context.IsMultiplayer,Context.ScreenId!=0))
            return new(VarietyMutationStatus.ReadOnly);
        if(!HostSaveAvailable())return new(VarietyMutationStatus.Unavailable);
        if(controller.Role!=VarietySessionRole.Host||!controller.IsWritable)
            return new(VarietyMutationStatus.ReadOnly);
        return null;
    }

    private bool HostSaveAvailable()
    {
        if(hostApi==null)return false;
        try
        {
            var status=hostApi.GetStatus();
            return status.IsInitialized&&status.IsSaveSessionAvailable&&
                status.Role is not (HostMultiplayerRole.Guest or HostMultiplayerRole.Unknown)&&
                AlphaRuntimePolicy.IsSinglePlayerStatus(status,Context.IsMultiplayer,Context.ScreenId!=0);
        }
        catch(Exception)
        {
            return false;
        }
    }

    private VarietyPageSource BuildPageSource()
    {
        if(!saveLoaded||!controller.IsLoaded)
        {
            return new VarietyPageSource
            {
                Mode=VarietyViewMode.Unavailable,
                ReadOnlyReason=Text.Text("variety.unavailable")
            };
        }
        if(controller.Role==VarietySessionRole.Guest)
        {
            return new VarietyPageSource
            {
                Mode=VarietyViewMode.ReadOnly,
                ReadOnlyReason=Text.Text(AlphaRuntimePolicy.IsMultiplayerUnsupported(SafeHostStatus(),
                    Context.IsMultiplayer,Context.ScreenId!=0)
                    ?"variety.readonly.multiplayer":"variety.readonly.guest")
            };
        }
        if(controller.LastLoadStatus is VarietyLoadStatus.Invalid or VarietyLoadStatus.ReadFailed)
        {
            return new VarietyPageSource
            {
                Mode=VarietyViewMode.ReadOnly,
                ReadOnlyReason=Text.Text("variety.readonly.invalid")
            };
        }
        bool ready=!awaitingHostSave&&HostSaveAvailable()&&Context.IsWorldReady&&Context.IsMainPlayer;
        if(!ready)
        {
            bool multiplayer=AlphaRuntimePolicy.IsMultiplayerUnsupported(SafeHostStatus(),Context.IsMultiplayer,
                Context.ScreenId!=0);
            return new VarietyPageSource
            {
                Mode=VarietyViewMode.ReadOnly,
                ReadOnlyReason=Text.Text(multiplayer?"variety.readonly.multiplayer":"variety.readonly.unavailable")
            };
        }
        return new VarietyPageSource
        {
            Mode=VarietyViewMode.Ready,
            Varieties=controller.Records.ToArray(),
            Candidates=BuildCandidates(),
            DetailBuilder=BuildDetailForRecord
        };
    }

    private IReadOnlyList<VarietyCandidateMaterialView> BuildCandidates()
    {
        if(!Context.IsWorldReady||!Context.IsMainPlayer||Game1.player?.Items==null)return Array.Empty<VarietyCandidateMaterialView>();
        var result=new List<VarietyCandidateMaterialView>();
        var text=Text;
        int count=Math.Min(Game1.player.Items.Count,128);
        for(int slot=0;slot<count;slot++)
        {
            var item=Game1.player.Items[slot];
            if(item==null||item.Stack<=0)continue;
            var lookup=SafeInspect(item);
            if(!lookup.Resolved||lookup.Material?.Record.Material==null)continue;
            if(lookup.Material.Record.Material.Kind!=GeneticMaterialKind.Individual)continue;
            if(lookup.Material.State is not ("core.active" or "core.stored"))continue;
            if(!VarietyIdentityResolver.TryResolve(lookup.Material.Record,catalog,query,out var identity,out _)||
                identity==null)continue;
            string speciesName=text.DisplaySpeciesName(identity.SpeciesId);
            string display=string.Concat(item.DisplayName," ×",item.Stack.ToString(CultureInfo.InvariantCulture),
                " · ",speciesName);
            result.Add(new VarietyCandidateMaterialView(
                string.Concat("slot:",slot.ToString(CultureInfo.InvariantCulture)),display,string.Empty));
        }
        return result.AsReadOnly();
    }

    private VarietyDetailView BuildDetailForRecord(VarietyRecord record)
    {
        var codexState=CodexStateProvider?.Invoke();
        var difficulty=codexState?.Difficulty??ResearchDifficulty.Normal;
        long inspectionRevision=0;
        try{inspectionRevision=inspection?.InspectionRevision??0;}
        catch(Exception){inspectionRevision=0;}
        string key=string.Concat(record.VarietyId,"|",record.Name,"|",record.RegisteredDay.ToString(
            CultureInfo.InvariantCulture),"|",controller.Revision.ToString(CultureInfo.InvariantCulture),"|",
            inspectionRevision.ToString(CultureInfo.InvariantCulture),"|",((int)difficulty).ToString(
            CultureInfo.InvariantCulture),"|",activeSaveId??string.Empty);
        if(cachedDetail!=null&&string.Equals(cachedDetailKey,key,StringComparison.Ordinal))
            return cachedDetail;
        var text=Text;
        HostMaterialEntityLookup? lookup=null;
        string? itemId=null,category=null;
        TryFindMaterial(record,out lookup,out itemId,out category);
        EvaluationRuleSet? ruleSet=null;
        try{ruleSet=EvaluationRuleSetProvider?.Invoke();}
        catch(Exception){ruleSet=null;}
        string scope=SaveScopeProvider?.Invoke()??(activeSaveId??"default");
        var detail=VarietyPresentation.BuildDetail(record,lookup,itemId,category,catalog,query,codexState,
            difficulty,text,EvaluationService,ruleSet,EvaluationAuthority.HostAuthoritative,scope,
            TastingEffectRanges.FromCatalog(catalog));
        cachedDetailKey=key;
        cachedDetail=detail;
        return detail;
    }

    private bool TryFindMaterial(VarietyRecord variety,out HostMaterialEntityLookup? lookup,out string? itemId,
        out string? category)
    {
        lookup=null;
        itemId=null;
        category=null;
        if(inspection==null||catalog==null||query==null)return false;
        if(Context.IsWorldReady&&Context.IsMainPlayer&&Game1.player?.Items!=null)
        {
            int count=Math.Min(Game1.player.Items.Count,128);
            for(int slot=0;slot<count;slot++)
            {
                var item=Game1.player.Items[slot];
                if(item==null||item.Stack<=0)continue;
                var candidate=SafeInspect(item);
                if(!candidate.Resolved||candidate.Material?.Record.Material==null)continue;
                if(!MatchesVariety(variety,candidate.Material))continue;
                lookup=candidate;
                itemId=item.QualifiedItemId;
                category=TrustedItemCategoryResolver.FromItem(item);
                return true;
            }
        }
        if(bankApi==null)return false;
        try
        {
            var snapshot=bankApi.GetGeneBank(BaseOfficialContent.OwnerId);
            if(snapshot.Status!=HostGeneBankReadStatus.Available||snapshot.Records==null)return false;
            foreach(var record in snapshot.Records)
            {
                if(record==null||record.IsCarrier||record.Lookup==null||!record.Lookup.Resolved||
                    record.Lookup.Material?.Record.Material==null)continue;
                if(!MatchesVariety(variety,record.Lookup.Material))continue;
                lookup=record.Lookup;
                itemId=record.QualifiedItemId;
                category=TrustedItemCategoryResolver.FromQualifiedItemId(record.QualifiedItemId);
                return true;
            }
        }
        catch(Exception)
        {
        }
        return false;
    }

    private bool MatchesVariety(VarietyRecord variety,TrackedMaterial material)
    {
        if(!string.Equals(material.Record.Material.Identity.SpeciesId,variety.SpeciesId,StringComparison.Ordinal))
            return false;
        if(!VarietyIdentityResolver.TryResolve(material.Record,catalog,query,out var identity,out _)||
            identity==null)return false;
        return string.Equals(identity.GenotypeKey,variety.GenotypeKey,StringComparison.Ordinal);
    }

    private static bool IsOwnedPlayerItem(Item item)
    {
        var player=Game1.player;
        if(player==null)return false;
        if(ReferenceEquals(player.CurrentItem,item)||ReferenceEquals(player.CursorSlotItem,item))return true;
        if(player.Items==null)return false;
        int count=Math.Min(player.Items.Count,128);
        for(int slot=0;slot<count;slot++)
            if(ReferenceEquals(player.Items[slot],item))return true;
        return false;
    }

    private HostMaterialEntityLookup SafeInspect(object entity)
    {
        if(inspection==null)return new(HostMaterialLookupStatus.Unavailable);
        try{return inspection.InspectEntity(BaseOfficialContent.OwnerId,entity)??new(HostMaterialLookupStatus.Unavailable);}
        catch(Exception ex)
        {
            MonitorLog($"Base variety material inspection failed: {ex.GetType().Name}.",LogLevel.Trace);
            return new(HostMaterialLookupStatus.Unavailable);
        }
    }

    private int CurrentGameDay()=>Context.IsWorldReady
        ?(int)Math.Min(int.MaxValue,Math.Max(0L,(long)Game1.stats.DaysPlayed))
        :0;

    private static bool TryParseSlotCandidate(string? candidateId,out int slot)
    {
        slot=-1;
        if(string.IsNullOrWhiteSpace(candidateId)||!candidateId!.StartsWith("slot:",StringComparison.Ordinal))
            return false;
        return int.TryParse(candidateId.Substring(5),NumberStyles.None,CultureInfo.InvariantCulture,out slot);
    }

    private void NotifyStateChanged()
    {
        ClearDetailCache();
        pendingUiRefresh=false;
        StateChanged?.Invoke();
    }

    private void ClearDetailCache()
    {
        cachedDetailKey=null;
        cachedDetail=null;
    }

    private void MonitorLog(string message,LogLevel level)=>monitor.Log(message,level);
}
