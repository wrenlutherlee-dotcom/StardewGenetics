using StardewGenetics.Core.Api;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewModdingAPI;
using HarmonyLib;
using StardewValley;
using StardewValley.Menus;
using StardewValley.SpecialOrders;
using StardewValley.TerrainFeatures;
using StardewValley.Tools;
using StardewModdingAPI.Events;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.Diagnostics;
using System.Security.Cryptography;
using System.Globalization;

namespace StardewGenetics.Host;

/// <summary>开发宿主入口，初始化规则并管理主机存档会话。</summary>
public sealed class ModEntry : Mod
{
    private const string EmbeddedCheckpointKey="StardewGenetics.Host/CheckpointV1";
    private const string SaveConfirmationKey="StardewGenetics.Host/SaveConfirmationV1";
    private const string GroundSaveOmissionsKey="StardewGenetics.Host/GroundSaveOmissionsV1";
    private const string OfficialBaseModId="StardewGenetics.Base";
    private (string Checkpoint,string Confirmation,string? Omissions)? pendingJournalConfirmation;
    private GeneticsCore? core;
    private StartupApi? startup;
    private HostSaveSession? save;
    private HostSaveLifecycle? saveLifecycle;
    private ResourceSession? resourceSession;
    private HostJointRecoveryJournal? recoveryJournal;
    private SmapiFounderBootstrap? founderBootstrap;
    private SmapiPlantingTransaction? planting;
    private SmapiPlantRemovalTransaction? plantRemoval;
    private SmapiMaturityTransaction? maturity;
    private SmapiHarvestTransaction? harvest;
    private HostJointTransactionExecutor? groundTransactions;
    private HostGeneBankService? geneBank;
    private HostBreedingService? breeding;
    private HostEngineeringService? engineering;
    private HostCommissionService? commission;
    private HostBreedingBindingIndex? breedingMappings;
    private byte[]? hostSecret;
    private bool founderBootstrapBlocked;
    private bool plantingBlocked;
    private bool plantRemovalBlocked;
    private bool maturityBlocked;
    private bool harvestBlocked;
    private bool founderBootstrapPending;
    private bool deferredFounderRegistration;
    private bool deferredWorldBinding;
    private bool quickLoadPending;
    private HostSaveLifecycle? quickSaveLifecycle;
    private bool blocked;
    private bool growthBlocked;
    private bool colorBlocked;
    private bool pollinationBlocked;
    private SmapiNetworkAdapter? network;
    private string? networkRuntimeRevision;
    private bool hostRuntimeReady;
    private (int Slot,string Fingerprint)? pendingGuestFounder;
    private int guestFounderWait;
    private SmapiContentPatcherReadiness? patcherReadiness;
    private HostStartupGate? startupGate;
    private bool legacyChecked;
    private readonly HashSet<HoeDirt> pendingGrowth=new(ReferenceEqualityComparer.Instance);
    private readonly List<(HoeDirt Dirt,Crop Crop)> pendingMaturity=new();
    private bool lifecyclePending;
    private long? lastLifecycleDay;
    private Farmer? sessionPlayer;
    private string? sessionSaveId;
    private (bool Present,string? Raw)? sessionLoadedEmbeddedCheckpoint;
    private long sessionPlayerId=-1;
    private bool? lastSinglePlayerRuntime;
    private long materialInspectionGeneration;
    private long cachedMaterialInspectionGeneration=-1;
    private Dictionary<string,TrackedMaterial>? cachedMaterialIndex;
    private string? cachedMaterialSaveId;
    private readonly HostMarketPriceCache marketPriceCache=new();
    private long cachedMaterialEligibilityGeneration=-1;
    private readonly Dictionary<(HostMaterialUse Use,string Key),HostMaterialEligibility> materialEligibilityCache=new();
    private long cachedGeneBankEligibilityGeneration=-1;
    private HostGeneBankState? cachedGeneBankEligibilityState;
    private bool cachedGeneBankEligibilityValid;
    private readonly Dictionary<string,HostMaterialEntityLookup> geneBankLookupCache=new(StringComparer.Ordinal);
    private readonly Dictionary<(HostMaterialUse Use,string RecordId),HostMaterialEligibility> geneBankMaterialEligibilityCache=new();
    private GeneticsCatalog? frozenCatalog;
    private IReadOnlySet<string>? marketValueEffectIds;
    private Func<HostSeedValueRequest,double?>? seedValueResolver;
    private Func<long>? seedValueRevisionProvider;
    private IReadOnlySet<string>? yieldBonusEffectIds;
    private IReadOnlySet<string>? regrowthSpeedEffectIds;
    private IReadOnlySet<string>? continuousHarvestEffectIds;
    private IReadOnlySet<string>? birdResistanceEffectIds;
    private IReadOnlyList<HostCropEnvironmentPolicyDefinition> cropEnvironmentPolicies=
        Array.Empty<HostCropEnvironmentPolicyDefinition>();
    private HostNaturalPollinationSettings naturalPollinationSettings=HostNaturalPollinationSettings.Default;

    /// <summary>注册生命周期事件。</summary>
    public override void Entry(IModHelper helper)
    {
        HostStackDiagnostics.Configure(helper.DirectoryPath,message=>Monitor.Log(message,LogLevel.Warn));
        startup=new StartupApi(id=>helper.ModRegistry.IsLoaded(id),
            ()=>network?.CurrentAuthorizedInventoryView(),
            ()=>network?.RequestInventoryRefresh()==true,
            ()=>hostRuntimeReady,
            ()=>SaveSessionAvailableForApi(),
            ()=>CanWriteSinglePlayerGameplay(),
            ()=>
            {
                var role=HostAlphaRuntime.ResolveRole(Context.IsWorldReady,Context.ScreenId,Context.IsMainPlayer,
                    Context.IsMultiplayer);
                if(role==HostMultiplayerRole.SinglePlayer&&!SinglePlayerContextActive())
                    return HostMultiplayerRole.Unknown;
                return role;
            },
            SubmitHostOperation,
            owner=>resourceSession?.ForOwner(owner),
            InspectMaterialEntity,
            inspectionRevision:()=>materialInspectionGeneration,
            geneBankSnapshot:_=>geneBank?.GetSnapshot()??new(HostGeneBankReadStatus.Unavailable,"host.bank.unavailable"),
            geneBankOperation:(_,request)=>SubmitGeneBankOperation(request),
            geneBankCarrierQuery:(_,filter)=>geneBank?.QueryCarriers(filter)??new HostGeneBankCarrierQueryResult(
                HostGeneBankReadStatus.Unavailable,"host.bank.unavailable"),
            breedingSnapshot:_=>breeding?.GetSnapshot()??new(HostBreedingReadStatus.Unavailable,"host.breeding.unavailable"),
            breedingOperation:(_,request)=>SubmitBreedingOperation(request),
            gameplayPreview:(_,request)=>breeding?.PreviewGameplayOperation(request)??new(
                HostGameplayQuoteStatus.Unavailable,"host.breeding.unavailable"),
            policyLog:message=>Monitor.Log(message,LogLevel.Warn),
            engineeringPreview:(_,request)=>SubmitEngineeringPreview(request),
            engineeringOperation:(_,request)=>SubmitEngineeringOperation(request),
            playerCarrierQuery:filter=>engineering?.QueryPlayerCarriers(filter)??new HostEngineeringCarrierQueryResult(
                HostEngineeringCarrierQueryStatus.Unavailable,"host.engineering.carrier_unavailable"),
            materialEligibility:QueryMaterialEligibility,
            geneBankMaterialEligibility:QueryGeneBankMaterialEligibility,
            commissionConsume:(_,request)=>commission?.ConsumeCommissionMaterial(request)??
                new HostCommissionConsumeResult(HostOperationStatus.Unavailable,"host.commission.unavailable"),
            commissionDeposit:(_,request)=>commission?.DepositCommissionToSpecialOrder(request)??
                new HostCommissionDepositResult(HostOperationStatus.Unavailable,"host.commission.unavailable"),
            commissionEscrow:(_,request)=>commission?.ConsumeCompletedSpecialOrderEscrow(request)??
                new HostCommissionEscrowResult(HostOperationStatus.Unavailable,"host.commission.unavailable"));
        network=new SmapiNetworkAdapter(helper,Monitor,ModManifest.UniqueID,
            ()=>!blocked&&!founderBootstrapPending&&!founderBootstrapBlocked&&save!=null,
            ()=>save?.CanBeginTransaction==true,
            ObserveRemoteInventory);
        network.AuthorizedViewChanged+=()=>startup?.NotifyAuthorizedInventoryViewChanged();
        helper.Events.Content.AssetRequested+=OnAssetRequested;
        helper.Events.Content.AssetsInvalidated+=OnAssetsInvalidated;
        helper.Events.GameLoop.UpdateTicked+=OnFirstTick;
        helper.Events.GameLoop.UpdateTicked+=OnAlphaRuntimeWatch;
        helper.Events.GameLoop.UpdateTicked+=OnClosedShopTick;
        helper.Events.GameLoop.UpdateTicked+=OnDeferredLifecycleTick;
        helper.Events.GameLoop.SaveLoaded+=OnSaveLoaded;
        helper.Events.GameLoop.DayStarted+=OnDayStarted;
        helper.Events.GameLoop.Saving+=OnSaving;
        helper.Events.GameLoop.Saved+=OnSaved;
        helper.Events.GameLoop.ReturnedToTitle+=OnReturnedToTitle;
        helper.Events.Player.InventoryChanged+=OnInventoryChanged;
        helper.Events.Display.MenuChanged+=OnFounderMenuChanged;
    }

    /// <summary>返回启动能力，不暴露核心实例。</summary>
    public override object GetApi()=>startup??throw new InvalidOperationException("Host not initialized.");

    private void OnAssetRequested(object? sender,AssetRequestedEventArgs e)
    {
        if(e.NameWithoutLocale.IsEquivalentTo(HostDefaultCropRegistration.AutoGameteTextureAsset))
        {
            e.LoadFrom(()=>Helper.ModContent.Load<Microsoft.Xna.Framework.Graphics.Texture2D>(
                HostDefaultCropRegistration.AutoGameteModContentPath),AssetLoadPriority.Exclusive);
            return;
        }
        if(e.NameWithoutLocale.IsEquivalentTo("Data/Objects"))
        {
            // 在所有常规 Data/Objects 编辑（含 CP）之后提交自动模板配子物品，不覆盖已有物品。
            e.Edit(EditAutomaticCropGameteObjects,AssetEditPriority.Late+1000);
            return;
        }
        if(e.NameWithoutLocale.IsEquivalentTo(GeneticsContentAsset.DefaultCropTemplatesName))
        {
            e.LoadFrom(()=>new Dictionary<string,string>(StringComparer.Ordinal),AssetLoadPriority.Low);
            return;
        }
        if(!e.NameWithoutLocale.IsEquivalentTo(GeneticsContentAsset.Name))return;
        e.LoadFrom(()=>new Dictionary<string,GeneticContentPack>(StringComparer.Ordinal),AssetLoadPriority.Low);
    }

    /// <summary>为合法默认模板自动作物注册独立宿主配子物品定义；不接触物品实体、遗传状态或存档。</summary>
    private void EditAutomaticCropGameteObjects(IAssetData asset)
    {
        try
        {
            var templates=Helper.GameContent.Load<Dictionary<string,string>>(
                GeneticsContentAsset.DefaultCropTemplatesName);
            if(templates==null||templates.Count==0)return;
            var enabled=templates.Where(pair=>!string.IsNullOrWhiteSpace(pair.Value)).ToArray();
            if(enabled.Length!=1||!Helper.ModRegistry.IsLoaded(enabled[0].Key))return;
            string owner=enabled[0].Key;
            var crops=Helper.GameContent.Load<Dictionary<string,StardewValley.GameData.Crops.CropData>>(
                "Data/Crops");
            if(crops==null||crops.Count==0)return;
            var objects=asset.AsDictionary<string,StardewValley.GameData.Objects.ObjectData>().Data;
            var content=Helper.GameContent.Load<Dictionary<string,GeneticContentPack>>(GeneticsContentAsset.Name);
            var bindings=content==null?Array.Empty<SpeciesBinding>():content.Values
                .Where(pack=>pack!=null)
                .SelectMany(pack=>pack.Bindings??Array.Empty<SpeciesBinding>()).ToArray();
            var candidates=new List<HostDefaultCropCandidate>();
            foreach(var pair in crops)
            {
                string? seed=HostDefaultCropRegistration.ObjectId(pair.Key);
                string? harvest=HostDefaultCropRegistration.ObjectId(pair.Value?.HarvestItemId);
                if(seed==null||seed!=pair.Key||harvest==null||
                    !objects.TryGetValue(seed,out var seedData)||seedData==null||
                    !objects.TryGetValue(harvest,out _))continue;
                candidates.Add(new(seed,harvest,seedData.Category==-74,(pair.Value?.RegrowDays??-1)>0));
            }
            foreach(var item in HostDefaultCropRegistration.GameteItemsFor(candidates,bindings,owner))
            {
                if(objects.ContainsKey(item.ItemId))continue;
                objects[item.ItemId]=new StardewValley.GameData.Objects.ObjectData
                {
                    Name=item.ItemId,
                    DisplayName=HostDefaultCropRegistration.AutoGameteName,
                    Description=HostDefaultCropRegistration.AutoGameteDescription,
                    Type="Basic",
                    Category=0,
                    Price=0,
                    Texture=HostDefaultCropRegistration.AutoGameteTextureAsset,
                    SpriteIndex=0,
                    Edibility=-300,
                    CanBeGivenAsGift=false
                };
            }
        }
        catch(Exception ex)
        {
            Monitor.Log($"Automatic crop gamete item registration skipped: {ex.GetType().Name}: {ex.Message}",
                LogLevel.Warn);
        }
    }

    private void OnAssetsInvalidated(object? sender,AssetsInvalidatedEventArgs e)
    {
        if(core==null||!core.RulesFrozen||e.NamesWithoutLocale==null)return;
        foreach(var asset in new[]{GeneticsContentAsset.Name,GeneticsContentAsset.DefaultCropTemplatesName})
            if(e.NamesWithoutLocale.Any(name=>name.IsEquivalentTo(asset)))
                Monitor.Log(
                    $"Genetic content asset '{asset}' was invalidated after rules froze; frozen definitions remain unchanged until the next game launch.",
                    LogLevel.Warn);
    }

    private void OnFirstTick(object? sender,UpdateTickedEventArgs e)
    {
        if(!legacyChecked)
        {
            legacyChecked=true;
            if(Helper.ModRegistry.IsLoaded("StardewGenetics.Core"))
            {
                Helper.Events.GameLoop.UpdateTicked-=OnFirstTick;
                blocked=true;
                startup?.Abort();
                Monitor.Log("Legacy preview detected. Development host disabled.",LogLevel.Warn);
                return;
            }
            AttachQuickSaveEvents();
            startupGate=new HostStartupGate();
            patcherReadiness=new SmapiContentPatcherReadiness(Helper);
        }
        var readiness=patcherReadiness!.Probe();
        var decision=startupGate!.Evaluate(readiness.Readiness,readiness.Detail);
        switch(decision)
        {
            case HostStartupGateDecision.Wait:
                return;
            case HostStartupGateDecision.AlreadyCompleted:
                Helper.Events.GameLoop.UpdateTicked-=OnFirstTick;
                return;
            case HostStartupGateDecision.TimedOut:
                Helper.Events.GameLoop.UpdateTicked-=OnFirstTick;
                blocked=true;
                core=null;
                startup?.Abort();
                Monitor.Log(
                    $"Genetics host initialization aborted: Content Patcher did not report ready within {startupGate.WaitedTicks} update ticks "+
                    $"(last state: {startupGate.LastReadiness}{(string.IsNullOrWhiteSpace(startupGate.LastDetail)?"":"; "+startupGate.LastDetail)}).",
                    LogLevel.Error);
                return;
            default:
                Helper.Events.GameLoop.UpdateTicked-=OnFirstTick;
                InitializeHost();
                return;
        }
    }

    /// <summary>读取 SMAPI/Content Patcher 最终作物数据；仅在既有启动注册窗口补齐常规作物映射。</summary>
    private void RegisterDefaultCropTemplates(GeneticsCore candidate,RegistrationSession session)
    {
        Dictionary<string,string>? templates;
        try
        {
            templates=Helper.GameContent.Load<Dictionary<string,string>>(GeneticsContentAsset.DefaultCropTemplatesName);
        }
        catch(Exception ex)
        {
            Monitor.Log($"Default crop template asset unavailable; automatic fallback disabled: {ex.Message}",LogLevel.Warn);
            return;
        }
        if(templates==null||templates.Count==0)return; // 无 Base/默认配置时 Host 保持独立，不自动启用遗传内容。
        var enabled=templates.Where(pair=>!string.IsNullOrWhiteSpace(pair.Value)).ToArray();
        if(enabled.Length==0)return;
        if(enabled.Length!=1||!Helper.ModRegistry.IsLoaded(enabled[0].Key))
        {
            Monitor.Log("Default crop genetics disabled: configure exactly one loaded template owner.",LogLevel.Warn);
            return;
        }
        var (owner,template)=enabled[0];
        var candidates=new List<HostDefaultCropCandidate>();
        IGeneticsRegistry registry;
        try
        {
            registry=session.ForOwner(owner);
            var crops=Helper.GameContent.Load<Dictionary<string,StardewValley.GameData.Crops.CropData>>("Data/Crops");
            var objects=Helper.GameContent.Load<Dictionary<string,StardewValley.GameData.Objects.ObjectData>>("Data/Objects");
            foreach(var pair in crops)
            {
                // Data/Crops 以原版未限定种子 ID 索引；不猜测非标准/非法内容的物品类型。
                string? seed=HostDefaultCropRegistration.ObjectId(pair.Key);
                string? harvest=HostDefaultCropRegistration.ObjectId(pair.Value?.HarvestItemId);
                if(seed==null||seed!=pair.Key||harvest==null||
                    !objects.TryGetValue(seed,out var seedData)||seedData==null||
                    !objects.TryGetValue(harvest,out var harvestData)||harvestData==null)continue;
                candidates.Add(new(seed,harvest,seedData.Category==-74,(pair.Value?.RegrowDays??-1)>0));
            }
        }
        catch(Exception ex)
        {
            // 可选内容发现失败且没有写入候选注册表：保留显式遗传内容。
            Monitor.Log($"Default crop discovery failed; automatic fallback disabled: {ex.Message}",LogLevel.Warn);
            return;
        }
        int count=HostDefaultCropRegistration.Register(candidate,registry,owner,template,candidates,
            message=>Monitor.Log(message,LogLevel.Warn));
        Monitor.Log($"Default crop genetics registered {count} additional crop species.",LogLevel.Info);
    }

    private void InitializeHost()
    {
        try
        {
            var key=HostRandomSecret.LoadOrCreate(Path.Combine(Helper.DirectoryPath,"host-secret.bin"));
            hostSecret=key.ToArray();
            var loaded=ContentPackLoader.Load(SmapiContentDiscovery.Read(Helper,Monitor),
                ()=>new GeneticsCore(logger:new SmapiGeneticsLogger(Monitor),calculationRandom:new CalculationRandom(key)));
            if(loaded.Core==null)
            {
                foreach(var error in loaded.Errors)
                    Monitor.Log(
                        $"Content error: {error.OwnerId} / {error.Stage} / {error.Index} / {error.Code}{(error.ResourceId==null?"":" / "+error.ResourceId)}",
                        LogLevel.Error);
                blocked=true;
                startup?.Abort();
                return;
            }
            var candidate=loaded.Core;
            var contentRevision=loaded.ContentRevision;
            startup!.Complete(candidate,()=>
            {
                core=candidate;
                if(!core.RulesFrozen||string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint))
                    throw new InvalidOperationException("Rules must be frozen with an effective fingerprint before opening network sessions.");
                networkRuntimeRevision=RuntimeRevision.Compute(
                    contentRevision??throw new InvalidOperationException("Missing content revision."),
                    new[] {
                        new RuntimeComponent("host",ModManifest.Version.ToString(),typeof(ModEntry).Module.ModuleVersionId.ToString("N")),
                        new RuntimeComponent("core","1",typeof(GeneticsCore).Module.ModuleVersionId.ToString("N")),
                        new RuntimeComponent("game",Game1.version,Constants.ApiVersion.ToString()),
                        new RuntimeComponent("rules","1",core.EffectiveRuleFingerprint!)
                    });
                var harmony=new Harmony(ModManifest.UniqueID);
                try
                {
                    SmapiGrowthHook.Install(harmony,ApplyGrowth);
                    SmapiFlowerColorHook.Install(harmony,ApplyFlowerColor);
                    SmapiCropEnvironmentHook.Install(harmony,AllowCropEnvironmentGrowth,
                        AdjustCropEnvironmentWater);
                    SmapiGiantCropHook.Install(harmony,crop=>Monitor.Log(
                        $"Giant crop formation blocked for genetically managed crop at {crop.Dirt?.Location?.NameOrUniqueName} ({crop.tilePosition.X},{crop.tilePosition.Y}).",
                        LogLevel.Trace));
                    SmapiPlantingInputHook.Install(harmony,InterceptManagedPlanting,InterceptManagedPotPlanting,
                        seedId=>core.Bindings.Find("stardew",seedId.StartsWith("(O)",StringComparison.Ordinal)
                            ?seedId:"(O)"+seedId,MaterialRoles.Seed)!=null);
                    SmapiPlantRemovalHook.Install(harmony,InterceptManagedCropRemoval,InterceptManagedCropHarvest,Monitor,EnsureMappedCropBeforeHarvest);
                    SmapiCrowHook.Install(harmony,InterceptCrowCropDestruction,Monitor);
                    SmapiMachineHook.Install(harmony,InterceptManagedMachineConsumption,
                        message=>Monitor.Log(message,LogLevel.Warn),IsMappedHarvestInput,
                        ()=>{save?.BlockTransactions();},
                        ()=>!blocked&&!founderBootstrapBlocked&&founderBootstrap!=null&&save!=null&&
                            save.CanBeginTransaction&&Context.IsMainPlayer);
                    SmapiContainerHook.Install(harmony,message=>Monitor.Log(message,LogLevel.Warn));
                    SmapiMaturityHook.Install(harmony,ApplyMaturity);
                    SmapiGroundPickupHook.Install(harmony,InterceptManagedGroundPickup,
                        InterceptManagedGroundRetirement,CanAcceptManagedGroundItem);
                    // Alpha.2 当前版本范围：普通野外采集及地图自然刷新来源不开放遗传初始化，
                    // 不安装自然采集接管钩子；既有野生植物模板、旧材料与恢复证明代码保留用于兼容。
                    SmapiSpecialOrderRewardHook.Install(harmony,InterceptSpecialOrderReward);
                    SmapiMailAttachmentHook.Install(harmony,InterceptMailAttachment);
                    SmapiBatchHook.Install(harmony,InterceptManagedBatch,CanMoveManagedCursor,BlockUncertainCursorMove,
                        InterceptManagedConsumption,InterceptManagedCursorDrop,InterceptManagedChestMove,
                        InterceptManagedShippingMove,OrganizeManagedInventory);
                    SmapiInventoryAddHook.Install(harmony,TryAutoStackIncomingItem);
                    SmapiConsumptionHook.Install(harmony,InterceptManagedConsumption,BlockUncertainCursorMove,
                        InterceptManagedTransfer,InterceptManagedRetirement,InterceptManagedShippingMove,SettleBeforeNight,
                        TryPurchaseShopSeed,ValidateReturnedDonationWithdrawal,
                        message=>Monitor.Log(message,LogLevel.Warn));
                    SmapiShopSeedGestureHook.Install(harmony,IsShopSeedGestureOffer,TryFinalizeShopSeedGesture,
                        message=>Monitor.Log(message,LogLevel.Warn));
                    marketPriceCache.Reset();
                    SmapiMarketPricingHook.Reset();
                    marketValueEffectIds=startup.MarketValueEffectIds;
                    seedValueResolver=startup.SeedValueResolver;
                    seedValueRevisionProvider=startup.SeedValueRevisionProvider;
                    yieldBonusEffectIds=startup.YieldBonusEffectIds;
                    regrowthSpeedEffectIds=startup.RegrowthSpeedEffectIds;
                    continuousHarvestEffectIds=startup.ContinuousHarvestEffectIds;
                    birdResistanceEffectIds=startup.BirdResistanceEffectIds;
                    naturalPollinationSettings=startup.NaturalPollinationSettings;
                    if(marketValueEffectIds.Count>0||seedValueResolver!=null)
                        SmapiMarketPricingHook.Install(harmony,AdjustGeneticSalePrice);
                }
                catch
                {
                    RollbackHarmonyPatches(harmony);
                    throw;
                }
            },session=>RegisterDefaultCropTemplates(candidate,session));
            cropEnvironmentPolicies=startup.CropEnvironmentPolicies;
            hostRuntimeReady=true;
            Monitor.Log(
                $"Independent genetics host initialized. Content revision: {contentRevision}; rules fingerprint: {candidate.EffectiveRuleFingerprint}.",
                LogLevel.Info);
        }
        catch(Exception ex)
        {
            blocked=true;
            core=null;
            hostRuntimeReady=false;
            networkRuntimeRevision=null;
            startup?.Abort();
            Monitor.Log($"Genetics host initialization failed: {ex}",LogLevel.Error);
        }
    }

    private void RollbackHarmonyPatches(Harmony harmony)
    {
        try
        {
            harmony.UnpatchAll(ModManifest.UniqueID);
        }
        catch(Exception ex)
        {
            Monitor.Log($"Genetics host Harmony rollback failed: {ex}",LogLevel.Error);
        }
    }

    private void OnSaveLoaded(object? sender,SaveLoadedEventArgs e)
    {
        // 保留正常 SMAPI 读档顺序，Base 仍可在其 SaveLoaded / DayStarted 中看到 Host 会话。
        OpenSaveSession();
    }

    private void OpenSaveSession()
    {
        var runtimeRevision=networkRuntimeRevision;
        if(Context.ScreenId!=0||blocked||core==null||runtimeRevision==null||
            !core.RulesFrozen||string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint))return;
        if(!Context.IsMainPlayer)
        {
            CloseSave();
            growthBlocked=false;
            pollinationBlocked=false;
            maturityBlocked=false;
            colorBlocked=false;
            harvestBlocked=false;
            network?.Open(runtimeRevision);
            return;
        }
        CloseSave();
        growthBlocked=false;
        pollinationBlocked=false;
        maturityBlocked=false;
        colorBlocked=false;
        harvestBlocked=false;
        try
        {
            var saveId=Constants.SaveFolderName;
            if(string.IsNullOrWhiteSpace(saveId))throw new InvalidOperationException("Missing save ID.");
            // 内嵌检查点存在时绝不回退到独立文件，包括内容损坏的情况。
            var embedded=Game1.player.modData.TryGetValue(EmbeddedCheckpointKey,out var value);
            var saved=HostCheckpointStorage.Select(saveId,embedded,value,()=>Helper.Data.ReadSaveData<string>("genetics-checkpoint"));
            string? physicalSavedCheckpoint=saved;
            // 恢复日志放在存档目录旁，避免更新模组时随着 Mods 目录被覆盖而丢失。
            var journal=new HostJointRecoveryJournal(HostRecoveryPaths.PrepareJournal(
                Helper.DirectoryPath,Constants.CurrentSavePath,saveId),saveId);
            var recovery=journal.Inspect(saved);
            HostGroundSaveOmissions? loadedOmissions=null;
            string? projectedOmissionsCheckpoint=null;
            if(Game1.player.modData.TryGetValue(GroundSaveOmissionsKey,out var omissionRaw))
            {
                if(!embedded||saved==null||
                    !TransactionCheckpointCodec.TryDecode(saved,out var rawCheckpoint)||rawCheckpoint==null||
                    !core.TryRestoreSave(saveId,rawCheckpoint.State,out var rawState)||rawState==null)
                    throw new InvalidDataException("Ground omissions lack their saved Core checkpoint.");
                loadedOmissions=HostGroundSaveOmissions.Decode(omissionRaw,saved,rawState);
                var loadedScan=SmapiJointInventoryScanner.Scan(Game1.player,saveId,0,
                    core.Bindings,rawState.Lifecycle.Find,out _,RecoveryBankSlots(rawState,saveId),
                    rawState.Lifecycle.FindCarrier,core.InheritanceDefinitions);
                if(loadedScan.Snapshot==null||loadedScan.Issues.Count!=0)
                    throw new InvalidDataException("Loaded ground omission inventory unavailable.");
                CoreSaveState? RestoreOmissions(CoreSaveSnapshot snapshot)=>
                    core.TryRestoreSave(saveId,snapshot,out var restored)?restored:null;
                projectedOmissionsCheckpoint=loadedOmissions.ProjectLoadedCheckpoint(saved,
                    loadedScan.Snapshot,RestoreOmissions);
                // 同一旧存档再次加载时，未保存的后续事务可能以确定性投影为基线。
                // 只选择日志明确认识的检查点，不根据修订数字猜测。
                if(recovery==HostRecoveryStatus.Uncertain&&
                    journal.Inspect(projectedOmissionsCheckpoint) is
                        (HostRecoveryStatus.CheckpointMatches or HostRecoveryStatus.CheckpointBeforeIntent))
                {
                    saved=projectedOmissionsCheckpoint;
                    recovery=journal.Inspect(saved);
                    loadedOmissions=null;
                    projectedOmissionsCheckpoint=null;
                }
            }
            // The player's selected embedded save, not the most recent external journal,
            // is the persistence authority. Validate complete material/virtual-slot coverage
            // and actual markers before archiving a completed, unrelated history.
            if(embedded&&!Context.IsMultiplayer&&saved!=null&&recovery==HostRecoveryStatus.Uncertain)
            {
                string selectedCheckpoint=saved;
                string effectiveCheckpoint=projectedOmissionsCheckpoint??selectedCheckpoint;
                bool VerifySelectedSave()
                {
                    if(!Game1.player.modData.TryGetValue(EmbeddedCheckpointKey,out var current)||
                        current!=selectedCheckpoint||
                        (Game1.player.modData.TryGetValue(GroundSaveOmissionsKey,out var proof)?proof:null)!=omissionRaw||
                        !SmapiHarvestMarkerRecovery.HasNoPhysicalMarkers()||
                        !TransactionCheckpointCodec.TryDecode(effectiveCheckpoint,out var decoded)||decoded==null||
                        decoded.State.SaveId!=saveId||
                        !core.TryRestoreSave(saveId,decoded.State,out var state)||state==null)return false;
                    // Open the full checkpoint as well as its state, including receipt invariants.
                    using var verifiedSession=HostSaveSession.Open(core,saveId,effectiveCheckpoint);
                    var scan=SmapiJointInventoryScanner.Scan(Game1.player,saveId,0,core.Bindings,
                        state.Lifecycle.Find,out _,RecoveryBankSlots(state,saveId),
                        state.Lifecycle.FindCarrier,core.InheritanceDefinitions);
                    return scan.Snapshot!=null&&scan.Issues.Count==0&&
                        !HostGroundSlotAddress.ContainsTransientSlots(scan.Snapshot)&&
                        HostJointRecoveryJournal.MatchesCompleteSavedInventory(decoded.State,state,scan.Snapshot);
                }
                if(journal.TryArchiveDetachedCheckpoint(selectedCheckpoint,VerifySelectedSave))
                {
                    recovery=HostRecoveryStatus.Clear;
                    Monitor.Log("Genetics selected save verified; detached completed recovery history archived without replay.",LogLevel.Info);
                }
            }
            if(journal.HasBreedingMoneyEvidence&&recovery is not (HostRecoveryStatus.Clear or HostRecoveryStatus.CheckpointMatches))
            {
                var currentMoney=journal.CurrentBreedingMoneyEvidence;
                bool provenUnchanged=recovery==HostRecoveryStatus.CheckpointBeforeIntent&&
                    currentMoney!=null&&Game1.player.Money==currentMoney.MoneyBefore;
                if(!provenUnchanged)
                {
                    Monitor.Log(
                        $"Genetics nursery money transaction requires recovery: {saveId} / {recovery}. Existing checkpoint and journal preserved; Host writes remain unavailable.",
                        LogLevel.Error);
                    return;
                }
            }
            if(journal.HasEngineeringResourceEvidence&&
                recovery is not (HostRecoveryStatus.Clear or HostRecoveryStatus.CheckpointMatches))
            {
                var evidence=journal.CurrentEngineeringResourceEvidence;
                bool provenBefore=recovery==HostRecoveryStatus.CheckpointBeforeIntent&&
                    evidence!=null&&HostEngineeringRecovery.Matches(evidence,false,Game1.player.Money);
                bool provenForward=recovery==HostRecoveryStatus.Uncertain&&evidence!=null&&
                    journal.GetApplyState(evidence.TransactionId)==InventoryApplyState.Applied&&
                    HostEngineeringRecovery.Matches(evidence,true,Game1.player.Money);
                if(!provenBefore&&!provenForward)
                {
                    Monitor.Log(
                        $"Genetics engineering resource transaction requires recovery: {saveId} / {recovery}. Existing checkpoint and journal preserved; Host writes remain unavailable.",
                        LogLevel.Error);
                    return;
                }
            }
            if(journal.HasShopPurchaseEvidence)
            {
                // R1-C：正常保存边界以游戏存档/Core 检查点及背包/同步库存整体为准，不将历史购买
                // MoneyBefore/After 或同步库存前后值当作未来余额/库存约束；Uncertain/Unknown 保持 fail-closed。
                bool boundaryKnown=false;
                IReadOnlyList<InventoryApplyState>? pendingShopStates=null;
                if(recovery==HostRecoveryStatus.CheckpointBeforeIntent&&saved!=null&&
                    journal.TryGetUnpersistedShopPurchaseStates(saved,out _,out var unpersistedShop))
                {
                    boundaryKnown=true;
                    pendingShopStates=unpersistedShop.Select(entry=>entry.State).ToArray();
                }
                if(!HostShopPurchaseRecovery.AllowsLoadRecovery(recovery,pendingShopStates,boundaryKnown))
                {
                    Monitor.Log(
                        $"Genetics shop seed purchase requires recovery: {saveId} / {recovery}. Existing checkpoint and journal preserved; Host writes remain unavailable.",
                        LogLevel.Error);
                    return;
                }
            }
            // 回滚的每次重新授权仍需读取真实保存的检查点及省略证明。
            // 仅对本次已经验证的同一原文返回确定性加载投影。
            string ReadLoadedCheckpoint(Farmer player)
            {
                bool hasEmbedded=player.modData.TryGetValue(EmbeddedCheckpointKey,out var raw);
                var current=HostCheckpointStorage.Select(saveId,hasEmbedded,raw,
                    ()=>Helper.Data.ReadSaveData<string>("genetics-checkpoint"));
                if(current!=physicalSavedCheckpoint||
                    (player.modData.TryGetValue(GroundSaveOmissionsKey,out var proofRaw)?proofRaw:null)!=omissionRaw)
                    return string.Empty;
                return saved??string.Empty;
            }
            HostSaveSession? recoveredSession=null;
            bool awaitingForwardCheckpoint=false;
            bool awaitingRecoveryCheckpoint=false;
            // 旧存档/QuickSave 未写入最新遗传检查点：统一重放已完成且仅涉及库存/作物实体的尾链，
            // 以实际加载的库存、完整最终实体证明及精确 Core 回执链验证，不重新生成基因。
            if(!Game1.player.modData.ContainsKey(GroundSaveOmissionsKey)&&
                recovery is (HostRecoveryStatus.CheckpointBeforeIntent or HostRecoveryStatus.Uncertain)&&
                journal.TryRestoreCommittedInventoryTail(core,saved,candidate=>
                {
                    var checkpoint=candidate.Capture();
                    if(!core.TryRestoreSave(saveId,candidate.Store.Read(),out var state)||state==null)return false;
                    var scan=SmapiJointInventoryScanner.Scan(Game1.player,saveId,0,core.Bindings,
                        state.Lifecycle.Find,out _,RecoveryBankSlots(state,saveId),
                        state.Lifecycle.FindCarrier,core.InheritanceDefinitions);
                    return scan.Snapshot!=null&&scan.Issues.Count==0&&
                        SmapiJointCropHistory.TryConfirmCommitted(saveId,checkpoint,core,core.Bindings,journal,
                            scan.Snapshot,address=>IsCurrentInventoryAddress(address,scan.Snapshot),clearJournal:false);
                },out recoveredSession)&&recoveredSession!=null)
            {
                awaitingForwardCheckpoint=true;
                Monitor.Log("Recovered committed inventory/crop genetics from the QuickSave inventory and journal; evidence retained until a matching save is confirmed.",LogLevel.Info);
            }
            if(recovery!=HostRecoveryStatus.Clear&&!awaitingForwardCheckpoint)
            {
                var evidence=HostInventoryEvidence.Invalid;
                bool reconciled=false;
                if(saved!=null&&(recovery==HostRecoveryStatus.CheckpointMatches||
                    recovery==HostRecoveryStatus.CheckpointBeforeIntent))
                {
                    using var evidenceSession=HostSaveSession.Open(core,saveId,saved);
                    var snapshot=evidenceSession.Store.Read();
                    if(core.TryRestoreSave(saveId,snapshot,out var state)&&state!=null)
                    {
                        // 联合事务可能同时改变背包种子槽与田间 Crop 槽；恢复证据必须扫描同一库存范围。
                        var pendingForScan=journal.Read();
                        Func<string,StardewGenetics.Core.History.TrackedMaterial?> scanFind=
                            state.Lifecycle.Find;
                        Func<string,StardewGenetics.Core.History.TrackedCarrier?> scanCarrierFind=
                            state.Lifecycle.FindCarrier;
                        if(pendingForScan?.Core!=null&&
                            CoreSaveCodec.TryDecode(pendingForScan.Core.CandidateJson,out var scanCandidateSnapshot)&&
                            scanCandidateSnapshot!=null&&
                            core.TryRestoreSave(saveId,scanCandidateSnapshot,out var scanCandidateState)&&
                            scanCandidateState!=null)
                        {
                            scanFind=id=>scanCandidateState.Lifecycle.Find(id)??state.Lifecycle.Find(id);
                            scanCarrierFind=id=>scanCandidateState.Lifecycle.FindCarrier(id)??state.Lifecycle.FindCarrier(id);
                        }
                        // 批次旧存档的材料数量与候选不同，必须用实际加载的 Core 记录核验。
                        if(recovery==HostRecoveryStatus.CheckpointBeforeIntent&&loadedOmissions==null)
                        {
                            var player=Game1.player;
                            GeneticInventorySnapshot? loadedView=null;
                            GeneticInventorySnapshot? CaptureSavedInventory()
                            {
                                if(!ReferenceEquals(player,Game1.player))return null;
                                var result=SmapiJointInventoryScanner.Scan(player,saveId,0,
                                    core.Bindings,state.Lifecycle.Find,out _,RecoveryBankSlots(state,saveId),
                                    state.Lifecycle.FindCarrier,core.InheritanceDefinitions);
                                loadedView=result.Issues.Count==0?result.Snapshot:null;
                                return loadedView;
                            }
                            bool AddressExists(InventoryAddress address)
                                =>loadedView!=null&&IsCurrentInventoryAddress(address,loadedView);
                            if(journal.TryConfirmSavedBatchBoundary(core,()=>ReadLoadedCheckpoint(player),
                                CaptureSavedInventory,AddressExists,SmapiItemContainer.Player(player).Id,
                                SmapiHarvestMarkerRecovery.HasNoPhysicalMarkers,
                                SmapiWildForagePickupHook.HasOriginalForagePresent,
                                SmapiSpecialOrderRewardHook.VerifyBeforeClaim,
                                SmapiMailAttachmentHook.VerifyBeforeClaim,out int retained))
                            {
                                reconciled=retained==0||
                                    (CaptureSavedInventory() is { } finalView&&
                                     SmapiJointCropHistory.TryConfirmCommitted(saveId,saved,core,core.Bindings,
                                         journal,finalView,AddressExists));
                                if(reconciled)evidence=HostInventoryEvidence.Before;
                            }
                        }
                        var scan=SmapiJointInventoryScanner.Scan(Game1.player,saveId,0,
                            core.Bindings,reconciled?state.Lifecycle.Find:scanFind,out _,
                            RecoveryBankSlots(state,saveId),
                            reconciled?state.Lifecycle.FindCarrier:scanCarrierFind,core.InheritanceDefinitions);
                        if(!reconciled&&scan.Snapshot!=null&&scan.Issues.Count==0)
                        {
                            if(loadedOmissions!=null&&recovery==HostRecoveryStatus.CheckpointMatches)
                            {
                                // 只在完整最终检查点下使用保存省略证据；不授权回滚/前滚。
                                var savedOmissionCheckpoint=saved;
                                string? confirmation=Game1.player.modData.TryGetValue(
                                    SaveConfirmationKey,out var marker)?marker:null;
                                if(SmapiHarvestMarkerRecovery.HasNoPhysicalMarkers()&&
                                    SmapiJointCropHistory.TryConfirmCommitted(saveId,saved,core,core.Bindings,
                                        journal,scan.Snapshot,address=>IsCurrentInventoryAddress(address,scan.Snapshot),
                                        verifyOrdinaryOutputs:()=>journal.MatchesOrdinarySaveConfirmation(savedOmissionCheckpoint,confirmation),
                                        omissions:loadedOmissions,loadedOmissions:true))
                                {
                                    reconciled=true;
                                    evidence=HostInventoryEvidence.After;
                                }
                            }
                            else if(journal.HasOrdinaryHarvestOutputs)
                            {
                                // 普通物品不在遗传库存投影中，旧的仅遗传库存恢复入口不能用于混合收获。
                                // 仅当本次真实主存档的保存标记与日志证据相符，才允许最终确认。
                                if(recovery==HostRecoveryStatus.CheckpointMatches&&
                                    !SmapiHarvestMarkerRecovery.HasMarkers()&&
                                    Game1.player.modData.TryGetValue(SaveConfirmationKey,out var ordinaryConfirmation)&&
                                    SmapiJointCropHistory.TryConfirmCommitted(saveId,saved,core,core.Bindings,
                                        journal,scan.Snapshot,address=>IsCurrentInventoryAddress(address,scan.Snapshot),
                                        verifyOrdinaryOutputs:()=>journal.MatchesOrdinarySaveConfirmation(saved,ordinaryConfirmation)))
                                {
                                    reconciled=true;
                                    evidence=HostInventoryEvidence.After;
                                }
                                else if(recovery==HostRecoveryStatus.CheckpointBeforeIntent&&
                                    SmapiHarvestMarkerRecovery.HasNoPhysicalMarkers())
                                {
                                    var recoveryPlayer=Game1.player;
                                    string? confirmation=recoveryPlayer.modData.TryGetValue(
                                        SaveConfirmationKey,out var savedMarker)?savedMarker:null;
                                    bool EmptyOrdinarySlot(InventoryAddress address)
                                    {
                                        if(!Context.IsMainPlayer||!ReferenceEquals(Game1.player,recoveryPlayer)||
                                            address.AdapterId!=SmapiInventoryScanner.AdapterId)return false;
                                        if(HostOrdinaryHarvestOutputEvidence.IsGroundAddress(address))
                                        {
                                            // 仅在加载旧检查点且已有完整联合边界证据的路径使用。
                                            // 普通 Debris 不持久化；只有明确已加载且空的地图才证明
                                            // 本次临时交付未保留。不猜测同类普通物品身份，不执行恢复写入。
                                            var seen=new HashSet<GameLocation>(ReferenceEqualityComparer.Instance);
                                            var maps=Game1.locations.Append(recoveryPlayer.currentLocation)
                                                .Where(map=>map!=null&&seen.Add(map)&&
                                                    address.ContainerId=="location:"+Uri.EscapeDataString(map.NameOrUniqueName))
                                                .ToArray();
                                            return maps.Length==1&&maps[0].debris.Count==0;
                                        }
                                        return address.ContainerId=="player:"+recoveryPlayer.UniqueMultiplayerID.ToString(
                                                System.Globalization.CultureInfo.InvariantCulture)&&
                                            int.TryParse(address.SlotId,System.Globalization.NumberStyles.None,
                                                System.Globalization.CultureInfo.InvariantCulture,out int slot)&&
                                            slot>=0&&slot<recoveryPlayer.Items.Count&&recoveryPlayer.Items[slot]==null;
                                    }
                                    GeneticInventorySnapshot? freshView=scan.Snapshot;
                                    bool AddressExists(InventoryAddress address)
                                        =>freshView!=null&&IsCurrentInventoryAddress(address,freshView);
                                    IReadOnlyList<HostCropHistoryBoundaryEvidence>? CollectCrops(
                                        IReadOnlyList<HostTransactionHistoryEvidence> history)
                                        =>SmapiJointCropHistory.Collect(saveId,saved,core,core.Bindings,journal,history);
                                    bool ValidateMarkers(IReadOnlyList<HostTransactionHistoryEvidence> history)
                                        =>SmapiHarvestMarkerRecovery.ValidateHistoricalPhysicalMarkers(saveId,history);
                                    GeneticInventorySnapshot CaptureInventory()
                                    {
                                        var fresh=SmapiJointInventoryScanner.Scan(recoveryPlayer,saveId,0,
                                            core.Bindings,scanFind,out _,RecoveryBankSlots(state,saveId),
                                            scanCarrierFind,core.InheritanceDefinitions);
                                        if(fresh.Snapshot==null||fresh.Issues.Count!=0)
                                            throw new InvalidOperationException("Mixed harvest recovery inventory unavailable.");
                                        freshView=fresh.Snapshot;
                                        return fresh.Snapshot;
                                    }
                                    string ReadCheckpoint()
                                    {
                                        return ReadLoadedCheckpoint(recoveryPlayer);
                                    }
                                    if(journal.TryAuthorizeJointRollback(core,saved,scan.Snapshot,
                                        AddressExists,CollectCrops,ValidateMarkers,out var authorization,
                                        EmptyOrdinarySlot,confirmation)&&authorization!=null&&
                                        journal.TryExecuteJointRollback(authorization,core,ReadCheckpoint,
                                            CaptureInventory,AddressExists,CollectCrops,ValidateMarkers,
                                            SmapiHarvestMarkerRecovery.HasNoPhysicalMarkers,out int retained,
                                            EmptyOrdinarySlot,confirmation))
                                    {
                                        reconciled=retained==0||
                                            SmapiJointCropHistory.TryConfirmCommitted(saveId,saved,core,core.Bindings,
                                                journal,CaptureInventory(),AddressExists,
                                                verifyOrdinaryOutputs:()=>journal.MatchesOrdinarySaveConfirmation(saved,confirmation));
                                        if(reconciled)evidence=HostInventoryEvidence.Before;
                                    }
                                }
                            }
                            else if(recovery==HostRecoveryStatus.CheckpointMatches)
                            {
                                evidence=journal.InspectInventory(scan.Snapshot,address=>IsCurrentInventoryAddress(address,scan.Snapshot));
                                // Crop 标记属于游戏存档的一部分。当前加载时移除标记只改变内存；
                                // 若此时清除日志，游戏在下一次保存前崩溃会留下无日志的旧标记。
                                bool hadHarvestMarkers=SmapiHarvestMarkerRecovery.HasMarkers();
                                // 单笔和多笔使用同一最终确认；只有加载时就没有标记，
                                // 才能证明实体标记清理已经随存档持久化。
                                bool multiIntent=journal.IntentCount>1;
                                if(!hadHarvestMarkers&&
                                    SmapiJointCropHistory.TryConfirmCommitted(saveId,saved,core,core.Bindings,
                                        journal,scan.Snapshot,address=>IsCurrentInventoryAddress(address,scan.Snapshot)))
                                {
                                    reconciled=true;
                                    evidence=HostInventoryEvidence.After;
                                }
                                else
                                {
                                    bool markerReconciled=evidence==HostInventoryEvidence.After&&
                                        SmapiHarvestMarkerRecovery.TryReconcile(saveId,journal.Read(),
                                            checkpointCommitted:true,core.Bindings,state.Lifecycle.Find,journal);
                                    // 保留原有受限标记恢复；不能以仅库存匹配绕过最终实体证明。
                                    reconciled=markerReconciled&&(hadHarvestMarkers||multiIntent);
                                    if(reconciled&&multiIntent)
                                        Monitor.Log("Committed journal retained: full durable Crop history not confirmed.",LogLevel.Warn);
                                }
                            }
                            else
                            {
                                bool boundaryTrimmed=false;
                                // 多事务恢复必须具有联合实体证明，不能仅凭库存投影截断。
                                if(journal.IntentCount>1)
                                {
                                    GeneticInventorySnapshot? freshView=scan.Snapshot;
                                    bool AddressExists(InventoryAddress address)
                                        =>freshView!=null&&IsCurrentInventoryAddress(address,freshView);
                                    IReadOnlyList<HostCropHistoryBoundaryEvidence>? CollectCrops(
                                        IReadOnlyList<HostTransactionHistoryEvidence> history)
                                        =>SmapiJointCropHistory.Collect(saveId,saved,core,core.Bindings,journal,history);
                                    bool ValidateMarkers(IReadOnlyList<HostTransactionHistoryEvidence> history)
                                        =>SmapiHarvestMarkerRecovery.ValidateHistoricalPhysicalMarkers(saveId,history);
                                    bool hasPartialCandidate=SmapiJointCropHistory.TryIdentifyPartialRollback(
                                        saveId,saved,core,core.Bindings,journal,scan.Snapshot,
                                        AddressExists,out var partialCandidate)&&partialCandidate!=null;
                                    if(hasPartialCandidate)
                                    {
                                        var recoveryPlayer=Game1.player;
                                        bool ReadCheckpoint(out string value)
                                        {
                                            value=ReadLoadedCheckpoint(Game1.player);
                                            return !string.IsNullOrEmpty(value);
                                        }
                                        bool CropRestored=false;
                                        var history=journal.ReadHistoryEvidence();
                                        bool opened=journal.TryOpenHistoricalEntity(core,saved,
                                            partialCandidate!.Boundary,partialCandidate.TransactionId,
                                            out var candidateEvidence,out _,out var candidateFind);
                                        var cropStep=opened&&candidateEvidence?.HarvestMutation is {Regrows:true}&&
                                            candidateFind!=null
                                            ?SmapiHarvestMarkerRecovery.CreateHistoricalRegrowthCompensationStep(
                                                saveId,saved,partialCandidate.Boundary,partialCandidate.TransactionId,
                                                core,core.Bindings,journal,history)
                                            :null;
                                        HostJointCompensationBatch.Step? BuildInventoryStep(InventorySlotChange change)
                                            =>opened&&candidateFind!=null
                                                ?SmapiJointInventoryScanner.CreateCreatedPlayerSlotRemovalStep(
                                                    change,Game1.player,saveId,candidateFind)
                                                :null;
                                        HostJointCompensationBatch.Step? BuildCropStep(HostTransactionHistoryEvidence evidence)
                                        {
                                            if(cropStep==null||evidence.TransactionId!=partialCandidate.TransactionId)
                                                return null;
                                            return new HostJointCompensationBatch.Step(
                                                cropStep.Revalidate,
                                                ()=>{
                                                    var restored=cropStep.Restore();
                                                    CropRestored=restored;
                                                    return restored;
                                                });
                                        }
                                        bool AuthorizePartial()
                                            =>Context.IsMainPlayer&&ReferenceEquals(Game1.player,recoveryPlayer)&&
                                                Constants.SaveFolderName==saveId&&
                                                ReadCheckpoint(out var currentCheckpoint)&&
                                                currentCheckpoint==saved&&
                                                journal.MatchesPartialRollbackIdentity(partialCandidate,currentCheckpoint);
                                        bool VerifyPartial()
                                        {
                                            var current=CaptureInventoryForPartial();
                                            // 不能只验证候选 Crop：所有物理收获/移除标记都必须清空，
                                            // 否则可能把其他事务遗留的实体证据带入“恢复完成”状态。
                                            if(current==null||!CropRestored||!cropStep!.Revalidate()||
                                                !SmapiHarvestMarkerRecovery.HasNoPhysicalMarkers())return false;
                                            var remaining=journal.PlanCandidateInventoryRollback(
                                                partialCandidate,saved,current,AddressExists);
                                            return remaining!=null&&remaining.Count==0;
                                        }
                                        GeneticInventorySnapshot? CaptureInventoryForPartial()
                                        {
                                            var fresh=SmapiJointInventoryScanner.Scan(Game1.player,saveId,0,
                                                core.Bindings,scanFind,out _,RecoveryBankSlots(state,saveId),
                                                scanCarrierFind,core.InheritanceDefinitions);
                                            if(fresh.Snapshot==null||fresh.Issues.Count!=0)return null;
                                            freshView=fresh.Snapshot;
                                            return fresh.Snapshot;
                                        }
                                        bool compensated=opened&&cropStep!=null&&
                                            journal.TryExecuteCandidateCompensation(partialCandidate,
                                                ()=>ReadCheckpoint(out var current)?current:string.Empty,
                                                scan.Snapshot,AddressExists,BuildInventoryStep,BuildCropStep,
                                                AuthorizePartial,VerifyPartial,evidenceSession.BlockTransactions);
                                        if(compensated)
                                        {
                                            evidence=HostInventoryEvidence.Before;
                                            // 这里只完成内存实体补偿；游戏存档尚未重新持久化，
                                            // 不确认、不截断、不删除日志，等待后续保存后重新加载证明。
                                            reconciled=true;
                                            awaitingRecoveryCheckpoint=true;
                                            Monitor.Log($"Partial joint compensation applied; transactions remain blocked until the repaired save is persisted and reloaded: {partialCandidate.TransactionId}.",LogLevel.Warn);
                                        }
                                        else
                                            Monitor.Log($"Partial joint compensation was not safely executable: {partialCandidate.TransactionId}. Journal preserved.",LogLevel.Warn);
                                    }
                                    else if(journal.TryAuthorizeJointRollback(core,saved,scan.Snapshot,
                                        AddressExists,CollectCrops,ValidateMarkers,out var authorization)&&
                                        authorization!=null)
                                    {
                                        GeneticInventorySnapshot CaptureInventory()
                                        {
                                            var fresh=SmapiJointInventoryScanner.Scan(Game1.player,saveId,0,
                                                core.Bindings,scanFind,out _,RecoveryBankSlots(state,saveId),
                                                scanCarrierFind,core.InheritanceDefinitions);
                                            if(fresh.Snapshot==null||fresh.Issues.Count!=0)
                                                throw new InvalidOperationException("Joint recovery inventory scan failed.");
                                            return freshView=fresh.Snapshot;
                                        }
                                        string ReadCheckpoint()
                                        {
                                            return ReadLoadedCheckpoint(Game1.player);
                                        }
                                        if(journal.TryExecuteJointRollback(authorization,core,ReadCheckpoint,
                                            CaptureInventory,AddressExists,CollectCrops,ValidateMarkers,
                                            SmapiHarvestMarkerRecovery.HasNoPhysicalMarkers,out var retainedIntentCount))
                                        {
                                            boundaryTrimmed=true;
                                            evidence=HostInventoryEvidence.Before;
                                            // 截断只证明未持久化尾部已回滚；保留的前缀仍需独立的
                                            // 持久化实体确认，不能用库存匹配替代 Crop 历史证明。
                                            reconciled=retainedIntentCount==0||
                                                SmapiJointCropHistory.TryConfirmCommitted(saveId,saved,core,core.Bindings,
                                                    journal,freshView!,AddressExists)||
                                                (journal.MatchesCheckpoint(saved)&&
                                                 journal.InspectInventory(freshView!,AddressExists)==HostInventoryEvidence.After);
                                        }
                                    }
                                }

                                if(!reconciled&&!boundaryTrimmed&&journal.IntentCount==1)
                                {
                                    evidence=journal.InspectCurrentIntentInventory(scan.Snapshot,
                                        address=>IsCurrentInventoryAddress(address,scan.Snapshot));
                                    if(evidence==HostInventoryEvidence.After&&
                                        journal.MatchesBeforeCheckpoint(saved)&&pendingForScan!=null&&
                                        SmapiHarvestForwardRecovery.TryCommit(Game1.player,saveId,saved,
                                            pendingForScan,scan.Snapshot,core,core.Bindings,
                                            state.Lifecycle.Find,evidenceSession.Store,journal,
                                            (address,view)=>IsCurrentInventoryAddress(address,view),
                                            out recoveredSession)&&recoveredSession!=null)
                                    {
                                        // 非再生 Crop 已由土壤标记证明移除；Core 候选已提交到会话。
                                        // 标记和日志必须保留到下一次游戏保存并重新加载后再清理。
                                        awaitingForwardCheckpoint=true;
                                        reconciled=true;
                                    }

                                    bool hadHarvestMarkers=SmapiHarvestMarkerRecovery.HasMarkers();
                                    bool markerReconciled=evidence==HostInventoryEvidence.Before&&
                                        SmapiHarvestMarkerRecovery.TryReconcile(saveId,journal.Read(),
                                            checkpointCommitted:false,core.Bindings,state.Lifecycle.Find,journal);
                                    if(markerReconciled&&evidence==HostInventoryEvidence.Before&&
                                        (hadHarvestMarkers||journal.TryConfirmRollback(saved,scan.Snapshot,
                                            address=>IsCurrentInventoryAddress(address,scan.Snapshot),
                                            SmapiWildForagePickupHook.HasOriginalForageRemoved,
                                            SmapiWildForagePickupHook.HasOriginalForagePresent,
                                            SmapiSpecialOrderRewardHook.VerifyBeforeClaim,
                                            SmapiMailAttachmentHook.VerifyBeforeClaim)))
                                    {
                                        // 有标记时只完成内存恢复并保留日志；后续加载确认标记清理已进入存档后再清除。
                                        // 若没有标记，才可立即确认回滚并处理此前已持久化的事务链。
                                        reconciled=hadHarvestMarkers||journal.Read()==null||
                                            journal.TryConfirmCommit(saved,scan.Snapshot,
                                                address=>IsCurrentInventoryAddress(address,scan.Snapshot));
                                    }
                                    else if(evidence==HostInventoryEvidence.MixedOrDifferent&&
                                        journal.MatchesBeforeCheckpoint(saved))
                                    {
                                        // 只处理输出优先批次中的严格部分写入：Crop 必须仍处于原态，
                                        // 每件已写入产物必须与候选 Core 材料及实体指纹完全匹配。
                                        var pending=journal.Read();
                                        if(pending?.Core!=null&&
                                            CoreSaveCodec.TryDecode(pending.Core.CandidateJson,
                                                out var candidateSnapshot)&&candidateSnapshot!=null&&
                                            core.TryRestoreSave(saveId,candidateSnapshot,
                                                out var candidateState)&&candidateState!=null)
                                        {
                                            if(SmapiHarvestPartialOutputRecovery.TryRollback(
                                                Game1.player,saveId,saved,pending,scan.Snapshot,
                                                core.Bindings,state.Lifecycle.Find,
                                                candidateState.Lifecycle.Find,journal,
                                                (address,view)=>IsCurrentInventoryAddress(address,view),
                                                out var restoredInventory)&&restoredInventory!=null)
                                            {
                                                bool noCropMarker=SmapiHarvestMarkerRecovery.TryReconcile(
                                                    saveId,pending,checkpointCommitted:false,
                                                    core.Bindings,state.Lifecycle.Find,journal);
                                                if(noCropMarker&&SmapiHarvestMarkerRecovery.HasNoPhysicalMarkers()&&
                                                    journal.MatchesBeforeCheckpoint(saved)&&
                                                    journal.InspectCurrentIntentInventory(restoredInventory,address=>
                                                        IsCurrentInventoryAddress(address,restoredInventory))==HostInventoryEvidence.Before)
                                                {
                                                    // 内存补偿不等于游戏存档已持久化；与多事务补偿使用同一保存门禁。
                                                    evidence=HostInventoryEvidence.Before;
                                                    reconciled=true;
                                                    awaitingRecoveryCheckpoint=true;
                                                }
                                                else
                                                    evidence=HostInventoryEvidence.MixedOrDifferent;
                                            }
                                        }
                                    }
                                }
                            }
                        }
                        Monitor.Log($"Genetics inventory recovery evidence: {evidence}; scan issues: {scan.Issues.Count}.",LogLevel.Warn);
                    }
                }
                if(!reconciled)
                {
                    Monitor.Log($"Genetics recovery required: {saveId} / {recovery} / {HostJointRecoveryJournal.Decide(recovery,evidence)}. Existing checkpoint and journal preserved.",LogLevel.Error);
                    return;
                }
                Monitor.Log($"Genetics recovery reconciled from the loaded save: {saveId} / {recovery}.",LogLevel.Info);
            }
            // 没有联合日志却残留 Crop 标记，或日志已清理但实体恢复证据仍在时，禁止静默开放存档。
            if(!awaitingForwardCheckpoint&&
                !SmapiHarvestMarkerRecovery.TryReconcile(saveId,journal.Read(),
                    checkpointCommitted:false,core.Bindings,_=>null,journal))
            {
                Monitor.Log($"Genetics harvest Crop marker has no matching recovery journal: {saveId}. Transactions remain blocked.",LogLevel.Error);
                return;
            }
            if(saved!=null)journal.TrimUnpersistedCoreOnlyAdvances(saved);
            if(projectedOmissionsCheckpoint!=null)
            {
                // 未完成恢复链不能被省略投影覆盖。只在完整确认或截断后使用加载终态。
                if(journal.IntentCount!=0||recoveredSession!=null||
                    awaitingForwardCheckpoint||awaitingRecoveryCheckpoint)
                    throw new InvalidDataException("Ground omission projection requires a reconciled save boundary.");
                saved=projectedOmissionsCheckpoint;
            }
            string? sessionSaved=saved;
            bool preparedDefinitionMigration=false;
            if(saved!=null)
            {
                if(!TransactionCheckpointCodec.TryDecode(saved,out var loadedDefinitionCheckpoint)||
                    loadedDefinitionCheckpoint==null)
                {
                    Monitor.Log($"Genetics definition migration cannot decode the selected checkpoint: {saveId}.",LogLevel.Error);
                    return;
                }
                var definitionMigration=DefinitionSaveMigration.Apply(core,saveId,loadedDefinitionCheckpoint.State);
                if(!definitionMigration.CanOpen)
                {
                    Monitor.Log(
                        $"Genetics definition migration refused the selected checkpoint: {saveId} / {definitionMigration.Status} / {definitionMigration.Reason}. Original data and recovery evidence are preserved.",
                        LogLevel.Error);
                    return;
                }
                if(definitionMigration.Status==DefinitionMigrationStatus.Prepared)
                {
                    if(recoveredSession!=null||awaitingForwardCheckpoint||awaitingRecoveryCheckpoint||journal.Read()!=null||
                        SmapiHarvestMarkerRecovery.HasMarkers())
                    {
                        Monitor.Log(
                            $"Genetics definition migration deferred because recovery evidence is still pending: {saveId}. Original data and recovery evidence are preserved.",
                            LogLevel.Error);
                        return;
                    }
                    var migratedCheckpoint=loadedDefinitionCheckpoint with { State=definitionMigration.Snapshot };
                    sessionSaved=TransactionCheckpointCodec.Encode(migratedCheckpoint);
                    preparedDefinitionMigration=true;
                    Monitor.Log(
                        $"Genetics definition migration prepared in memory: {saveId}; records={definitionMigration.MigratedRecords}, added loci={definitionMigration.AddedLoci}. It will persist with the next normal save.",
                        LogLevel.Info);
                }
            }
            save=recoveredSession??HostSaveSession.Open(core,saveId,sessionSaved);
            HostDefinitionMigrationGate.SetEvidence(saveId,
                save.Store.Read().Lifecycle.Materials.Select(item=>item?.Record)
                    .Where(record=>record!=null).Select(record=>record!));
            if(preparedDefinitionMigration)
            {
                // Host 可独立于 Base 使用；只有官方 Base 已加载且当前确为单人主机时才等待其
                // 品种/图鉴键迁移。否则 Host 材料迁移独立完成，不因缺少 Base 永久冻结会话。
                bool waitForBase=Context.IsMainPlayer&&!Context.IsMultiplayer&&
                    Helper.ModRegistry.IsLoaded(OfficialBaseModId);
                if(waitForBase)
                {
                    var activeMigrationSave=save;
                    save.BeginDefinitionMigrationPending();
                    HostDefinitionMigrationGate.Begin(saveId,success=>
                    {
                        if(!ReferenceEquals(save,activeMigrationSave))return;
                        if(!success)
                        {
                            Monitor.Log("Base definition key migration failed; Host definition migration was discarded and the save session closed.",
                                LogLevel.Error);
                            CloseSave();
                            return;
                        }
                        save.ConfirmDefinitionMigration();
                        Monitor.Log("Host and Base definition migrations completed in memory; persistence awaits the next normal save.",
                            LogLevel.Info);
                    });
                }
                else Monitor.Log(
                    $"Host definition migration completed in memory without a Base definition-key migration gate: {saveId}.",
                    LogLevel.Info);
            }
            // Legacy recovery remains durable until completely reconciled. New clean
            // single-player sessions use memory until the next actual save boundary.
            if(!Context.IsMultiplayer&&!awaitingForwardCheckpoint&&!awaitingRecoveryCheckpoint&&
                journal.IntentCount==0)
                journal.EnableSessionBuffering();
            recoveryJournal=journal;
            sessionPlayer=Game1.player;
            sessionPlayerId=sessionPlayer.UniqueMultiplayerID;
            sessionSaveId=saveId;
            sessionLoadedEmbeddedCheckpoint=(embedded,value);
            lastSinglePlayerRuntime=null;
            if(awaitingRecoveryCheckpoint)
                save.BlockForRecoveryCheckpoint();
            saveLifecycle=new HostSaveLifecycle(save);
            var resourceReader=new CommittedResourceReader(save.Store,
                snapshot=>core.TryRestoreSave(snapshot.SaveId,snapshot,out var restored)?restored:null);
            resourceSession?.Close();
            resourceSession=new ResourceSession(resourceReader.Read,
                (owner,_,_)=>Helper.ModRegistry.IsLoaded(owner));
            if(hostSecret==null)throw new InvalidOperationException("Host identity secret unavailable.");
            var transactionExecutor=new HostJointTransactionExecutor(core,save,journal,
                receipt=>PublishCommitted(receipt));
            groundTransactions=transactionExecutor;
            commission=new HostCommissionService(core,save,transactionExecutor,hostSecret,Game1.player);
            geneBank=new HostGeneBankService(core,save,journal,transactionExecutor,hostSecret,Game1.player);
            breeding=new HostBreedingService(core,save,journal,transactionExecutor,hostSecret,Game1.player,
                startup?.GameplayPolicyEngine,message=>Monitor.Log(message,LogLevel.Warn));
            engineering=new HostEngineeringService(core,save,journal,transactionExecutor,hostSecret,Game1.player,
                startup?.GameplayPolicyEngine,message=>Monitor.Log(message,LogLevel.Warn));
            founderBootstrap=new SmapiFounderBootstrap(core,save,transactionExecutor,hostSecret,
                startup==null?null:startup.ResolveFounderSource);
            planting=new SmapiPlantingTransaction(core,save,transactionExecutor,hostSecret,
                startup?.GameplayPolicyEngine,cropEnvironmentPolicies);
            plantRemoval=new SmapiPlantRemovalTransaction(core,save,transactionExecutor,hostSecret);
            maturity=new SmapiMaturityTransaction(core,save,hostSecret,
                receipt=>PublishCommitted(receipt));
            harvest=new SmapiHarvestTransaction(core,save,transactionExecutor,hostSecret,
                yieldBonusEffectIds,regrowthSpeedEffectIds,continuousHarvestEffectIds,
                message=>Monitor.Log(message,LogLevel.Warn));
            plantingBlocked=false;
            plantRemovalBlocked=false;
            founderBootstrapBlocked=false;
            founderBootstrapPending=true;
            Helper.Events.GameLoop.UpdateTicked+=OnFounderBootstrapTick;
            if(Context.IsMultiplayer)
            {
                // 多人游戏遗传玩法写入及 Base 同步已暂停；保留既有只读/安全架构，并在统一门禁处拒绝本地写入。
                network?.Open(runtimeRevision,CreateRemoteTransactionCoordinator(saveId),
                    CreateRemoteSplitHandler(saveId),CreateRemoteFieldHandler(saveId),
                    CreateRemoteStorageHandler(saveId));
                Monitor.Log(
                    "Stardew Genetics Alpha supports single-player only; multiplayer genetic gameplay writes and sync are suspended.",
                    LogLevel.Warn);
            }
            else
            {
                // 单人模式不初始化多人网络握手、远端协调器或客机同步状态，仅使用已验证的本地单人运行上下文。
                network?.Close();
                var activeSession=save;
                activeSession.SetExternalGate(()=>SinglePlayerContextActive());
            }
            startup?.OpenEvents(saveId);
            startup?.NotifySaveSessionChanged(Context.IsMultiplayer
                ?HostSaveSessionState.Frozen:HostSaveSessionState.Available);
            Monitor.Log($"Genetics checkpoint opened: {saveId}. Bound-crop growth hook available.",LogLevel.Info);
        }
        catch(Exception ex)
        {
            CloseSave();
            Monitor.Log($"Genetics save unavailable; existing data preserved: {ex}",LogLevel.Error);
        }
    }

    /// <summary>接管明确映射的自然生成采集物；未映射或非自然采集物返回 null 保持原版。</summary>
    private bool? InterceptWildForagePickup(GameLocation location,int tileX,int tileY,Farmer who)=>
        SmapiWildForagePickupHook.TryPickup(location,tileX,tileY,who,core,save,groundTransactions,
            hostSecret,startup==null?null:startup.ResolveFounderSource,blocked,
            message=>Monitor.Log(message,LogLevel.Warn));

    /// <summary>B8.3 特殊订单单项对象奖励接管；true 表示继续原版 Update，false 表示已接管或安全暂缓。</summary>
    private bool InterceptSpecialOrderReward(SpecialOrder order)=>
        SmapiSpecialOrderRewardHook.ProcessUpdate(order,core,save,groundTransactions,hostSecret,
            startup==null?null:startup.ResolveFounderSource,blocked,
            message=>Monitor.Log(message,LogLevel.Warn));

    /// <summary>B8.3 确定性单物品邮件附件接管；true 表示继续原版 mailbox，false 表示已接管或安全暂缓。</summary>
    private bool InterceptMailAttachment(GameLocation location)=>
        SmapiMailAttachmentHook.ProcessMailbox(location,core,save,groundTransactions,hostSecret,
            startup==null?null:startup.ResolveFounderSource,blocked,
            message=>Monitor.Log(message,LogLevel.Warn));

    /// <summary>接管明确映射的普通种子；失败时也阻止原版绕过遗传绑定。</summary>
    private bool InterceptManagedPlanting(StardewValley.Object seed,GameLocation location,
        int pixelX,int pixelY,Farmer? player)
    {
        if(core==null)
            return false;
        bool isOrdinarySeed=seed.Category==-74;
        bool hasExplicitSeedMapping=core.Bindings.Find("stardew",seed.QualifiedItemId,MaterialRoles.Seed)!=null;
        bool hasGeneticBinding=seed.modData.ContainsKey(SmapiMaterialBinding.Key);
        bool ordinaryHostAvailable=Context.IsMainPlayer
            ?(!blocked&&planting!=null&&!plantingBlocked&&!founderBootstrapBlocked&&
                save!=null&&save.CanBeginTransaction)
            :(network!=null&&network.CanSubmitFieldRequest&&!blocked);
        if(!HostPlantingInputPolicy.ShouldIntercept(isOrdinarySeed,hasExplicitSeedMapping,
            hasGeneticBinding,ordinaryHostAvailable))
            return false;

        if(!Context.IsMainPlayer)
        {
            // 客机只提交意图；门禁关闭、未就绪或未绑定种子一律阻止原版绕过，不本地生成 Crop。
            if(player!=null&&ReferenceEquals(player,Game1.player)&&network!=null&&
                location!=null&&HostPlantingInputPolicy.TryGetTileCoordinates(pixelX,pixelY,
                    out int guestTileX,out int guestTileY)&&
                seed.modData.TryGetValue(SmapiMaterialBinding.Key,out var seedBinding))
            {
                int slot=-1;
                for(int i=0;i<player.Items.Count;i++)
                    if(ReferenceEquals(player.Items[i],seed)){slot=i;break;}
                if(slot>=0)
                {
                    var request=new RemoteFieldRequest(HostRemoteFieldOperations.Plant,slot,
                        seedBinding,seed.Stack,SmapiItemFingerprint.Compute(seed),
                        location.NameOrUniqueName,guestTileX,guestTileY,-1,"","");
                    if(request.Valid())network.TrySubmitFieldRequest(request);
                }
            }
            else if(player!=null&&ReferenceEquals(player,Game1.player))
                TryRegisterRemoteFounders(player);
            return true;
        }

        // Host 会话不可用时 fail-closed，避免生成没有遗传身份的植株。
        if(!ordinaryHostAvailable||player==null||!ReferenceEquals(player,Game1.player)||
            planting==null||plantingBlocked||save==null||!save.CanBeginTransaction)
            return true;

        try
        {
            // 获得种子与库存变化事件可能同一帧；先通过原始祖事务登记，再进入种植，绝不回退原版。
            if(!hasGeneticBinding)
            {
                TryRegisterFounders(player);
                if(!save.CanBeginTransaction||founderBootstrapBlocked||
                    !seed.modData.ContainsKey(SmapiMaterialBinding.Key)||
                    !ReferenceEquals(player.ActiveObject,seed))return true;
            }
            var status=planting.TryPlant(seed,location,pixelX,pixelY,player);
            if(status==JointCommitStatus.Committed)
                Monitor.Log($"Genetic planting committed at {location.NameOrUniqueName} ({pixelX/64},{pixelY/64}).",LogLevel.Trace);
            else
            {
                if(status==JointCommitStatus.RecoveryRequired)
                {
                    plantingBlocked=true;
                    save.BlockTransactions();
                }
                Monitor.Log($"Managed seed planting was blocked: {status}.",LogLevel.Warn);
            }
        }
        catch(Exception ex)
        {
            plantingBlocked=true;
            save.BlockTransactions();
            Monitor.Log($"Managed seed planting failed; Host writes suspended for recovery: {ex}",LogLevel.Error);
        }

        return true;
    }

    /// <summary>接管花盆投料：受管理种子仅经同一遗传种植联合事务处理。</summary>
    private bool InterceptManagedPotPlanting(StardewValley.Objects.IndoorPot pot,Item dropInItem,
        bool probe,Farmer? who,bool returnFalseIfItemConsumed,out bool result)
    {
        result=false;
        if(core==null||dropInItem is not StardewValley.Object seed)
            return false;
        bool isOrdinarySeed=seed.Category==-74;
        bool hasExplicitSeedMapping=core.Bindings.Find("stardew",seed.QualifiedItemId,MaterialRoles.Seed)!=null;
        bool hasGeneticBinding=seed.modData.ContainsKey(SmapiMaterialBinding.Key);
        bool ordinaryHostAvailable=Context.IsMainPlayer
            ?(!blocked&&planting!=null&&!plantingBlocked&&!founderBootstrapBlocked&&
                save!=null&&save.CanBeginTransaction)
            :(network!=null&&network.CanSubmitFieldRequest&&!blocked);
        if(!HostPlantingInputPolicy.ShouldIntercept(isOrdinarySeed,hasExplicitSeedMapping,
            hasGeneticBinding,ordinaryHostAvailable))
            return false;
        if(!Context.IsMainPlayer)
        {
            Monitor.Log("Managed flower pot planting is host-authoritative; guest input blocked.",
                LogLevel.Warn);
            return true;
        }
        if(probe)
        {
            result=ordinaryHostAvailable;
            return true;
        }
        if(!ordinaryHostAvailable||who==null||!ReferenceEquals(who,Game1.player)||pot?.Location is not GameLocation location||
            planting==null||plantingBlocked||save==null||!save.CanBeginTransaction||
            !ReferenceEquals(location,Game1.currentLocation))
            return true;
        try
        {
            int pixelX=checked((int)(pot.TileLocation.X*64f));
            int pixelY=checked((int)(pot.TileLocation.Y*64f));
            if(!hasGeneticBinding)
            {
                TryRegisterFounders(who);
                if(!save.CanBeginTransaction||founderBootstrapBlocked||
                    !seed.modData.ContainsKey(SmapiMaterialBinding.Key)||
                    !ReferenceEquals(who.ActiveObject,seed))return true;
            }
            var status=planting.TryPlant(seed,location,pixelX,pixelY,who,pot:true);
            if(status==JointCommitStatus.Committed)
            {
                // 事务已精确扣减种子，阻止原版调用者再次扣料。
                who.ignoreItemConsumptionThisFrame=true;
                result=true;
                Monitor.Log($"Genetic flower pot planting committed at {location.NameOrUniqueName} "+
                    $"({(int)pot.TileLocation.X},{(int)pot.TileLocation.Y}).",LogLevel.Trace);
            }
            else
            {
                if(status==JointCommitStatus.RecoveryRequired)
                {
                    plantingBlocked=true;
                    save.BlockTransactions();
                }
                Monitor.Log($"Managed flower pot planting was blocked: {status}.",LogLevel.Warn);
            }
        }
        catch(Exception ex)
        {
            plantingBlocked=true;
            save.BlockTransactions();
            Monitor.Log($"Managed flower pot planting failed; Host writes suspended: {ex}",LogLevel.Error);
        }
        return true;
    }

    private bool IsMappedHarvestInput(Item? item)
        =>item!=null&&core!=null&&
            core.Bindings.Find("stardew",item.QualifiedItemId,MaterialRoles.Harvest)!=null;

    /// <summary>
    /// 机器输入消耗统一走宿主联合事务；种子制造机正常种子产物按已注册克隆规则绑定。
    /// 未绑定但明确映射的收获物先建立始祖身份，再进入同一加工消耗/克隆事务。
    /// </summary>
    private bool InterceptManagedMachineConsumption(StardewValley.Object machine,Farmer player,
        Item input,int index,int amount)
    {
        if(blocked||core==null||save==null||groundTransactions==null||hostSecret==null||
            !save.CanBeginTransaction||!Context.IsMainPlayer||
            !ReferenceEquals(player,Game1.player)||machine==null||input==null||
            index<0||index>=player.Items.Count||
            !ReferenceEquals(player.Items[index],input)||amount<=0||amount>input.Stack||
            machine.Location is not GameLocation location||!HostPlantSite.IsLoaded(location)||
            machine.TileLocation.X<0||machine.TileLocation.Y<0||
            machine.TileLocation.X!=(int)machine.TileLocation.X||
            machine.TileLocation.Y!=(int)machine.TileLocation.Y)
            return false;
        try
        {
            var tile=machine.TileLocation;
            if(!location.Objects.TryGetValue(tile,out var current)||!ReferenceEquals(current,machine))
                return false;
            if(!SmapiBatchHook.IsManaged(input))
            {
                if(!IsMappedHarvestInput(input)||founderBootstrap==null||
                    !founderBootstrap.TryRegisterMappedHarvestInput(player,index,input)||
                    !SmapiBatchHook.IsManaged(input))
                    return false;
            }
            var snapshot=save.Store.Read();
            string saveId=snapshot.SaveId;
            CoreSaveState? Restore(CoreSaveSnapshot value)=>
                core.TryRestoreSave(saveId,value,out var state)?state:null;
            var state=Restore(snapshot);
            if(state==null)return false;
            var physical=SmapiPhysicalItemSlot.Player(player,index,
                ()=>Context.IsMainPlayer&&ReferenceEquals(Game1.player,player)&&
                    index<player.Items.Count&&ReferenceEquals(player.Items[index],input));
            if(!physical.Available()||
                !physical.Read()!.modData.TryGetValue(SmapiMaterialBinding.Key,out _))
                return false;
            bool seedMaker=machine.QualifiedItemId=="(BC)25";
            if(!seedMaker)
                return ExecuteProcessingConsumption(physical,input,amount,"processing",snapshot.SaveId)!=
                    JointCommitStatus.Rejected;
            var output=machine.heldObject?.Value as Item;
            if(output==null||output.Stack<=0)return false;
            bool special=output.QualifiedItemId is "(O)770" or "(O)499";
            if(special)
                return ExecuteProcessingConsumption(physical,input,amount,"processing",snapshot.SaveId)!=
                    JointCommitStatus.Rejected;
            return ExecuteSeedMakerClonalProduction(machine,location,snapshot,Restore,state,
                physical,input,amount,output);
        }
        catch(Exception ex)
        {
            save.BlockTransactions();
            Monitor.Log($"Managed machine production failed; Host writes suspended: {ex}",LogLevel.Error);
            return false;
        }
    }

    private JointCommitStatus ExecuteProcessingConsumption(SmapiPhysicalItemSlot physical,Item input,
        int amount,string reason,string saveId)
    {
        var status=groundTransactions!.ExecuteConsumptionAt(Game1.player,physical,input,amount,reason,
            hostSecret!);
        if(status==JointCommitStatus.RecoveryRequired)save!.BlockTransactions();
        return status;
    }

    private bool ExecuteSeedMakerClonalProduction(StardewValley.Object machine,GameLocation location,
        CoreSaveSnapshot snapshot,Func<CoreSaveSnapshot,CoreSaveState?> restore,CoreSaveState state,
        SmapiPhysicalItemSlot sourcePhysical,Item input,int amount,Item output)
    {
        if(core==null||save==null||groundTransactions==null||hostSecret==null||
            !ReferenceEquals(location,Game1.currentLocation))
            return false;
        string saveId=snapshot.SaveId;
        var inputMapping=core.Bindings.Find("stardew",input.QualifiedItemId,MaterialRoles.Harvest);
        var outputSeed=core.Bindings.Find("stardew",output.QualifiedItemId,MaterialRoles.Seed);
        var outputItem=core.Bindings.Find("stardew",output.QualifiedItemId,MaterialRoles.Item);
        if(inputMapping==null||outputSeed==null||outputItem==null||
            inputMapping.CarrierDefinitionId!=null||outputSeed.CarrierDefinitionId!=null||
            outputItem.CarrierDefinitionId!=null||
            inputMapping.SpeciesId!=outputSeed.SpeciesId||outputSeed.SpeciesId!=outputItem.SpeciesId)
            return false;
        var sourceMaterial=SmapiMaterialBinding.Resolve(input,saveId,state.Lifecycle.Find,
            inputMapping.SpeciesId,GeneticMaterialKind.Individual);
        if(sourceMaterial.Status!=MaterialBindingStatus.Resolved||
            sourceMaterial.Material?.State!="core.active"||
            sourceMaterial.Material.Record.Material.Identity.SpeciesId!=inputMapping.SpeciesId)
            return false;
        var rules=core.ReproductionRules.ForSpecies(inputMapping.SpeciesId)
            .Where(rule=>rule.Mode==ReproductionMode.Clonal).ToArray();
        if(rules.Length!=1)return false;
        int outputMaterialQuantity=output.Stack;
        HostGameplayRemainderState? nextRemainders=null;
        int remainderRevision=0;
        bool remainderChanged=false;
        var gameplayPolicies=startup?.GameplayPolicyEngine;
        if(gameplayPolicies!=null)
        {
            if(!HostGameplayRemainderCodec.TryReadExtension(state,out var remainders,out remainderRevision,
                out var remainderError)||remainders==null)
            {
                Monitor.Log($"Gameplay policy remainder state invalid; clonal production rejected: {remainderError}.",
                    LogLevel.Warn);
                return false;
            }
            var context=new HostGameplayPolicyContext(Game1.player.UniqueMultiplayerID,saveId,
                HostGameplayOperationKind.ClonalProduction,amount,inputMapping.SpeciesId,
                sourceMaterial.Material.Record.MaterialId!,input.QualifiedItemId,machine.QualifiedItemId,
                Game1.stats.DaysPlayed,Game1.timeOfDay,Game1.currentSeason,null,amount,output.Stack,
                output.QualifiedItemId);
            var evaluation=gameplayPolicies.Evaluate(context,0,allowLegacyFallback:false,remainders);
            if(!evaluation.Success||evaluation.OutputQuantity==null)
            {
                Monitor.Log($"Clonal production rejected by gameplay policy: {evaluation.ErrorCode}.",
                    LogLevel.Warn);
                return false;
            }
            outputMaterialQuantity=evaluation.OutputQuantity.Value;
            if(outputMaterialQuantity<output.Stack||outputMaterialQuantity>output.maximumStackSize())
            {
                Monitor.Log(
                    $"Clonal production policy output {outputMaterialQuantity} exceeds machine output capacity "+
                    $"{output.maximumStackSize()} or is below the vanilla base.",LogLevel.Warn);
                return false;
            }
            nextRemainders=evaluation.NextRemainders;
            remainderChanged=evaluation.RemainderChanged;
        }

        int tileX=(int)machine.TileLocation.X,tileY=(int)machine.TileLocation.Y;
        var machineAddress=HostInventoryAddressEvidence.MachineSlot(location.NameOrUniqueName,tileX,tileY);
        var sourceAddress=sourcePhysical.Address;
        var scan=SmapiJointInventoryScanner.Scan(Game1.player,saveId,0,core.Bindings,
            state.Lifecycle.Find,out var observations,null,state.Lifecycle.FindCarrier,
            core.InheritanceDefinitions);
        if(scan.Snapshot==null||scan.Issues.Count!=0)return false;
        string outputMaterialId=HostStableIdentity.Derive(hostSecret!,"machine-clonal-material",
            saveId,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
            sourceMaterial.Material.Record.MaterialId!,machineAddress.ContainerId,
            machineAddress.SlotId,output.QualifiedItemId,outputMaterialQuantity.ToString(
                System.Globalization.CultureInfo.InvariantCulture),
            amount.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var time=new GeneticTime("stardew:"+saveId,
            checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay));
        var preparation=new ClonalProductionPreparation(save.Store,restore,core.Bindings,
            (rule,localSaveId,id,fingerprint,individual,parent)=>
                core.CreateClonalOutcome(localSaveId,id,fingerprint,rule,individual,parent));
        var prepared=preparation.Prepare(core.EffectiveRuleFingerprint!,snapshot.Revision,
            scan.Snapshot,sourceAddress,amount,machineAddress,outputMaterialId,outputMaterialQuantity,
            "stardew",input.QualifiedItemId,MaterialRoles.Harvest,output.QualifiedItemId,
            MaterialRoles.Seed,rules[0].Id,time,output.Quality,
            remainderChanged&&nextRemainders!=null
                ?candidate=>HostGameplayRemainderCodec.TryWriteExtension(candidate,nextRemainders,remainderRevision)
                :null);
        if(prepared==null)return false;
        if(remainderChanged&&nextRemainders!=null)
        {
            if(!CoreSaveCodec.TryDecode(prepared.Core.CandidateJson,out var candidateSnapshot)||
                candidateSnapshot==null)
                return false;
            var candidateState=restore(candidateSnapshot);
            if(candidateState==null||
                !HostGameplayRemainderCodec.TryReadExtension(candidateState,out var writtenRemainders,
                    out int writtenRevision,out _)||writtenRemainders==null||
                writtenRevision!=remainderRevision+1||
                HostGameplayRemainderCodec.Encode(writtenRemainders)!=HostGameplayRemainderCodec.Encode(nextRemainders))
                return false;
        }
        var guard=PhysicalInventoryGuard.ForControlledClonalOutput(scan.Snapshot,prepared.Inventory,observations);
        if(guard==null)return false;
        SmapiPhysicalItemSlot? Resolve(InventoryAddress address)
        {
            if(address==sourceAddress)return sourcePhysical;
            if(address==machineAddress)
                return SmapiMachineInventoryScanner.OutputSlot(machine,
                    ()=>ReferenceEquals(location,Game1.currentLocation)&&
                        location.Objects.TryGetValue(machine.TileLocation,out var current)&&
                        ReferenceEquals(current,machine));
            return null;
        }
        var status=groundTransactions.ExecuteClonalProduction(Game1.player,prepared.Core,
            scan.Snapshot,prepared.Inventory,guard,Resolve,
            change=>change.Address==machineAddress?output.QualifiedItemId:null);
        if(status==JointCommitStatus.RecoveryRequired)save.BlockTransactions();
        return status==JointCommitStatus.Committed;
    }

    /// <summary>对可确认的工具破坏执行植株生命周期与田间实体联合移除。</summary>
    private SmapiPlantRemovalDecision InterceptManagedCropRemoval(HoeDirt dirt,
        StardewValley.Tool? tool,int damage,Microsoft.Xna.Framework.Vector2 tile)
    {
        if(dirt.crop is not Crop crop||
            !crop.modData.ContainsKey(SmapiMaterialBinding.Key))
            return SmapiPlantRemovalDecision.NotManaged;

        if(!Context.IsMainPlayer)
        {
            if(network!=null&&dirt.Location is GameLocation guestLocation&&
                crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var guestBinding)&&
                tool!=null&&tool.QualifiedItemId.Length>0)
            {
                int tileX=(int)dirt.Tile.X,tileY=(int)dirt.Tile.Y;
                if(tileX>=0&&tileY>=0&&dirt.Tile==tile)
                {
                    string fingerprint=SmapiCropInventoryScanner.Fingerprint(
                        guestLocation,tileX,tileY,crop.netSeedIndex.Value,crop);
                    var request=new RemoteFieldRequest(HostRemoteFieldOperations.Remove,-1,guestBinding,1,
                        fingerprint,guestLocation.NameOrUniqueName,tileX,tileY,-1,
                        crop.dead.Value?"death":"destruction",tool.QualifiedItemId);
                    if(request.Valid())network.TrySubmitFieldRequest(request);
                }
            }
            return SmapiPlantRemovalDecision.Blocked;
        }

        if(blocked||plantRemovalBlocked||core==null||save==null||
            plantRemoval==null||!save.CanBeginTransaction)
            return SmapiPlantRemovalDecision.Blocked;

        try
        {
            var reason=crop.dead.Value
                ?PlantRemovalReason.Death
                :PlantRemovalReason.Destruction;
            var decision=plantRemoval.TryRemove(dirt,tile,reason,showAnimation:true);
            if(decision==SmapiPlantRemovalDecision.Removed)
                Monitor.Log($"Managed crop lifecycle removal committed at {Game1.currentLocation.NameOrUniqueName} ({(int)tile.X},{(int)tile.Y}).",LogLevel.Trace);
            else if(decision==SmapiPlantRemovalDecision.Blocked)
                Monitor.Log($"Managed crop removal was blocked; the vanilla action was not allowed to orphan its genetic record at ({(int)tile.X},{(int)tile.Y}).",LogLevel.Warn);
            return decision;
        }
        catch(Exception ex)
        {
            plantRemovalBlocked=true;
            save.BlockTransactions();
            Monitor.Log($"Managed crop removal failed; Host writes suspended for recovery: {ex}",LogLevel.Error);
            return SmapiPlantRemovalDecision.Blocked;
        }
    }

    /// <summary>
    /// 原版乌鸦已完成目标选择且不在稻草人范围内时调用：先按绑定材料表型判定抗性；
    /// 抵抗成功不写入事务，失败才复用受管理植株移除联合事务，始终阻止原版孤立删除。
    /// </summary>
    private bool InterceptCrowCropDestruction(HoeDirt dirt)
    {
        var crop=dirt?.crop;
        if(dirt==null||crop==null||!crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var binding))
            return false;
        if(!Context.IsMainPlayer||blocked||core==null||save==null||plantRemoval==null||hostSecret==null)
        {
            Monitor.Log("Crow resistance could not inspect the managed crop; vanilla destruction was blocked.",LogLevel.Warn);
            return true;
        }
        try
        {
            var snapshot=save.Store.Read();
            var state=save.Restore(snapshot);
            string saveId=snapshot.SaveId;
            if(state==null||string.IsNullOrWhiteSpace(saveId))
                return true;
            long tileX=(long)dirt.Tile.X,tileY=(long)dirt.Tile.Y;
            if(tileX<0||tileY<0)return true;
            var resolved=PlantBinding.Resolve(binding,saveId,"stardew",crop.netSeedIndex.Value,
                core.Bindings,state.Lifecycle.Find);
            if(resolved.Status!=PlantBindingStatus.Resolved||
                resolved.Binding?.Material?.Record?.Material.Kind!=GeneticMaterialKind.Individual||
                resolved.Binding.Material.State!="core.active")
            {
                Monitor.Log("Crow resistance found an unavailable crop binding; vanilla destruction was blocked.",LogLevel.Warn);
                return true;
            }
            var record=resolved.Binding.Material.Record;
            string materialId=record.MaterialId!;
            double resistance=HostHarvestTraits.ResolveBirdResistance(record,core.Phenotypes,
                birdResistanceEffectIds)??0d;
            if(resistance>0d&&HostHarvestTraits.ResistsBirdAttack(resistance,
                    resistance>=1d?0d:CreateCrowResistanceRoll(saveId,materialId,tileX,tileY).NextDouble()))
            {
                Monitor.Log($"Crow attack resisted at {dirt.Location?.NameOrUniqueName} ({tileX},{tileY}); the selected crop was preserved.",
                    LogLevel.Trace);
                return true;
            }
            var reason=crop.dead.Value?PlantRemovalReason.Death:PlantRemovalReason.Destruction;
            var decision=plantRemoval.TryRemove(dirt,dirt.Tile,reason,showAnimation:false,
                backgroundLocation:dirt.Location);
            if(decision==SmapiPlantRemovalDecision.Removed)
                Monitor.Log($"Crow destruction committed with crop lifecycle at {dirt.Location?.NameOrUniqueName} ({tileX},{tileY}).",
                    LogLevel.Trace);
            else if(decision==SmapiPlantRemovalDecision.Blocked)
                Monitor.Log($"Crow destruction was blocked because the managed crop removal could not be committed safely at {dirt.Location?.NameOrUniqueName} ({tileX},{tileY}).",
                    LogLevel.Warn);
            return true;
        }
        catch(Exception ex)
        {
            save?.BlockTransactions();
            Monitor.Log($"Crow resistance or managed crop removal failed; Host writes suspended for recovery: {ex}",LogLevel.Error);
            return true;
        }
    }

    private Random CreateCrowResistanceRoll(string saveId,string materialId,long tileX,long tileY)
    {
        if(hostSecret==null||hostSecret.Length<32)throw new InvalidOperationException("Host identity secret unavailable.");
        string identity=materialId+":"+tileX.ToString(CultureInfo.InvariantCulture)+":"+
            tileY.ToString(CultureInfo.InvariantCulture)+":"+Game1.stats.DaysPlayed.ToString(CultureInfo.InvariantCulture);
        return new CalculationRandom(hostSecret).Create(saveId,"crow-resistance",materialId,identity);
    }

    // Third-party and older planting paths may bypass the normal planting hook.
    // Only actual mapped mature plants are adopted, without fabricating a parent.
    private bool? EnsureMappedCropBeforeHarvest(Crop crop,HoeDirt dirt)
    {
        if(!Context.IsMainPlayer||founderBootstrap==null||dirt==null||!ReferenceEquals(dirt.crop,crop)||
            !SmapiMaturityHook.IsMature(crop)||!founderBootstrap.IsEligibleUnboundPlant(crop))return null;
        TryRegisterFounders(Game1.player,includeWorld:true,atSaveBoundary:true);
        return crop.modData.ContainsKey(SmapiMaterialBinding.Key);
    }

    /// <summary>接管已绑定 Crop 的普通 Grab 收获；不支持或失败时阻止原版绕过遗传事务。</summary>
    private bool InterceptManagedCropHarvest(Crop crop,int xTile,int yTile,HoeDirt dirt,
        StardewValley.Characters.JunimoHarvester? junimoHarvester,bool isForcedScytheHarvest)
    {
        if(!crop.modData.ContainsKey(SmapiMaterialBinding.Key))return true;
        if(!Context.IsMainPlayer)
        {
            // 客机只提交收获意图；始终阻止原版收获直接兑现，由 Host 验证后返回授权。
            if(junimoHarvester==null&&network!=null&&Game1.player!=null&&
                dirt.Location is GameLocation guestLocation&&dirt.crop==crop&&
                xTile==(int)dirt.Tile.X&&yTile==(int)dirt.Tile.Y&&
                crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var guestBinding))
            {
                bool scythe=Game1.player.CurrentTool is MeleeWeapon weapon&&weapon.isScythe();
                string mode=isForcedScytheHarvest?"scythe.forced":scythe?"scythe":"grab";
                string toolId=Game1.player.CurrentTool?.QualifiedItemId??"";
                string fingerprint=SmapiCropInventoryScanner.Fingerprint(
                    guestLocation,xTile,yTile,crop.netSeedIndex.Value,crop);
                var request=new RemoteFieldRequest(HostRemoteFieldOperations.Harvest,-1,guestBinding,1,
                    fingerprint,guestLocation.NameOrUniqueName,xTile,yTile,-1,mode,toolId);
                if(request.Valid())network.TrySubmitFieldRequest(request);
            }
            return false;
        }
        if(blocked||harvestBlocked||core==null||save==null||harvest==null||
            !save.CanBeginTransaction)
            return false;

        try
        {
            // 催熟/同日直接收获可能未经过 DayStarted；不得把尚未处理的成熟周期
            // 当作无授粉结果。先核验真实收获入口，再复用同一成熟与授粉事务。
            bool junimo=junimoHarvester!=null;
            if(Game1.player==null||
                !SmapiHarvestSlotPreparation.IsSupportedRoute(crop,Game1.player,isForcedScytheHarvest,junimo)||
                xTile!=(int)dirt.Tile.X||yTile!=(int)dirt.Tile.Y)return false;
            long cycleStarted=PerformanceDiagnostics.Start();
            bool cycleReady=TryPrepareHarvestCycle(dirt,crop,junimo);
            PerformanceDiagnostics.Stop("host.harvest.cycle.ms",cycleStarted);
            if(!cycleReady)return false;
            bool vanillaResult=harvest.TryHarvest(crop,dirt,xTile,yTile,
                junimoHarvester,isForcedScytheHarvest);
            if(!save.CanBeginTransaction)
            {
                harvestBlocked=true;
                Monitor.Log("Harvest transaction requires recovery; further Host harvests are blocked.",LogLevel.Error);
            }
            else if(vanillaResult)
                Monitor.Log($"Managed non-regrowing harvest committed at {dirt.Location?.NameOrUniqueName} ({xTile},{yTile}).",LogLevel.Trace);
            return vanillaResult;
        }
        catch(Exception ex)
        {
            harvestBlocked=true;
            save.BlockTransactions();
            Monitor.Log($"Managed harvest failed; Host writes suspended for recovery: {ex}",LogLevel.Error);
            return false;
        }
    }

    private void OnFounderBootstrapTick(object? sender,UpdateTickedEventArgs e)
    {
        Helper.Events.GameLoop.UpdateTicked-=OnFounderBootstrapTick;
        if(!founderBootstrapPending)return;
        TryRegisterFounders(Game1.player);
    }

    /// <summary>原版明确请求自然移除时才允许材料终止；失败保留掉落引用并阻止外层删除。</summary>
    private bool InterceptManagedGroundRetirement(Debris debris,GameLocation location)
    {
        if(!Context.IsMainPlayer)
        {
            if(network!=null&&location!=null&&debris?.item is Item guestItem&&
                guestItem.modData.TryGetValue(SmapiMaterialBinding.Key,out var guestBinding))
            {
                var request=new RemoteFieldRequest(HostRemoteFieldOperations.GroundDestroy,-1,
                    guestBinding,guestItem.Stack,SmapiItemFingerprint.Compute(guestItem),
                    location.NameOrUniqueName,-1,-1,-1,"","");
                if(request.Valid())network.TrySubmitFieldRequest(request);
            }
            return false;
        }
        if(blocked||core==null||save==null||groundTransactions==null||
            !save.CanBeginTransaction)return false;
        try
        {
            var status=SmapiGroundSlotMutation.TryRetire(debris,location,Game1.player,
                core,save,groundTransactions);
            if(status==JointCommitStatus.RecoveryRequired)
            {
                save.BlockTransactions();
                Monitor.Log("Genetic ground retirement requires recovery.",LogLevel.Error);
            }
            return status==JointCommitStatus.Committed;
        }
        catch(Exception ex)
        {
            save.BlockTransactions();
            Monitor.Log($"Genetic ground retirement failed: {ex}",LogLevel.Error);
            return false;
        }
    }

    /// <summary>仅权威主机允许全量拾取已绑定掉落；普通掉落继续原版路径。</summary>
    private bool CanAcceptManagedGroundItem(Farmer player,Item item)
    {
        if(blocked||core==null||save==null||groundTransactions==null||hostSecret==null||
            !save.CanBeginTransaction||!Context.IsMainPlayer||player==null||
            !ReferenceEquals(player,Game1.player))return false;
        try
        {
            var snapshot=save.Store.Read();
            if(string.IsNullOrWhiteSpace(snapshot.SaveId))return false;
            var state=TransactionStateCache.ReadOnlyState(snapshot,save.Restore);
            if(state==null)return false;
            return SmapiGroundSlotMutation.CouldAcceptManagedItem(item,player,snapshot.SaveId,core,
                state.Lifecycle.Find);
        }
        catch{return false;}
    }

    private bool InterceptManagedGroundPickup(Debris debris,Farmer player)
    {
        if(!Context.IsMainPlayer)
        {
            if(network!=null&&player!=null&&ReferenceEquals(player,Game1.player)&&
                player.currentLocation is GameLocation guestLocation&&
                debris?.item is Item guestItem&&
                guestItem.modData.TryGetValue(SmapiMaterialBinding.Key,out var guestBinding))
            {
                var request=new RemoteFieldRequest(HostRemoteFieldOperations.GroundPickup,-1,
                    guestBinding,guestItem.Stack,SmapiItemFingerprint.Compute(guestItem),
                    guestLocation.NameOrUniqueName,-1,-1,-1,"","");
                if(request.Valid())network.TrySubmitFieldRequest(request);
            }
            return false;
        }
        if(blocked||core==null||save==null||groundTransactions==null||hostSecret==null||
            !save.CanBeginTransaction||!ReferenceEquals(player,Game1.player))return false;
        try
        {
            long restoreStarted=PerformanceDiagnostics.Start();
            var snapshot=save.Store.Read();
            var state=TransactionStateCache.ReadOnlyState(snapshot,save.Restore);
            PerformanceDiagnostics.Stop("host.ground.pickup.restore.ms",restoreStarted);
            if(state==null)return false;
            long pickupStarted=PerformanceDiagnostics.Start();
            var status=SmapiGroundSlotMutation.TryPickup(debris,player,snapshot.SaveId,
                core,core.Bindings,state.Lifecycle.Find,groundTransactions,hostSecret);
            PerformanceDiagnostics.Stop("host.ground.pickup.ms",pickupStarted);
            if(status==PlayerSlotWriteStatus.RecoveryRequired)
            {
                save.BlockTransactions();
                Monitor.Log("Genetic ground pickup could not be compensated; host writes suspended.",LogLevel.Error);
            }
            return status==PlayerSlotWriteStatus.Applied;
        }
        catch(Exception ex)
        {
            save.BlockTransactions();
            Monitor.Log($"Genetic ground pickup failed: {ex}",LogLevel.Error);
            return false;
        }
    }

    // 只读诊断入口：绑定真实 Host Core 检查点并观察当前在线背包。
    // 原有 A2 写入路径仍仅允许本地主机，不能以此观察替代远端同步证明。
    private RemoteInventoryView? ObserveRemoteInventory(long actor,HostRemoteInventoryObservation observer)
    {
        if(blocked||core==null||save==null||!Context.IsMainPlayer||!save.SessionReadable)return null;
        try
        {
            var checkpoint=save.Store.Read();
            if(!core.TryRestoreSave(checkpoint.SaveId,checkpoint,out var state)||state==null)
            {observer.InvalidateAll();return null;}
            var frames=SmapiRemoteInventoryObservation.CaptureOnline(actor,core.Bindings);
            var current=save.Store.Read();
            if(current.SaveId!=checkpoint.SaveId||current.Revision!=checkpoint.Revision||!save.SessionReadable)
            {observer.InvalidateAll();return null;}
            return observer.Observe(actor,checkpoint.SaveId,checkpoint.Revision,frames,state.Lifecycle.Find);
        }
        catch(Exception)
        {
            observer.InvalidateAll();
            return null;
        }
    }

    // 远端库存事务裁决器：签发受控授权、独立观察验证并经同一 Core 事务存储提交。
    // 在途远端事务期间通过外部门禁串行阻止本地/自动事务推进 Core 修订；真实写入门禁仍关闭。
    private Func<HostRemoteTransactionCoordinator>? CreateRemoteTransactionCoordinator(string saveId)
    {
        if(core==null||save==null)return null;
        bool TryRestore(CoreSaveSnapshot value,out CoreSaveState? state)
            =>core.TryRestoreSave(value.SaveId,value,out state);
        CoreSaveState? Restore(CoreSaveSnapshot value)=>TryRestore(value,out var state)?state:null;
        return ()=>{
            HostRemoteTransactionCoordinator? coordinator=null;
            coordinator=new HostRemoteTransactionCoordinator(save.Store,Restore,SmapiInventoryScanner.AdapterId,saveId,
                SmapiRemoteSlotObservation.ReadHost,
                id=>Restore(save.Store.Read())?.Lifecycle.Find(id),
                ()=>{
                    save.BlockTransactions();
                    Monitor.Log("Remote inventory transaction quarantined; host writes suspended.",LogLevel.Error);
                },
                canOperate:()=>save.SessionUsable);
            save.SetExternalGate(()=>SinglePlayerContextActive()&&!coordinator.HasOpenTransaction);
            return coordinator;
        };
    }

    // 规范拆分请求的最小 Host 处理链；真实写入门禁关闭时明确返回 Unavailable，不签发授权或写库存。
    private Func<HostRemoteTransactionCoordinator,Func<long,NetworkPacket,NetworkPacket?>?>?
        CreateRemoteSplitHandler(string saveId)
    {
        if(core==null||save==null)return null;
        bool TryRestore(CoreSaveSnapshot value,out CoreSaveState? state)
            =>core.TryRestoreSave(value.SaveId,value,out state);
        CoreSaveState? Restore(CoreSaveSnapshot value)=>TryRestore(value,out var state)?state:null;
        return coordinator=>{
            if(!SmapiNetworkAdapter.RealRemoteWritesEnabled)
                return (_,p)=>p.Reply("result",NetworkStatus.Unavailable) with {Payload=""};
            var service=new HostRemoteSplitService(core,save.Store,Restore,
                id=>Restore(save.Store.Read())?.Lifecycle.Find(id),
                SmapiRemoteSlotObservation.ReadHost,SmapiInventoryScanner.AdapterId,saveId,
                ()=>new StardewGenetics.Core.History.GeneticTime("stardew:"+saveId,
                    checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay)),
                coordinator);
            return (sender,p)=>service.HandlePacket(sender,p,Environment.TickCount64);
        };
    }

    // 普通田间生命周期生产处理链：真实验证、候选准备、授权/执行/裁决复用同一协调器。
    // 真实远端写入门禁关闭时拒绝一切新请求（仍允许只读历史查询），不签发授权或修改实体。
    private Func<HostRemoteTransactionCoordinator,Func<long,NetworkPacket,NetworkPacket?>?>?
        CreateRemoteFieldHandler(string saveId)
    {
        if(core==null||save==null)return null;
        bool TryRestore(CoreSaveSnapshot value,out CoreSaveState? state)
            =>core.TryRestoreSave(value.SaveId,value,out state);
        CoreSaveState? Restore(CoreSaveSnapshot value)=>TryRestore(value,out var state)?state:null;
        return coordinator=>
        {
            if(hostSecret==null||hostSecret.Length<32)
                return (_,p)=>p.Reply("result",NetworkStatus.Unavailable) with {Payload=""};
            HostRemoteFieldService service;
            try
            {
                var world=new SmapiRemoteFieldWorld(core,save,TryPrepareRemoteHarvestCycle);
                service=new HostRemoteFieldService(core,save.Store,Restore,
                    id=>Restore(save.Store.Read())?.Lifecycle.Find(id),
                    SmapiInventoryScanner.AdapterId,saveId,
                    ()=>new StardewGenetics.Core.History.GeneticTime("stardew:"+saveId,
                        checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay)),
                    coordinator,world,hostSecret);
            }
            catch(Exception ex)
            {
                Monitor.Log($"Remote field lifecycle unavailable: {ex.Message}",LogLevel.Error);
                return (_,p)=>p.Reply("result",NetworkStatus.Unavailable) with {Payload=""};
            }
            return (sender,p)=>
            {
                if(!SmapiNetworkAdapter.RealRemoteWritesEnabled&&p.Kind!="query")
                    return p.Reply("result",NetworkStatus.Unavailable) with {Payload=""};
                return service.HandlePacket(sender,p,Environment.TickCount64);
            };
        };
    }

    // A3.5 容器/商店/出货/消耗生产处理链：真实远端原版容器互斥锁/访问权、客机本地菜单与
    // 钱包/商店副作用、远端游标可观察性尚未证明，使用阻塞式世界适配保持拒绝；查询只读既有裁决。
    private Func<HostRemoteTransactionCoordinator,Func<long,NetworkPacket,NetworkPacket?>?>?
        CreateRemoteStorageHandler(string saveId)
    {
        if(core==null||save==null)return null;
        bool TryRestore(CoreSaveSnapshot value,out CoreSaveState? state)
            =>core.TryRestoreSave(value.SaveId,value,out state);
        CoreSaveState? Restore(CoreSaveSnapshot value)=>TryRestore(value,out var state)?state:null;
        return coordinator=>
        {
            var service=new HostRemoteStorageService(core,save.Store,Restore,
                id=>Restore(save.Store.Read())?.Lifecycle.Find(id),
                SmapiInventoryScanner.AdapterId,saveId,
                ()=>new StardewGenetics.Core.History.GeneticTime("stardew:"+saveId,
                    checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay)),
                coordinator,BlockedRemoteStorageWorld.Instance);
            Monitor.Log("A3.5 remote storage/shop/shipping/consumption paths remain blocked: "+
                "remote chest mutex/access, guest local menu/wallet side effects and remote cursor "+
                "cannot be host-verified; RealRemoteWritesEnabled=false.",LogLevel.Trace);
            return (sender,p)=>
            {
                if(!SmapiNetworkAdapter.RealRemoteWritesEnabled&&p.Kind!="query")
                    return p.Reply("result",NetworkStatus.Unavailable) with {Payload=""};
                return service.HandlePacket(sender,p,Environment.TickCount64);
            };
        };
    }

    /// <summary>Host 为远端普通田间收获补登记成熟及自然授粉周期；不依赖主机本地玩家位置。</summary>
    private bool TryPrepareRemoteHarvestCycle(HoeDirt dirt,Crop crop)
    {
        if(blocked||maturityBlocked||pollinationBlocked||core==null||save==null||maturity==null||
            !Context.IsMainPlayer||!save.CanBeginTransaction||!SmapiMaturityHook.IsMature(crop)||
            crop.dead.Value||crop.forageCrop.Value||crop.isWildSeedCrop()||crop.IsErrorCrop()||
            dirt.Location is not GameLocation location||!ReferenceEquals(dirt.crop,crop)||
            !ReferenceEquals(crop.Dirt,dirt)||!ReferenceEquals(crop.currentLocation,location)||
            crop.tilePosition!=dirt.Tile||
            !HostPlantSite.Matches(location,dirt.Tile,dirt,HostPlantSite.IsPotDirt(location,dirt.Tile,dirt))||
            crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key)||
            dirt.modData.ContainsKey(HarvestCropMutationMarkerCodec.RemovalKey)||
            !crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw))return false;
        return TryPrepareHarvestCycleCore(dirt,crop,location,raw);
    }

    /// <summary>本地与远端收获共用的成熟周期、授粉回执与候选采集权威流程。</summary>
    private bool TryPrepareHarvestCycleCore(HoeDirt dirt,Crop crop,GameLocation location,string raw)
    {
        var activeCore=core!;
        var activeSave=save!;
        var snapshot=activeSave.Store.Read();
        var restore=activeSave.Restore;
        var state=TransactionStateCache.ReadOnlyState(snapshot,restore);
        if(state==null)return false;
        var resolved=PlantBinding.Resolve(raw,snapshot.SaveId,"stardew",crop.netSeedIndex.Value,
            activeCore.Bindings,state.Lifecycle.Find);
        var material=resolved.Binding?.Material;
        string? id=material?.Record.MaterialId;
        if(resolved.Status!=PlantBindingStatus.Resolved||material==null||
            material.State!="core.active"||material.Quantity!=1||string.IsNullOrWhiteSpace(id)||
            material.Record.Material.Identity.SpeciesId!=
                activeCore.Bindings.Find("stardew",crop.netSeedIndex.Value,MaterialRoles.Plant)?.SpeciesId)
            return false;
        bool HasUnharvestedCycle(out long cycle)
            =>SmapiMaturityCycleStateCodec.TryReadCurrent(
                crop.modData.TryGetValue(SmapiMaturityCycleStateCodec.Key,out var marker)?marker:null,
                snapshot.SaveId,id,out cycle)&&
                MaturityPreparation.TryGetReceiptRevision(activeSave.Store,id,cycle,out _)&&
                !HarvestPreparation.HasAnyReceipt(activeSave.Store,id,cycle);
        if(!HasUnharvestedCycle(out long currentCycle))
        {
            if(!maturity!.TryCommit(dirt,crop)||!HasUnharvestedCycle(out currentCycle))return false;
            ApplyFlowerColor(crop);
            snapshot=activeSave.Store.Read();
            state=TransactionStateCache.ReadOnlyState(snapshot,restore);
            if(state==null)return false;
        }
        // 无需重复采集候选或重新计算已经终止的成熟周期。
        if(PollinationOffspringReceipt.TryRead(activeSave.Store,id,currentCycle,out _)||
            PollinationOffspringReceipt.IsTerminalWithoutTransfer(activeSave.Store,id,currentCycle))return true;
        long now=checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay);
        var target=new SmapiDailyPollination.Target(id,currentCycle,
            SmapiPollinationCandidates.Collect(location,dirt.Tile,snapshot.SaveId,
                activeCore.Bindings,state.Lifecycle.Find));
        return EnsurePollinationCycle(target,now,restore,out _);
    }

    private bool InterceptManagedBatch(Farmer player,int source,int target,int quantity,bool split)
    {
        if(blocked||core==null||save==null||groundTransactions==null||hostSecret==null||
            !save.CanBeginTransaction||!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))
        {
            HostStackDiagnostics.Trace("intercept-precondition",
                $"InterceptManagedBatch precondition rejected: blocked={blocked} core={core!=null} save={save!=null} "+
                $"executor={groundTransactions!=null} secret={hostSecret!=null} canBegin={save?.CanBeginTransaction} "+
                $"main={Context.IsMainPlayer} samePlayer={ReferenceEquals(player,Game1.player)} split={split} quantity={quantity}.");
            return false;
        }
        try
        {
            var result=groundTransactions.ExecuteBatch(player,source,target,quantity,split,
                StardewGenetics.Core.Materials.MergePolicy.SameGenotype,hostSecret);
            if(result==JointCommitStatus.RecoveryRequired)
            {
                save.BlockTransactions();
                Monitor.Log("Genetic batch transaction requires recovery.",LogLevel.Error);
            }
            if(result!=JointCommitStatus.Committed)
                HostStackDiagnostics.Trace($"batch-result:{source}:{target}:{split}:{result}",
                    $"ExecuteBatch source={source} target={target} quantity={quantity} split={split} result={result}.");
            return result==JointCommitStatus.Committed;
        }
        catch(Exception ex)
        {
            save.BlockTransactions();
            Monitor.Log($"Genetic batch transaction failed: {ex}",LogLevel.Error);
            return false;
        }
    }

    /// <summary>B8.1 标准金币种子购买接管；null 表示不适用，非 null 表示已接管并阻止原版再次执行。</summary>
    private HostShopSeedTakeoverResult? TryPurchaseShopSeed(ShopMenu shop,ISalable item,ISalable heldItem,
        ItemStockInformation info,int stockToBuy)
    {
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolver=
            startup==null?null:startup.ResolveFounderSource;
        return SmapiShopSeedPurchaseHook.TryPurchase(shop,item,heldItem,info,stockToBuy,core,save,
            groundTransactions,hostSecret,resolver,blocked,message=>Monitor.Log(message,LogLevel.Warn));
    }

    /// <summary>右键游标入口只接管安全子集内的普通未绑定种子；着色商品和复杂商店沿用原路径。</summary>
    private bool IsShopSeedGestureOffer(ShopMenu shop,ISalable offer)
    {
        if(blocked||core?.Bindings==null||offer is not Item item||
            item is StardewValley.Objects.ColoredObject||
            !shop.itemPriceAndStock.TryGetValue(offer,out var info))return false;
        try
        {
            return SmapiShopSeedPurchaseHook.ClassifyOffer(shop,offer,info,core)==
                HostShopSeedBranchDecision.Takeover;
        }
        catch(Exception ex)
        {
            Monitor.Log($"Shop gesture classification failed: {ex.GetType().Name}",LogLevel.Trace);
            return false;
        }
    }

    /// <summary>游标种子放入背包时按整次手势读取商店来源、逐件变异并一次提交绑定与掉落。</summary>
    private bool TryFinalizeShopSeedGesture(PendingShopSeedGesture state)
    {
        var shop=state?.Shop;var player=Game1.player;var location=Game1.currentLocation;
        if(blocked||core==null||save==null||groundTransactions==null||hostSecret==null||state==null||
            shop==null||player==null||location==null||!Context.IsWorldReady||!Context.IsMainPlayer||
            !ReferenceEquals(player,Game1.player)||!ReferenceEquals(Game1.activeClickableMenu,shop)||
            !save.CanBeginTransaction||!ReferenceEquals(shop.heldItem,state.HeldItem)||
            player.CursorSlotItem!=null)
            return false;
        var held=state.HeldItem;
        if(held.Stack<=0||held.QualifiedItemId!=state.QualifiedItemId||SmapiBatchHook.IsManaged(held)||
            state.ItemStackPerSet<=0||held.Stack%state.ItemStackPerSet!=0)
            return false;
        int sets=held.Stack/state.ItemStackPerSet;
        if(sets<=0||state.TotalCost<0||state.TotalCost>int.MaxValue||state.TotalCost%sets!=0)
        {
            Monitor.Log("Shop seed gesture rejected before binding: shop-price-invalid.",LogLevel.Warn);
            return false;
        }
        int unitPrice=(int)(state.TotalCost/sets);
        try
        {
            var snapshot=save.Store.Read();
            string saveId=snapshot.SaveId;
            var currentState=TransactionStateCache.ReadOnlyState(snapshot,save.Restore);
            if(currentState==null)return false;
            var scan=SmapiShopSeedGestureScanner.Scan(player,location,saveId,0,core.Bindings,
                currentState.Lifecycle.Find,out var observations,currentState.Lifecycle.FindCarrier,
                core.InheritanceDefinitions);
            if(scan.Snapshot==null||scan.Issues.Count!=0)
            {
                Monitor.Log("Shop seed gesture inventory scan unavailable.",LogLevel.Warn);
                return false;
            }
            string playerContainer="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
            var inventorySlots=new List<HostShopSeedInventorySlot>(player.Items.Count);
            for(int i=0;i<player.Items.Count;i++)
            {
                var actual=player.Items[i];
                inventorySlots.Add(new HostShopSeedInventorySlot
                {
                    Address=new InventoryAddress(HostShopSeedBatch.InventoryAdapterId,playerContainer,
                        i.ToString(CultureInfo.InvariantCulture)),
                    Empty=actual==null,Quantity=actual?.Stack??0,
                    MaximumStackSize=actual?.maximumStackSize()??state.MaxStackSize
                });
            }
            long tick;
            try{tick=checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay);}
            catch(OverflowException){return false;}
            var request=new HostShopSeedGestureRequest
            {
                SaveId=saveId,AbsoluteDay=Game1.stats.DaysPlayed,
                Time=new GeneticTime("stardew:"+saveId,tick),PlayerContainerId=playerContainer,
                ShopId=shop.ShopId,QualifiedItemId=state.QualifiedItemId,Category=state.Category,
                ItemStackPerSet=state.ItemStackPerSet,Sets=sets,MaxStackSize=state.MaxStackSize,
                UnitPrice=unitPrice,TotalCost=(int)state.TotalCost,
                LocationUniqueName=location.NameOrUniqueName,InventorySlotCount=player.Items.Count,
                InventorySlots=inventorySlots.AsReadOnly()
            };
            Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolver=
                startup==null?null:startup.ResolveFounderSource;
            var plan=HostShopSeedGesturePlanner.Prepare(core,save.Store,scan.Snapshot,observations,
                hostSecret,request,resolver);
            if(plan.Status!=HostShopSeedGestureStatus.Prepared)
            {
                Monitor.Log($"Shop seed gesture rejected before binding: {plan.ErrorCode}.",LogLevel.Warn);
                Game1.playSound("cancel");
                return false;
            }
            var status=groundTransactions.Execute(player,plan.Prepared!,plan.Baseline!,plan.InventoryPlan!,
                plan.Guard!,_=>plan.QualifiedItemId,
                intent=>HostShopDeferredEvidenceCodec.TryReadFromIntent(intent,out _),
                context=>new SmapiShopSeedGestureInventory(player,location,shop,saveId,core.Bindings,
                    context.Journal,plan,context.Checkpoint,context.Current,context.Candidate,
                    context.CurrentCarrier,context.CandidateCarrier,context.Inheritance));
            if(status!=JointCommitStatus.Committed)
            {
                if(status==JointCommitStatus.RecoveryRequired)
                {
                    save.BlockTransactions();
                    Monitor.Log($"Shop seed gesture requires recovery: {shop.ShopId} / {plan.TransactionId}.",
                        LogLevel.Error);
                }
                Game1.playSound("cancel");
                return false;
            }
            Monitor.Log($"Shop seed gesture committed: {plan.Groups.Count} group(s), {sets} set(s).",LogLevel.Trace);
            return true;
        }
        catch(Exception ex)
        {
            save.BlockTransactions();
            Monitor.Log($"Shop seed gesture failed; host writes suspended for recovery: {ex}",LogLevel.Error);
            Game1.playSound("cancel");
            return false;
        }
    }

    /// <summary>原版背包整理前自动合并兼容的受管遗传材料；普通物品仍由原版整理排序</summary>
    private void OrganizeManagedInventory(Farmer player)
    {
        if(blocked||core==null||save==null||groundTransactions==null||hostSecret==null||
            !save.CanBeginTransaction||!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))return;
        try
        {
            for(int pass=0;pass<player.Items.Count*player.Items.Count;pass++)
            {
                bool mergedAny=false;
                for(int target=0;target<player.Items.Count;target++)
                {
                    if(player.Items[target] is not Item targetItem||!SmapiBatchHook.IsManaged(targetItem)||
                        !TryStackMaterial(targetItem,out var targetMaterialId))continue;
                    if(targetItem.Stack>=targetItem.maximumStackSize())continue;
                    for(int source=target+1;source<player.Items.Count;source++)
                    {
                        if(player.Items[source] is not Item sourceItem||!SmapiBatchHook.IsManaged(sourceItem)||
                            !TryStackMaterial(sourceItem,out var sourceMaterialId))continue;
                        int capacity=targetItem.maximumStackSize()-targetItem.Stack;
                        if(capacity<=0)break;
                        if(!HostStackContract.IsMergeCompatible(SmapiItemFingerprint.View(sourceItem),
                            SmapiItemFingerprint.View(targetItem),
                            SmapiBatchHook.VanillaCompatible(targetItem,sourceItem)))continue;
                        var snapshot=save.Store.Read();
                        if(!core.TryRestoreSave(snapshot.SaveId,snapshot,out var state)||state==null)return;
                        var sourceTracked=state.Lifecycle.Find(sourceMaterialId);
                        var targetTracked=state.Lifecycle.Find(targetMaterialId);
                        if(sourceTracked?.State!="core.active"||targetTracked?.State!="core.active"||
                            sourceTracked.Quantity!=sourceItem.Stack||targetTracked.Quantity!=targetItem.Stack)
                            continue;
                        var mergeCheck=core.Merge.Prepare(sourceTracked.Record,targetTracked.Record,
                            StardewGenetics.Core.Materials.MergePolicy.SameGenotype,"organize-merge-check");
                        if(!mergeCheck.Allowed)continue;
                        int quantity=Math.Min(sourceItem.Stack,capacity);
                        if(quantity<=0)continue;
                        var status=groundTransactions.ExecuteTransfer(player,SmapiPhysicalItemSlot.Player(player,source),
                            SmapiPhysicalItemSlot.Player(player,target),quantity,
                            StardewGenetics.Core.Materials.MergePolicy.SameGenotype,hostSecret);
                        if(status==JointCommitStatus.RecoveryRequired)
                        {
                            save.BlockTransactions();
                            Monitor.Log("Genetic organize merge requires recovery.",LogLevel.Error);
                            return;
                        }
                        if(status!=JointCommitStatus.Committed)continue;
                        mergedAny=true;
                        if(player.Items[target] is not Item updated||
                            updated.Stack>=updated.maximumStackSize())break;
                        targetItem=updated;
                        targetMaterialId=TryStackMaterial(updated,out var refreshed)?refreshed:targetMaterialId;
                    }
                }
                if(!mergedAny)break;
            }
        }
        catch(Exception ex)
        {
            save.BlockTransactions();
            Monitor.Log($"Genetic organize failed; host writes suspended: {ex}",LogLevel.Error);
        }
    }

    private static bool TryStackMaterial(Item item,out string materialId)
    {
        materialId=string.Empty;
        if(item.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key)||
            !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
            !MaterialBindingCodec.TryDecode(raw,out var binding)||binding==null||
            string.IsNullOrWhiteSpace(binding.MaterialId))return false;
        materialId=binding.MaterialId;
        return true;
    }

    /// <summary>原版公共入库入口的受管遗传材料优先合并；剩余数量仍交还原版空槽流程</summary>
    private bool TryAutoStackIncomingItem(Farmer player,Item item,List<Item>? affected,out Item? result)
    {
        result=item;
        if(blocked||core==null||save==null||groundTransactions==null||hostSecret==null||
            !save.CanBeginTransaction||!Context.IsMainPlayer||player==null||
            !ReferenceEquals(player,Game1.player)||item==null||
            !SmapiBatchHook.IsManaged(item)||
            item.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key)||
            player.Items.Any(existing=>ReferenceEquals(existing,item))||item.Stack<=0)return false;
        if(!TryStackMaterial(item,out var incomingMaterialId))return false;
        try
        {
            var snapshot=save.Store.Read();
            var state=TransactionStateCache.ReadOnlyState(snapshot,save.Restore);
            if(state==null)return false;
            var incomingTracked=state.Lifecycle.Find(incomingMaterialId);
            var incomingKind=incomingTracked?.Record.Material.Kind;
            if(incomingTracked==null||incomingTracked.State!="core.active"||
                incomingTracked.Quantity!=item.Stack||
                incomingKind is not (StardewGenetics.Core.Contracts.GeneticMaterialKind.Individual or
                    StardewGenetics.Core.Contracts.GeneticMaterialKind.Gamete))
                return false;
            var targets=new List<(int Slot,int Quantity)>();
            int remaining=item.Stack;
            for(int index=0;index<player.Items.Count&&remaining>0;index++)
            {
                if(player.Items[index] is not Item targetItem||!SmapiBatchHook.IsManaged(targetItem)||
                    targetItem.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key)||
                    targetItem.Stack>=targetItem.maximumStackSize()||
                    !TryStackMaterial(targetItem,out var targetMaterialId))continue;
                var targetTracked=state.Lifecycle.Find(targetMaterialId);
                if(targetTracked==null||targetTracked.State!="core.active"||
                    targetTracked.Quantity!=targetItem.Stack||
                    targetTracked.Record.Material.Kind!=incomingKind)
                    continue;
                if(!HostStackContract.IsMergeCompatible(SmapiItemFingerprint.View(item),
                    SmapiItemFingerprint.View(targetItem),
                    SmapiBatchHook.VanillaCompatible(targetItem,item)))continue;
                if(!core.Merge.Prepare(incomingTracked.Record,targetTracked.Record,
                    StardewGenetics.Core.Materials.MergePolicy.SameGenotype,"incoming-merge-check").Allowed)
                    continue;
                int take=Math.Min(remaining,targetItem.maximumStackSize()-targetItem.Stack);
                if(take<=0)continue;
                targets.Add((index,take));
                remaining-=take;
            }
            if(targets.Count==0)return false;
            bool mergedAny=false;
            int totalMerged=0;
            foreach(var (slot,quantity) in targets)
            {
                if(item.Stack<=0)break;
                if(slot<0||slot>=player.Items.Count||player.Items[slot]==null)continue;
                int request=Math.Min(quantity,item.Stack);
                if(request<=0)continue;
                int before=item.Stack;
                var target=SmapiPhysicalItemSlot.Player(player,slot,
                    ()=>Context.IsMainPlayer&&ReferenceEquals(Game1.player,player));
                var status=groundTransactions.ExecuteIncomingMerge(player,item,target,request,hostSecret);
                if(status==JointCommitStatus.RecoveryRequired)
                {
                    save.BlockTransactions();
                    Monitor.Log("Incoming genetic merge requires recovery.",LogLevel.Error);
                    result=item;
                    return true;
                }
                if(status!=JointCommitStatus.Committed)continue;
                int added=before-item.Stack;
                if(added<=0)continue;
                mergedAny=true;
                totalMerged+=added;
                var targetAfter=player.Items[slot];
                if(targetAfter!=null)
                {
                    try{player.OnItemReceived(item,added,targetAfter,true);}catch{}
                    affected?.Add(targetAfter);
                }
            }
            if(!mergedAny)return false;
            if(item.Stack<=0)
            {
                try{player.ShowItemReceivedHudMessageIfNeeded(item,totalMerged);}catch{}
                result=null;
                return true;
            }
            result=item;
            return false;
        }
        catch(Exception ex)
        {
            save.BlockTransactions();
            Monitor.Log($"Incoming genetic auto-stack failed; host writes suspended: {ex}",LogLevel.Error);
            result=item;
            return true;
        }
    }

    private bool InterceptManagedConsumption(Farmer player,int index,Item item,int quantity,string reason)
    {
        if(blocked||core==null||save==null||groundTransactions==null||hostSecret==null||
            !save.CanBeginTransaction||!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))return false;
        try
        {
            var status=groundTransactions.ExecuteConsumption(player,index,item,quantity,reason,hostSecret);
            if(status==JointCommitStatus.RecoveryRequired)save.BlockTransactions();
            return status==JointCommitStatus.Committed;
        }
        catch(Exception ex)
        {
            save.BlockTransactions();
            Monitor.Log($"Genetic consumption failed: {ex}",LogLevel.Error);
            return false;
        }
    }

    private bool InterceptManagedCursorDrop(Farmer player)
    {
        if(blocked||core==null||save==null||!save.CanBeginTransaction||
            !Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))return false;
        try
        {
            var snapshot=save.Store.Read();
            if(!core.TryRestoreSave(snapshot.SaveId,snapshot,out var state)||state==null)return false;
            var status=SmapiGroundSlotMutation.TryDropCursor(player,snapshot.SaveId,core.Bindings,state.Lifecycle.Find);
            if(status==PlayerSlotWriteStatus.RecoveryRequired)save.BlockTransactions();
            return status==PlayerSlotWriteStatus.Applied;
        }
        catch(Exception ex)
        {
            save.BlockTransactions();
            Monitor.Log($"Genetic cursor drop failed: {ex}",LogLevel.Error);
            return false;
        }
    }

    private bool InterceptManagedChestMove(Farmer player,StardewValley.Menus.ItemGrabMenu menu,int index,
        bool withdraw,int quantity,bool preferMerge)
        =>SmapiContainerDiscovery.MoveChest(player,menu,index,withdraw,quantity,preferMerge,InterceptManagedTransfer);

    private bool InterceptManagedShippingMove(Farmer player,Item item,int quantity,bool withdraw)
        =>SmapiContainerDiscovery.MoveShipping(player,item,quantity,withdraw,InterceptManagedTransfer);

    private bool InterceptManagedTransfer(SmapiPhysicalItemSlot source,SmapiPhysicalItemSlot target,int quantity,
        HostSlotMutation? sideEffect)
    {
        if(blocked||core==null||save==null||groundTransactions==null||hostSecret==null||
            !save.CanBeginTransaction||!Context.IsMainPlayer)return false;
        try
        {
            var player=Game1.player;
            if(!ValidateCarrierBatchTransferBoundary(player,source,target))return false;
            var oldActive=player.ActiveObject;
            var status=groundTransactions.ExecuteTransfer(player,source,target,quantity,
                StardewGenetics.Core.Materials.MergePolicy.SameGenotype,hostSecret,sideEffect);
            if(status==JointCommitStatus.RecoveryRequired)save.BlockTransactions();
            if(status!=JointCommitStatus.Committed)return false;
            if(!ReferenceEquals(oldActive,player.ActiveObject))
            {
                oldActive?.actionWhenStopBeingHeld(player);
                player.ActiveObject?.actionWhenBeingHeld(player);
            }
            return true;
        }
        catch(Exception ex)
        {
            save.BlockTransactions();
            Monitor.Log($"Genetic transfer failed; host writes suspended: {ex}",LogLevel.Error);
            return false;
        }
    }

    // B6.3-E：仅对涉及已装载载体的批次转移强制主机背包/游标 + 合法普通箱白名单与访问校验；
    // 普通遗传材料与其他玩法保持 B6.2 既有路径。
    private bool ValidateCarrierBatchTransferBoundary(Farmer player,SmapiPhysicalItemSlot source,
        SmapiPhysicalItemSlot target)
    {
        if(player==null||source==null||target==null||
            !ReferenceEquals(player,Game1.player))return false;
        bool sourceCarrier=SmapiBatchHook.IsCarrier(source.Read());
        bool targetCarrier=SmapiBatchHook.IsCarrier(target.Read());
        if(!sourceCarrier&&!targetCarrier)return true;
        string playerContainer="player:"+player.UniqueMultiplayerID.ToString(
            System.Globalization.CultureInfo.InvariantCulture);
        if(!HostCarrierTransferRules.ValidateTransfer(source.Address,target.Address,playerContainer,
            sourceCarrier,targetCarrier))return false;
        foreach(var address in new[]{source.Address,target.Address})
        {
            if(!HostCarrierTransferRules.IsOrdinaryChestAddress(address))continue;
            if(!HostEngineeringContainerSet.IsAccessibleOrdinaryChest(player,address))return false;
        }
        return true;
    }

    private bool InterceptManagedRetirement(SmapiPhysicalItemSlot slot,Item item,int quantity,string reason,
        Item? payload,HostSlotMutation? sideEffect)
    {
        if(blocked||core==null||save==null||groundTransactions==null||hostSecret==null||
            !save.CanBeginTransaction||!Context.IsMainPlayer)return false;
        try
        {
            var status=groundTransactions.ExecuteConsumptionAt(Game1.player,slot,item,quantity,reason,
                hostSecret,payload,sideEffect);
            if(status==JointCommitStatus.RecoveryRequired)save.BlockTransactions();
            return status==JointCommitStatus.Committed;
        }
        catch(Exception ex)
        {
            save.BlockTransactions();
            Monitor.Log($"Genetic retirement failed; host writes suspended: {ex}",LogLevel.Error);
            return false;
        }
    }

    private void OnClosedShopTick(object? sender,UpdateTickedEventArgs e)
    {
        if(!Context.IsWorldReady||!Context.IsMainPlayer)return;
        // 暂态拒绝下一 tick 重试；真正不确定的事务已在 InterceptManagedRetirement 内设置写保护。
        SmapiConsumptionHook.RetireClosedBuybacks();
    }

    // 在 Game1 启动原版夜间任务之前，用独立未绑定结算载荷替换已联合终止的遗传材料。
    // 原版仍负责出货统计、特殊订单回调、金钱及迷你出货箱搬运/清理。
    private bool SettleBeforeNight()
    {
        if(!Context.IsMainPlayer)return true;
        try
        {
            SmapiMarketPricingHook.BeginShippingSettlement();
            if(!SmapiConsumptionHook.RetireClosedBuybacks(all:true))return false;
            // 先以同一 Core 代次与单次读取快照预算全部出货载荷单价，再逐槽执行既有终止事务，避免逐槽重建缓存。
            var prepared=new List<(SmapiPhysicalItemSlot Slot,Item Item,Item Payload,int? FinalUnitPrice)>();
            foreach(var slot in SmapiContainerDiscovery.ShippingSlots(Game1.player).ToArray())
            {
                var item=slot.Read();
                if(item==null||!SmapiBatchHook.IsManaged(item)||
                    SmapiConsumptionHook.Payload(item,item.Stack) is not Item payload)return false;
                int? finalUnit=null;
                if(SmapiMarketPricingHook.Installed&&item is StardewValley.Object obj)
                {
                    int vanilla=SmapiMarketPricingHook.GetVanillaSellToStorePrice(obj);
                    int adjusted=AdjustGeneticSalePrice(item,vanilla);
                    if(adjusted!=vanilla&&adjusted>0)finalUnit=adjusted;
                }
                prepared.Add((slot,item,payload,finalUnit));
            }
            var farm=Game1.getFarm();
            foreach(var entry in prepared)
            {
                if(!ReferenceEquals(entry.Slot.Read(),entry.Item))return false;
                if(!InterceptManagedRetirement(entry.Slot,entry.Item,entry.Item.Stack,"shipping",entry.Payload,null))
                    return false;
                if(!ReferenceEquals(entry.Slot.Read(),entry.Payload))
                    throw new InvalidOperationException("Shipping settlement payload mismatch.");
                if(entry.FinalUnitPrice is int finalUnit)
                    SmapiMarketPricingHook.TryRegisterShippingPayload(entry.Payload,finalUnit);
                if(ReferenceEquals(farm.lastItemShipped,entry.Item))farm.lastItemShipped=entry.Payload;
            }
            return !SmapiContainerDiscovery.ShippingSlots(Game1.player).Any();
        }
        catch(Exception ex)
        {
            save?.BlockTransactions();
            Monitor.Log($"Shipping settlement failed: {ex}",LogLevel.Error);
            return false;
        }
    }

    private void BlockUncertainCursorMove()
    {
        save?.BlockTransactions();
        Monitor.Log("Genetic cursor move could not be compensated; host writes suspended.",LogLevel.Error);
    }

    // 整批换位不改变 Core 身份/数量；先验证当前主机联合库存，拒绝未知绑定。
    private bool CanMoveManagedCursor(Farmer player,int index)
    {
        if(blocked||core==null||save==null||!save.CanBeginTransaction||
            !Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            index<0||index>=player.Items.Count)return false;
        try
        {
            var snapshot=save.Store.Read();
            if(!core.TryRestoreSave(snapshot.SaveId,snapshot,out var state)||state==null)
            {
                HostStackDiagnostics.Trace("canmove-restore",
                    "CanMoveManagedCursor rejected: core save restore failed.");
                return false;
            }
            var scan=SmapiJointInventoryScanner.Scan(player,snapshot.SaveId,0,core.Bindings,
                state.Lifecycle.Find,out var observations,null,state.Lifecycle.FindCarrier,
                core.InheritanceDefinitions);
            if(scan.Snapshot==null)
                HostStackDiagnostics.Trace("canmove-scan:"+index,
                    $"CanMoveManagedCursor rejected: joint inventory scan failed issues=["+
                    string.Join(",",scan.Issues.Select(issue=>issue.Code+"@"+issue.Address.ContainerId+":"+
                        issue.Address.SlotId))+"] item=[{HostStackDiagnostics.DescribeItem(player.Items[index])}] "+
                    $"observations={observations.Count}.");
            return scan.Snapshot!=null;
        }
        catch(Exception ex)
        {
            HostStackDiagnostics.Trace("canmove-exception:"+ex.GetType().Name,
                $"CanMoveManagedCursor exception: {ex.GetType().Name}: {ex.Message}");
            Monitor.Log($"Genetic cursor validation unavailable; cursor move rejected: {ex}",LogLevel.Warn);
            return false;
        }
    }

    private void OnInventoryChanged(object? sender,InventoryChangedEventArgs e)
    {
        if(!e.IsLocalPlayer||!ReferenceEquals(e.Player,Game1.player))return;
        if(Context.IsMainPlayer)deferredFounderRegistration=true;
        else
        {
            TryRegisterRemoteFounders(e.Player);
            network?.RequestInventoryRefresh();
        }
    }

    // All transient item-transfer menus share the same stable inventory boundary.
    private static bool IsUnstableInventoryMenu(IClickableMenu? menu)=>menu is ItemGrabMenu;

    private void OnFounderMenuChanged(object? sender,MenuChangedEventArgs e)
    {
        if(Context.ScreenId!=0||!Context.IsWorldReady||!Context.IsMainPlayer||
            blocked||founderBootstrapBlocked||founderBootstrap==null||save==null)return;
        if(e.OldMenu!=null&&!ReferenceEquals(e.OldMenu,e.NewMenu))
            deferredFounderRegistration=true;
    }

    /// <summary>客机本地背包出现明确映射且未绑定的普通种子时，只提交一次始祖登记意图。</summary>
    private void TryRegisterRemoteFounders(Farmer player)
    {
        if(core==null||network==null||Context.IsMainPlayer||player==null||
            !ReferenceEquals(player,Game1.player)||!Context.IsWorldReady||
            pendingGuestFounder!=null||!network.CanSubmitFieldRequest)return;
        if(player.Items==null)return;
        for(int index=0;index<player.Items.Count;index++)
        {
            if(player.Items[index] is not StardewValley.Object seed||seed.Category!=-74||
                seed.modData.ContainsKey(SmapiMaterialBinding.Key))continue;
            var itemMap=core.Bindings.Find("stardew",seed.QualifiedItemId,MaterialRoles.Item);
            var seedMap=core.Bindings.Find("stardew",seed.QualifiedItemId,MaterialRoles.Seed);
            string species=seedMap?.SpeciesId??string.Empty;
            if(!HostFounderCandidateSelection.IsEligibleSeed(true,itemMap,seedMap,species)||
                !core.Definitions.TryGetSpecies(species,out _))continue;
            string fingerprint=SmapiItemFingerprint.Compute(seed);
            var request=new RemoteFieldRequest(HostRemoteFieldOperations.FounderRegister,index,
                "",seed.Stack,fingerprint,"",-1,-1,-1,"","");
            if(!request.Valid())continue;
            if(network.TrySubmitFieldRequest(request))
            {
                pendingGuestFounder=(index,fingerprint);
                guestFounderWait=0;
            }
            return;
        }
    }

    private void OnDeferredLifecycleTick(object? sender,UpdateTickedEventArgs e)
    {
        if(Context.ScreenId!=0||!Context.IsWorldReady||quickLoadPending)return;
        if(!Context.IsMainPlayer)
        {
            if(pendingGuestFounder is { } pending&&Game1.player!=null)
            {
                var slot=Game1.player.Items!=null&&pending.Slot>=0&&pending.Slot<Game1.player.Items.Count
                    ?Game1.player.Items[pending.Slot]:null;
                guestFounderWait++;
                if(slot==null||SmapiItemFingerprint.Compute(slot)!=pending.Fingerprint||
                    slot.modData.ContainsKey(SmapiMaterialBinding.Key)||guestFounderWait>=600)
                {
                    pendingGuestFounder=null;
                    guestFounderWait=0;
                    TryRegisterRemoteFounders(Game1.player);
                }
            }
            else if(Game1.player!=null)TryRegisterRemoteFounders(Game1.player);
            return;
        }
        if(blocked||core==null||save==null)return;
        if(!save.SessionUsable||!save.CanBeginTransaction)return;
        if((deferredFounderRegistration||founderBootstrapPending||SmapiHarvestSupplementHook.HasInventoryCandidates)&&!founderBootstrapBlocked&&
            !IsUnstableInventoryMenu(Game1.activeClickableMenu)&&Game1.player!=null)
        {
            TryRegisterFounders(Game1.player);
            if(!save.CanBeginTransaction)return;
        }
        if(lifecyclePending)
        {
            lifecyclePending=false;
            RunDailyLifecycle();
            if(!save.SessionUsable)return;
        }
        if(pendingGrowth.Count>0)
        {
            var dirt=pendingGrowth.ToArray();
            pendingGrowth.Clear();
            foreach(var value in dirt)ApplyGrowthNow(value);
        }
        if(pendingMaturity.Count>0)
        {
            var crops=pendingMaturity.ToArray();
            pendingMaturity.Clear();
            foreach(var pending in crops)
                if(ReferenceEquals(pending.Dirt.crop,pending.Crop))ApplyMaturityNow(pending.Dirt,pending.Crop);
        }
    }

    /// <summary>登记稳定库存中明确映射的材料及世界边界上的普通植株；来源无关，事务不确定时停止登记。</summary>
    private void TryRegisterFounders(Farmer player,bool includeWorld=false,bool atSaveBoundary=false,bool auditOrphans=false)
    {
        if(blocked||founderBootstrapBlocked||core==null||save==null||
            founderBootstrap==null||!Context.IsMainPlayer||
            !ReferenceEquals(player,Game1.player))return;
        bool initialBootstrap=founderBootstrapPending;
        includeWorld|=founderBootstrapPending||deferredWorldBinding;
        if(quickLoadPending||!save.CanBeginTransaction||(!atSaveBoundary&&IsUnstableInventoryMenu(Game1.activeClickableMenu)))
        {
            deferredFounderRegistration=true;
            deferredWorldBinding|=includeWorld;
            return;
        }
        deferredFounderRegistration=false;
        deferredWorldBinding=false;
        try
        {
            if(initialBootstrap&&recoveryJournal?.IntentCount==0&&Game1.player!=null)
            {
                var physical=founderBootstrap.ReconcilePhysicalInventory(player);
                if(physical.LastStatus==JointCommitStatus.RecoveryRequired)
                {
                    founderBootstrapBlocked=true;
                    save.BlockTransactions();
                    Monitor.Log("Physical inventory reconciliation requires transaction recovery.",LogLevel.Error);
                    return;
                }
                if(physical.Registered>0)
                {
                    InvalidateMaterialInspectionCache();
                    Monitor.Log($"Physical inventory reconciliation repaired {physical.Registered} Core material/quantity/state item(s) from current physical bindings; physical slots unchanged. Persistence awaits the next save.",LogLevel.Warn);
                }
                else if(physical.LastStatus==JointCommitStatus.Rejected&&physical.Issues.Count>0)
                {
                    Monitor.Log("Physical inventory reconciliation skipped; original state preserved: "+
                        physical.Issues[0].Code+".",LogLevel.Warn);
                }
            }
            if(founderBootstrapPending)
            {
                founderBootstrapPending=false;
                // 优先处理旧存档背包及原版普通持久箱子中已带始祖身份但 Core 记录缺失的普通种子。
                // 已存在日志意图时继续由原恢复流程负责，绝不覆盖历史。
                if(recoveryJournal?.IntentCount==0)
                {
                    var recovered=founderBootstrap.RecoverMissingPlainFounder(player);
                    if(recovered.LastStatus==JointCommitStatus.RecoveryRequired)
                    {
                        founderBootstrapBlocked=true;
                        save.BlockTransactions();
                        Monitor.Log("Missing founder repair requires transaction recovery.",LogLevel.Error);
                        return;
                    }
                    if(recovered.Registered>0)
                        Monitor.Log($"Reconstructed {recovered.Registered} missing plain seed founder stack(s) in one transaction under current default rules; original bindings and quantities retained. Original genotypes cannot be independently verified.",LogLevel.Info);
                    else if(recovered.LastStatus==JointCommitStatus.Rejected)
                        Monitor.Log("Missing founder repair rejected; original item preserved: "+
                            string.Join(", ",recovered.Issues.Select(issue=>issue.Code+"@"+
                                issue.Address.ContainerId+":"+issue.Address.SlotId)),LogLevel.Warn);
                }
                else Monitor.Log("Missing founder reconstruction skipped because the joint recovery journal is not clear.",LogLevel.Trace);
            }
            if((initialBootstrap||auditOrphans)&&recoveryJournal?.IntentCount==0)
            {
                var repaired=founderBootstrap.RecoverOrphanedBindings(player);
                if(repaired.LastStatus==JointCommitStatus.RecoveryRequired)
                {
                    founderBootstrapBlocked=true;
                    save.BlockTransactions();
                    Monitor.Log("Orphan binding repair requires transaction recovery.",LogLevel.Error);
                    return;
                }
                if(repaired.Registered>0)
                {
                    InvalidateMaterialInspectionCache();
                    Monitor.Log($"Reconstructed {repaired.Registered} missing binding material(s) as new default founder(s); "+
                        "physical items, crops and old binding references retained. Original genotypes cannot be verified.",LogLevel.Warn);
                }
                if(repaired.Issues.Count>0)
                {
                    var details=string.Join(", ",repaired.Issues.Take(8)
                        .Select(issue=>$"{issue.Code}@{issue.Address.ContainerId}:{issue.Address.SlotId}"));
                    Monitor.Log($"Orphan binding repair skipped; inventory anomalies remain: {details}.",LogLevel.Warn);
                }
            }
            if((initialBootstrap||auditOrphans)&&recoveryJournal?.IntentCount==0)
            {
                var rebound=founderBootstrap.RecoverProvenBindings(player);
                if(rebound.LastStatus==JointCommitStatus.RecoveryRequired)
                {
                    founderBootstrapBlocked=true;
                    save.BlockTransactions();
                    Monitor.Log("Proven binding recovery requires transaction recovery.",LogLevel.Error);
                    return;
                }
                if(rebound.Registered>0)
                {
                    InvalidateMaterialInspectionCache();
                    Monitor.Log($"Recovered {rebound.Registered} existing genetic material binding(s) from committed receipts; "+
                        "no new genetic records were created.",LogLevel.Info);
                }
                else if(rebound.Issues.Count>0)
                {
                    Monitor.Log("Proven binding recovery skipped; inventory evidence is not complete.",LogLevel.Trace);
                }
            }
            var report=founderBootstrap.RegisterMappedPlayerItems(player,includeWorld:includeWorld);
            if(report.LastStatus==JointCommitStatus.RecoveryRequired)
            {
                founderBootstrapBlocked=true;
                save.BlockTransactions();
                Monitor.Log("Founder registration paused: transaction recovery is required.",LogLevel.Error);
                return;
            }
            if(report.Issues.Count>0)
            {
                founderBootstrapBlocked=true;
                var details=string.Join(", ",report.Issues.Take(8)
                    .Select(issue=>$"{issue.Code}@{issue.Address.ContainerId}:{issue.Address.SlotId}"));
                Monitor.Log($"Founder registration paused: inventory validation reported {report.Issues.Count} issue(s): {details}.",LogLevel.Warn);
                return;
            }
            if(report.Registered>0)
                Monitor.Log($"Registered {report.Registered} mapped material stack(s) or plant(s) with genetic identity.",LogLevel.Info);
            if(report.LastStatus==JointCommitStatus.Rejected)
                Monitor.Log("Founder registration transaction rejected; unbound items retained for the next eligible inventory scan.",LogLevel.Warn);
        }
        catch(Exception ex)
        {
            founderBootstrapBlocked=true;
            save.BlockTransactions();
            Monitor.Log($"Founder registration failed; host writes suspended for recovery: {ex}",LogLevel.Error);
        }
        finally
        {
            // Do not retry a rejected proof on every tick; future inventory/menu or save boundaries retry it.
            SmapiHarvestSupplementHook.CompleteInventoryCandidates(Array.Empty<Item>());
        }
    }

    /// <summary>验证恢复地址对应的物理槽位与联合扫描结果一致；拒绝未绑定实体伪装成空槽。</summary>
    private static bool IsCurrentInventoryAddress(InventoryAddress address,
        StardewGenetics.Core.Integration.GeneticInventorySnapshot snapshot)
    {
        bool observed=snapshot.Slots.Any(slot=>slot.Address==address);
        if(IsPlayerInventoryAddress(address))
        {
            if(!SmapiItemContainer.TryPlayerIndex(Game1.player,address.SlotId,out int index))
                return false;
            var item=SmapiItemContainer.ReadPlayerSlot(Game1.player,index);
            bool hasItem=item!=null;
            bool itemHasBinding=item!=null&&item.modData.ContainsKey(SmapiMaterialBinding.Key);
            return HostInventoryAddressEvidence.IsConsistent(
                containerExists:true,hasPhysicalItem:hasItem,hasBinding:itemHasBinding,isObserved:observed);
        }

        if(HostInventoryAddressEvidence.TryChestSlot(address,out _,out _,out _,out _)||
            HostInventoryAddressEvidence.TryChestSlot(address,out _,out _,out _,out _,true)||
            HostInventoryAddressEvidence.TryStockSlot(address,out _,out _,out _))
            return SmapiContainerDiscovery.MatchesAddress(Game1.player,address,observed);

        if(HostInventoryAddressEvidence.TryMachineSlot(address,out _,out _,out _))
            return SmapiMachineInventoryScanner.MatchesAddress(address,observed,Game1.player);

        if(HostGroundSlotAddress.TryParse(address,out _,out _))
            return SmapiGroundInventoryScanner.MatchesAddress(address,observed,Game1.player);

        if(HostGeneBankAddress.TryParse(address,out var bankRecordId))
        {
            var matches=snapshot.Slots.Where(slot=>slot.Address==address).ToArray();
            return matches.Length==0||
                (matches.Length==1&&string.Equals(matches[0].MaterialId,bankRecordId,StringComparison.Ordinal));
        }
        if(HostBreedingAddress.TryParse(address,out var breedingMaterialId))
        {
            var matches=snapshot.Slots.Where(slot=>slot.Address==address).ToArray();
            return matches.Length==0||
                (matches.Length==1&&string.Equals(matches[0].MaterialId,breedingMaterialId,StringComparison.Ordinal));
        }
        if(!HostPlantSlotAddress.TryParse(address,out var locationName,out int tileX,out int tileY,out bool pot))
            return false;
        var location=HostPlantSite.FindUniqueLoaded(locationName);
        if(location==null||!HostPlantSite.TryGetDirt(location,tileX,tileY,pot,out var dirt)||dirt==null)
            return false;
        var crop=dirt.crop;
        bool hasCrop=crop!=null;
        bool cropHasBinding=crop!=null&&crop.modData.ContainsKey(SmapiMaterialBinding.Key);
        return HostInventoryAddressEvidence.IsConsistent(
            containerExists:true,hasPhysicalItem:hasCrop,hasBinding:cropHasBinding,isObserved:observed);
    }

    private static bool IsPlayerInventoryAddress(InventoryAddress address)
        =>address.AdapterId==SmapiInventoryScanner.AdapterId&&
          address.ContainerId=="player:"+Game1.player.UniqueMultiplayerID.ToString(
              System.Globalization.CultureInfo.InvariantCulture);

    private void ApplyGrowth(HoeDirt dirt)
    {
        if(blocked||growthBlocked||core==null||save==null)return;
        if(!Context.IsMainPlayer)return;
        if(!save.CanBeginTransaction)
        {
            if(save.SessionUsable)pendingGrowth.Add(dirt);
            return;
        }
        ApplyGrowthNow(dirt);
    }

    private void ApplyGrowthNow(HoeDirt dirt)
    {
        if(blocked||growthBlocked||core==null||save==null||!save.CanBeginTransaction)return;
        try
        {
            if(!TryGetCachedCoreState(out var state)||state==null)return;
            SmapiGrowthHook.Apply(dirt,core,save,state,save.CoreRevision);
        }
        catch(Exception ex){growthBlocked=true;Monitor.Log($"Growth writes suspended for reconciliation: {ex}",LogLevel.Error);}
    }

    /// <summary>原版季节检查拒绝后，仅对已绑定且有有效表型的个体应用已注册的生长/存活扩展规则。</summary>
    private bool AllowCropEnvironmentGrowth(Crop crop,GameLocation location)
    {
        if(blocked||core==null||save==null||cropEnvironmentPolicies.Count==0||!Context.IsMainPlayer||
            crop==null||location==null||location.SeedsIgnoreSeasonsHere()||crop.dead.Value||
            crop.forageCrop.Value||crop.isWildSeedCrop()||!HostPlantSite.TryGetRegularSeedId(crop,out _)||
            !crop.modData.ContainsKey(SmapiMaterialBinding.Key))return false;
        if(!TryResolveCropEnvironment(crop,out _,out _,out var record,out _)||record==null)return false;
        return SmapiCropEnvironment.AllowsGrowth(core,record,crop,location,cropEnvironmentPolicies);
    }

    /// <summary>
    /// 在原版 Crop.newDay 前仅调整传入的水分参数并维护最小连续缺水状态；
    /// 不写 HoeDirt 水分、天气或洒水器，不自行调用生长，也不改变无需浇水作物。
    /// </summary>
    private int AdjustCropEnvironmentWater(Crop crop,int waterState)
    {
        if(blocked||core==null||save==null||cropEnvironmentPolicies.Count==0||!Context.IsMainPlayer||
            crop==null||crop.dead.Value||crop.forageCrop.Value||crop.isWildSeedCrop()||
            !HostPlantSite.TryGetRegularSeedId(crop,out _)||
            !crop.modData.ContainsKey(SmapiMaterialBinding.Key))return waterState;
        if(!TryResolveCropEnvironment(crop,out var state,out string materialId,out var record,out var rawState)||
            state==null||record==null)
        {
            RemoveCropDroughtState(crop);
            return waterState;
        }
        var data=crop.GetData();
        bool needsWatering=data?.NeedsWatering==true&&(crop.Dirt==null||crop.Dirt.needsWatering());
        if(!needsWatering)
        {
            RemoveCropDroughtState(crop);
            return waterState;
        }
        var readings=HostCropEnvironment.ReadValues(core.Phenotypes,record,cropEnvironmentPolicies);
        if(readings.Count==0)
        {
            RemoveCropDroughtState(crop);
            return waterState;
        }
        HostCropDroughtState? previous=null;
        bool valid=rawState!=null&&HostCropDroughtStateCodec.TryDecode(rawState,state.SaveId,materialId,
            out previous);
        bool invalid=rawState!=null&&!valid;
        var advance=HostCropEnvironment.AdvanceDrought(valid?previous:null,invalid,state.SaveId,materialId,
            Game1.stats.DaysPlayed,needsWatering,waterState==1,
            HostCropEnvironment.DroughtProtectionDays(readings));
        if(advance.NextState==null)
        {
            RemoveCropDroughtState(crop);
        }
        else
        {
            try
            {
                string encoded=HostCropDroughtStateCodec.Encode(advance.NextState);
                if(!string.Equals(rawState,encoded,StringComparison.Ordinal))
                    crop.modData[HostCropEnvironment.StateKey]=encoded;
                if(!crop.modData.TryGetValue(HostCropEnvironment.StateKey,out var saved)||
                    !string.Equals(saved,encoded,StringComparison.Ordinal))
                    return waterState;
            }
            catch(Exception)
            {
                return waterState;
            }
        }
        return advance.AllowGrowth&&waterState!=1?1:waterState;
    }

    private bool TryResolveCropEnvironment(Crop crop,out CoreSaveState? state,out string materialId,
        out GeneticRecord? record,out string? droughtRaw)
    {
        state=null;materialId=string.Empty;record=null;droughtRaw=null;
        if(!TryGetCachedCoreState(out state)||state==null||
            !crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw))return false;
        var resolved=PlantBinding.Resolve(raw,state.SaveId,"stardew",crop.netSeedIndex.Value,
            core!.Bindings,state.Lifecycle.Find);
        if(resolved.Status!=PlantBindingStatus.Resolved||resolved.Binding?.Material?.Record is not { } found||
            string.IsNullOrWhiteSpace(found.MaterialId)||
            found.Material.Kind!=GeneticMaterialKind.Individual)return false;
        materialId=found.MaterialId!;
        record=found;
        crop.modData.TryGetValue(HostCropEnvironment.StateKey,out droughtRaw);
        return true;
    }

    private static void RemoveCropDroughtState(Crop crop)
    {
        try
        {
            if(crop.modData.ContainsKey(HostCropEnvironment.StateKey))
                crop.modData.Remove(HostCropEnvironment.StateKey);
        }
        catch(Exception)
        {
        }
    }

    /// <summary>提交原版日更新确认的成熟周期，并在遗传突变后刷新花色。</summary>
    private void ApplyMaturity(HoeDirt dirt,Crop crop)
    {
        if(!crop.modData.ContainsKey(SmapiMaterialBinding.Key))return;
        if(blocked||maturityBlocked||core==null||save==null||maturity==null||!Context.IsMainPlayer)
        {
            maturityBlocked=true;
            return;
        }
        if(!save.CanBeginTransaction)
        {
            if(save.SessionUsable&&!pendingMaturity.Any(item=>
                ReferenceEquals(item.Dirt,dirt)&&ReferenceEquals(item.Crop,crop)))
                pendingMaturity.Add((dirt,crop));
            else if(!save.SessionUsable)maturityBlocked=true;
            return;
        }
        ApplyMaturityNow(dirt,crop);
    }

    private void ApplyMaturityNow(HoeDirt dirt,Crop crop)
    {
        if(blocked||maturityBlocked||core==null||save==null||maturity==null||
            !Context.IsMainPlayer||!save.CanBeginTransaction)return;
        try
        {
            if(!maturity.TryCommit(dirt,crop))
                throw new InvalidOperationException("Managed crop maturity could not be committed or reconciled.");
            ApplyFlowerColor(crop);
            Monitor.Log($"Managed crop maturity committed for {crop.netSeedIndex.Value}.",LogLevel.Trace);
        }
        catch(Exception ex)
        {
            maturityBlocked=true;
            save.BlockTransactions();
            Monitor.Log($"Maturity writes suspended for reconciliation: {ex}",LogLevel.Error);
        }
    }

    private void ApplyFlowerColor(Crop crop)
    {
        if(blocked||colorBlocked||core==null||save==null||!save.CanBeginTransaction)return;
        try
        {
            if(!TryGetCachedCoreState(out var state)||state==null)return;
            SmapiFlowerColorHook.Apply(crop,core,save,state,save.CoreRevision);
        }
        catch(Exception ex){colorBlocked=true;Monitor.Log($"Flower color writes suspended: {ex}",LogLevel.Error);}
    }

    /// <summary>为真实成熟收获补判当前周期，已提交周期只读复用，失败不放行收获。</summary>
    private bool TryPrepareHarvestCycle(HoeDirt dirt,Crop crop,bool allowBackground=false)
    {
        var location=HostPlantSite.FindLocation(dirt);
        if(blocked||maturityBlocked||pollinationBlocked||core==null||save==null||maturity==null||
            !save.CanBeginTransaction||!SmapiMaturityHook.IsMature(crop)||
            crop.forageCrop.Value||crop.isWildSeedCrop()||crop.IsErrorCrop()||
            location==null||!HostPlantSite.IsLoaded(location)||
            (!allowBackground&&
                (!ReferenceEquals(location,Game1.currentLocation)||
                 !ReferenceEquals(Game1.player.currentLocation,location)))||
            !ReferenceEquals(dirt.crop,crop)||!ReferenceEquals(crop.Dirt,dirt)||
            !ReferenceEquals(crop.currentLocation,location)||crop.tilePosition!=dirt.Tile||
            !HostPlantSite.Matches(location,dirt.Tile,dirt,HostPlantSite.IsPotDirt(location,dirt.Tile,dirt))||
            crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key)||
            dirt.modData.ContainsKey(HarvestCropMutationMarkerCodec.RemovalKey)||
            !crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw))return false;
        return TryPrepareHarvestCycleCore(dirt,crop,location,raw);
    }

    /// <summary>每日与直接收获共用同一周期授粉/受精入口，不重抽已提交结果。</summary>
    private bool EnsurePollinationCycle(SmapiDailyPollination.Target target,long now,
        Func<CoreSaveSnapshot,CoreSaveState?> restore,out bool fertilized)
    {
        fertilized=false;
        if(core==null||save==null||!save.CanBeginTransaction)return false;
        var store=save.Store;
        var id=PollinationCycleIdentity.Create(target.MaterialId,target.Cycle);
        if(PollinationOffspringReceipt.TryRead(store,target.MaterialId,target.Cycle,out _)||
            PollinationOffspringReceipt.IsTerminalWithoutTransfer(store,target.MaterialId,target.Cycle))return true;
        var state=restore(store.Read());
        if(state?.Pollination==null)return false;
        var fertilize=new PollinationFertilizationPreparation(store,restore);
        if(store.Find(id)!=null)
        {
            // 已提交传粉必须复用原花粉，不使用新的候选集合；过期结果由 Core 终止。
            if(!state.Pollination.Export().Pending.Any(x=>x.Id==id&&x.RecipientId==target.MaterialId))return false;
        }
        else
        {
            if(store.Find(id+":fertilize")!=null)return false;
            var plant=state.Lifecycle.Find(target.MaterialId);
            if(plant==null)return false;
            var rules=NaturalPollinationRuleSelector.PollinationRules(core.ReproductionRules,
                plant.Record.Material.Identity.SpeciesId);
            if(rules.Count==0)return true;
            // 每个合法成熟周期最多一次自然授粉成功率判定：先按保存/周期确定性抽取并持久化失败结果，
            // 成功后才选择规则并提交传粉/受精；失败不产生子代且不阻断正常收获。
            double successRate=HostNaturalPollinationRules.SuccessRate(naturalPollinationSettings);
            double roll=NaturalPollinationSuccessRandom(state,target,naturalPollinationSettings).NextDouble();
            if(!HostNaturalPollinationRules.Succeeds(roll,successRate))
            {
                var failure=new PollinationPreparation(store,restore);
                var failed=failure.PrepareFailure(target.MaterialId,target.Cycle,rules[0].Id,
                    store.Read().Revision,out var preparedFailure);
                if(failed.Status==TransactionStatus.Prepared&&preparedFailure!=null)
                    failed=failure.Commit(preparedFailure);
                if(failed.Status!=TransactionStatus.Committed&&failed.Status!=TransactionStatus.Reused)
                    return false;
                if(failed.Status==TransactionStatus.Committed)PublishCommitted(failed);
                return PollinationOffspringReceipt.IsTerminalWithoutTransfer(store,target.MaterialId,
                    target.Cycle);
            }
            var selected=NaturalPollinationRuleSelector.Select(core.ReproductionRules,core.Validation,
                record=>core.Development.Evaluate(record).Viable,
                record=>core.Development.Evaluate(record).Fertile,
                new ReproductionParent(target.MaterialId,plant.Record),target.Candidates,
                NaturalPollinationRuleRandom(state,target,rules));
            if(selected==null)return true;
            var transfer=new PollinationPreparation(store,restore);
            var result=transfer.Prepare(target.MaterialId,target.Cycle,selected.RuleId,
                store.Read().Revision,target.Candidates,now,checked(now+10000),out var prepared);
            if(result.Status==TransactionStatus.Prepared&&prepared!=null)result=transfer.Commit(prepared);
            if(result.Status!=TransactionStatus.Committed&&result.Status!=TransactionStatus.Reused)return false;
            if(result.Status==TransactionStatus.Committed)PublishCommitted(result);
            if(PollinationOffspringReceipt.IsTerminalWithoutTransfer(store,target.MaterialId,target.Cycle))return true;
            state=restore(store.Read());
            if(state?.Pollination==null||
                !state.Pollination.Export().Pending.Any(x=>x.Id==id&&x.RecipientId==target.MaterialId))return false;
        }
        var fusion=fertilize.Prepare(target.MaterialId,target.Cycle,store.Read().Revision,now,out var offspring);
        if(fusion.Status==TransactionStatus.Prepared&&offspring!=null)fusion=fertilize.Commit(offspring);
        if(fusion.Status!=TransactionStatus.Committed&&fusion.Status!=TransactionStatus.Reused||
            !PollinationOffspringReceipt.TryRead(store,target.MaterialId,target.Cycle,out _))return false;
        if(fusion.Status==TransactionStatus.Committed)PublishCommitted(fusion);
        fertilized=true;
        return true;
    }

    /// <summary>为自然授粉规则选择派生确定性的每周期随机源，保留保存内重试一致性。</summary>
    private Random NaturalPollinationRuleRandom(CoreSaveState state,SmapiDailyPollination.Target target,
        IReadOnlyList<ReproductionDefinition> rules)
    {
        if(hostSecret==null||hostSecret.Length<32)return new Random();
        var candidates=(target.Candidates??Array.Empty<PollenCandidate>())
            .Where(candidate=>candidate?.Donor!=null)
            .OrderBy(candidate=>candidate.Donor.IndividualId,StringComparer.Ordinal)
            .Select(candidate=>candidate.Donor.IndividualId+":"+
                candidate.Weight.ToString("R",System.Globalization.CultureInfo.InvariantCulture));
        var candidateSignature=string.Join("|",candidates);
        if(candidateSignature.Length==0)candidateSignature="none";
        var ruleSignature=string.Join("|",rules.Select(rule=>rule.Id));
        var cycle=target.Cycle.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var fingerprint=HostStableIdentity.Fingerprint("natural-pollination.rule.v1",
            state.SaveId,target.MaterialId,cycle,ruleSignature,candidateSignature);
        return new CalculationRandom(hostSecret).Create(state.SaveId,"natural-pollination-rule",
            target.MaterialId+":"+cycle,fingerprint);
    }

    /// <summary>派生自然授粉成功率判定的每周期确定性随机源；仅依赖存档、植株、周期与冻结设置。</summary>
    private Random NaturalPollinationSuccessRandom(CoreSaveState state,SmapiDailyPollination.Target target,
        HostNaturalPollinationSettings settings)
    {
        if(hostSecret==null||hostSecret.Length<32)
            throw new InvalidOperationException("Host secret is unavailable for natural pollination.");
        var culture=System.Globalization.CultureInfo.InvariantCulture;
        string cycle=target.Cycle.ToString(culture);
        string baseRate=settings.BaseSuccessRate.ToString("R",culture);
        string maxRate=settings.MaxSuccessRate.ToString("R",culture);
        string fingerprint=HostStableIdentity.Fingerprint("natural-pollination.success.v1",
            state.SaveId,target.MaterialId,cycle,baseRate,maxRate);
        return new CalculationRandom(hostSecret).Create(state.SaveId,
            HostNaturalPollinationRules.SuccessRandomDomain,target.MaterialId+":"+cycle,fingerprint);
    }

    /// <summary>原版每日更新完成后统一采集成熟植株，供授粉事务调度使用。</summary>
    private void OnDayStarted(object? sender,DayStartedEventArgs e)
    {
        planting?.ClearCropFingerprints();
        harvest?.ClearCropFingerprints();
        SmapiMarketPricingHook.EndShippingSettlement();
        if(Context.ScreenId==0)LogPerformanceDiagnostics("day-start",reset:true);
        if(blocked||pollinationBlocked||maturityBlocked||core==null||save==null||
            !Context.IsMainPlayer)return;
        if(!save.CanBeginTransaction)
        {
            // 在途远端事务只暂时关闭本地业务门禁；记录待补处理，待事务收敛后同日补跑一次。
            if(save.SessionUsable)lifecyclePending=true;
            return;
        }
        RunDailyLifecycle();
    }

    private void RunDailyLifecycle()
    {
        if(blocked||pollinationBlocked||maturityBlocked||core==null||save==null||
            !Context.IsMainPlayer||!save.CanBeginTransaction)return;
        long lifecycleDay=Game1.stats.DaysPlayed;
        if(lastLifecycleDay==lifecycleDay)return;
        try
        {
            if(Game1.player!=null)TryRegisterFounders(Game1.player,includeWorld:true,auditOrphans:true);
            if(!save.CanBeginTransaction)return;
            // 原版枯死实体仍占据耕地；只提交生物死亡，不执行库存移除。
            var deathSnapshot=save.Store.Read();
            CoreSaveState? RestoreDeath(CoreSaveSnapshot value)=>
                core.TryRestoreSave(deathSnapshot.SaveId,value,out var restored)?restored:null;
            var deathState=RestoreDeath(deathSnapshot)??throw new InvalidOperationException("Death snapshot unavailable.");
            var death=new BiologicalDeathPreparation(save.Store,RestoreDeath);
            var deathTime=new StardewGenetics.Core.History.GeneticTime("stardew:"+deathSnapshot.SaveId,
                checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay));
            foreach(var location in HostPlantSite.LoadedLocations())
            {
                foreach(var plant in HostPlantSite.Enumerate(location))
                {
                    if(!save.CanBeginTransaction)return;
                    var dirt=plant.Dirt;var crop=plant.Crop;
                    if(!crop.dead.Value||
                        !ReferenceEquals(dirt.Location,location)||crop.tilePosition!=plant.Tile||
                        !ReferenceEquals(crop.Dirt,dirt)||!ReferenceEquals(crop.currentLocation,location)||
                        !HostPlantSite.Matches(location,plant.Tile,dirt,plant.IsPot)||
                        crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key)||
                        !crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw))continue;
                    var binding=PlantBinding.Resolve(raw,deathSnapshot.SaveId,"stardew",crop.netSeedIndex.Value,
                        core.Bindings,deathState.Lifecycle.Find);
                    if(binding.Status!=PlantBindingStatus.Resolved||binding.Binding?.Material==null)continue;
                    var material=binding.Binding.Material;
                    if(material.BiologicalStatus==StardewGenetics.Core.History.BiologicalStatus.Dead)continue;
                    var result=death.Prepare(material.Record.MaterialId!,save.Store.Read().Revision,deathTime,"host.crop.dead",out var preparedDeath);
                    if(result.Status==TransactionStatus.Prepared&&preparedDeath!=null)result=death.Commit(preparedDeath);
                    if(result.Status!=TransactionStatus.Committed&&result.Status!=TransactionStatus.Reused)
                        throw new InvalidOperationException($"Crop death transaction rejected: {result.Status}");
                    if(result.Status==TransactionStatus.Committed)PublishCommitted(result);
                }
            }
            // 首次成熟及再生成熟均复用成熟事务；周期推进必须有 Core 回执证据。
            foreach(var location in Game1.locations.Append(Game1.currentLocation).Distinct())
            {
                if(location==null)continue;
                foreach(var plant in HostPlantSite.Enumerate(location))
                {
                    if(maturityBlocked||!save.CanBeginTransaction)return;
                    var dirt=plant.Dirt;var crop=plant.Crop;
                    if(!ReferenceEquals(dirt.Location,location)||crop.tilePosition!=plant.Tile||
                        !ReferenceEquals(crop.Dirt,dirt)||!ReferenceEquals(crop.currentLocation,location)||
                        !HostPlantSite.Matches(location,plant.Tile,dirt,plant.IsPot)||
                        !SmapiMaturityHook.IsMature(crop)||
                        !crop.modData.ContainsKey(SmapiMaterialBinding.Key)||
                        (crop.fullyGrown.Value!=crop.modData.ContainsKey(SmapiMaturityCycleStateCodec.Key)&&
                            !(crop.fullyGrown.Value&&maturity?.IsAdoptedFirstCycle(dirt,crop)==true))||
                        crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key))continue;
                    ApplyMaturity(dirt,crop);
                }
            }
            if(maturityBlocked||!save.CanBeginTransaction)return;
            var snapshot=save.Store.Read();
            if(!core.TryRestoreSave(snapshot.SaveId,snapshot,out var state)||state==null)
                throw new InvalidOperationException("Pollination snapshot unavailable.");
            var targets=SmapiDailyPollination.Collect(snapshot.SaveId,core.Bindings,state.Lifecycle.Find);
            int committed=0;
            CoreSaveState? Restore(CoreSaveSnapshot value)=>
                core.TryRestoreSave(snapshot.SaveId,value,out var restored)?restored:null;
            long now=checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay);
            foreach(var target in targets)
            {
                if(!save.CanBeginTransaction)break;
                if(!EnsurePollinationCycle(target,now,Restore,out bool fertilized))
                {
                    var id=PollinationCycleIdentity.Create(target.MaterialId,target.Cycle);
                    Monitor.Log($"Unresolved pollination cycle: {id}",LogLevel.Warn);
                    continue;
                }
                if(fertilized)committed++;
            }
            Monitor.Log($"Daily mature pollination targets: {targets.Count}; fertilized: {committed}.",LogLevel.Trace);
            lastLifecycleDay=lifecycleDay;
            lifecyclePending=false;
        }
        catch(Exception ex)
        {
            pollinationBlocked=true;
            Monitor.Log($"Daily pollination collection suspended: {ex}",LogLevel.Error);
        }
    }

    /// <summary>当前本地玩家、会话玩家与当前存档完全匹配且处于主屏单人世界时才允许本地遗传写入。</summary>
    private bool SinglePlayerContextActive()
    {
        if(core==null||save==null||blocked||Game1.player==null)return false;
        return HostAlphaRuntime.IsSinglePlayerContext(
            Context.IsWorldReady,Context.ScreenId,Context.IsMainPlayer,
            Game1.player.IsLocalPlayer,Context.IsMultiplayer,
            ReferenceEquals(Game1.player,sessionPlayer),
            Game1.player.UniqueMultiplayerID,sessionPlayerId,
            Constants.SaveFolderName,sessionSaveId);
    }

    private bool SaveSessionAvailableForApi()
    {
        if(core==null||save==null||!save.SessionReadable||!Context.IsWorldReady||Context.ScreenId!=0||
            Game1.player==null)return false;
        if(!ReferenceEquals(Game1.player,sessionPlayer))return false;
        if(Game1.player.UniqueMultiplayerID!=sessionPlayerId)return false;
        if(string.IsNullOrWhiteSpace(sessionSaveId)||
            !string.Equals(Constants.SaveFolderName,sessionSaveId,StringComparison.Ordinal))return false;
        return true;
    }

    private bool CanWriteSinglePlayerGameplay()=>
        hostRuntimeReady&&!blocked&&SinglePlayerContextActive()&&save?.CanBeginTransaction==true;

    /// <summary>监测单人存档运行期间切换为多人或玩家/存档上下文变化，及时通知 Base 刷新并停止遗传写入。</summary>
    private void OnAlphaRuntimeWatch(object? sender,UpdateTickedEventArgs e)
    {
        if(Context.ScreenId!=0||blocked||core==null||save==null||!Context.IsWorldReady)return;
        bool active=SinglePlayerContextActive();
        if(lastSinglePlayerRuntime==active)return;
        bool first=lastSinglePlayerRuntime==null;
        lastSinglePlayerRuntime=active;
        if(first)return;
        if(!active)
        {
            var role=HostAlphaRuntime.ResolveRole(Context.IsWorldReady,Context.ScreenId,Context.IsMainPlayer,
                Context.IsMultiplayer);
            Monitor.Log(
                $"Stardew Genetics Alpha supports single-player only; genetic gameplay writes and multiplayer sync are suspended (role={role}).",
                LogLevel.Warn);
            startup?.NotifySaveSessionChanged(HostSaveSessionState.Frozen);
            return;
        }
        if(save.SessionReadable)
            startup?.NotifySaveSessionChanged(HostSaveSessionState.Available);
    }

    // Optional integration with DeLiXx QuickSave's public API. No DLL reference or required dependency.
    // The event delegate types belong to QuickSave; bind their reference-type arguments contravariantly.
    private void AttachQuickSaveEvents()
    {
        const string modId="DLX.QuickSave";
        if(!Helper.ModRegistry.IsLoaded(modId))return;
        var attached=new List<(System.Reflection.EventInfo Event,Delegate Handler)>();
        object? api=null;
        try
        {
            var quickApi=Helper.ModRegistry.GetApi(modId)??throw new InvalidOperationException("QuickSave API unavailable.");
            api=quickApi;
            void Attach(string name,Action<object?,object> callback)
            {
                var evt=quickApi.GetType().GetEvent(name)??throw new InvalidOperationException("Missing QuickSave event: "+name);
                var handler=Delegate.CreateDelegate(evt.EventHandlerType!,callback.Target,callback.Method);
                evt.AddEventHandler(quickApi,handler);
                attached.Add((evt,handler));
            }
            Attach("SavingEvent",OnQuickSaveStarting);
            Attach("SavedEvent",OnQuickSaveFinished);
            Attach("LoadingEvent",OnQuickLoadStarting);
            Attach("LoadedEvent",OnQuickLoadFinished);
            Monitor.Log("QuickSave lifecycle integration enabled.",LogLevel.Info);
        }
        catch(Exception ex)
        {
            foreach(var entry in attached)entry.Event.RemoveEventHandler(api,entry.Handler);
            Monitor.Log($"QuickSave lifecycle integration unavailable; use normal overnight saves: {ex.Message}",LogLevel.Warn);
        }
    }

    private void OnQuickSaveStarting(object? sender,object args)
    {
        if(Context.ScreenId!=0||!Context.IsMainPlayer||Context.IsMultiplayer||
            !SinglePlayerContextActive()||saveLifecycle==null)return;
        quickSaveLifecycle=saveLifecycle;
        StageSave();
        Monitor.Log($"QuickSave Host checkpoint staged at Core revision {save?.CoreRevision}.",LogLevel.Info);
    }

    private void OnQuickSaveFinished(object? sender,object args)
    {
        if(Context.ScreenId!=0||quickSaveLifecycle==null)return;
        bool paired=ReferenceEquals(quickSaveLifecycle,saveLifecycle);
        quickSaveLifecycle=null;
        if(paired)
        {
            FinishSave(confirmVanillaFile:false);
            LogPerformanceDiagnostics("quick-save",reset:true);
        }
    }

    private void OnQuickLoadStarting(object? sender,object args)
    {
        if(Context.ScreenId!=0||!Context.IsMainPlayer||Context.IsMultiplayer)return;
        CloseSave();
        quickLoadPending=true;
    }

    private void OnQuickLoadFinished(object? sender,object args)
    {
        if(Context.ScreenId!=0||!quickLoadPending)return;
        quickLoadPending=false;
        // QuickSave may finish mutating the same Farmer after SMAPI SaveLoaded. Compare the actual
        // embedded snapshot as well as player identity; never keep a session opened on an older snapshot.
        if(Game1.player==null){CloseSave();return;}
        var present=Game1.player.modData.TryGetValue(EmbeddedCheckpointKey,out var raw);
        if(save==null||!ReferenceEquals(Game1.player,sessionPlayer)||
            Constants.SaveFolderName!=sessionSaveId||sessionLoadedEmbeddedCheckpoint is not { } opened||
            opened.Present!=present||!string.Equals(opened.Raw,raw,StringComparison.Ordinal))
            OpenSaveSession();
        if(save!=null)
        {
            lifecyclePending=true;
            Monitor.Log($"QuickSave Host load completed at Core revision {save.CoreRevision}.",LogLevel.Info);
        }
    }

    private void OnSaving(object? sender,SavingEventArgs e)
    {
        if(!SmapiShopSeedGestureHook.TryFinalizeForSave())
        {
            save?.BlockTransactions();
            Monitor.Log("Shop seed cursor could not be finalized before save; host writes suspended.",LogLevel.Error);
        }
        if(quickSaveLifecycle==null)StageSave();
    }

    private void StageSave()
    {
        try
        {
            bool unresolvedRemote=false;
            if(Context.ScreenId==0&&Context.IsMainPlayer)
            {
                // InventoryChanged may be coalesced or a quick save may precede it.
                long registerStarted=PerformanceDiagnostics.Start();
                if(Game1.player!=null)TryRegisterFounders(Game1.player,includeWorld:true,atSaveBoundary:true);
                PerformanceDiagnostics.Stop("host.save.founders.ms",registerStarted);
                startup?.NotifySaveSessionChanged(HostSaveSessionState.Saving);
                if(Context.IsMultiplayer)
                {
                    // SMAPI 的 Saving 事件没有取消原版保存的接口，抛异常只会被记录并继续保存。
                    // 先无条件挂起网络并保留已收到证据，再决定是否冻结 Host 写入。
                    network?.SetSaving(true);
                    unresolvedRemote=network?.HasUnresolvedRemoteTransaction==true;
                    if(unresolvedRemote)
                    {
                        // 在途/待确认/已隔离远端事务尚无持久化证明；不能取消保存时维持 fail-closed，
                        // 冻结当前存档会话直到重新加载，不暂存新检查点，也不宣称保存已被阻止。
                        Monitor.Log("Save started with unresolved remote transaction. SMAPI Saving cannot cancel the vanilla save; host writes frozen until reload.",LogLevel.Error);
                        saveLifecycle?.FreezeForUnresolvedRemoteSave();
                        startup?.NotifySaveSessionChanged(HostSaveSessionState.Frozen);
                    }
                }
            }
            if(!Context.IsMainPlayer||saveLifecycle==null)return;
            pendingJournalConfirmation=null;
            if(unresolvedRemote)return;
            var savingPlayer=Game1.player??throw new InvalidOperationException("Missing player for genetics checkpoint staging.");
            bool allowConfirmation=save?.CanBeginTransaction==true;
            bool hasOrdinaryHarvestOutputs=false;
            long saveStarted=PerformanceDiagnostics.Start();
            saveLifecycle.RunSave(()=>
            {
                // 游标不是可依赖的持久容器。正常菜单关闭前应归还物品；
                // 强制保存时尽可能归入真实空槽，否则拒绝暂存不完整的 Core 检查点。
                if(SmapiBatchHook.IsManaged(savingPlayer.CursorSlotItem)&&
                    !SmapiBatchHook.TryReturnCursor(savingPlayer))
                    throw new InvalidOperationException("Return the genetic cursor item to a backpack slot before saving.");
                // 主/迷你出货箱中的受管材料随游戏存档持久化，仍由夜间结算处理，不得阻止快速保存。
                // 这里只拒绝无法随存档保留的游标和已关闭商店的临时回购库存。
                if(!SmapiConsumptionHook.RetireClosedBuybacks()||SmapiConsumptionHook.BuybackStocks().Any())
                    throw new InvalidOperationException("Unsettled temporary shop stock cannot be saved.");
            },checkpoint=>
            {
                if(!ReferenceEquals(savingPlayer,Game1.player))
                    throw new InvalidOperationException("Player changed during genetics checkpoint staging.");
                // 游戏保存前先保留可信的 Core-only 后继指纹；失败冻结存档写入而不伪造已持久化证据。
                long boundaryStarted=PerformanceDiagnostics.Start();
                if(recoveryJournal!=null&&recoveryJournal.IntentCount>0)
                {
                    if(recoveryJournal.TryGetCheckpointBoundary(checkpoint,out _,out var ordinaryAtBoundary))
                        hasOrdinaryHarvestOutputs=ordinaryAtBoundary;
                    else if(!recoveryJournal.TryRecordCoreOnlyAdvance(checkpoint))
                        throw new InvalidOperationException("Unproven Core-only checkpoint advance.");
                }
                PerformanceDiagnostics.Stop("host.save.boundary.ms",boundaryStarted);
                long omissionsStarted=PerformanceDiagnostics.Start();
                var omissions=CaptureGroundSaveOmissions(checkpoint);
                PerformanceDiagnostics.Stop("host.save.omissions.ms",omissionsStarted);
                string? omissionRaw=omissions?.Encode();
                // 同一玩家主存档同时序列化检查点和本次省略证明；没有掉落时清除上一份证明。
                if(omissionRaw==null)savingPlayer.modData.Remove(GroundSaveOmissionsKey);
                else savingPlayer.modData[GroundSaveOmissionsKey]=omissionRaw;
                if((savingPlayer.modData.TryGetValue(GroundSaveOmissionsKey,out var writtenOmissions)
                    ?writtenOmissions:null)!=omissionRaw)
                    throw new InvalidOperationException("Ground omission staging failed.");
                string? saveFolder=Constants.SaveFolderName;
                if(string.IsNullOrWhiteSpace(saveFolder))
                    throw new InvalidOperationException("Missing save identity for checkpoint staging.");
                long checkpointStageStarted=PerformanceDiagnostics.Start();
                HostCheckpointStorage.Stage(saveFolder,checkpoint,
                    value=>savingPlayer.modData[EmbeddedCheckpointKey]=value,
                    ()=>savingPlayer.modData.TryGetValue(EmbeddedCheckpointKey,out var staged)?staged:null);
                PerformanceDiagnostics.Stop("host.save.checkpoint_stage.ms",checkpointStageStarted);
                // 保存前只读预检：仍保留日志。只有全部实体证据通过才暂存本次唯一标记。
                long confirmationStarted=PerformanceDiagnostics.Start();
                if(allowConfirmation&&recoveryJournal?.IntentCount>0)
                {
                    if(!hasOrdinaryHarvestOutputs)
                    {
                        // 当前日志不含普通收获产物证据，无需在游戏写盘前执行完整确认预检。
                        // QuickSave 由加载真实检查点的确认路径核验；普通保存只写入本次唯一标记，
                        // 由 OnSaved 读取真实主存档并统一确认和清理日志。
                        if(quickSaveLifecycle==null)
                        {
                            string confirmation=Guid.NewGuid().ToString("N");
                            savingPlayer.modData[SaveConfirmationKey]=confirmation;
                            if(savingPlayer.modData.TryGetValue(SaveConfirmationKey,out var written)&&written==confirmation)
                                pendingJournalConfirmation=(checkpoint,confirmation,omissionRaw);
                        }
                    }
                    else
                    {
                        try
                        {
                            if(TryConfirmLiveJournal(checkpoint,clearJournal:false,omissions:omissions))
                            {
                                string confirmation=Guid.NewGuid().ToString("N");
                                if(!recoveryJournal.TryStageOrdinarySaveConfirmation(checkpoint,confirmation))
                                    throw new InvalidOperationException("Ordinary harvest save confirmation staging failed.");
                                savingPlayer.modData[SaveConfirmationKey]=confirmation;
                                if(savingPlayer.modData.TryGetValue(SaveConfirmationKey,out var written)&&written==confirmation)
                                    pendingJournalConfirmation=(checkpoint,confirmation,omissionRaw);
                            }
                        }
                        catch(Exception ex)
                        {
                            Monitor.Log($"Genetics save confirmation precheck unavailable; recovery journal retained: {ex.Message}",LogLevel.Warn);
                        }
                    }
                }
                PerformanceDiagnostics.Stop("host.save.confirmation.ms",confirmationStarted);
            });
            PerformanceDiagnostics.Stop("host.save.run.ms",saveStarted);
            // The game has not serialized yet. Persist recovery evidence once at
            // this boundary, after any checkpoint/ordinary-output confirmation staging.
            long flushStarted=PerformanceDiagnostics.Start();
            recoveryJournal?.FlushSessionEvidence();
            PerformanceDiagnostics.Stop("host.save.flush.ms",flushStarted);
        }
        catch(Exception ex)
        {
            pendingJournalConfirmation=null;
            // SMAPI cannot cancel the vanilla save. Preserve any completed or
            // uncertain session evidence even when checkpoint staging fails.
            try{recoveryJournal?.FlushSessionEvidence();}
            catch(Exception flushError)
            {Monitor.Log($"Genetics recovery evidence publication failed: {flushError}",LogLevel.Error);}
            saveLifecycle?.OnSaveFailed();
            startup?.NotifySaveSessionChanged(save?.SessionReadable==true
                ?HostSaveSessionState.Available:HostSaveSessionState.Frozen);
            Monitor.Log($"Genetics checkpoint staging failed; transaction writes disabled: {ex}",LogLevel.Error);
            throw;
        }
    }

    /// <summary>配对保存结束后读取真实主存档，并重新核对实体证据，才可清理已提交日志。</summary>
    private void OnSaved(object? sender,SavedEventArgs e)
    {
        if(quickSaveLifecycle==null)FinishSave(confirmVanillaFile:true);
    }

    private void FinishSave(bool confirmVanillaFile)
    {
        if(Context.ScreenId==0&&Context.IsMainPlayer&&Context.IsMultiplayer)network?.SetSaving(false);
        if(!Context.IsMainPlayer)return;
        saveLifecycle?.OnSaved();
        if(Context.ScreenId==0&&Context.IsMainPlayer)
            startup?.NotifySaveSessionChanged(save?.SessionReadable==true
                ?HostSaveSessionState.Available:HostSaveSessionState.Frozen);
        var pending=pendingJournalConfirmation;
        pendingJournalConfirmation=null;
        // QuickSave can target a custom file name; its SavedEvent does not prove the vanilla file.
        // Retain the journal for the existing loaded-checkpoint confirmation path.
        if(!confirmVanillaFile||pending==null||save?.CanBeginTransaction!=true||recoveryJournal==null)return;
        try
        {
            // Saved 本身及内存 modData 均不视为持久化证明。实际文件须包括本次唯一标记，
            // 排除前一次恰好含相同 Core 检查点的旧文件。
            string? folder=Constants.CurrentSavePath;
            string? saveId=Constants.SaveFolderName;
            if(string.IsNullOrWhiteSpace(folder)||string.IsNullOrWhiteSpace(saveId)||
                save.Capture()!=pending.Value.Checkpoint)return;
            using var stream=File.Open(Path.Combine(folder,saveId),FileMode.Open,FileAccess.Read,FileShare.Read);
            var currentProof=CaptureGroundSaveOmissions(pending.Value.Checkpoint,pending.Value.Omissions);
            if((currentProof?.Encode())!=pending.Value.Omissions||
                !HostCheckpointStorage.MatchesSavedCheckpoint(stream,EmbeddedCheckpointKey,pending.Value.Checkpoint,
                SaveConfirmationKey,pending.Value.Confirmation,
                GroundSaveOmissionsKey,pending.Value.Omissions)||
                !TryConfirmLiveJournal(pending.Value.Checkpoint,clearJournal:true,
                    confirmation:pending.Value.Confirmation,
                    omissions:currentProof))
            {
                Monitor.Log("Genetics save confirmation incomplete; recovery journal retained.",LogLevel.Warn);
                return;
            }
            try
            {
                recoveryJournal.FlushSessionEvidence();
                if(!Context.IsMultiplayer&&recoveryJournal.IntentCount==0)
                    recoveryJournal.EnableSessionBuffering();
            }
            catch
            {
                save?.BlockTransactions();
                throw;
            }
            Monitor.Log("Committed genetics journal confirmed after saving.",LogLevel.Trace);
        }
        catch(Exception ex)
        {
            Monitor.Log($"Genetics save confirmation unavailable; recovery evidence retained where possible: {ex.Message}",LogLevel.Warn);
        }
    }

    /// <summary>从同一 Core 检查点及完整实时观察取得普通地面省略材料；不修改实际物品。</summary>
    private HostGroundSaveOmissions? CaptureGroundSaveOmissions(string checkpoint,string? stagedProof=null)
    {
        // 未涉及地面遗传物品的正常存档不新增完整库存扫描或检查点恢复开销。
        if(!SmapiGroundInventoryScanner.HasBoundGroundItems(Game1.player))return null;
        if(core==null||Game1.player==null||
            !TransactionCheckpointCodec.TryDecode(checkpoint,out var decoded)||decoded==null||
            decoded.State.SaveId!=Constants.SaveFolderName||
            !core.TryRestoreSave(decoded.State.SaveId,decoded.State,out var state)||state==null)
            throw new InvalidDataException("Ground omission checkpoint unavailable.");
        var scan=SmapiJointInventoryScanner.Scan(Game1.player,decoded.State.SaveId,0,core.Bindings,
            state.Lifecycle.Find,out _,null,state.Lifecycle.FindCarrier,core.InheritanceDefinitions);
        if(scan.Snapshot==null||scan.Issues.Count!=0)
            throw new InvalidDataException("Ground omission inventory unavailable.");
        if(!HostGroundSlotAddress.ContainsTransientSlots(scan.Snapshot))return null;
        var time=new GeneticTime("stardew:"+decoded.State.SaveId,
            checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay));
        var proof=stagedProof==null
            ?HostGroundSaveOmissions.Create(decoded.State.SaveId,checkpoint,state,time,scan.Snapshot)
            :HostGroundSaveOmissions.Decode(stagedProof,checkpoint,state);
        if(!proof.MatchesInventory(scan.Snapshot,loaded:false)||
            !SmapiGroundInventoryScanner.CanOmitFromSave(Game1.player,proof))
            throw new InvalidDataException("Ground material is not a confirmed ordinary transient item.");
        return proof;
    }

    private bool TryConfirmLiveJournal(string checkpoint,bool clearJournal,string? confirmation=null,
        HostGroundSaveOmissions? omissions=null)
    {
        if(core==null||recoveryJournal==null||Game1.player==null||
            !TransactionCheckpointCodec.TryDecode(checkpoint,out var decoded)||decoded==null||
            decoded.State.SaveId!=Constants.SaveFolderName||
            !core.TryRestoreSave(decoded.State.SaveId,decoded.State,out var state)||state==null)return false;
        var scan=SmapiJointInventoryScanner.Scan(Game1.player,decoded.State.SaveId,0,core.Bindings,
            state.Lifecycle.Find,out _,RecoveryBankSlots(state,decoded.State.SaveId),
            state.Lifecycle.FindCarrier,core.InheritanceDefinitions);
        return scan.Snapshot!=null&&scan.Issues.Count==0&&
            (omissions!=null?omissions.MatchesInventory(scan.Snapshot,loaded:false):
                !HostGroundSlotAddress.ContainsTransientSlots(scan.Snapshot))&&
            SmapiJointCropHistory.TryConfirmCommitted(decoded.State.SaveId,checkpoint,core,core.Bindings,
                recoveryJournal,scan.Snapshot,address=>IsCurrentInventoryAddress(address,scan.Snapshot),clearJournal,
                // 保存前只读预检依赖本会话完整联合事务；清理时必须额外核对真实主存档标记。
                verifyOrdinaryOutputs:()=>!clearJournal||
                    recoveryJournal.MatchesOrdinarySaveConfirmation(checkpoint,confirmation),
                omissions:omissions);
    }

    private void OnReturnedToTitle(object? sender,ReturnedToTitleEventArgs e)
    {
        if(Context.ScreenId!=0)return;
        LogPerformanceDiagnostics("return-to-title",reset:true);
        quickLoadPending=false;
        CloseSave();
    }

    /// <summary>仅在显式开启聚合诊断时，于每日开始/返回标题输出一条累计摘要，默认完全不输出。</summary>
    private void LogPerformanceDiagnostics(string phase,bool reset)
    {
        if(!PerformanceDiagnostics.Enabled)return;
        try{Monitor.Log($"genetics-perf {phase} {PerformanceDiagnostics.Snapshot(reset)}",LogLevel.Info);}
        catch(Exception){}
    }

    private void CloseSave()
    {
        HostDefinitionMigrationGate.Clear();
        network?.Close();
        Helper.Events.GameLoop.UpdateTicked-=OnFounderBootstrapTick;
        SmapiShopSeedGestureHook.Reset();
        SmapiConsumptionHook.ClearBuybackStocks();
        SmapiHarvestSupplementHook.Reset();
        SmapiSpecialOrderRewardHook.ResetState();
        SmapiMailAttachmentHook.ResetState();
        resourceSession?.Close();
        resourceSession=null;
        commission=null;
        save?.SetExternalGate(null);
        save?.Dispose();
        save=null;
        sessionPlayer=null;
        sessionPlayerId=-1;
        sessionSaveId=null;
        sessionLoadedEmbeddedCheckpoint=null;
        lastSinglePlayerRuntime=null;
        saveLifecycle=null;
        quickSaveLifecycle=null;
        pendingJournalConfirmation=null;
        recoveryJournal=null;
        founderBootstrap=null;
        planting=null;
        plantRemoval=null;
        maturity=null;
        harvest=null;
        groundTransactions=null;
        geneBank=null;
        breeding=null;
        founderBootstrapBlocked=false;
        plantingBlocked=false;
        harvestBlocked=false;
        founderBootstrapPending=false;
        deferredFounderRegistration=false;
        deferredWorldBinding=false;
        pendingGuestFounder=null;
        guestFounderWait=0;
        pendingGrowth.Clear();
        pendingMaturity.Clear();
        lifecyclePending=false;
        lastLifecycleDay=null;
        startup?.CloseEvents();
        SmapiMarketPricingHook.Reset();
        marketPriceCache.Reset();
        InvalidateMaterialInspectionCache();
        startup?.NotifySaveSessionChanged(HostSaveSessionState.Unavailable);
    }

    /// <summary>
    /// 读取当前事务修订对应的只读 Core 恢复视图：仅在会话 CoreRevision 变化时读取并恢复一次，
    /// 供每日花色/生长等高频只读 Hook 复用，不修改任何状态或持久化数据。
    /// </summary>
    private bool TryGetCachedCoreState(out CoreSaveState? state)
    {
        state=null;
        if(blocked||core==null||save==null||!save.SessionReadable)return false;
        var snapshot=save.Store.Read();
        state=TransactionStateCache.ReadOnlyState(snapshot,save.Restore);
        return state!=null;
    }

    private void InvalidateMaterialInspectionCache()
    {
        materialInspectionGeneration++;
        cachedMaterialInspectionGeneration=-1;
        cachedMaterialIndex=null;
        cachedMaterialSaveId=null;
        cachedMaterialEligibilityGeneration=-1;
        materialEligibilityCache.Clear();
        cachedGeneBankEligibilityGeneration=-1;
        cachedGeneBankEligibilityState=null;
        cachedGeneBankEligibilityValid=false;
        geneBankLookupCache.Clear();
        geneBankMaterialEligibilityCache.Clear();
    }

    private void PublishCommitted(TransactionReceipt? receipt)
    {
        if(receipt!=null)materialInspectionGeneration++;
        startup?.PublishCommitted(receipt);
    }

    private void PublishCommitted(TransactionResult? result)
    {
        if(result?.Status==TransactionStatus.Committed)materialInspectionGeneration++;
        startup?.PublishCommitted(result);
    }

    private bool TryEnsureMaterialIndex()
    {
        if(cachedMaterialIndex!=null&&cachedMaterialInspectionGeneration==materialInspectionGeneration)
            return !string.IsNullOrWhiteSpace(cachedMaterialSaveId);
        if(save==null)return false;
        var snapshot=save.Store.Read();
        var index=new Dictionary<string,TrackedMaterial>(StringComparer.Ordinal);
        foreach(var material in snapshot.Lifecycle.Materials)
        {
            var id=material.Record.MaterialId;
            if(!string.IsNullOrWhiteSpace(id))index[id]=material;
        }
        cachedMaterialIndex=index;
        cachedMaterialSaveId=snapshot.SaveId;
        cachedMaterialInspectionGeneration=materialInspectionGeneration;
        return !string.IsNullOrWhiteSpace(cachedMaterialSaveId);
    }

    private TrackedMaterial? FindCachedMaterial(string id)=>cachedMaterialIndex?.GetValueOrDefault(id);

    // 唯一遗传售价计算回调：仅由原版最终售价读取层后置补丁、商店受管结算与夜间出货预计算调用。
    private int AdjustGeneticSalePrice(Item item,int vanillaPrice)
    {
        if(blocked||core==null||save==null||!Context.IsWorldReady||Context.ScreenId!=0||
            !Context.IsMainPlayer||!save.SessionReadable||vanillaPrice<=0)return vanillaPrice;
        try
        {
            var effects=marketValueEffectIds;
            if((effects==null||effects.Count==0)&&seedValueResolver==null)return vanillaPrice;
            effects??=new HashSet<string>(StringComparer.Ordinal);
            // 普通物品/无绑定物品先快速返回，避免事务提交后为无关售价查询重建全量材料索引。
            var raw=item.modData.TryGetValue(SmapiMaterialBinding.Key,out var value)?value:null;
            if(raw==null)return vanillaPrice;
            if(!TryEnsureMaterialIndex())return vanillaPrice;
            long seedRevision=0;
            if(seedValueResolver!=null)
            {
                try{seedRevision=seedValueRevisionProvider?.Invoke()??0;}
                catch{seedRevision=-1;}
            }
            var multiplier=marketPriceCache.Resolve(item,raw,item.QualifiedItemId,item.Stack,
                cachedMaterialSaveId!,materialInspectionGeneration,core.EffectiveRuleFingerprint,core.Bindings,
                core.Phenotypes,effects,FindCachedMaterial,seedValueResolver,seedRevision);
            return HostMarketPricing.FinalizePrice(vanillaPrice,multiplier);
        }
        catch
        {
            return vanillaPrice;
        }
    }

    /// <summary>只读检查主玩家本地物品或已加载植株；不修改实体、库存或核心状态。</summary>
    private HostMaterialEntityLookup InspectMaterialEntity(string ownerId,object? entity)
    {
        if(blocked||core==null||save==null||!Context.IsWorldReady||Context.ScreenId!=0)
            return new(HostMaterialLookupStatus.Unavailable);
        if(!Context.IsMainPlayer)return new(HostMaterialLookupStatus.Unauthorized);
        if(!save.SessionReadable)return new(HostMaterialLookupStatus.Unavailable);
        try
        {
            if(!TryEnsureMaterialIndex())
                return new(HostMaterialLookupStatus.Unavailable);
        }
        catch(Exception ex)
        {
            Monitor.Log($"Genetics host material inspection snapshot unavailable: {ex.GetType().Name}",LogLevel.Trace);
            return new(HostMaterialLookupStatus.Unavailable);
        }
        var saveId=cachedMaterialSaveId;
        if(string.IsNullOrWhiteSpace(saveId))return new(HostMaterialLookupStatus.Unavailable);
        if(entity is Crop crop)
        {
            if(crop.Dirt==null||!ReferenceEquals(crop.Dirt.crop,crop)||HostPlantSite.FindLocation(crop.Dirt)==null)
                return new(HostMaterialLookupStatus.Unavailable,EntityKind:HostMaterialEntityKind.Plant);
            var raw=crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var cropValue)?cropValue:null;
            return HostMaterialEntityLookupLogic.ResolvePlant(raw,crop.netSeedIndex.Value,saveId,core.Bindings,
                FindCachedMaterial);
        }
        if(entity is Item item)
        {
            var raw=item.modData.TryGetValue(SmapiMaterialBinding.Key,out var itemValue)?itemValue:null;
            return HostMaterialEntityLookupLogic.ResolveItem(raw,item.QualifiedItemId,item.Stack,saveId,
                core.Bindings,FindCachedMaterial);
        }
        return new(HostMaterialLookupStatus.UnsupportedEntity);
    }

    private static string? ReturnedDonationMaterialId(Item? item)
    {
        if(item==null||!SmapiBatchHook.IsManaged(item)||item.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key))
            return null;
        if(!item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
            !MaterialBindingCodec.TryDecode(raw,out var binding)||binding==null||
            string.IsNullOrWhiteSpace(binding.MaterialId))return null;
        return binding.MaterialId;
    }

    /// <summary>
    /// Alpha R6-R1：失物招领取回受管遗传材料前的只读身份/数量/唯一性复核。
    /// 仅允许核心记录仍为活跃个体、数量与绑定完全一致、且当前背包/容器/持有槽/归还清单中不存在同材料副本的零价取出；
    /// 保持原版 getOne 复制与归还列表移除流程，不绕过既有 Host 安全门禁与恢复日志。
    /// </summary>
    private bool ValidateReturnedDonationWithdrawal(Item item)
    {
        if(blocked||core==null||save==null||!save.SessionUsable||!Context.IsWorldReady||
            !Context.IsMainPlayer||Context.IsMultiplayer||Game1.player==null||
            !ReferenceEquals(Game1.player,sessionPlayer)||Game1.player.UniqueMultiplayerID!=sessionPlayerId||
            string.IsNullOrWhiteSpace(sessionSaveId)||
            !string.Equals(Constants.SaveFolderName,sessionSaveId,StringComparison.Ordinal))
            return false;
        try
        {
            var team=Game1.player.team;
            if(team?.returnedDonations==null||!SmapiBatchHook.IsManaged(item)||
                item.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key)||item.Stack<=0||
                !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
                !MaterialBindingCodec.TryDecode(raw,out var binding)||binding==null||
                string.IsNullOrWhiteSpace(binding.MaterialId))return false;
            bool listed=false;
            int returnedCopies=0;
            foreach(var entry in team.returnedDonations)
            {
                if(entry==null||!SmapiBatchHook.IsManaged(entry))continue;
                if(ReferenceEquals(entry,item))listed=true;
                string? entryId=ReturnedDonationMaterialId(entry);
                if(string.Equals(entryId,binding.MaterialId,StringComparison.Ordinal))returnedCopies++;
            }
            if(!listed||returnedCopies!=1)return false;
            var snapshot=save.Store.Read();
            if(string.IsNullOrWhiteSpace(snapshot.SaveId)||
                !string.Equals(binding.SaveId,snapshot.SaveId,StringComparison.Ordinal))return false;
            if(!core.TryRestoreSave(snapshot.SaveId,snapshot,out var state)||state==null)return false;
            var material=state.Lifecycle.Find(binding.MaterialId);
            if(material==null||material.State!="core.active"||material.Quantity!=item.Stack||
                material.Record.MaterialId!=binding.MaterialId||
                material.Record.Material.Kind!=GeneticMaterialKind.Individual)return false;
            var lookup=HostMaterialEntityLookupLogic.ResolveItem(raw,item.QualifiedItemId,item.Stack,
                snapshot.SaveId,core.Bindings,state.Lifecycle.Find);
            if(!lookup.Resolved)return false;
            if(Game1.activeClickableMenu is ShopMenu activeShop&&activeShop.heldItem is Item heldCopy&&
                (ReferenceEquals(heldCopy,item)||
                 string.Equals(ReturnedDonationMaterialId(heldCopy),binding.MaterialId,StringComparison.Ordinal)))
                return false;
            var scan=SmapiJointInventoryScanner.Scan(Game1.player,snapshot.SaveId,0,core.Bindings,
                state.Lifecycle.Find,out _,null,state.Lifecycle.FindCarrier,core.InheritanceDefinitions);
            if(scan.Snapshot==null||scan.Issues.Count!=0)return false;
            return !scan.Snapshot.Slots.Any(slot=>
                string.Equals(slot.MaterialId,binding.MaterialId,StringComparison.Ordinal));
        }
        catch(Exception ex)
        {
            Monitor.Log($"Returned donation withdrawal validation failed closed: {ex.GetType().Name}.",LogLevel.Warn);
            return false;
        }
    }

    private static HostMaterialEligibility FailMaterialEligibility(HostMaterialLookupStatus status,string reason)=>
        HostMaterialEligibilityLogic.Fail(new HostMaterialEntityLookup(status),false,reason);

    private HostMaterialEligibilityEnvironment CreateEligibilityEnvironment(CoreSaveState state)
    {
        var catalog=frozenCatalog??=core!.Query.GetCatalog();
        return new HostMaterialEligibilityEnvironment(catalog,core!.Query,BreedingMappings(),
            id=>state.Lifecycle.History(id),id=>state.Lifecycle.FindBatchOrigin(id),id=>save!.Store.Find(id));
    }

    /// <summary>只读评估主玩家本地实体材料资格；复用实体解析、缓存快照与既有权威规则，不写入任何状态或授权。</summary>
    private HostMaterialEligibility QueryMaterialEligibility(string ownerId,object? entity,HostMaterialUse use)
    {
        if(blocked||core==null||save==null||!Context.IsWorldReady||Context.ScreenId!=0)
            return FailMaterialEligibility(HostMaterialLookupStatus.Unavailable,
                HostMaterialEligibilityLogic.ReasonUnavailable);
        if(!Context.IsMainPlayer)
            return FailMaterialEligibility(HostMaterialLookupStatus.Unauthorized,
                HostMaterialEligibilityLogic.ReasonUnauthorized);
        if(!save.SessionReadable)
            return FailMaterialEligibility(HostMaterialLookupStatus.Unavailable,
                HostMaterialEligibilityLogic.ReasonUnavailable);
        if(!Enum.IsDefined(typeof(HostMaterialUse),use))
            return FailMaterialEligibility(HostMaterialLookupStatus.Unavailable,
                HostMaterialEligibilityLogic.ReasonInvalidRequest);
        try
        {
            if(!TryGetCachedCoreState(out var state)||state==null)
                return FailMaterialEligibility(HostMaterialLookupStatus.Unavailable,
                    HostMaterialEligibilityLogic.ReasonUnavailable);
            string saveId=state.SaveId;
            if(string.IsNullOrWhiteSpace(saveId))
                return FailMaterialEligibility(HostMaterialLookupStatus.Unavailable,
                    HostMaterialEligibilityLogic.ReasonUnavailable);
            HostMaterialEntityLookup lookup;
            string? qualifiedItemId=null;
            string? cacheKey=null;
            if(entity is Crop crop)
            {
                if(crop.Dirt==null||!ReferenceEquals(crop.Dirt.crop,crop)||HostPlantSite.FindLocation(crop.Dirt)==null)
                    return FailMaterialEligibility(HostMaterialLookupStatus.Unavailable,
                        HostMaterialEligibilityLogic.ReasonUnavailable);
                var raw=crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var cropValue)?cropValue:null;
                lookup=HostMaterialEntityLookupLogic.ResolvePlant(raw,crop.netSeedIndex.Value,saveId,core.Bindings,
                    state.Lifecycle.Find);
            }
            else if(entity is Item item)
            {
                qualifiedItemId=item.QualifiedItemId;
                var raw=item.modData.TryGetValue(SmapiMaterialBinding.Key,out var itemValue)?itemValue:null;
                if(cachedMaterialEligibilityGeneration!=materialInspectionGeneration)
                {
                    cachedMaterialEligibilityGeneration=materialInspectionGeneration;
                    materialEligibilityCache.Clear();
                }
                cacheKey=string.Concat(((int)use).ToString(System.Globalization.CultureInfo.InvariantCulture),"|",
                    qualifiedItemId,"|",item.Stack.ToString(System.Globalization.CultureInfo.InvariantCulture),"|",
                    raw??string.Empty);
                if(materialEligibilityCache.TryGetValue((use,cacheKey),out var cached))return cached;
                lookup=HostMaterialEntityLookupLogic.ResolveItem(raw,qualifiedItemId,item.Stack,saveId,
                    core.Bindings,state.Lifecycle.Find);
            }
            else
            {
                return FailMaterialEligibility(HostMaterialLookupStatus.UnsupportedEntity,
                    HostMaterialEligibilityLogic.ReasonUnsupportedEntity);
            }
            var result=HostMaterialEligibilityLogic.Evaluate(use,qualifiedItemId,lookup,
                CreateEligibilityEnvironment(state));
            if(cacheKey!=null)materialEligibilityCache[(use,cacheKey)]=result;
            return result;
        }
        catch(Exception ex)
        {
            Monitor.Log($"Genetics host material eligibility query unavailable: {ex.GetType().Name}",LogLevel.Trace);
            return FailMaterialEligibility(HostMaterialLookupStatus.Unavailable,
                HostMaterialEligibilityLogic.ReasonUnavailable);
        }
    }

    private bool TryEnsureGeneBankEligibilityState(CoreSaveState state)
    {
        if(cachedGeneBankEligibilityGeneration==materialInspectionGeneration)
            return cachedGeneBankEligibilityValid;
        cachedGeneBankEligibilityGeneration=materialInspectionGeneration;
        cachedGeneBankEligibilityState=null;
        cachedGeneBankEligibilityValid=false;
        geneBankLookupCache.Clear();
        geneBankMaterialEligibilityCache.Clear();
        if(core==null)return false;
        if(!HostGeneBankStateCodec.TryReadExtension(state,out var bank,out _,out _)||bank==null)
            return false;
        if(!HostGeneBankInvariant.Validate(bank,state,core.Bindings,out _,core.InheritanceDefinitions))
            return false;
        cachedGeneBankEligibilityState=bank;
        cachedGeneBankEligibilityValid=true;
        return true;
    }

    /// <summary>只读评估当前存档种质库记录的材料资格；按提交代次缓存只读结果，不暴露事务日志或写入能力。</summary>
    private HostMaterialEligibility QueryGeneBankMaterialEligibility(string ownerId,string recordId,HostMaterialUse use)
    {
        if(blocked||core==null||save==null||!Context.IsWorldReady||Context.ScreenId!=0)
            return FailMaterialEligibility(HostMaterialLookupStatus.Unavailable,
                HostMaterialEligibilityLogic.ReasonUnavailable);
        if(!Context.IsMainPlayer)
            return FailMaterialEligibility(HostMaterialLookupStatus.Unauthorized,
                HostMaterialEligibilityLogic.ReasonUnauthorized);
        if(!save.SessionReadable)
            return FailMaterialEligibility(HostMaterialLookupStatus.Unavailable,
                HostMaterialEligibilityLogic.ReasonUnavailable);
        if(!Enum.IsDefined(typeof(HostMaterialUse),use)||!HostGeneBank.ValidIdentifier(recordId))
            return FailMaterialEligibility(HostMaterialLookupStatus.Unavailable,
                HostMaterialEligibilityLogic.ReasonInvalidRequest);
        try
        {
            if(!TryGetCachedCoreState(out var state)||state==null)
                return FailMaterialEligibility(HostMaterialLookupStatus.Unavailable,
                    HostMaterialEligibilityLogic.ReasonUnavailable);
            string saveId=state.SaveId;
            if(string.IsNullOrWhiteSpace(saveId)||!TryEnsureGeneBankEligibilityState(state))
                return FailMaterialEligibility(HostMaterialLookupStatus.Unavailable,
                    HostMaterialEligibilityLogic.ReasonUnavailable);
            var record=cachedGeneBankEligibilityState!.Find(recordId);
            if(record==null)
                return FailMaterialEligibility(HostMaterialLookupStatus.Unavailable,"host.bank.record_missing");
            if(record.Carrier)
                return FailMaterialEligibility(HostMaterialLookupStatus.UnsupportedEntity,
                    HostMaterialEligibilityLogic.ReasonUnsupportedEntity);
            if(geneBankMaterialEligibilityCache.TryGetValue((use,recordId),out var cached))return cached;
            if(!geneBankLookupCache.TryGetValue(recordId,out var lookup))
            {
                string binding=MaterialBindingCodec.Encode(new MaterialBinding(1,saveId,record.MaterialId));
                lookup=HostMaterialEntityLookupLogic.ResolveItem(binding,record.Template.QualifiedItemId,record.Quantity,
                    saveId,core.Bindings,state.Lifecycle.Find);
                geneBankLookupCache[recordId]=lookup;
            }
            var result=HostMaterialEligibilityLogic.Evaluate(use,lookup.ObjectId,lookup,
                CreateEligibilityEnvironment(state));
            geneBankMaterialEligibilityCache[(use,recordId)]=result;
            return result;
        }
        catch(Exception ex)
        {
            Monitor.Log($"Genetics host gene bank eligibility query unavailable: {ex.GetType().Name}",LogLevel.Trace);
            return FailMaterialEligibility(HostMaterialLookupStatus.Unavailable,
                HostMaterialEligibilityLogic.ReasonUnavailable);
        }
    }

    /// <summary>将加载的 Core 检查点中的权威种质库与育种虚拟槽投影为联合库存只读槽；损坏时拒绝恢复。</summary>
    private IReadOnlyList<ObservedInventorySlot> RecoveryBankSlots(CoreSaveState state,string saveId)
    {
        if(core==null)throw new InvalidDataException("Virtual inventory recovery requires frozen core bindings.");
        if(!HostGeneBankStateCodec.TryReadExtension(state,out var bank,out _,out var error)||bank==null)
            throw new InvalidDataException($"Gene bank recovery state unavailable: {error}");
        if(!HostGeneBankInvariant.Validate(bank,state,core.Bindings,out error,core.InheritanceDefinitions))
            throw new InvalidDataException($"Gene bank recovery invariant failed: {error}");
        var mappings=BreedingMappings();
        if(!HostBreedingStateCodec.TryReadExtension(state,out var breedingState,out _,out error)||
            breedingState==null)
            throw new InvalidDataException($"Breeding recovery state unavailable: {error}");
        if(!HostBreedingInvariant.Validate(breedingState,state,mappings,out error))
            throw new InvalidDataException($"Breeding recovery invariant failed: {error}");
        var slots=new List<ObservedInventorySlot>();
        slots.AddRange(HostGeneBankObservation.Build(saveId,bank,core.Bindings,state.Lifecycle.Find));
        slots.AddRange(HostBreedingObservation.Build(saveId,breedingState,mappings,core.Bindings));
        return slots.AsReadOnly();
    }

    private HostBreedingBindingIndex BreedingMappings()
    {
        if(core==null)throw new InvalidOperationException("Host core unavailable.");
        return breedingMappings??=new HostBreedingBindingIndex(core.Bindings,
            core.Query.GetCatalog().Bindings,core.ReproductionRules.Export());
    }

    /// <summary>通过 Host 正式受限育种接口执行操作；事务不确定时冻结写入。</summary>
    /// <summary>通过 Host 正式工程接口执行权威预览；不产生任何写入或持久化副作用</summary>
    private HostEngineeringPreviewResult SubmitEngineeringPreview(HostEngineeringRequest? request)
    {
        if(blocked||core==null||save==null||engineering==null||!Context.IsWorldReady)
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable,
                "host.save.unavailable");
        if(!Context.IsMainPlayer)
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unauthorized,
                "host.main_player_required");
        if(!save.SessionReadable)
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable,
                "host.transaction_gate_closed");
        return engineering.Preview(request);
    }

    /// <summary>通过 Host 正式工程接口即时执行提取/编辑；事务不确定时冻结写入</summary>
    private HostEngineeringOperationResult SubmitEngineeringOperation(HostEngineeringRequest? request)
    {
        if(blocked||core==null||save==null||engineering==null||!Context.IsWorldReady)
            return new HostEngineeringOperationResult(HostOperationStatus.Unavailable,"host.save.unavailable");
        if(!Context.IsMainPlayer)
            return new HostEngineeringOperationResult(HostOperationStatus.Unauthorized,"host.main_player_required");
        if(!save.CanBeginTransaction)
            return new HostEngineeringOperationResult(HostOperationStatus.Unavailable,"host.transaction_gate_closed");
        try
        {
            var result=engineering.Execute(request);
            if(result.Status==HostOperationStatus.RecoveryRequired)
            {
                save.BlockTransactions();
                Monitor.Log($"Engineering operation requires recovery: {result.ErrorCode}.",LogLevel.Error);
            }
            return result;
        }
        catch(Exception ex)
        {
            save.BlockTransactions();
            Monitor.Log($"Engineering operation failed; Host writes suspended for recovery: {ex}",LogLevel.Error);
            return new HostEngineeringOperationResult(HostOperationStatus.RecoveryRequired,
                "host.operation.failed");
        }
    }

    private HostBreedingOperationResult SubmitBreedingOperation(HostBreedingRequest? request)
    {
        if(blocked||core==null||save==null||breeding==null||!Context.IsWorldReady)
            return new(HostOperationStatus.Unavailable,"host.save.unavailable");
        if(!Context.IsMainPlayer)
            return new(HostOperationStatus.Unauthorized,"host.main_player_required");
        if(!save.CanBeginTransaction)
            return new(HostOperationStatus.Unavailable,"host.transaction_gate_closed");
        try
        {
            var result=breeding.Submit(request);
            if(result.Status==HostOperationStatus.RecoveryRequired)
            {
                save.BlockTransactions();
                Monitor.Log($"Breeding operation requires recovery: {result.ErrorCode}.",LogLevel.Error);
            }
            return result;
        }
        catch(Exception ex)
        {
            save.BlockTransactions();
            Monitor.Log($"Breeding operation failed; Host writes suspended for recovery: {ex}",LogLevel.Error);
            return new(HostOperationStatus.RecoveryRequired,"host.operation.failed");
        }
    }

    /// <summary>通过 Host 正式受限种质库接口执行操作；事务不确定时冻结写入。</summary>
    private HostGeneBankOperationResult SubmitGeneBankOperation(HostGeneBankRequest? request)
    {
        if(blocked||core==null||save==null||geneBank==null||!Context.IsWorldReady)
            return new(HostOperationStatus.Unavailable,"host.save.unavailable");
        if(!Context.IsMainPlayer)
            return new(HostOperationStatus.Unauthorized,"host.main_player_required");
        if(!save.CanBeginTransaction)
            return new(HostOperationStatus.Unavailable,"host.transaction_gate_closed");
        try
        {
            var result=geneBank.Submit(request);
            if(result.Status==HostOperationStatus.RecoveryRequired)
            {
                save.BlockTransactions();
                Monitor.Log($"Gene bank operation requires recovery: {result.ErrorCode}.",LogLevel.Error);
            }
            return result;
        }
        catch(Exception ex)
        {
            save.BlockTransactions();
            Monitor.Log($"Gene bank operation failed; Host writes suspended for recovery: {ex}",LogLevel.Error);
            return new(HostOperationStatus.RecoveryRequired,"host.operation.failed");
        }
    }

    /// <summary>通过 Host 正式操作入口执行已支持的遗传操作；失败返回稳定状态与错误代码。</summary>
    private HostOperationResult SubmitHostOperation(HostOperationRequest request)
    {
        if(blocked||core==null||save==null||!Context.IsWorldReady)
            return new(HostOperationStatus.Unavailable,"host.save.unavailable");
        if(!Context.IsMainPlayer)
            return new(HostOperationStatus.Unauthorized,"host.main_player_required");
        if(!save.CanBeginTransaction)
            return new(HostOperationStatus.Unavailable,"host.transaction_gate_closed");
        if(request==null||string.IsNullOrWhiteSpace(request.RequestId))
            return new(HostOperationStatus.InvalidRequest,"host.request.invalid");
        if(request.Kind!=HostOperationKind.RegisterInventoryFounder&&
            (request.FounderPopulation!=null||request.FounderSourceType!=null||request.FounderSourceId!=null))
            return new(HostOperationStatus.InvalidRequest,"host.request.invalid");
        HostOperationResult result;
        try
        {
            switch(request.Kind)
            {
                case HostOperationKind.RegisterInventoryFounder:
                    bool sourceValid=HostFounderSourceIdentifier.TryNormalizeOptional(
                        request.FounderSourceType,request.FounderSourceId,out var sourceType,out var sourceId);
                    if(request.TargetSlot!=-1||request.Quantity!=1||
                        request.SourceSlot<0||request.SourceSlot>=Game1.player.Items.Count||
                        (request.FounderPopulation!=null&&string.IsNullOrWhiteSpace(request.FounderPopulation))||
                        !sourceValid)
                    {
                        result=new(HostOperationStatus.InvalidRequest,"host.founder.invalid_request");
                        break;
                    }
                    if(founderBootstrapBlocked||founderBootstrap==null)
                    {
                        result=new(HostOperationStatus.Unavailable,"host.founder.unavailable");
                        break;
                    }
                    if(SmapiBatchHook.IsManaged(Game1.player.Items[request.SourceSlot]))
                    {
                        result=new(HostOperationStatus.Reused,"host.founder.already_bound");
                        break;
                    }
                    var report=founderBootstrap.RegisterMappedPlayerItems(Game1.player,
                        allowMappedHarvest:false,onlyIndex:request.SourceSlot,
                        populationName:request.FounderPopulation,sourceType:sourceType,sourceId:sourceId);
                    if(report.LastStatus==JointCommitStatus.RecoveryRequired)
                    {
                        founderBootstrapBlocked=true;
                        save.BlockTransactions();
                        result=new(HostOperationStatus.RecoveryRequired,"host.transaction.recovery_required");
                    }
                    else if(report.Issues.Count>0)
                        result=new(HostOperationStatus.Rejected,report.Issues[0].Code);
                    else if(report.Registered>0&&report.LastStatus==JointCommitStatus.Committed)
                        result=new(HostOperationStatus.Completed);
                    else
                        result=new(HostOperationStatus.Rejected,"host.founder.not_eligible");
                    break;
                case HostOperationKind.SplitInventoryMaterial:
                case HostOperationKind.MergeInventoryMaterial:
                    if(groundTransactions==null||hostSecret==null)
                    {
                        result=new(HostOperationStatus.Unavailable,"host.inventory.unavailable");
                        break;
                    }
                    if(request.Quantity<=0||request.SourceSlot<0||request.TargetSlot<0||
                        request.SourceSlot==request.TargetSlot||
                        request.SourceSlot>=Game1.player.Items.Count||
                        request.TargetSlot>=Game1.player.Items.Count)
                    {
                        result=new(HostOperationStatus.InvalidRequest,"host.inventory.invalid_request");
                        break;
                    }
                    var status=groundTransactions.ExecuteBatch(Game1.player,request.SourceSlot,
                        request.TargetSlot,request.Quantity,
                        request.Kind==HostOperationKind.SplitInventoryMaterial,
                        MergePolicy.SameGenotype,hostSecret);
                    if(status==JointCommitStatus.RecoveryRequired)save.BlockTransactions();
                    result=status switch {
                        JointCommitStatus.Committed=>new(HostOperationStatus.Completed),
                        JointCommitStatus.RecoveryRequired=>new(HostOperationStatus.RecoveryRequired,
                            "host.transaction.recovery_required"),
                        _=>new(HostOperationStatus.Rejected,"host.batch.rejected")
                    };
                    break;
                default:
                    result=new(HostOperationStatus.Unsupported,"host.operation.unsupported");
                    break;
            }
        }
        catch(Exception ex)
        {
            save.BlockTransactions();
            Monitor.Log($"Host API operation failed; writes suspended for recovery: {ex}",LogLevel.Error);
            result=new(HostOperationStatus.RecoveryRequired,"host.operation.failed");
        }
        return result;
    }
}
