using System.Globalization;
using StardewGenetics.Core.Api;
using StardewGenetics.Host;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Objects;
using Object=StardewValley.Object;

namespace StardewGenetics.Base;

/// <summary>
/// B7.2 品鉴运行时：
/// 复用 Host 只读身份/表型查询与现有原版食用消耗事务，食用前捕获不可变快照，
/// 仅在原版食用被接受、Host 精确扣料且 doneEating 结算完成后记录首次堆叠等价品鉴；
/// 反馈为非阻塞 HUD；客机/只读/损坏状态不写入权威记录；不修改原版生命/体力/Buff。
/// </summary>
internal sealed class TastingRuntime
{
    private readonly IModHelper helper;
    private readonly IMonitor monitor;
    private readonly BaseConfig config;
    private readonly EvaluationService evaluationService;
    private readonly Func<EvaluationRuleSet> ruleSetProvider;
    private readonly TastingPersistenceController controller=new(300);
    private readonly TastingPendingTracker pending=new();
    private IGeneticsHostApi? hostApi;
    private IGeneticsHostEntityInspection? inspection;
    private IGeneticsQuery? query;
    private GeneticsCatalog? catalog;
    private IReadOnlyDictionary<string,TastingEffectRange> effectRanges=
        new Dictionary<string,TastingEffectRange>(StringComparer.Ordinal);
    private bool saveLoaded;
    private bool awaitingHostSave;
    private bool hookInstalled;
    private long tickCounter;
    private string? activeSaveId;
    private string? activePlayerId;
    private string? lastLoggedDiagnostic;

    internal TastingRuntime(IModHelper helper,IMonitor monitor,BaseConfig config,
        EvaluationService evaluationService,Func<EvaluationRuleSet> ruleSetProvider)
    {
        this.helper=helper;
        this.monitor=monitor;
        this.config=config;
        this.evaluationService=evaluationService;
        this.ruleSetProvider=ruleSetProvider;
    }

    internal bool HookInstalled=>hookInstalled;
    internal TastingPersistenceController Controller=>controller;
    internal TastingPendingTracker Pending=>pending;

    internal void MarkHookInstalled(bool installed)=>hookInstalled=installed;

    internal void AttachHost(IGeneticsHostApi api,IGeneticsHostEntityInspection inspectionApi)
    {
        hostApi=api;
        inspection=inspectionApi;
        query=api.GetQuery();
        catalog=query?.GetCatalog();
        effectRanges=TastingEffectRanges.FromCatalog(catalog);
    }

    internal void OnSaveLoaded()
    {
        pending.Cancel();
        controller.Close();
        tickCounter=0;
        activeSaveId=Constants.SaveFolderName;
        activePlayerId=Game1.player?.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
        awaitingHostSave=false;
        saveLoaded=true;
        lastLoggedDiagnostic=null;
        if(hostApi==null||inspection==null||query==null||catalog==null)
            return;
        if(!Context.IsMainPlayer)
        {
            controller.LoadGuest();
            MonitorLog("Base tasting guest session started read-only; guest eating remains vanilla and writes no authoritative tasting records.",LogLevel.Trace);
            return;
        }
        awaitingHostSave=true;
        TryAttachHostSave();
    }

    internal void OnHostSaveSessionChanged(HostSaveSessionState state)
    {
        if(!saveLoaded)return;
        pending.Cancel();
        if(awaitingHostSave&&Context.IsMainPlayer&&
            state is HostSaveSessionState.Available or HostSaveSessionState.Saved)
            TryAttachHostSave();
    }

    internal void OnReturnedToTitle()
    {
        pending.Cancel();
        controller.Close();
        saveLoaded=false;
        awaitingHostSave=false;
        activeSaveId=null;
        activePlayerId=null;
        lastLoggedDiagnostic=null;
        tickCounter=0;
    }

    internal void DetachHost()
    {
        pending.Cancel();
        controller.Close();
        hostApi=null;
        inspection=null;
        query=null;
        catalog=null;
        effectRanges=new Dictionary<string,TastingEffectRange>(StringComparer.Ordinal);
        saveLoaded=false;
        awaitingHostSave=false;
        activeSaveId=null;
        activePlayerId=null;
    }

    internal void OnDayStarted()
    {
        if(!saveLoaded)return;
        try{controller.OnDayStarted();}
        catch(Exception ex){MonitorLog($"Base tasting day-start persistence failed safely: {ex.GetType().Name}.",LogLevel.Trace);}
    }

    internal void OnSaving()
    {
        if(!saveLoaded)return;
        try{controller.OnSaving();}
        catch(Exception ex){MonitorLog($"Base tasting saving persistence failed safely: {ex.GetType().Name}.",LogLevel.Trace);}
    }

    internal void OnUpdateTicked()
    {
        try
        {
            tickCounter++;
            controller.OnUpdateTicked();
            if(pending.Phase==TastingPendingPhase.None)return;
            string? playerId=CurrentPlayerId();
            string? saveId=activeSaveId??Constants.SaveFolderName;
            bool isEating=Game1.player?.isEating==true;
            string? payloadFingerprint=null;
            if(pending.Phase==TastingPendingPhase.AwaitingCompletion&&Game1.player?.itemToEat is Item payload)
                payloadFingerprint=TryItemFingerprint(payload);
            pending.OnTick(playerId,saveId,isEating,payloadFingerprint,tickCounter);
        }
        catch(Exception ex)
        {
            pending.Cancel();
            MonitorLog($"Base tasting tick update failed safely: {ex.GetType().Name}.",LogLevel.Trace);
        }
    }

    private void TryAttachHostSave()
    {
        if(!saveLoaded||!awaitingHostSave||!Context.IsMainPlayer)return;
        if(hostApi==null||inspection==null||query==null||catalog==null)return;
        HostApiStatus? status;
        try{status=hostApi.GetStatus();}
        catch(Exception ex)
        {
            MonitorLog($"Base tasting could not read Host status: {ex.GetType().Name}.",LogLevel.Trace);
            return;
        }
        if(status==null||!status.IsSaveSessionAvailable)return;
        if(AlphaRuntimePolicy.IsMultiplayerUnsupported(status,Context.IsMultiplayer,Context.ScreenId!=0)||
            status.Role is HostMultiplayerRole.Guest or HostMultiplayerRole.Unknown||
            status.Role!=HostMultiplayerRole.SinglePlayer)
        {
            awaitingHostSave=false;
            controller.LoadGuest();
            MonitorLog("Base tasting session kept read-only because Host role is not single-player or host.",LogLevel.Trace);
            return;
        }
        var load=controller.LoadHost(
            ()=>helper.Data.ReadSaveData<string>(TastingContract.SaveDataKey),
            encoded=>helper.Data.WriteSaveData(TastingContract.SaveDataKey,encoded),
            out var diagnostic);
        awaitingHostSave=false;
        if(load is TastingLoadStatus.Invalid or TastingLoadStatus.ReadFailed)
            MonitorLog(diagnostic,LogLevel.Error);
        else if(load==TastingLoadStatus.Loaded)
            MonitorLog(diagnostic,LogLevel.Trace);
        else MonitorLog(diagnostic,LogLevel.Trace);
    }

    internal bool CanObserveEating(Farmer? player)
    {
        if(!saveLoaded||controller.Role!=TastingSessionRole.Host||!controller.IsWritable||
            hostApi==null||inspection==null||query==null||catalog==null||
            !Context.IsWorldReady||!Context.IsMainPlayer||Context.ScreenId!=0)
            return false;
        if(player==null||!ReferenceEquals(player,Game1.player)||!player.IsLocalPlayer)return false;
        if(Game1.fadeToBlack||player.isEating)return false;
        try
        {
            var status=hostApi.GetStatus();
            return !AlphaRuntimePolicy.IsMultiplayerUnsupported(status,Context.IsMultiplayer,Context.ScreenId!=0)&&
                status.IsInitialized&&status.IsSaveSessionAvailable&&
                TastingAuthority.CanWriteHostRecord(Context.IsMainPlayer,player.IsLocalPlayer,
                    ReferenceEquals(player,Game1.player),status.Role)&&
                status.Role==HostMultiplayerRole.SinglePlayer;
        }
        catch(Exception)
        {
            return false;
        }
    }

    /// <summary>在 Host 消耗事务之前捕获可信材料身份、客观表型、堆叠等价指纹与物品快照。</summary>
    internal TastingEatCallState? CaptureBeforeEating(Farmer? player)
    {
        if(!CanObserveEating(player)||player?.ActiveObject is not Object item)return null;
        pending.Cancel();
        int index=player.CurrentToolIndex;
        if(index<0||index>=player.Items.Count||!ReferenceEquals(player.Items[index],item)||
            item.Stack<=0)
            return null;
        try
        {
            var lookup=inspection!.InspectEntity(BaseOfficialContent.OwnerId,item);
            if(lookup==null||lookup.Status!=HostMaterialLookupStatus.Available||!lookup.Resolved||
                lookup.Material?.Record?.Material==null||lookup.Material.State!="core.active")
                return null;
            if(!string.Equals(lookup.Material.Record.MaterialId,lookup.MaterialId,StringComparison.Ordinal))
                return null;
            string? playerId=CurrentPlayerId();
            string? saveId=activeSaveId??Constants.SaveFolderName;
            if(playerId==null||string.IsNullOrWhiteSpace(saveId)||!TastingSaveStateCodec.ValidPlayerId(playerId))
                return null;
            var view=BuildItemView(item);
            string? stableFingerprint=TastingStackFingerprint.TryComputeItemFingerprint(view);
            if(stableFingerprint==null)return null;
            var record=lookup.Material.Record;
            var schema=catalog!.Schemas.FirstOrDefault(candidate=>
                string.Equals(candidate.Identity.Id,record.Material.Identity.Schema.Id,StringComparison.Ordinal)&&
                candidate.Identity.Version==record.Material.Identity.Schema.Version);
            if(schema==null)return null;
            try
            {
                var validation=query!.Validate(record);
                if(validation==null||validation.Count!=0)return null;
            }
            catch(Exception){return null;}
            if(!TastingStackFingerprint.TryCreate(new TastingStackInput(view,record,schema,true),
                    out var stackIdentity,out _)||stackIdentity==null)
                return null;
            if(!SmapiTastingRuntimeProbe.ProbeStaticStackContract(item,view,stableFingerprint,out var probeReason))
            {
                MonitorLog($"Base tasting stack contract could not be confirmed ({probeReason??"unknown"}); no tasting record will be produced for this eating event.",LogLevel.Trace);
                return null;
            }
            var phenotype=EvaluationPhenotypeAdapter.FromHostLookup(lookup,query,catalog);
            if(phenotype.Status!=EvaluationInputStatus.Trusted)return null;
            int day=CurrentGameDay();
            string displayName=SafeDisplayName(item);
            var snapshot=new TastingPreEatSnapshot(
                playerId,saveId,day,item.QualifiedItemId,displayName,
                view.RuntimeType,item.Stack,stableFingerprint,
                lookup.MaterialId!,lookup.SpeciesId??record.Material.Identity.SpeciesId,
                CategoryForItem(item),stackIdentity,phenotype);
            if(!pending.BeginAttempt(snapshot,tickCounter))return null;
            return new TastingEatCallState(snapshot,item,index,item.Stack,stableFingerprint);
        }
        catch(Exception ex)
        {
            MonitorLog($"Base tasting snapshot capture failed safely: {ex.GetType().Name}.",LogLevel.Trace);
            pending.Cancel();
            return null;
        }
    }

    /// <summary>在原版 eatHeldObject 返回后验证可信消耗成功证据；不执行任何物品/生命/体力/Buff 写入。</summary>
    internal void OnEatingCallReturned(Farmer? player,TastingEatCallState? state)
    {
        if(state==null)return;
        try
        {
            if(player==null||!TastingEatingAuthority.IsObservedFarmer(Context.IsWorldReady,Context.IsMainPlayer,
                    player.IsLocalPlayer,ReferenceEquals(player,Game1.player)))
            {
                pending.Cancel();
                state.Completed=true;
                return;
            }
            string? playerId=CurrentPlayerId();
            string? saveId=activeSaveId??Constants.SaveFolderName;
            var payload=player.itemToEat as Object;
            bool vanillaAccepted=player.isEating&&payload!=null;
            bool payloadIdentity=false;
            bool payloadUnbound=false;
            string? payloadFingerprint=null;
            if(payload!=null)
            {
                payloadUnbound=!payload.modData.ContainsKey(TastingContract.MaterialBindingKey)&&
                    !payload.modData.ContainsKey(TastingContract.CarrierBindingKey);
                var payloadView=BuildItemView(payload);
                payloadFingerprint=TastingStackFingerprint.TryComputeItemFingerprint(payloadView);
                payloadIdentity=!ReferenceEquals(payload,state.OriginalItem)&&
                    payloadFingerprint!=null&&
                    string.Equals(payloadFingerprint,state.StableItemFingerprint,StringComparison.Ordinal);
            }
            int slotStackAfter=-1;
            bool? remainingVerified=null;
            if(state.InventoryIndex>=0&&state.InventoryIndex<player.Items.Count)
            {
                var current=player.Items[state.InventoryIndex];
                if(state.OriginalStack>1)
                {
                    if(ReferenceEquals(current,state.OriginalItem)&&current!=null)
                    {
                        slotStackAfter=current.Stack;
                        try
                        {
                            var lookup=inspection?.InspectEntity(BaseOfficialContent.OwnerId,current);
                            remainingVerified=lookup!=null&&lookup.Status==HostMaterialLookupStatus.Available&&
                                lookup.Resolved&&lookup.Material!=null&&
                                string.Equals(lookup.Material.Record.MaterialId,state.Snapshot.MaterialId,StringComparison.Ordinal)&&
                                lookup.Material.Quantity==state.OriginalStack-1;
                        }
                        catch(Exception){remainingVerified=false;}
                    }
                }
                else if(current==null)slotStackAfter=0;
            }
            var evidence=new TastingEatEvidence(
                playerId??string.Empty,saveId??string.Empty,vanillaAccepted,payloadIdentity,
                payloadUnbound,slotStackAfter,remainingVerified);
            bool confirmed=pending.ConfirmConsumption(evidence,payloadFingerprint,tickCounter,state.Snapshot);
            if(!confirmed)
            {
                pending.Cancel();
            }
            state.Completed=true;
        }
        catch(Exception ex)
        {
            pending.Cancel();
            state.Completed=true;
            MonitorLog($"Base tasting consumption evidence check failed safely: {ex.GetType().Name}.",LogLevel.Trace);
        }
    }

    internal void OnEatingCallAborted(TastingEatCallState? state)
    {
        if(state!=null&&state.Completed)return;
        pending.Cancel();
        if(state!=null)state.Completed=true;
    }

    /// <summary>原版 doneEating 完成后尝试记录首次品鉴并按配置显示非阻塞反馈。</summary>
    internal void OnEatingCompleted(Farmer? player)
    {
        try
        {
            if(player==null||!TastingEatingAuthority.IsObservedFarmer(Context.IsWorldReady,Context.IsMainPlayer,
                    player.IsLocalPlayer,ReferenceEquals(player,Game1.player)))
                return;
            string? playerId=CurrentPlayerId();
            string? saveId=activeSaveId??Constants.SaveFolderName;
            string? payloadFingerprint=player.itemToEat is Item payload?TryItemFingerprint(payload):null;
            var snapshot=pending.Complete(playerId,saveId,payloadFingerprint,tickCounter);
            if(snapshot==null)return;
            if(controller.Role!=TastingSessionRole.Host||!controller.IsWritable||!HostStatusReady())
            {
                LogOnce("tasting.persistence_unavailable","Base tasting record skipped because the save state is read-only or unavailable; normal eating was unaffected.",LogLevel.Trace);
                return;
            }
            EvaluationRuleSet? ruleSet;
            try{ruleSet=ruleSetProvider();}
            catch(Exception){ruleSet=null;}
            var subject=EvaluationSubject.RawMaterial(snapshot.SpeciesId,snapshot.ItemQualifiedItemId,snapshot.Category);
            var context=new EvaluationContext(BaseEvaluationContent.FreshEatingUseId,
                EvaluationAuthority.HostAuthoritative,2,saveId??"default",false);
            var projection=TastingSensoryProjector.Project(ruleSet,snapshot.Phenotype,subject,context,
                effectRanges,evaluationService);
            if(!projection.Success||projection.Knowledge==null)
            {
                LogOnce("tasting.projection_untrusted",
                    "Base tasting projection was unavailable or untrusted; no tasting record or feedback was produced.",LogLevel.Trace);
                return;
            }
            var result=controller.TryRecord(snapshot.PlayerId,snapshot.Day,
                config.MaxTastingRecordsPerPlayer,snapshot.StackIdentity,projection.Knowledge);
            switch(result.Status)
            {
                case TastingOutcomeStatus.RecordedFirstTime:
                    if(config.ShowTastingFeedback)
                        ShowFeedback(snapshot.ItemDisplayName,result.Observations??projection.Knowledge.Observations,
                            result.Conclusion);
                    break;
                case TastingOutcomeStatus.Duplicate:
                    break;
                case TastingOutcomeStatus.CapacityExceeded:
                    LogOnce("tasting.capacity","Base tasting capacity limit reached; no new record or feedback was shown and normal eating was unaffected.",LogLevel.Trace);
                    break;
                case TastingOutcomeStatus.PersistenceUnavailable:
                    LogOnce("tasting.persistence_unavailable","Base tasting persistence is unavailable for this save; no new record or feedback was shown and normal eating was unaffected.",LogLevel.Trace);
                    break;
                default:
                    LogOnce("tasting.input_untrusted","Base tasting input was not trusted; no new record or feedback was shown and normal eating was unaffected.",LogLevel.Trace);
                    break;
            }
        }
        catch(Exception ex)
        {
            pending.Cancel();
            MonitorLog($"Base tasting record failed safely after eating: {ex.GetType().Name}.",LogLevel.Trace);
        }
    }

    private bool HostStatusReady()
    {
        if(hostApi==null)return false;
        try
        {
            var status=hostApi.GetStatus();
            return !AlphaRuntimePolicy.IsMultiplayerUnsupported(status,Context.IsMultiplayer,Context.ScreenId!=0)&&
                status.IsInitialized&&status.IsSaveSessionAvailable&&
                status.Role==HostMultiplayerRole.SinglePlayer;
        }
        catch(Exception)
        {
            return false;
        }
    }

    private void ShowFeedback(string itemName,IReadOnlyList<SensoryObservation> observations,
        TastingConclusion conclusion)
    {
        try
        {
            string message=TastingFeedbackFormatter.Format(itemName,observations,conclusion,key=>
            {
                var translated=helper.Translation.Get(key);
                string? value=translated?.ToString();
                return string.IsNullOrWhiteSpace(value)||string.Equals(value,key,StringComparison.Ordinal)
                    ?null:value;
            });
            if(string.IsNullOrWhiteSpace(message))return;
            Game1.addHUDMessage(new HUDMessage(message));
        }
        catch(Exception ex)
        {
            MonitorLog($"Base tasting feedback failed safely: {ex.GetType().Name}.",LogLevel.Trace);
        }
    }

    private void LogOnce(string key,string message,LogLevel level)
    {
        if(string.Equals(lastLoggedDiagnostic,key,StringComparison.Ordinal))return;
        lastLoggedDiagnostic=key;
        MonitorLog(message,level);
    }

    private void MonitorLog(string message,LogLevel level)
    {
        try{monitor.Log(message,level);}catch(Exception){}
    }

    private string? CurrentPlayerId()=>Context.IsWorldReady&&Game1.player!=null
        ?Game1.player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture)
        :null;

    private static int CurrentGameDay()
    {
        try{return (int)Math.Min(int.MaxValue,Math.Max(0L,(long)Game1.stats.DaysPlayed));}
        catch(Exception){return 0;}
    }

    private static string SafeDisplayName(Item item)
    {
        string? name=null;
        try{name=item.DisplayName;}catch(Exception){}
        if(string.IsNullOrWhiteSpace(name))name=item.QualifiedItemId;
        name=name?.Trim()??string.Empty;
        if(name.Length>TastingContract.MaxDisplayNameLength)
            name=name[..TastingContract.MaxDisplayNameLength];
        return string.IsNullOrWhiteSpace(name)?"Unknown item":name;
    }

    private static string? CategoryForItem(Item item)=>TrustedItemCategoryResolver.FromItem(item);

    private static TastingStackItemView BuildItemView(Item item)=>SmapiTastingRuntimeProbe.BuildItemView(item);

    private static string? TryItemFingerprint(Item item)
    {
        try{return TastingStackFingerprint.TryComputeItemFingerprint(SmapiTastingRuntimeProbe.BuildItemView(item));}
        catch(Exception){return null;}
    }
}

/// <summary>单次 eatHeldObject 调用内的局部状态；仅存在于补丁调用栈并随 finalizer 清理。</summary>
internal sealed class TastingEatCallState
{
    internal TastingEatCallState(TastingPreEatSnapshot snapshot,Item originalItem,int inventoryIndex,
        int originalStack,string stableItemFingerprint)
    {
        Snapshot=snapshot;
        OriginalItem=originalItem;
        InventoryIndex=inventoryIndex;
        OriginalStack=originalStack;
        StableItemFingerprint=stableItemFingerprint;
    }

    internal TastingPreEatSnapshot Snapshot {get;}
    internal Item OriginalItem {get;}
    internal int InventoryIndex {get;}
    internal int OriginalStack {get;}
    internal string StableItemFingerprint {get;}
    internal bool Completed {get;set;}
}
