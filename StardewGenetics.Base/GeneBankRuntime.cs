using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;

namespace StardewGenetics.Base;

/// <summary>
/// Base 种质资源库运行时：主机权威读取/受限操作/共享过滤快照，客机只读展示与个人收藏，
/// 不建立遗传库存第二权威副本、不绕过 Host 写入门禁。
/// </summary>
internal sealed class GeneBankRuntime : IGeneBankOperations
{
    internal const string FavoritesSaveDataKey="genetics-bank-favorites-v1";
    internal const string SyncMessageType="StardewGenetics.Base/bank.sync";
    internal const string SyncRequestType="StardewGenetics.Base/bank.request";

    private readonly IModHelper helper;
    private readonly IMonitor monitor;
    private readonly CodexRuntime codexRuntime;
    private readonly GeneBankGuestSession guestSession=new();
    private readonly SaveRetryGate favoritesRetry=new(300);
    private IGeneticsHostApi? hostApi;
    private IGeneticsHostGeneBank? bankApi;
    private IGeneticsHostEntityInspection? inspection;
    private IGeneticsHostMaterialEligibility? materialEligibility;
    private IGeneticsHostEngineering? engineeringApi;
    private GeneticsCatalog? catalog;
    private IGeneticsQuery? query;
    private IReadOnlyDictionary<string,TastingEffectRange> evaluationEffectRanges=
        new Dictionary<string,TastingEffectRange>(StringComparer.Ordinal);
    private GeneBankFavoritesState favorites=new();
    private string? playerId;
    private string? saveId;
    private string? guestFavoritesPath;
    private bool saveLoaded;
    private bool hostReady;
    private bool awaitingHostSave;
    private bool favoritesWritable=true;
    private bool guestFavoritesFile;
    private bool favoriteFailureLogged;
    private bool pendingUiRefresh;
    private bool guestRequestLogged;
    private long tickCounter;
    private long nextGuestRequestTick;
    private long cachedCore=-1,cachedBank=-1,cachedCodexRevision=-1;
    private int cachedDifficulty=-1;
    private IReadOnlyList<GeneBankRecordView> cachedHostViews=Array.Empty<GeneBankRecordView>();
    private string? hostSyncSessionId;
    private long hostSyncRevision;

    internal GeneBankRuntime(IModHelper helper,IMonitor monitor,BaseConfig config,CodexRuntime codexRuntime)
    {
        this.helper=helper;
        this.monitor=monitor;
        this.codexRuntime=codexRuntime;
    }

    internal event Action? StateChanged;
    internal EvaluationService? EvaluationService {get;set;}
    internal Func<EvaluationRuleSet?>? EvaluationRuleSetProvider {get;set;}
    internal VarietyGenotypeLookup? VarietyLookup {get;set;}
    private GeneticsBrowserText Text=>new(key=>helper.Translation.Get(key));

    internal void AttachHost(IGeneticsHostApi api,IGeneticsHostGeneBank geneBankApi,
        IGeneticsHostEntityInspection inspectionApi,IGeneticsHostEngineering? engineering=null)
    {
        hostApi=api;
        bankApi=geneBankApi;
        inspection=inspectionApi;
        engineeringApi=engineering;
        query=api.GetQuery();
        catalog=query?.GetCatalog();
        evaluationEffectRanges=TastingEffectRanges.FromCatalog(catalog);
    }

    internal void AttachMaterialEligibility(IGeneticsHostMaterialEligibility? api)=>materialEligibility=api;

    internal void OnSaveLoaded()
    {
        if(hostApi==null||bankApi==null||inspection==null||catalog==null||query==null)return;
        saveLoaded=true;
        hostReady=false;
        awaitingHostSave=false;
        pendingUiRefresh=false;
        guestRequestLogged=false;
        favoritesRetry.Abandon();
        favoriteFailureLogged=false;
        InvalidateHostCache();
        guestSession.Reset();
        saveId=Constants.SaveFolderName;
        playerId=Game1.player?.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
        hostSyncSessionId=Guid.NewGuid().ToString("N");
        hostSyncRevision=0;
        nextGuestRequestTick=tickCounter+60;
        if(!Context.IsMainPlayer)
        {
            LoadGuestFavorites();
            return;
        }
        LoadHostFavorites();
        awaitingHostSave=true;
        TryAttachHostSave();
    }

    internal void OnHostSaveSessionChanged(HostSaveSessionState state)
    {
        if(!saveLoaded)return;
        InvalidateHostCache();
        if(Context.IsMainPlayer)
        {
            var status=SafeHostStatus();
            bool supported=AlphaRuntimePolicy.IsSinglePlayerStatus(status,Context.IsMultiplayer,
                Context.ScreenId!=0,requireSaveAvailable:false);
            hostReady=supported&&(state is HostSaveSessionState.Available or HostSaveSessionState.Saved);
            if(awaitingHostSave&&hostReady)TryAttachHostSave();
        }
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
        saveLoaded=false;
        hostReady=false;
        awaitingHostSave=false;
        pendingUiRefresh=false;
        favoritesRetry.Abandon();
        favoriteFailureLogged=false;
        favorites=new GeneBankFavoritesState();
        guestSession.Reset();
        guestFavoritesPath=null;
        guestFavoritesFile=false;
        InvalidateHostCache();
    }

    internal void OnDayStarted()
    {
        if(!saveLoaded)return;
        if(favoritesRetry.Dirty)
        {
            favoritesRetry.ForceAttempt();
            SaveFavorites();
        }
        if(Context.IsMainPlayer)
        {
            MaintainHostFavoritesFromApi();
            if(hostReady&&Context.IsMultiplayer)SendHostSnapshot();
        }
        else
        {
            MaintainGuestFavorites();
        }
    }

    internal void OnSaving()
    {
        if(!saveLoaded)return;
        if(favoritesRetry.Dirty)
        {
            favoritesRetry.ForceAttempt();
            SaveFavorites();
        }
    }

    internal void OnUpdateTicked()
    {
        tickCounter++;
        if(pendingUiRefresh)
        {
            pendingUiRefresh=false;
            if(HasOpenView?.Invoke()!=false)StateChanged?.Invoke();
        }
        if(saveLoaded&&Context.IsMainPlayer&&favoritesRetry.Dirty&&favoritesRetry.ShouldAttempt(tickCounter))
            SaveFavorites();
        if(saveLoaded&&!Context.IsMainPlayer&&Context.IsWorldReady&&!guestSession.IsSynchronized&&
            tickCounter>=nextGuestRequestTick)
        {
            RequestHostSnapshot();
            nextGuestRequestTick=tickCounter+600;
        }
    }

    internal void OnInventoryChanged(InventoryChangedEventArgs e)
    {
        if(e==null||!e.IsLocalPlayer||!ReferenceEquals(e.Player,Game1.player))return;
        pendingUiRefresh=true;
    }

    /// <summary>仅在对应界面已打开时派发刷新；未打开时丢弃待刷新标记，打开动作本身会读取最新状态。</summary>
    internal Func<bool>? HasOpenView {get;set;}

    internal void OnEvaluationRulesChanged()
    {
        InvalidateHostCache();
        pendingUiRefresh=true;
        StateChanged?.Invoke();
    }

    internal void OnVarietyStateChanged()
    {
        InvalidateHostCache();
        pendingUiRefresh=true;
    }

    internal void OnCodexStateChanged()
    {
        InvalidateHostCache();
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
            if(saveLoaded&&Context.IsMainPlayer&&hostReady&&Context.IsMultiplayer)
                SendHostSnapshot();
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
            monitor.Log("Base gene bank ignored a shared snapshot that was not sent by the host.",LogLevel.Trace);
            return;
        }
        GeneBankGuestSyncMessage? message;
        try{message=e.ReadAs<GeneBankGuestSyncMessage>();}
        catch(Exception ex)
        {
            monitor.Log($"Base gene bank shared snapshot could not be decoded: {ex.GetType().Name}",LogLevel.Trace);
            return;
        }
        var codexState=codexRuntime.Session.State;
        if(codexState==null||!codexRuntime.Session.IsSynchronized||
            !guestSession.Apply(message,codexState.Difficulty,codexRuntime.Session.Revision))
            return;
        MaintainGuestFavorites();
        pendingUiRefresh=true;
        monitor.Log("Base gene bank shared snapshot synchronized from host.",LogLevel.Trace);
    }

    private void TryAttachHostSave()
    {
        if(!saveLoaded||!Context.IsMainPlayer||hostApi==null||bankApi==null||catalog==null||query==null)return;
        var status=SafeHostStatus();
        if(status==null||!status.IsSaveSessionAvailable)return;
        if(AlphaRuntimePolicy.IsMultiplayerUnsupported(status,Context.IsMultiplayer,Context.ScreenId!=0)||
            !AlphaRuntimePolicy.IsSinglePlayerStatus(status,Context.IsMultiplayer,Context.ScreenId!=0))
        {
            hostReady=false;
            awaitingHostSave=false;
            pendingUiRefresh=true;
            monitor.Log("Base germplasm bank is read-only: Stardew Genetics Alpha supports single-player only.",LogLevel.Trace);
            return;
        }
        hostReady=true;
        awaitingHostSave=false;
        pendingUiRefresh=true;
        MaintainHostFavoritesFromApi();
        if(Context.IsMultiplayer&&status.Role==HostMultiplayerRole.Host)SendHostSnapshot();
        monitor.Log("Base gene bank host session ready.",LogLevel.Trace);
    }

    private void MaintainHostFavorites(HostGeneBankSnapshot? snapshot)
    {
        if(!saveLoaded||!Context.IsMainPlayer||!favoritesWritable||string.IsNullOrWhiteSpace(playerId))return;
        GeneBankFavoritesMaintenance.MaintainFromHost(favorites,playerId,snapshot,favoritesWritable,
            ()=>
            {
                pendingUiRefresh=true;
                OnFavoritesChanged();
            });
    }

    private void MaintainHostFavoritesFromApi()
    {
        if(!saveLoaded||!Context.IsMainPlayer||!hostReady||hostApi==null||bankApi==null||
            !favoritesWritable||string.IsNullOrWhiteSpace(playerId))return;
        try
        {
            var status=hostApi.GetStatus();
            if(!status.IsSaveSessionAvailable)return;
            MaintainHostFavorites(bankApi.GetGeneBank(BaseOfficialContent.OwnerId));
        }
        catch(Exception)
        {
        }
    }

    private void MaintainGuestFavorites()
    {
        if(!saveLoaded||Context.IsMainPlayer||!favoritesWritable||string.IsNullOrWhiteSpace(playerId))return;
        var codexState=codexRuntime.Session.State;
        if(guestSession.IsSynchronized&&(codexState==null||!codexRuntime.Session.IsSynchronized||
            !guestSession.MatchesCodexState(codexState.Difficulty,codexRuntime.Session.Revision)))
        {
            guestSession.Reset();
            nextGuestRequestTick=tickCounter;
            return;
        }
        GeneBankFavoritesMaintenance.MaintainFromGuest(favorites,playerId,guestSession,favoritesWritable,
            ()=>
            {
                pendingUiRefresh=true;
                OnFavoritesChanged();
            });
    }

    private void InvalidateHostCache()
    {
        cachedCore=-1;
        cachedBank=-1;
        cachedCodexRevision=-1;
        cachedDifficulty=-1;
        cachedHostViews=Array.Empty<GeneBankRecordView>();
    }

    private IReadOnlyList<GeneBankRecordView> BuildHostViews(HostGeneBankSnapshot snapshot,bool observeMaterials)
    {
        // 仅在玩家实际打开/刷新种质库视图时记录可观察知识；难度切换或后台共享快照不得自动产生永久知识。
        if(observeMaterials&&snapshot.Records!=null)
        {
            foreach(var record in snapshot.Records)
                codexRuntime.ObserveBankMaterial(record?.Lookup?.Material);
        }
        var state=codexRuntime.Session.State;
        long codexRevision=codexRuntime.Session.Revision;
        int difficultyRank=(int)(state?.Difficulty??ResearchDifficulty.Normal);
        if(cachedCore==snapshot.CoreRevision&&cachedBank==snapshot.BankRevision&&
            cachedCodexRevision==codexRevision&&cachedDifficulty==difficultyRank)
            return cachedHostViews;
        var difficulty=state?.Difficulty??ResearchDifficulty.Normal;
        IReadOnlyList<HostGeneBankCarrierEntry>? carrierEntries=null;
        bool carrierQueryComplete=true;
        if(snapshot.Records!=null&&snapshot.Records.Any(record=>record?.IsCarrier==true)&&bankApi!=null)
        {
            try
            {
                var carrierQuery=bankApi.QueryGeneBankCarriers(BaseOfficialContent.OwnerId,
                    new HostGeneBankCarrierFilter(Visibility:EngineeringContent.HostVisibilityFor(difficulty)));
                if(carrierQuery.Status==HostGeneBankReadStatus.Available)
                    carrierEntries=carrierQuery.Entries;
                else
                    carrierQueryComplete=false;
            }
            catch(Exception ex)
            {
                carrierQueryComplete=false;
                monitor.Log($"Base gene bank carrier query failed: {ex.GetType().Name}",LogLevel.Trace);
            }
        }
        // B7.4-R1：运行时只构建普通浏览视图与可信表型输入；用途评价由 ViewModel 在启用筛选/排序或查看详情时按需生成。
        var views=GeneBankPresentation.BuildRecords(snapshot.Records,catalog,query,state,
            difficulty,Text,carrierEntries,categoryResolver:TrustedItemCategoryResolver.FromQualifiedItemId,
            varietyLookup:VarietyLookup);
        if(carrierQueryComplete)
        {
            cachedCore=snapshot.CoreRevision;
            cachedBank=snapshot.BankRevision;
            cachedCodexRevision=codexRevision;
            cachedDifficulty=difficultyRank;
            cachedHostViews=views;
        }
        return views;
    }

    private HostMaterialEligibility SafeEligibility(Item item)
    {
        if(materialEligibility==null)
            return MaterialEligibilityRules.UnavailableResult("host.material.unsupported");
        try
        {
            return materialEligibility.QueryMaterialEligibility(BaseOfficialContent.OwnerId,item,
                HostMaterialUse.GeneBankDeposit)??
                MaterialEligibilityRules.UnavailableResult("host.material.unavailable");
        }
        catch(Exception)
        {
            return MaterialEligibilityRules.UnavailableResult("host.material.unavailable");
        }
    }

    private IReadOnlyList<GeneBankInventoryItem> BuildInventory(
        HostEngineeringCarrierQueryResult? playerCarriers=null)
    {
        if(!Context.IsMainPlayer||!Context.IsWorldReady||Game1.player?.Items==null)
            return Array.Empty<GeneBankInventoryItem>();
        var text=Text;
        var result=new List<GeneBankInventoryItem>();
        var carriers=new Dictionary<int,HostEngineeringCarrierEntry>();
        if(playerCarriers?.Status==HostEngineeringCarrierQueryStatus.Available&&playerCarriers.Entries!=null)
            foreach(var entry in playerCarriers.Entries)
                if(entry!=null&&entry.SlotIndex>=0)carriers.TryAdd(entry.SlotIndex,entry);
        for(int slot=0;slot<Game1.player.Items.Count;slot++)
        {
            var item=Game1.player.Items[slot];
            if(item==null)continue;
            int quality=item is StardewValley.Object obj?obj.Quality:0;
            if(carriers.TryGetValue(slot,out var carrier)&&carrier.Resolved&&
                !string.IsNullOrWhiteSpace(carrier.CarrierMaterialId))
            {
                result.Add(new GeneBankInventoryItem(slot,item.DisplayName,carrier.Quantity,quality,
                    GeneBankPresentation.QualityLabel(quality,text),true,carrier.CarrierMaterialId,
                    text.Text("bank.carrier.role")));
                continue;
            }
            var queried=SafeEligibility(item);
            var eligibility=MaterialEligibilityRules.EvaluateGeneBankItem(queried);
            if(!eligibility.Relevant)continue;
            var lookup=queried.Lookup;
            if(!GeneticEntityIdentity.Classify(lookup,catalog,item.QualifiedItemId).IsRecognized)continue;
            string? reasonLabel=string.IsNullOrWhiteSpace(eligibility.ReasonKey)
                ?null
                :text.SafeText(eligibility.ReasonKey!,eligibility.ReasonKey!);
            result.Add(new GeneBankInventoryItem(slot,item.DisplayName,item.Stack,quality,
                GeneBankPresentation.QualityLabel(quality,text),eligibility.CanDeposit,
                eligibility.CanDeposit?lookup.MaterialId:null,text.RoleName(lookup.Role),reasonLabel));
        }
        return result.AsReadOnly();
    }

    internal GeneBankViewSource BuildViewSource()
    {
        if(!saveLoaded)return GeneBankViewSource.Unavailable();
        var localStatus=SafeHostStatus();
        if(AlphaRuntimePolicy.IsMultiplayerUnsupported(localStatus,Context.IsMultiplayer,Context.ScreenId!=0))
            return new GeneBankViewSource(HostGeneBankReadStatus.Available,null,0,0,
                Array.Empty<GeneBankRecordView>(),Array.Empty<GeneBankInventoryItem>(),false,false,
                Text.Text("bank.readonly.multiplayer"))
            {
                Difficulty=codexRuntime.Session.State?.Difficulty??ResearchDifficulty.Normal
            };
        if(!Context.IsMainPlayer)
        {
            var guestCodex=codexRuntime.Session.State;
            if(guestSession.IsSynchronized&&(guestCodex==null||!codexRuntime.Session.IsSynchronized||
                !guestSession.MatchesCodexState(guestCodex.Difficulty,codexRuntime.Session.Revision)))
            {
                guestSession.Reset();
                nextGuestRequestTick=tickCounter;
            }
            if(!guestSession.IsSynchronized)
                return new(HostGeneBankReadStatus.Available,null,0,0,Array.Empty<GeneBankRecordView>(),
                    Array.Empty<GeneBankInventoryItem>(),false,true,null);
            MaintainGuestFavorites();
            var text=Text;
            var guestViews=guestSession.Records
                .Select(record=>GeneBankSharedSync.ToView(record,"",text.Text("material.title"),
                    text.Text("material.help"),text)).ToArray();
            return new(HostGeneBankReadStatus.Available,null,0,guestSession.Revision,guestViews,
                Array.Empty<GeneBankInventoryItem>(),false,true,null)
            {
                Difficulty=codexRuntime.Session.State?.Difficulty??ResearchDifficulty.Normal
            };
        }
        if(hostApi==null||bankApi==null||catalog==null||query==null||inspection==null)
            return GeneBankViewSource.Unavailable("host.bank.unsupported");
        var status=hostApi.GetStatus();
        if(!status.IsInitialized||!status.IsSaveSessionAvailable)
            return new(HostGeneBankReadStatus.Unavailable,"host.save.unavailable",0,0,
                Array.Empty<GeneBankRecordView>(),Array.Empty<GeneBankInventoryItem>(),false,false,null);
        var snapshot=bankApi.GetGeneBank(BaseOfficialContent.OwnerId);
        if(snapshot.Status!=HostGeneBankReadStatus.Available)
            return new(snapshot.Status,snapshot.ErrorCode,snapshot.CoreRevision,snapshot.BankRevision,
                Array.Empty<GeneBankRecordView>(),Array.Empty<GeneBankInventoryItem>(),false,false,null);
        MaintainHostFavorites(snapshot);
        var views=BuildHostViews(snapshot,observeMaterials:true);
        HostEngineeringCarrierQueryResult? playerCarriers=null;
        if(engineeringApi!=null&&status.Capabilities.HasFlag(HostApiCapabilities.EngineeringCarrierProjection))
        {
            try
            {
                var difficulty=codexRuntime.Session.State?.Difficulty??ResearchDifficulty.Normal;
                playerCarriers=engineeringApi.QueryPlayerCarriers(BaseOfficialContent.OwnerId,
                    new HostEngineeringCarrierFilter(Visibility:EngineeringContent.HostVisibilityFor(difficulty)));
            }
            catch(Exception ex)
            {
                monitor.Log($"Base gene bank player carrier query failed: {ex.GetType().Name}",LogLevel.Trace);
            }
        }
        var inventory=BuildInventory(playerCarriers);
        bool canWrite=AlphaRuntimePolicy.CanWriteLocalSinglePlayer(status,Context.IsMultiplayer,
            Context.ScreenId!=0,saveLoaded,Context.IsWorldReady,Context.IsMainPlayer,Game1.player!=null);
        return new(HostGeneBankReadStatus.Available,null,snapshot.CoreRevision,snapshot.BankRevision,
            views,inventory,canWrite,false,canWrite?null:Text.Text("bank.readonly.unavailable"))
        {
            Difficulty=codexRuntime.Session.State?.Difficulty??ResearchDifficulty.Normal
        };
    }

    internal GeneBankViewModel CreateViewModel()
    {
        var player=playerId??Game1.player?.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture)??"unknown";
        return new GeneBankViewModel(BuildViewSource,this,favorites,player,OnFavoritesChanged,Text,
            ruleSetProvider:EvaluationRuleSetProvider,
            evaluationService:EvaluationService,
            evaluationAuthority:EvaluationAuthority.HostAuthoritative,
            saveScopeProvider:()=>Context.IsWorldReady?Constants.SaveFolderName??"default":"default",
            effectRangesProvider:()=>evaluationEffectRanges);
    }

    internal void OnFavoritesChanged()
    {
        if(!saveLoaded||!favoritesWritable||string.IsNullOrWhiteSpace(playerId))return;
        favoritesRetry.MarkDirty(tickCounter);
        SaveFavorites();
    }

    /// <summary>受限操作入口：仅主机主玩家经 Host 正式接口提交；客机与不可用状态安全拒绝。</summary>
    public HostGeneBankOperationResult Submit(HostGeneBankRequest request)
    {
        if(!saveLoaded||hostApi==null||bankApi==null)
            return new(HostOperationStatus.Unavailable,"host.save.unavailable");
        if(!Context.IsMainPlayer||Context.IsWorldReady==false)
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
        try
        {
            var result=bankApi.SubmitGeneBankOperation(BaseOfficialContent.OwnerId,request);
            if(result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused)
            {
                InvalidateHostCache();
                if(status.Role==HostMultiplayerRole.Host&&Context.IsMultiplayer)SendHostSnapshot();
                pendingUiRefresh=true;
            }
            return result;
        }
        catch(Exception ex)
        {
            monitor.Log($"Base gene bank operation failed: {ex.GetType().Name}",LogLevel.Trace);
            return new(HostOperationStatus.Unavailable,"host.operation.failed");
        }
    }

    private GeneBankFavoritesState? LoadFavoritesState(string? raw,string source)
    {
        if(string.IsNullOrWhiteSpace(raw))return new GeneBankFavoritesState();
        if(GeneBankFavoritesCodec.TryDecode(raw,out var decoded)&&decoded!=null)return decoded;
        monitor.Log($"Base gene bank favorites data is invalid or unsupported ({source}); original data is preserved and favorite writes are disabled for this save.",LogLevel.Error);
        favoritesWritable=false;
        return new GeneBankFavoritesState();
    }

    private void LoadHostFavorites()
    {
        favoritesWritable=true;
        guestFavoritesFile=false;
        guestFavoritesPath=null;
        try
        {
            var raw=helper.Data.ReadSaveData<string>(FavoritesSaveDataKey);
            favorites=LoadFavoritesState(raw,"save data")??new GeneBankFavoritesState();
        }
        catch(Exception ex)
        {
            monitor.Log($"Base gene bank favorites save data could not be read: {ex.GetType().Name}",LogLevel.Warn);
            favoritesWritable=false;
            favorites=new GeneBankFavoritesState();
        }
    }

    private void LoadGuestFavorites()
    {
        favoritesWritable=true;
        guestFavoritesFile=true;
        guestFavoritesPath=BuildGuestFavoritesPath();
        if(guestFavoritesPath==null||!File.Exists(guestFavoritesPath))
        {
            favorites=new GeneBankFavoritesState();
            return;
        }
        try
        {
            var raw=File.ReadAllText(guestFavoritesPath);
            favorites=LoadFavoritesState(raw,"local player file")??new GeneBankFavoritesState();
        }
        catch(Exception ex)
        {
            monitor.Log($"Base gene bank guest favorites file could not be read: {ex.GetType().Name}",LogLevel.Warn);
            favoritesWritable=false;
            favorites=new GeneBankFavoritesState();
        }
    }

    private string? BuildGuestFavoritesPath()
    {
        if(string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(playerId))return null;
        string key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(saveId))).ToLowerInvariant();
        return Path.Combine(helper.DirectoryPath,"bank-favorites",key,playerId+".json");
    }

    private void SaveFavorites()
    {
        if(!saveLoaded||!favoritesRetry.Dirty)return;
        if(!favoritesWritable||string.IsNullOrWhiteSpace(playerId))
        {
            favoritesRetry.Abandon();
            return;
        }
        if(!favoritesRetry.ShouldAttempt(tickCounter))return;
        try
        {
            var encoded=GeneBankFavoritesCodec.Encode(favorites);
            if(guestFavoritesFile)
            {
                var path=guestFavoritesPath??=BuildGuestFavoritesPath()
                    ??throw new InvalidOperationException("Guest favorites path unavailable.");
                var directory=Path.GetDirectoryName(path)
                    ??throw new InvalidOperationException("Guest favorites directory unavailable.");
                Directory.CreateDirectory(directory);
                var temporary=path+".tmp";
                File.WriteAllText(temporary,encoded,new UTF8Encoding(false));
                if(File.Exists(path))File.Replace(temporary,path,null);
                else File.Move(temporary,path);
            }
            else
            {
                helper.Data.WriteSaveData(FavoritesSaveDataKey,encoded);
            }
            if(favoritesRetry.MarkSuccess()&&favoriteFailureLogged)
            {
                favoriteFailureLogged=false;
                monitor.Log("Base gene bank favorites retry succeeded.",LogLevel.Trace);
            }
        }
        catch(Exception ex)
        {
            bool log=favoritesRetry.MarkFailure(tickCounter);
            if(log)
            {
                favoriteFailureLogged=true;
                monitor.Log($"Base gene bank favorites could not be saved; pending state retained for bounded retry: {ex.GetType().Name}: {ex.Message}",LogLevel.Warn);
            }
        }
    }

    private void SendHostSnapshot()
    {
        if(Context.IsMultiplayer)return;
        if(!saveLoaded||!Context.IsMainPlayer||!hostReady||hostApi==null||bankApi==null||catalog==null||
            query==null||!Context.IsMultiplayer)return;
        var status=hostApi.GetStatus();
        if(!status.IsSaveSessionAvailable)return;
        var snapshot=bankApi.GetGeneBank(BaseOfficialContent.OwnerId);
        if(snapshot.Status!=HostGeneBankReadStatus.Available||snapshot.Records==null)return;
        try
        {
            MaintainHostFavorites(snapshot);
            var views=BuildHostViews(snapshot,observeMaterials:false);
            var codexState=codexRuntime.Session.State;
            hostSyncRevision=checked(hostSyncRevision+1);
            string session=hostSyncSessionId??=Guid.NewGuid().ToString("N");
            var difficulty=codexState?.Difficulty??ResearchDifficulty.Normal;
            var message=GeneBankSharedSync.CreateMessage(session,hostSyncRevision,views,difficulty,
                codexRuntime.Session.Revision);
            helper.Multiplayer.SendMessage(message,SyncMessageType,new[]{BaseOfficialContent.OwnerId});
        }
        catch(Exception ex)
        {
            monitor.Log($"Base gene bank host snapshot could not be sent: {ex.GetType().Name}",LogLevel.Trace);
        }
    }

    private void RequestHostSnapshot()
    {
        if(Context.IsMultiplayer)return;
        try
        {
            helper.Multiplayer.SendMessage(new GeneBankSyncRequest(),SyncRequestType,
                new[]{BaseOfficialContent.OwnerId});
            if(!guestRequestLogged)
            {
                guestRequestLogged=true;
                monitor.Log("Base gene bank requested shared germplasm snapshot from the host.",LogLevel.Trace);
            }
        }
        catch(Exception ex)
        {
            monitor.Log($"Base gene bank sync request failed: {ex.GetType().Name}",LogLevel.Trace);
        }
    }
}
