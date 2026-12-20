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
/// 在 Host 精确扣料且原版食用成功启动后立即计算并显示品鉴，再独立尝试首次堆叠等价知识登记；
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
    private string? lastEatItemName;
    private string? lastEatItemId;
    private bool lastEatFinalized;
    private readonly HashSet<string> loggedDiagnostics=new(StringComparer.Ordinal);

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
        lastEatItemName=null;
        lastEatItemId=null;
        lastEatFinalized=false;
        loggedDiagnostics.Clear();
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
        lastEatItemName=null;
        lastEatItemId=null;
        lastEatFinalized=false;
        loggedDiagnostics.Clear();
        tickCounter=0;
    }

    internal void DetachHost()
    {
        pending.Cancel();
        controller.Close();
        lastEatItemName=null;
        lastEatItemId=null;
        lastEatFinalized=false;
        loggedDiagnostics.Clear();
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
            // 正常食用在同一调用栈内完成快照确认与品鉴；跨 tick 仍残留说明调用异常中断，
            // 仅清理残留并记录原因，不把动画期间可变的 isEating/itemToEat 作为正常路径阻断条件。
            var stalePhase=pending.Phase;
            pending.Cancel();
            Diagnostic($"Base tasting debug: stale snapshot cleared phase={stalePhase} reason=not_finalized_within_eat_call.");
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
        var active=player?.ActiveObject;
        string activeName=active!=null?SafeDisplayName(active):"<none>";
        string activeId=active?.QualifiedItemId??"<none>";
        bool materialBound=active?.modData.ContainsKey(TastingContract.MaterialBindingKey)==true;
        bool carrierBound=active?.modData.ContainsKey(TastingContract.CarrierBindingKey)==true;
        string bindingKind=materialBound?"material":carrierBound?"carrier":"none";
        lastEatItemName=activeName;
        lastEatItemId=activeId;
        lastEatFinalized=false;
        Diagnostic($"Base tasting debug: eatHeldObject item='{activeName}' ({activeId}) geneticBinding={bindingKind}.");
        if(!CanObserveEating(player))
        {
            Diagnostic($"Base tasting debug: pre-eat snapshot captured=False reason=session_unavailable item='{activeName}' ({activeId}).");
            return null;
        }
        if(active is not Object item)
        {
            Diagnostic($"Base tasting debug: pre-eat snapshot captured=False reason=no_active_object item='{activeName}' ({activeId}).");
            return null;
        }
        if(!materialBound&&!carrierBound)
        {
            Diagnostic($"Base tasting debug: pre-eat snapshot captured=False reason=no_genetic_binding item='{activeName}' ({activeId}); tasting skipped.");
            return null;
        }
        pending.Cancel();
        int index=player!.CurrentToolIndex;
        if(index<0||index>=player.Items.Count||!ReferenceEquals(player.Items[index],item)||
            item.Stack<=0)
        {
            Diagnostic($"Base tasting debug: pre-eat snapshot captured=False reason=slot_mismatch item='{activeName}' ({activeId}) index={index} stack={item.Stack}.");
            return null;
        }
        try
        {
            var lookup=inspection!.InspectEntity(BaseOfficialContent.OwnerId,item);
            if(lookup==null||lookup.Status!=HostMaterialLookupStatus.Available||!lookup.Resolved||
                lookup.Material?.Record?.Material==null||lookup.Material.State!="core.active")
            {
                Diagnostic($"Base tasting debug: pre-eat snapshot captured=False reason=material_lookup_failed status={lookup?.Status.ToString()??"null"} item='{activeName}' ({activeId}).");
                return null;
            }
            if(!string.Equals(lookup.Material.Record.MaterialId,lookup.MaterialId,StringComparison.Ordinal))
            {
                Diagnostic($"Base tasting debug: pre-eat snapshot captured=False reason=identity_mismatch item='{activeName}' ({activeId}).");
                return null;
            }
            string? playerId=CurrentPlayerId();
            string? saveId=activeSaveId??Constants.SaveFolderName;
            if(playerId==null||string.IsNullOrWhiteSpace(saveId)||!TastingSaveStateCodec.ValidPlayerId(playerId))
            {
                Diagnostic($"Base tasting debug: pre-eat snapshot captured=False reason=owner_invalid item='{activeName}' ({activeId}).");
                return null;
            }
            var view=BuildItemView(item);
            string? stableFingerprint=TastingStackFingerprint.TryComputeItemFingerprint(view);
            if(stableFingerprint==null)
            {
                Diagnostic($"Base tasting debug: pre-eat snapshot captured=False reason=item_view_invalid item='{activeName}' ({activeId}).");
                return null;
            }
            var record=lookup.Material.Record;
            var schema=catalog!.Schemas.FirstOrDefault(candidate=>
                string.Equals(candidate.Identity.Id,record.Material.Identity.Schema.Id,StringComparison.Ordinal)&&
                candidate.Identity.Version==record.Material.Identity.Schema.Version);
            if(schema==null)
            {
                Diagnostic($"Base tasting debug: pre-eat snapshot captured=False reason=schema_missing item='{activeName}' ({activeId}).");
                return null;
            }
            try
            {
                var validation=query!.Validate(record);
                if(validation==null||validation.Count!=0)
                {
                    Diagnostic($"Base tasting debug: pre-eat snapshot captured=False reason=record_invalid item='{activeName}' ({activeId}) errors={validation?.Count??-1}.");
                    return null;
                }
            }
            catch(Exception ex)
            {
                Diagnostic($"Base tasting debug: pre-eat snapshot captured=False reason=record_invalid exception={ex.GetType().Name} item='{activeName}' ({activeId}).");
                return null;
            }
            if(!TastingStackFingerprint.TryCreate(new TastingStackInput(view,record,schema,true),
                    out var stackIdentity,out var stackError)||stackIdentity==null)
            {
                Diagnostic($"Base tasting debug: pre-eat snapshot captured=False reason=stack_identity_invalid detail={stackError??"unknown"} item='{activeName}' ({activeId}).");
                return null;
            }
            if(!SmapiTastingRuntimeProbe.ProbeStaticStackContract(item,view,stableFingerprint,out var probeReason))
            {
                // 静态堆叠探针仅作为 Harmony 兼容性诊断；品鉴资格以权威材料身份、表型记录、
                // 实际消耗事务与堆叠等价指纹为准，不再因第三方堆叠补丁而阻断合法品鉴。
                Diagnostic($"Base tasting debug: stack probe advisory='{probeReason??"unknown"}'; continuing with authoritative material/phenotype/consumption evidence.");
            }
            var phenotype=EvaluationPhenotypeAdapter.FromHostLookup(lookup,query,catalog);
            if(phenotype.Status!=EvaluationInputStatus.Trusted)
            {
                Diagnostic($"Base tasting debug: pre-eat snapshot captured=False reason=phenotype_untrusted item='{activeName}' ({activeId}).");
                return null;
            }
            int day=CurrentGameDay();
            string displayName=SafeDisplayName(item);
            var snapshot=new TastingPreEatSnapshot(
                playerId,saveId,day,item.QualifiedItemId,displayName,
                view.RuntimeType,item.Stack,stableFingerprint,
                lookup.MaterialId!,lookup.SpeciesId??record.Material.Identity.SpeciesId,
                CategoryForItem(item),stackIdentity,phenotype);
            if(!pending.BeginAttempt(snapshot,tickCounter))
            {
                Diagnostic($"Base tasting debug: pre-eat snapshot captured=False reason=pending_snapshot_invalid item='{activeName}' ({activeId}).");
                return null;
            }
            var displayItem=CreateSafeDisplayItem(item);
            Diagnostic($"Base tasting debug: pre-eat snapshot captured=True item='{activeName}' ({activeId}) materialId={lookup.MaterialId} speciesId={snapshot.SpeciesId} stack={item.Stack} phenotypeStatus={phenotype.Status} phenotypeEffects={phenotype.Effects.Count} displayIconResolved={displayItem!=null}.");
            return new TastingEatCallState(snapshot,item,index,item.Stack,stableFingerprint,displayItem);
        }
        catch(Exception ex)
        {
            Diagnostic($"Base tasting debug: pre-eat snapshot captured=False reason=exception:{ex.GetType().Name} item='{activeName}' ({activeId}).");
            pending.Cancel();
            return null;
        }
    }

    /// <summary>在原版 eatHeldObject 返回后验证可信消耗成功证据；确认成功后立即完成品鉴展示，不依赖动画结束事件。</summary>
    internal void OnEatingCallReturned(Farmer? player,TastingEatCallState? state)
    {
        if(state==null)return;
        try
        {
            if(player==null||!TastingEatingAuthority.IsObservedFarmer(Context.IsWorldReady,Context.IsMainPlayer,
                    player.IsLocalPlayer,ReferenceEquals(player,Game1.player)))
            {
                Diagnostic("Base tasting debug: consumption confirmation failed reason=authority_lost.");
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
            Diagnostic($"Base tasting debug: consumption confirmation confirmed={confirmed} accepted={vanillaAccepted} payloadIdentity={payloadIdentity} payloadUnbound={payloadUnbound} slotAfter={slotStackAfter} remainingVerified={remainingVerified?.ToString()??"n/a"} expectedSlotAfter={Math.Max(0,state.OriginalStack-1)} payloadFingerprintMatches={string.Equals(payloadFingerprint,state.StableItemFingerprint,StringComparison.Ordinal)}.");
            if(!confirmed)
            {
                Diagnostic("Base tasting debug: tasting failed reason=consumption_evidence_rejected.");
                pending.Cancel();
            }
            else
            {
                var snapshot=pending.Complete(playerId,saveId,payloadFingerprint,tickCounter);
                if(snapshot==null)
                {
                    Diagnostic("Base tasting debug: tasting failed reason=confirmed_snapshot_missing.");
                }
                else
                {
                    FinalizeTasting(snapshot,state.DisplayItem);
                }
            }
            state.Completed=true;
        }
        catch(Exception ex)
        {
            pending.Cancel();
            state.Completed=true;
            Diagnostic($"Base tasting debug: consumption confirmation failed reason=exception:{ex.GetType().Name}.");
        }
    }

    internal void OnEatingCallAborted(TastingEatCallState? state)
    {
        if(state!=null&&state.Completed)return;
        if(pending.Phase!=TastingPendingPhase.None)
            Diagnostic($"Base tasting debug: tasting skipped reason=eat_call_aborted phase={pending.Phase}.");
        pending.Cancel();
        if(state!=null)state.Completed=true;
    }

    /// <summary>原版 doneEating 完成事件的非阻断诊断观测；品鉴结果已在确认实际消耗后独立完成。</summary>
    internal void OnEatingCompleted(Farmer? player)
    {
        try
        {
            if(player==null||!TastingEatingAuthority.IsObservedFarmer(Context.IsWorldReady,Context.IsMainPlayer,
                    player.IsLocalPlayer,ReferenceEquals(player,Game1.player)))
                return;
            if(lastEatItemName==null)return;
            Diagnostic($"Base tasting debug: doneEating completion event observed item='{lastEatItemName}' ({lastEatItemId??"<none>"}) tastingFinalized={lastEatFinalized}.");
            lastEatItemName=null;
            lastEatItemId=null;
            lastEatFinalized=false;
        }
        catch(Exception ex)
        {
            MonitorLog($"Base tasting completion observation failed safely: {ex.GetType().Name}.",LogLevel.Trace);
        }
    }

    /// <summary>基于食用前可信快照计算感官评价并显示非阻塞反馈；持久化知识登记独立尝试且不阻断展示。</summary>
    private void FinalizeTasting(TastingPreEatSnapshot snapshot,Item? displayItem)
    {
        string itemLabel=$"'{snapshot.ItemDisplayName}' ({snapshot.ItemQualifiedItemId})";
        try
        {
            EvaluationRuleSet? ruleSet;
            try{ruleSet=ruleSetProvider();}
            catch(Exception ex)
            {
                Diagnostic($"Base tasting debug: sensory projection failed reason=ruleset_exception:{ex.GetType().Name} item={itemLabel}.");
                return;
            }
            var subject=EvaluationSubject.RawMaterial(snapshot.SpeciesId,snapshot.ItemQualifiedItemId,snapshot.Category);
            var context=new EvaluationContext(BaseEvaluationContent.FreshEatingUseId,
                EvaluationAuthority.HostAuthoritative,2,snapshot.SaveId??"default",false);
            var projection=TastingSensoryProjector.Project(ruleSet,snapshot.Phenotype,subject,context,
                effectRanges,evaluationService);
            if(!projection.Success||projection.Knowledge==null)
            {
                Diagnostic($"Base tasting debug: sensory projection success=False reason={projection.Error??"unknown"} phenotypeEffects={snapshot.Phenotype.Effects.Count} item={itemLabel}; tasting skipped.");
                return;
            }
            var knowledge=projection.Knowledge;
            string sensory=knowledge.Observations.Count==0
                ?"none"
                :string.Join(",",knowledge.Observations.Select(observation=>observation.EffectId+"="+observation.Band));
            string configuredSensory=ruleSet?.TastingSensoryEffectIds.Count.ToString(CultureInfo.InvariantCulture)??"0";
            Diagnostic($"Base tasting debug: sensory projection success=True phenotypeStatus={snapshot.Phenotype.Status} phenotypeEffects={snapshot.Phenotype.Effects.Count} configuredSensoryTraits={configuredSensory} observations=[{sensory}] conclusion={knowledge.Conclusion} item={itemLabel}.");

            TastingMutationResult? result=null;
            string registrationDetail="not_attempted";
            if(controller.Role!=TastingSessionRole.Host||!controller.IsWritable)
            {
                registrationDetail="save_state_read_only_or_unavailable";
            }
            else if(!HostStatusReady())
            {
                registrationDetail="host_status_unavailable";
            }
            else
            {
                try
                {
                    result=controller.TryRecord(snapshot.PlayerId,snapshot.Day,
                        config.MaxTastingRecordsPerPlayer,snapshot.StackIdentity,knowledge);
                    registrationDetail=result.Error??result.Status.ToString();
                }
                catch(Exception ex)
                {
                    registrationDetail="exception:"+ex.GetType().Name;
                }
            }
            bool firstTime=result?.Status==TastingOutcomeStatus.RecordedFirstTime;
            string registrationStatus=result?.Status.ToString()??(registrationDetail.StartsWith("exception:",StringComparison.Ordinal)?"Failed":"NotAttempted");
            Diagnostic($"Base tasting debug: knowledge registration status={registrationStatus} firstTime={firstTime} detail={registrationDetail} knowledgeId={knowledge.KnowledgeId} item={itemLabel}.");

            if(config.ShowTastingFeedback)
            {
                bool hudQueued=ShowFeedback(snapshot.ItemDisplayName,knowledge.Observations,
                    knowledge.Conclusion,firstTime,displayItem);
                lastEatFinalized=true;
                Diagnostic($"Base tasting debug: tasting success=True feedbackShown={hudQueued} hudQueued={hudQueued} iconResolved={displayItem!=null} firstTime={firstTime} item={itemLabel}.");
            }
            else
            {
                lastEatFinalized=true;
                Diagnostic($"Base tasting debug: tasting success=True feedbackShown=False hudQueued=False reason=show_tasting_feedback_disabled item={itemLabel}.");
            }
        }
        catch(Exception ex)
        {
            Diagnostic($"Base tasting debug: tasting success=False reason=exception:{ex.GetType().Name} item={itemLabel}.");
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

    private bool ShowFeedback(string itemName,IReadOnlyList<SensoryObservation> observations,
        TastingConclusion conclusion,bool firstTime,Item? displayItem)
    {
        try
        {
            string message=TastingFeedbackFormatter.Format(itemName,observations,conclusion,key=>
            {
                var translated=helper.Translation.Get(key);
                string? value=translated?.ToString();
                return string.IsNullOrWhiteSpace(value)||string.Equals(value,key,StringComparison.Ordinal)
                    ?null:value;
            },firstTime);
            if(string.IsNullOrWhiteSpace(message))
            {
                Diagnostic("Base tasting debug: feedback HUD not queued reason=empty_message.");
                return false;
            }
            var hud=new HUDMessage(message,6000f,fadeIn:true);
            if(displayItem!=null)hud.messageSubject=displayItem;
            else hud.noIcon=true;
            Game1.addHUDMessage(hud);
            bool queued=Game1.hudMessages!=null&&Game1.hudMessages.Any(existing=>
                ReferenceEquals(existing,hud)||
                string.Equals(existing?.message,message,StringComparison.Ordinal));
            if(!queued)
                Diagnostic($"Base tasting debug: feedback HUD not found in Game1.hudMessages after addHUDMessage (queueCount={Game1.hudMessages?.Count??-1}).");
            return queued;
        }
        catch(Exception ex)
        {
            Diagnostic($"Base tasting debug: feedback HUD failed reason=exception:{ex.GetType().Name}.");
            return false;
        }
    }

    private void Diagnostic(string message)=>MonitorLog(message,LogLevel.Debug);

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

    /// <summary>创建仅用于 HUD 物品图标的独立展示副本；移除遗传绑定与模组元数据，不入库也不参与任何事务。</summary>
    private static Item? CreateSafeDisplayItem(Item source)
    {
        try
        {
            var copy=source.getOne();
            if(copy==null||ReferenceEquals(copy,source)||copy.Stack<=0)return null;
            copy.Stack=1;
            var keys=copy.modData.Keys
                .Where(key=>key==TastingContract.MaterialBindingKey||key==TastingContract.CarrierBindingKey||
                    key.StartsWith("StardewGenetics.",StringComparison.Ordinal))
                .ToArray();
            foreach(string key in keys)copy.modData.Remove(key);
            return copy.QualifiedItemId==source.QualifiedItemId?copy:null;
        }
        catch(Exception)
        {
            return null;
        }
    }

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
        int originalStack,string stableItemFingerprint,Item? displayItem=null)
    {
        Snapshot=snapshot;
        OriginalItem=originalItem;
        InventoryIndex=inventoryIndex;
        OriginalStack=originalStack;
        StableItemFingerprint=stableItemFingerprint;
        DisplayItem=displayItem;
    }

    internal TastingPreEatSnapshot Snapshot {get;}
    internal Item OriginalItem {get;}
    internal int InventoryIndex {get;}
    internal int OriginalStack {get;}
    internal string StableItemFingerprint {get;}
    internal Item? DisplayItem {get;}
    internal bool Completed {get;set;}
}
