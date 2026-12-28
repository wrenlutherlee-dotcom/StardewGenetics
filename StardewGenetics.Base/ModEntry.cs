using StardewGenetics.Core.Api;
using StardewGenetics.Core.Content;
using StardewGenetics.Host;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;

namespace StardewGenetics.Base;

/// <summary>官方玩法层独立 SMAPI 模组入口：提供官方声明式遗传内容并接入 Host 启动注册生命周期。</summary>
public sealed class ModEntry : Mod
{
    private IGeneticsHostApi? hostApi;
    private IGeneticsHostEntityInspection? entityInspection;
    private IGeneticsHostMaterialEligibility? materialEligibilityApi;
    private IGeneticsHostGeneBank? geneBankApi;
    private IGeneticsHostBreeding? breedingApi;
    private IGeneticsHostEngineering? engineeringApi;
    private IGeneticsHostGameplayPolicies? gameplayPoliciesApi;
    private IGeneticsHostFounderSources? founderSourcesApi;
    private IGeneticsHostMarketPricing? marketPricingApi;
    private IGeneticsHostSeedPricing? seedPricingApi;
    private IGeneticsHostHarvestTraits? harvestTraitsApi;
    private IGeneticsHostCropEnvironment? cropEnvironmentApi;
    private IGeneticsHostCommissions? commissionApi;
    private bool policyRegistrationFailed;
    private bool founderSourceRegistered;
    private GeneticsBrowserUi? browserUi;
    private BaseConfig config=new();
    private BaseFinalContentProvider? finalContent;
    private EvaluationContentProvider? evaluationContent;
    private SeedPricingContentProvider? seedPricing;
    private GeneticsCatalog? seedPricingCatalog;
    private FounderSourceContentProvider? founderSources;
    private CommissionContentProvider? commissionContent;
    private CommissionRuntime? commissionRuntime;
    private EvaluationService? evaluationService;
    private WorkbenchContent? workbenchContent;
    private CodexRuntime? codexRuntime;
    private WorldCropTooltipRuntime? worldCropTooltip;
    private TastingRuntime? tastingRuntime;
    private NpcPreferenceRuntime? npcPreferenceRuntime;
    private GeneBankRuntime? geneBankRuntime;
    private BreedingRuntime? breedingRuntime;
    private EngineeringRuntime? engineeringRuntime;
    private VarietyRuntime? varietyRuntime;
    private readonly GeneticsSkillRegistrar skillRegistrar=new();
    private readonly GeneticsSkillConfig skillConfig=GeneticsSkillConfig.Default();
    private bool browserUiInitialized;
    private bool initializationFailed;
    private bool saveLevelReady;
    private bool startupRegistrationRequested;
    private bool startupCallbackInvoked;
    private bool runtimeReady;
    private long recipeUnlockTickCounter;
    private long nextGeneRecipeUnlockTick;
    private bool geneRecipeSyncInitialized;
    private int? lastGeneRecipeSkillLevel;
    private TechnologyPolicySnapshot? lastGeneRecipePolicySnapshot;
    private bool lastGeneRecipeUnlocked;
    private bool pendingGeneBankMenuSwitch;

    /// <summary>注册生命周期事件、玩家玩法命令与官方遗传内容资产提供回调，不在加载阶段修改受保护游戏状态。</summary>
    public override void Entry(IModHelper helper)
    {
        Monitor.Log($"Stardew Genetics Base {ModManifest.Version} entry loaded.",LogLevel.Info);
        try
        {
            config=helper.ReadConfig<BaseConfig>()??new BaseConfig();
            config.Normalize();
        }
        catch(Exception ex)
        {
            config=new BaseConfig();
            config.Normalize();
            Monitor.Log($"Base config could not be read; defaults used: {ex.GetType().Name}",LogLevel.Warn);
        }
        finalContent=new BaseFinalContentProvider(
            ()=>helper.GameContent.Load<Dictionary<string,GeneticContentPack>>(GeneticsContentAsset.Name),
            ()=>helper.GameContent.Load<Dictionary<string,BreedingContentPack>>(
                BaseOfficialContent.BreedingContentAssetName),
            ()=>BaseBreedingConfig.Default(),
            message=>Monitor.Log(message,LogLevel.Warn));
        evaluationContent=new EvaluationContentProvider(
            ()=>helper.GameContent.Load<Dictionary<string,EvaluationContentPack>>(
                BaseOfficialContent.EvaluationContentAssetName),
            KnownEvaluationEffectIds,
            message=>Monitor.Log(message,LogLevel.Warn));
        seedPricing=new SeedPricingContentProvider(
            ()=>helper.GameContent.Load<Dictionary<string,SeedPricingContentPack>>(
                BaseOfficialContent.SeedPricingContentAssetName),
            KnownEvaluationEffectIds,
            message=>Monitor.Log(message,LogLevel.Warn));
        founderSources=new FounderSourceContentProvider(
            ()=>helper.GameContent.Load<Dictionary<string,FounderSourceContentPack>>(
                BaseOfficialContent.FounderSourceContentAssetName),
            ()=>hostApi?.GetQuery()?.GetCatalog(),
            message=>Monitor.Log(message,LogLevel.Warn));
        evaluationService=new EvaluationService(evaluationContent);
        commissionContent=new CommissionContentProvider(
            ()=>helper.GameContent.Load<Dictionary<string,CommissionContentPack>>(
                BaseOfficialContent.CommissionContentAssetName),
            ()=>hostApi?.GetQuery()?.GetCatalog(),
            ()=>finalContent.GetBreedingConfig().Progression,
            npcId=>NPC.TryGetData(npcId,out _),
            message=>Monitor.Log(message,LogLevel.Warn));
        var finalContentState=new WorkbenchFinalContentState(finalContent);
        workbenchContent=new WorkbenchContent(helper,Monitor,finalContentState,Helper.DirectoryPath,commissionContent);
        codexRuntime=new CodexRuntime(helper,Monitor,config);
        commissionRuntime=new CommissionRuntime(helper,Monitor,codexRuntime,commissionContent,finalContent);
        npcPreferenceRuntime=new NpcPreferenceRuntime(helper,Monitor,
            ()=>helper.GameContent.Load<Dictionary<string,NpcPreferenceContentPack>>(
                BaseOfficialContent.NpcPreferenceContentAssetName));
        npcPreferenceRuntime.CodexStateProvider=()=>codexRuntime.Session.State;
        npcPreferenceRuntime.DiscoveryRecorder=findings=>codexRuntime.RecordNpcPreferenceDiscoveries(findings);
        codexRuntime.NpcPreferencePageProvider=()=>npcPreferenceRuntime.CreatePageViewModel();
        worldCropTooltip=new WorldCropTooltipRuntime(helper,Monitor,config,codexRuntime);
        codexRuntime.SkillConfig=skillConfig;
        codexRuntime.ProgressionConfigProvider=()=>finalContent.GetBreedingConfig().Progression;
        codexRuntime.SkillGateway=skillRegistrar;
        codexRuntime.SkillProgressProvider=()=>skillRegistrar.Registered?skillRegistrar.ReadProgress():null;
        codexRuntime.SkillIconTextureProvider=()=>skillRegistrar.SkillIconTexture;
        codexRuntime.OverviewProvider=()=>ProgressionOverviewBuilder.Build(codexRuntime.Session,
            finalContent.GetBreedingConfig().Progression,skillConfig,
            new GeneticsBrowserText(key=>Helper.Translation.Get(key)),codexRuntime.CurrentPlayerId,
            skillRegistrar.Registered?skillRegistrar.ReadProgress():null,
            skillRegistrar.Registered?skillRegistrar.GetActiveProfessionKeys():null);
        codexRuntime.BatchOutputsResolver=ResolveBatchOutputs;
        tastingRuntime=new TastingRuntime(helper,Monitor,config,evaluationService,
            ()=>evaluationContent.GetRuleSet());
        geneBankRuntime=new GeneBankRuntime(helper,Monitor,config,codexRuntime);
        breedingRuntime=new BreedingRuntime(helper,Monitor,config,codexRuntime,finalContent,
            ResolveBatchCapacity,CurrentGeneticsSkillLevel);
        engineeringRuntime=new EngineeringRuntime(helper,Monitor,config,codexRuntime,finalContent,
            ()=>skillRegistrar.Registered?skillRegistrar.ReadLevel():null,
            key=>skillRegistrar.Registered&&skillRegistrar.HasActiveProfession(key));
        EvaluationRuleSet? CurrentEvaluationRules()
        {
            try{return evaluationContent?.GetRuleSet();}
            catch(Exception){return null;}
        }
        codexRuntime.EvaluationService=evaluationService;
        codexRuntime.EvaluationRuleSetProvider=CurrentEvaluationRules;
        codexRuntime.TastingStateProvider=()=>tastingRuntime?.Controller.State;
        geneBankRuntime.EvaluationService=evaluationService;
        geneBankRuntime.EvaluationRuleSetProvider=CurrentEvaluationRules;
        breedingRuntime.EvaluationService=evaluationService;
        breedingRuntime.EvaluationRuleSetProvider=CurrentEvaluationRules;
        engineeringRuntime.EvaluationService=evaluationService;
        engineeringRuntime.EvaluationRuleSetProvider=CurrentEvaluationRules;
        varietyRuntime=new VarietyRuntime(helper,Monitor);
        varietyRuntime.CodexStateProvider=()=>codexRuntime.Session.State;
        varietyRuntime.EvaluationService=evaluationService;
        varietyRuntime.EvaluationRuleSetProvider=CurrentEvaluationRules;
        varietyRuntime.SaveScopeProvider=()=>Context.IsWorldReady?Constants.SaveFolderName??"default":"default";
        codexRuntime.VarietyLookup=(speciesId,genotypeKey)=>varietyRuntime?.FindByGenotype(speciesId,genotypeKey);
        codexRuntime.RegisterVarietyFromEntity=(entity,name)=>
            varietyRuntime?.RegisterFromEntity(entity,name)??new(VarietyMutationStatus.Unavailable);
        codexRuntime.IsVarietyRegistrationTarget=entity=>varietyRuntime?.IsRegistrationTarget(entity)==true;
        codexRuntime.VarietyPageProvider=()=>varietyRuntime?.CreatePageViewModel();
        geneBankRuntime.VarietyLookup=(speciesId,genotypeKey)=>varietyRuntime?.FindByGenotype(speciesId,genotypeKey);
        breedingRuntime.VarietyNameResolver=record=>varietyRuntime?.ResolvePredictionVarietyName(record);
        codexRuntime.StateChanged+=()=>
        {
            browserUi?.RefreshActiveCodex();
            bool singlePlayerUiOnly=Context.IsMainPlayer&&!Context.IsMultiplayer;
            if(!singlePlayerUiOnly||browserUi?.HasGeneBankOpen==true)
                geneBankRuntime?.OnCodexStateChanged();
            if(!singlePlayerUiOnly||browserUi?.HasBreedingWorkbenchOpen==true)
                breedingRuntime?.OnCodexStateChanged();
            if(!singlePlayerUiOnly||browserUi?.HasEngineeringWorkbenchOpen==true)
                engineeringRuntime?.OnCodexStateChanged();
            varietyRuntime?.OnCodexStateChanged();
        };
        varietyRuntime.StateChanged+=()=>
        {
            codexRuntime?.OnVarietyStateChanged();
            browserUi?.RefreshActiveCodex();
            browserUi?.RefreshActiveGeneBank();
            browserUi?.RefreshActiveBreedingWorkbench();
            geneBankRuntime?.OnVarietyStateChanged();
            breedingRuntime?.OnVarietyStateChanged();
        };
        geneBankRuntime.StateChanged+=()=>browserUi?.RefreshActiveGeneBank();
        breedingRuntime.StateChanged+=()=>browserUi?.RefreshActiveBreedingWorkbench();
        engineeringRuntime.StateChanged+=()=>browserUi?.RefreshActiveEngineeringWorkbench();
        geneBankRuntime.HasOpenView=()=>browserUi?.HasGeneBankOpen==true;
        breedingRuntime.HasOpenView=()=>browserUi?.HasBreedingWorkbenchOpen==true;
        engineeringRuntime.HasOpenView=()=>browserUi?.HasEngineeringWorkbenchOpen==true;
        varietyRuntime.HasOpenView=()=>browserUi?.HasCodexOpen==true||
            browserUi?.HasGeneBankOpen==true||browserUi?.HasBreedingWorkbenchOpen==true;
        codexRuntime.OpenGeneBankRequested=RequestGeneBankMenuSwitch;
        breedingRuntime.OpenGeneBankRequested=RequestGeneBankMenuSwitch;
        SmapiTooltipHook.Install(BaseOfficialContent.OwnerId,codexRuntime.Hover,
            codexRuntime.BuildTooltipSuffix,codexRuntime.ResolveTooltipHoveredItem,
            message=>Monitor.Log(message,LogLevel.Warn),message=>Monitor.Log(message,LogLevel.Debug));
        TooltipLayoutHook.Install(BaseOfficialContent.OwnerId,
            message=>Monitor.Log(message,LogLevel.Warn),message=>Monitor.Log(message,LogLevel.Debug));
        tastingRuntime.MarkHookInstalled(SmapiTastingHook.Install(BaseOfficialContent.OwnerId,tastingRuntime,
            message=>Monitor.Log(message,LogLevel.Warn)));
        SmapiGiftPreferenceHook.Install(BaseOfficialContent.OwnerId,npcPreferenceRuntime,
            message=>Monitor.Log(message,LogLevel.Warn));
        SmapiCommissionHook.Install(BaseOfficialContent.OwnerId,commissionRuntime,
            message=>Monitor.Log(message,LogLevel.Warn));
        LocalizedGameText.RegisterOnce(helper,Monitor);
        helper.Events.Content.AssetRequested+=OnAssetRequested;
        helper.Events.Content.AssetRequested+=workbenchContent.OnAssetRequested;
        helper.Events.Content.AssetsInvalidated+=workbenchContent.OnAssetsInvalidated;
        helper.Events.Content.AssetsInvalidated+=OnEvaluationAssetsInvalidated;
        helper.Events.Content.AssetsInvalidated+=OnSeedPricingAssetsInvalidated;
        helper.Events.Content.AssetsInvalidated+=OnNpcPreferenceAssetsInvalidated;
        helper.Events.Content.AssetsInvalidated+=OnFounderSourceAssetsInvalidated;
        helper.Events.Content.AssetsInvalidated+=OnCommissionAssetsInvalidated;
        helper.Events.GameLoop.GameLaunched+=OnGameLaunched;
        helper.Events.GameLoop.SaveLoaded+=OnSaveLoaded;
        helper.Events.GameLoop.ReturnedToTitle+=OnReturnedToTitle;
        helper.Events.GameLoop.DayStarted+=OnDayStarted;
        helper.Events.GameLoop.Saving+=OnSaving;
        helper.Events.GameLoop.UpdateTicked+=OnBaseUpdateTicked;
        helper.Events.Display.RenderedHud+=OnRenderedHud;
        helper.Events.Display.Rendering+=OnRendering;
        helper.Events.Input.ButtonPressed+=OnButtonPressed;
        helper.Events.Player.InventoryChanged+=OnInventoryChanged;
        helper.Events.Multiplayer.ModMessageReceived+=OnModMessageReceived;
        helper.Events.Multiplayer.PeerConnected+=OnPeerConnected;
        helper.ConsoleCommands.Add("sg-codex",helper.Translation.Get("console.open-codex"),OnCodexCommand);
        helper.ConsoleCommands.Add("sg-bank",helper.Translation.Get("console.open-bank"),OnGeneBankCommand);
        helper.ConsoleCommands.Add("sg-genetics-browser",helper.Translation.Get("console.open-browser"),OnGeneticsBrowserCommand);
    }

    private void OnAssetRequested(object? sender,AssetRequestedEventArgs e)
    {
        if(e.NameWithoutLocale.IsEquivalentTo(GeneticsContentAsset.DefaultCropTemplatesName))
        {
            // 官方默认采用标准二倍体基础作物；第三方可通过最终资产显式替换模板或移除条目。
            e.LoadFrom(()=>
            {
                try
                {
                    return Helper.Data.ReadJsonFile<Dictionary<string,string>>("assets/default_crop_templates.json")
                        ??new Dictionary<string,string>(StringComparer.Ordinal)
                        {
                            [BaseOfficialContent.OwnerId]=BaseOfficialContent.ParsnipSpeciesId
                        };
                }
                catch(Exception ex)
                {
                    Monitor.Log($"Default crop template config is invalid; automatic fallback disabled: {ex.Message}",LogLevel.Warn);
                    return new Dictionary<string,string>(StringComparer.Ordinal);
                }
            },AssetLoadPriority.Medium);
            return;
        }
        if(!e.NameWithoutLocale.IsEquivalentTo(GeneticsContentAsset.Name))return;
        e.LoadFrom(()=>
        {
            try
            {
                return BaseOfficialContent.LoadAsset(Helper.DirectoryPath);
            }
            catch(Exception ex)
            {
                FailInitialization($"Base official genetic content asset failed to load: {ex}");
                throw;
            }
        },AssetLoadPriority.Medium);
    }

    private IReadOnlyCollection<string> KnownEvaluationEffectIds()
    {
        try
        {
            return hostApi?.GetQuery()?.GetCatalog()?.Effects.Select(effect=>effect.Id).ToArray()
                ??Array.Empty<string>();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    private void OnEvaluationAssetsInvalidated(object? sender,AssetsInvalidatedEventArgs e)
    {
        if(e.NamesWithoutLocale==null)return;
        bool invalidated=false;
        foreach(var name in e.NamesWithoutLocale)
        {
            string normalized=(name.Name??string.Empty).Trim().Replace('\\','/');
            if(normalized.Equals(BaseOfficialContent.EvaluationContentAssetName,StringComparison.OrdinalIgnoreCase))
                invalidated=true;
        }
        if(!invalidated)return;
        evaluationContent?.Invalidate();
        evaluationService?.NotifyRulesChanged();
        codexRuntime?.OnEvaluationRulesChanged();
        geneBankRuntime?.OnEvaluationRulesChanged();
        breedingRuntime?.OnEvaluationRulesChanged();
        engineeringRuntime?.OnEvaluationRulesChanged();
        varietyRuntime?.OnEvaluationRulesChanged();
        try{browserUi?.RefreshActiveCodex();}catch(Exception){}
        Monitor.Log("Base evaluation content asset invalidated; evaluation rules cache cleared and active use evaluation views refreshed.",LogLevel.Trace);
    }

    private void OnSeedPricingAssetsInvalidated(object? sender,AssetsInvalidatedEventArgs e)
    {
        if(e.NamesWithoutLocale==null)return;
        foreach(var name in e.NamesWithoutLocale)
        {
            string normalized=(name.Name??string.Empty).Trim().Replace('\\','/');
            if(!normalized.Equals(BaseOfficialContent.SeedPricingContentAssetName,
                StringComparison.OrdinalIgnoreCase))continue;
            seedPricing?.Invalidate();
            Monitor.Log("Base seed pricing content asset invalidated; seed pricing cache cleared.",LogLevel.Trace);
            return;
        }
    }

    private void OnNpcPreferenceAssetsInvalidated(object? sender,AssetsInvalidatedEventArgs e)
    {
        if(e.NamesWithoutLocale==null)return;
        foreach(var name in e.NamesWithoutLocale)
        {
            string normalized=(name.Name??string.Empty).Trim().Replace('\\','/');
            if(!normalized.Equals(BaseOfficialContent.NpcPreferenceContentAssetName,
                StringComparison.OrdinalIgnoreCase))continue;
            npcPreferenceRuntime?.InvalidateContent();
            Monitor.Log("Base NPC preference content asset invalidated; preference cache cleared.",LogLevel.Trace);
            return;
        }
    }

    private void OnFounderSourceAssetsInvalidated(object? sender,AssetsInvalidatedEventArgs e)
    {
        if(e.NamesWithoutLocale==null)return;
        foreach(var name in e.NamesWithoutLocale)
        {
            string normalized=(name.Name??string.Empty).Trim().Replace('\\','/');
            if(!normalized.Equals(BaseOfficialContent.FounderSourceContentAssetName,
                StringComparison.OrdinalIgnoreCase))continue;
            founderSources?.Invalidate();
            Monitor.Log("Base founder source content asset invalidated; mapping cache cleared.",LogLevel.Trace);
            return;
        }
    }

    private void OnCommissionAssetsInvalidated(object? sender,AssetsInvalidatedEventArgs e)
    {
        if(e.NamesWithoutLocale==null)return;
        foreach(var name in e.NamesWithoutLocale)
        {
            string normalized=(name.Name??string.Empty).Trim().Replace('\\','/');
            if(!normalized.Equals(BaseOfficialContent.CommissionContentAssetName,
                StringComparison.OrdinalIgnoreCase))continue;
            commissionContent?.Invalidate();
            commissionRuntime?.OnContentInvalidated();
            Monitor.Log("Base commission content asset invalidated; runtime templates and derived special order assets will refresh.",LogLevel.Trace);
            return;
        }
    }

    private void OnGameLaunched(object? sender,GameLaunchedEventArgs e)
    {
        GmcmConfigIntegration.TryRegister(Helper,ModManifest,config,Monitor,codexRuntime);
        if(hostApi!=null||initializationFailed)return;
        if(!EnsureBrowserUiInitialized())
        {
            FailInitialization("Base initialization failed: StardewUI Continued UI could not be initialized.");
            return;
        }
        try
        {
            var api=Helper.ModRegistry.GetApi<IGeneticsHostApi>(BaseHostApiContract.HostModId);
            var check=BaseHostApiContract.Evaluate(api);
            if(!check.Success||api==null)
            {
                FailInitialization($"Base initialization failed: {check.Failure}: {check.Message}");
                return;
            }
            var inspectionApi=Helper.ModRegistry.GetApi<IGeneticsHostEntityInspection>(BaseHostApiContract.HostModId);
            if(inspectionApi==null)
            {
                FailInitialization("Base initialization failed: Host read-only entity inspection API is unavailable.");
                return;
            }
            var materialEligibility=Helper.ModRegistry.GetApi<IGeneticsHostMaterialEligibility>(
                BaseHostApiContract.HostModId);
            if(materialEligibility==null)
            {
                FailInitialization("Base initialization failed: Host read-only material eligibility API is unavailable.");
                return;
            }
            hostApi=api;
            var bankApi=Helper.ModRegistry.GetApi<IGeneticsHostGeneBank>(BaseHostApiContract.HostModId);
            if(bankApi==null)
            {
                FailInitialization("Base initialization failed: Host germplasm bank API is unavailable.");
                return;
            }
            var breedApi=Helper.ModRegistry.GetApi<IGeneticsHostBreeding>(BaseHostApiContract.HostModId);
            if(breedApi==null)
            {
                FailInitialization("Base initialization failed: Host breeding API is unavailable.");
                return;
            }
            var policyApi=Helper.ModRegistry.GetApi<IGeneticsHostGameplayPolicies>(BaseHostApiContract.HostModId);
            if(policyApi==null)
            {
                FailInitialization("Base initialization failed: Host gameplay policy API is unavailable.");
                return;
            }
            var engApi=Helper.ModRegistry.GetApi<IGeneticsHostEngineering>(BaseHostApiContract.HostModId);
            if(engApi==null)
            {
                FailInitialization("Base initialization failed: Host engineering API is unavailable.");
                return;
            }
            var founderSourceApi=Helper.ModRegistry.GetApi<IGeneticsHostFounderSources>(BaseHostApiContract.HostModId);
            if(founderSourceApi==null)
            {
                FailInitialization("Base initialization failed: Host founder source API is unavailable.");
                return;
            }
            var marketPricing=Helper.ModRegistry.GetApi<IGeneticsHostMarketPricing>(BaseHostApiContract.HostModId);
            if(marketPricing==null)
            {
                FailInitialization("Base initialization failed: Host market pricing API is unavailable.");
                return;
            }
            var seedPricingHost=Helper.ModRegistry.GetApi<IGeneticsHostSeedPricing>(BaseHostApiContract.HostModId);
            if(seedPricingHost==null)
            {
                FailInitialization("Base initialization failed: Host seed pricing API is unavailable.");
                return;
            }
            var harvestTraits=Helper.ModRegistry.GetApi<IGeneticsHostHarvestTraits>(BaseHostApiContract.HostModId);
            if(harvestTraits==null)
            {
                FailInitialization("Base initialization failed: Host harvest traits API is unavailable.");
                return;
            }
            var cropEnvironment=Helper.ModRegistry.GetApi<IGeneticsHostCropEnvironment>(BaseHostApiContract.HostModId);
            if(cropEnvironment==null)
            {
                FailInitialization("Base initialization failed: Host crop environment API is unavailable.");
                return;
            }
            var commissions=Helper.ModRegistry.GetApi<IGeneticsHostCommissions>(BaseHostApiContract.HostModId);
            if(commissions==null)
            {
                FailInitialization("Base initialization failed: Host breeding commission API is unavailable.");
                return;
            }
            entityInspection=inspectionApi;
            materialEligibilityApi=materialEligibility;
            geneBankApi=bankApi;
            breedingApi=breedApi;
            engineeringApi=engApi;
            gameplayPoliciesApi=policyApi;
            founderSourcesApi=founderSourceApi;
            marketPricingApi=marketPricing;
            seedPricingApi=seedPricingHost;
            harvestTraitsApi=harvestTraits;
            cropEnvironmentApi=cropEnvironment;
            commissionApi=commissions;
            var status=check.Status!;
            ConfigureCropSeasonSource();
            Monitor.Log(
                $"Host API acquired: version={status.ApiVersion}, capabilities={status.Capabilities}, hostInitialized={status.IsInitialized}, saveAvailable={status.IsSaveSessionAvailable}, role={status.Role}, remoteWrites={status.RemoteWritesEnabled}.",
                LogLevel.Info);
            api.SaveSessionChanged+=OnHostSaveSessionChanged;
            if(status.IsInitialized)
            {
                VerifyRuntimeReady("Host already initialized before Base GameLaunched.",requireStartupCallback:false);
                return;
            }
            if(!api.RegisterStartup(BaseOfficialContent.OwnerId,OnStartupRegistration))
            {
                FailInitialization("Base initialization failed: Host startup registration window is closed or rejected this owner.");
                return;
            }
            startupRegistrationRequested=true;
            api.RegistrationCompleted+=OnHostRegistrationCompleted;
            Monitor.Log("Base startup registration requested; official content is supplied through the final content asset and awaiting Host registration completion.",LogLevel.Trace);
        }
        catch(Exception ex)
        {
            FailInitialization($"Base initialization failed while acquiring Host API: {ex}");
        }
    }

    /// <summary>运行时用最终 Data/Crops 与冻结目录映射解析原版适宜季节；纯逻辑测试显式传入季节，不依赖此静态回调。</summary>
    private void ConfigureCropSeasonSource()
    {
        CropSeasonSource.Configure(speciesId=>
        {
            try
            {
                var catalog=hostApi?.GetQuery()?.GetCatalog();
                if(catalog==null||string.IsNullOrWhiteSpace(speciesId))return null;
                var cropOrder=new[]{"seed","plant"};
                var crops=Helper.GameContent.Load<Dictionary<string,StardewValley.GameData.Crops.CropData>>(
                    "Data/Crops");
                if(crops==null)return null;
                foreach(var role in cropOrder)
                {
                    foreach(var binding in catalog.Bindings.Where(binding=>binding!=null&&
                        binding.AdapterId=="stardew"&&binding.Role==role&&
                        binding.CarrierDefinitionId==null&&
                        string.Equals(binding.SpeciesId,speciesId,StringComparison.Ordinal)))
                    {
                        string key=binding.ObjectId;
                        int qualifier=key.LastIndexOf(')');
                        if(qualifier>=0&&qualifier+1<key.Length)key=key[(qualifier+1)..];
                        if(!crops.TryGetValue(key,out var data)||data?.Seasons==null||data.Seasons.Count==0)
                            continue;
                        return data.Seasons.Select(season=>season switch
                        {
                            StardewValley.Season.Spring=>HostCropSeason.Spring,
                            StardewValley.Season.Summer=>HostCropSeason.Summer,
                            StardewValley.Season.Fall=>HostCropSeason.Fall,
                            StardewValley.Season.Winter=>HostCropSeason.Winter,
                            _=>HostCropSeason.Spring
                        }).Distinct().OrderBy(season=>(int)season).ToArray();
                    }
                }
            }
            catch(Exception ex)
            {
                Monitor.Log($"Base crop season lookup failed; resistance details omitted: {ex.GetType().Name}",LogLevel.Trace);
            }
            return null;
        });
        CropTraitSource.Configure(speciesId=>
        {
            try
            {
                var catalog=hostApi?.GetQuery()?.GetCatalog();
                if(catalog==null||string.IsNullOrWhiteSpace(speciesId))return null;
                var crops=Helper.GameContent.Load<Dictionary<string,StardewValley.GameData.Crops.CropData>>(
                    "Data/Crops");
                if(crops==null)return null;
                foreach(var role in new[]{"seed","plant"})
                {
                    foreach(var binding in catalog.Bindings.Where(binding=>binding!=null&&
                        binding.AdapterId=="stardew"&&binding.Role==role&&
                        binding.CarrierDefinitionId==null&&
                        string.Equals(binding.SpeciesId,speciesId,StringComparison.Ordinal)))
                    {
                        string key=binding.ObjectId;
                        int qualifier=key.LastIndexOf(')');
                        if(qualifier>=0&&qualifier+1<key.Length)key=key[(qualifier+1)..];
                        if(!crops.TryGetValue(key,out var data)||data==null)continue;
                        int? mature=null;
                        if(data.DaysInPhase is {Count:>0} days)
                        {
                            long total=0;
                            bool valid=true;
                            foreach(int day in days)
                            {
                                if(day<0){valid=false;break;}
                                total+=day;
                                if(total>int.MaxValue){valid=false;break;}
                            }
                            if(valid&&total>0)mature=(int)total;
                        }
                        return new CropNativeTiming(data.RegrowDays,mature);
                    }
                }
            }
            catch(Exception ex)
            {
                Monitor.Log($"Base crop timing lookup failed; continuous harvest period details omitted: {ex.GetType().Name}",LogLevel.Trace);
            }
            return null;
        });
    }

    private void OnStartupRegistration(IGeneticsRegistry registry)
    {
        startupCallbackInvoked=true;
        policyRegistrationFailed=false;
        Monitor.Log(
            $"Base startup registration callback entered before rule freeze; declarative official content is supplied through asset '{GeneticsContentAsset.Name}' and validated by Host/Core.",
            LogLevel.Trace);
        if(gameplayPoliciesApi==null)
        {
            policyRegistrationFailed=true;
            Monitor.Log("Base gameplay policy registration failed: Host gameplay policy API is unavailable.",LogLevel.Error);
            return;
        }
        try
        {
            var breedingConfig=finalContent?.GetBreedingConfig()??BaseBreedingConfig.Default();
            bool requested=gameplayPoliciesApi.RegisterGameplayPolicies(BaseOfficialContent.OwnerId,policyRegistry=>
            {
                if(!GameplayProfessionPolicies.Register(policyRegistry,breedingConfig,skillConfig,
                    (context,key)=>
                        Context.IsWorldReady&&Game1.player!=null&&
                        Game1.player.UniqueMultiplayerID==context.PlayerId&&skillRegistrar.Registered&&
                        skillRegistrar.HasActiveProfession(key),
                    key=>Helper.Translation.Get(key).ToString(),
                    context=>{
                        if(!Context.IsWorldReady||Game1.player==null||context==null||
                            context.PlayerId!=Game1.player.UniqueMultiplayerID||!skillRegistrar.Registered)
                            return null;
                        return skillRegistrar.ReadLevel();
                    },
                    ()=>finalContent?.GetBreedingConfig(),
                    context=>{
                        if(!Context.IsWorldReady||Game1.player==null||context==null||
                            context.PlayerId!=Game1.player.UniqueMultiplayerID||!skillRegistrar.Registered)
                            return null;
                        return skillRegistrar.ReadLevel();
                    }))
                    policyRegistrationFailed=true;
            });
            if(!requested)policyRegistrationFailed=true;
            if(policyRegistrationFailed)
            {
                Monitor.Log("Base gameplay rule/policy registration was rejected or incomplete; Base will not become ready.",LogLevel.Error);
                return;
            }
            if(marketPricingApi==null)
            {
                policyRegistrationFailed=true;
                Monitor.Log("Base market value policy registration failed: Host market pricing API is unavailable.",LogLevel.Error);
                return;
            }
            var marketStatus=marketPricingApi.RegisterMarketValuePolicy(BaseOfficialContent.OwnerId,
                new HostMarketValuePolicyDefinition(BaseOfficialContent.MarketValueEffectId,
                    "Official market value multiplier",1,
                    "Applies the official market_value_multiplier phenotype to eligible genetically identified seeds and harvested produce."));
            if(marketStatus!=HostMarketPricingRegistrationStatus.Registered)
            {
                policyRegistrationFailed=true;
                Monitor.Log($"Base market value policy registration returned {marketStatus}; Base will not become ready.",LogLevel.Error);
            }
            if(seedPricingApi==null)
            {
                policyRegistrationFailed=true;
                Monitor.Log("Base seed pricing policy registration failed: Host seed pricing API is unavailable.",LogLevel.Error);
                return;
            }
            var seedStatus=seedPricingApi.RegisterSeedValuePolicy(BaseOfficialContent.OwnerId,
                new HostSeedValuePolicyDefinition("Official seed breeding value",1,
                    "Evaluates seed breeding value from expressed crop traits with bounded premium and depreciation."),
                EvaluateSeedValuePolicy,
                ()=>seedPricing?.Revision??0);
            if(seedStatus!=HostMarketPricingRegistrationStatus.Registered)
            {
                policyRegistrationFailed=true;
                Monitor.Log($"Base seed pricing policy registration returned {seedStatus}; Base will not become ready.",LogLevel.Error);
            }
            if(harvestTraitsApi==null)
            {
                policyRegistrationFailed=true;
                Monitor.Log("Base harvest trait policy registration failed: Host harvest traits API is unavailable.",LogLevel.Error);
                return;
            }
            var yieldStatus=harvestTraitsApi.RegisterHarvestTraitPolicy(BaseOfficialContent.OwnerId,
                new HostHarvestTraitPolicyDefinition(BaseOfficialContent.YieldBonusEffectId,
                    HostHarvestTraitKind.YieldBonus,"Official yield bonus",1,
                    "Applies the official yield_bonus phenotype once to supported managed harvests."));
            var regrowthStatus=harvestTraitsApi.RegisterHarvestTraitPolicy(BaseOfficialContent.OwnerId,
                new HostHarvestTraitPolicyDefinition(BaseOfficialContent.RegrowthSpeedEffectId,
                    HostHarvestTraitKind.RegrowthSpeed,"Official regrowth speed",1,
                    "Applies the official regrowth_speed phenotype once when initializing regrowth after a successful harvest."));
            var continuousStatus=harvestTraitsApi.RegisterHarvestTraitPolicy(BaseOfficialContent.OwnerId,
                new HostHarvestTraitPolicyDefinition(BaseOfficialContent.ContinuousHarvestEffectId,
                    HostHarvestTraitKind.ContinuousHarvest,"Official continuous harvest",1,
                    "Preserves a harvested single-harvest plant and starts its supported regrowth cycle when the official phenotype is fully expressed."));
            var birdStatus=harvestTraitsApi.RegisterHarvestTraitPolicy(BaseOfficialContent.OwnerId,
                new HostHarvestTraitPolicyDefinition(BaseOfficialContent.BirdResistanceEffectId,
                    HostHarvestTraitKind.BirdResistance,"Official bird resistance",1,
                    "Applies the official bird_resistance phenotype only when vanilla crows already selected and would destroy a managed crop."));
            if(yieldStatus!=HostHarvestTraitRegistrationStatus.Registered||
                regrowthStatus!=HostHarvestTraitRegistrationStatus.Registered||
                continuousStatus!=HostHarvestTraitRegistrationStatus.Registered||
                birdStatus!=HostHarvestTraitRegistrationStatus.Registered)
            {
                policyRegistrationFailed=true;
                Monitor.Log($"Base harvest trait policy registration returned yield={yieldStatus}, regrowth={regrowthStatus}, continuous={continuousStatus}, bird={birdStatus}; Base will not become ready.",LogLevel.Error);
            }
            if(cropEnvironmentApi==null)
            {
                policyRegistrationFailed=true;
                Monitor.Log("Base crop environment policy registration failed: Host crop environment API is unavailable.",LogLevel.Error);
                return;
            }
            var cropEnvironmentStatus=cropEnvironmentApi.RegisterCropEnvironmentPolicy(
                BaseOfficialContent.OwnerId,CropResistanceRules.OfficialPolicy);
            if(cropEnvironmentStatus!=HostCropEnvironmentRegistrationStatus.Registered)
            {
                policyRegistrationFailed=true;
                Monitor.Log($"Base crop environment policy registration returned {cropEnvironmentStatus}; Base will not become ready.",LogLevel.Error);
            }
            var naturalPollinationStatus=gameplayPoliciesApi.RegisterNaturalPollinationSettings(
                BaseOfficialContent.OwnerId,
                new HostNaturalPollinationSettings(breedingConfig.NaturalPollinationBaseSuccessRate,
                    breedingConfig.NaturalPollinationMaxSuccessRate,1));
            if(naturalPollinationStatus!=HostNaturalPollinationSettingsRegistrationStatus.Registered)
            {
                policyRegistrationFailed=true;
                Monitor.Log($"Base natural pollination settings registration returned {naturalPollinationStatus}; Base will not become ready.",LogLevel.Error);
            }
        }
        catch(Exception ex)
        {
            policyRegistrationFailed=true;
            Monitor.Log($"Base gameplay rule/policy registration failed: {ex.GetType().Name}: {ex.Message}",LogLevel.Error);
        }
    }

    private void OnHostRegistrationCompleted()
    {
        if(initializationFailed||hostApi==null)return;
        try
        {
            hostApi.RegistrationCompleted-=OnHostRegistrationCompleted;
        }
        catch(Exception ex)
        {
            FailInitialization($"Base initialization failed while detaching Host registration notification: {ex}");
            return;
        }
        VerifyRuntimeReady("Host registration completed.",requireStartupCallback:true);
    }

    private void VerifyRuntimeReady(string reason,bool requireStartupCallback)
    {
        if(initializationFailed||hostApi==null)return;
        var api=hostApi;
        try
        {
            var check=BaseHostApiContract.Evaluate(api);
            if(!check.Success||check.Status==null)
            {
                FailInitialization($"Base initialization failed after Host startup: {check.Failure}: {check.Message}");
                return;
            }
            var status=check.Status;
            if(!status.IsInitialized)
            {
                FailInitialization(requireStartupCallback
                    ?"Base initialization failed: Host registration completed but Host reports not initialized."
                    :"Base initialization failed: Host API reports not initialized.");
                return;
            }
            if(requireStartupCallback&&(!startupRegistrationRequested||!startupCallbackInvoked))
            {
                FailInitialization("Base initialization failed: startup registration callback was not invoked before Host registration completion.");
                return;
            }
            if(policyRegistrationFailed)
            {
                FailInitialization("Base initialization failed: Host rejected Base gameplay base rules, profession policies, natural pollination settings, market value policy, harvest trait policies or crop environment policy.");
                return;
            }
            var marketPolicies=marketPricingApi?.GetMarketValuePolicies(BaseOfficialContent.OwnerId);
            if(marketPolicies==null||!marketPolicies.Frozen||
                !marketPolicies.Policies.Any(policy=>
                    string.Equals(policy.EffectId,BaseOfficialContent.MarketValueEffectId,StringComparison.Ordinal)))
            {
                FailInitialization("Base initialization failed: Host market value pricing policy is unavailable or incompatible.");
                return;
            }
            var seedPolicy=seedPricingApi?.GetSeedValuePolicy(BaseOfficialContent.OwnerId);
            if(seedPolicy==null||!seedPolicy.Frozen||
                !string.Equals(seedPolicy.OwnerId,BaseOfficialContent.OwnerId,StringComparison.Ordinal)||
                seedPolicy.Policy==null||seedPolicy.Policy.Version!=1)
            {
                FailInitialization("Base initialization failed: Host seed pricing policy is unavailable or incompatible.");
                return;
            }
            var harvestPolicies=harvestTraitsApi?.GetHarvestTraitPolicies(BaseOfficialContent.OwnerId);
            if(harvestPolicies==null||!harvestPolicies.Frozen||
                !harvestPolicies.Policies.Any(policy=>
                    string.Equals(policy.EffectId,BaseOfficialContent.YieldBonusEffectId,StringComparison.Ordinal)&&
                    policy.Kind==HostHarvestTraitKind.YieldBonus)||
                !harvestPolicies.Policies.Any(policy=>
                    string.Equals(policy.EffectId,BaseOfficialContent.RegrowthSpeedEffectId,StringComparison.Ordinal)&&
                    policy.Kind==HostHarvestTraitKind.RegrowthSpeed)||
                !harvestPolicies.Policies.Any(policy=>
                    string.Equals(policy.EffectId,BaseOfficialContent.ContinuousHarvestEffectId,StringComparison.Ordinal)&&
                    policy.Kind==HostHarvestTraitKind.ContinuousHarvest)||
                !harvestPolicies.Policies.Any(policy=>
                    string.Equals(policy.EffectId,BaseOfficialContent.BirdResistanceEffectId,StringComparison.Ordinal)&&
                    policy.Kind==HostHarvestTraitKind.BirdResistance))
            {
                FailInitialization("Base initialization failed: Host harvest trait policies are unavailable or incompatible.");
                return;
            }
            var cropEnvironmentPolicies=cropEnvironmentApi?.GetCropEnvironmentPolicies(BaseOfficialContent.OwnerId);
            if(cropEnvironmentPolicies==null||!cropEnvironmentPolicies.Frozen||
                !cropEnvironmentPolicies.Policies.Any(policy=>
                    CropResistanceRules.SamePolicy(policy,CropResistanceRules.OfficialPolicy)))
            {
                FailInitialization("Base initialization failed: Host crop environment policies are unavailable or incompatible.");
                return;
            }
            var naturalPollinationSettings=gameplayPoliciesApi?.GetNaturalPollinationSettings(
                BaseOfficialContent.OwnerId);
            if(naturalPollinationSettings==null||naturalPollinationSettings.Version!=1)
            {
                FailInitialization("Base initialization failed: Host natural pollination settings are unavailable or incompatible.");
                return;
            }
            var catalog=api.GetQuery()?.GetCatalog();
            seedPricingCatalog=catalog;
            var missing=BaseOfficialContent.ValidateCatalog(catalog);
            if(missing!=null)
            {
                FailInitialization(requireStartupCallback
                    ?$"Base initialization failed after Host registration: {missing}"
                    :$"Base initialization failed after Host startup: {missing}");
                return;
            }
            // 自动注册的第三方作物没有静态 species.<id> 翻译键；缺翻译时按冻结目录的
            // 显式收获物映射读取当前语言下的作物名，不按名称推断物种、不写存档。
            GeneticsBrowserText.ConfigureSpeciesDisplayNameFallback(speciesId=>SpeciesDisplayNames.Resolve(catalog,speciesId,
                qualifiedItemId=>{
                    try
                    {
                        var data=ItemRegistry.GetData(qualifiedItemId);
                        return data!=null&&!data.IsErrorItem?data.DisplayName:null;
                    }
                    catch(Exception){return null;}
                }));
            if(!founderSourceRegistered)
            {
                if(founderSourcesApi==null||founderSources==null)
                {
                    FailInitialization("Base initialization failed: Host founder source mapping integration is unavailable.");
                    return;
                }
                var sourceRegistration=founderSourcesApi.RegisterFounderSourceResolver(
                    BaseOfficialContent.OwnerId,request=>founderSources.Resolve(request));
                if(sourceRegistration!=HostFounderSourceRegistrationStatus.Registered)
                {
                    FailInitialization($"Base initialization failed: Host founder source resolver registration returned {sourceRegistration}.");
                    return;
                }
                founderSourceRegistered=true;
                var mappingResult=founderSources.WarmUp();
                if(!mappingResult.IsTrusted)
                    Monitor.Log(
                        "Base founder source mappings are unavailable or invalid; source-mapped founder initialization will fail closed until corrected. Default initialization remains available.",
                        LogLevel.Warn);
            }
            if(entityInspection!=null)codexRuntime?.AttachHost(api,entityInspection);
            if(entityInspection!=null)worldCropTooltip?.AttachHost(api,entityInspection);
            if(entityInspection!=null)tastingRuntime?.AttachHost(api,entityInspection);
            if(entityInspection!=null)npcPreferenceRuntime?.AttachHost(api,entityInspection);
            if(entityInspection!=null&&geneBankApi!=null)
                geneBankRuntime?.AttachHost(api,geneBankApi,entityInspection,engineeringApi);
            if(entityInspection!=null&&breedingApi!=null)
                breedingRuntime?.AttachHost(api,breedingApi,entityInspection,gameplayPoliciesApi);
            if(entityInspection!=null&&engineeringApi!=null&&geneBankApi!=null)
                engineeringRuntime?.AttachHost(api,engineeringApi,geneBankApi,entityInspection);
            geneBankRuntime?.AttachMaterialEligibility(materialEligibilityApi);
            breedingRuntime?.AttachMaterialEligibility(materialEligibilityApi);
            engineeringRuntime?.AttachMaterialEligibility(materialEligibilityApi);
            if(entityInspection!=null&&geneBankApi!=null)
                varietyRuntime?.AttachHost(api,entityInspection,geneBankApi);
            if(entityInspection!=null&&commissionApi!=null)
                commissionRuntime?.AttachHost(api,commissionApi,entityInspection);
            var skillRegistration=skillRegistrar.RegisterOnce(Helper,
                key=>Helper.Translation.Get(key).ToString(),skillConfig,
                ()=>finalContent?.GetBreedingConfig().Progression,Monitor);
            if(skillRegistration.Outcome==GeneticsSkillRegistrationOutcome.Registered)
            {
                Monitor.Log(skillRegistration.Message,LogLevel.Info);
            }
            else if(skillRegistration.Outcome!=GeneticsSkillRegistrationOutcome.AlreadyAttempted||
                !skillRegistrar.Registered)
            {
                FailInitialization(
                    $"Base initialization failed: genetics skill registration {skillRegistration.Outcome}: {skillRegistration.Message}");
                return;
            }
            runtimeReady=true;
            Monitor.Log(requireStartupCallback
                ?$"Base runtime foundation initialized with frozen official genetic content (rulesFingerprint={catalog!.EffectiveRuleFingerprint})."
                :$"Base runtime foundation initialized ({reason})",LogLevel.Info);
        }
        catch(Exception ex)
        {
            FailInitialization($"Base initialization failed while validating Host runtime: {ex}");
        }
    }

    private void OnHostSaveSessionChanged(HostSaveSessionState state)
    {
        if(initializationFailed||!runtimeReady||hostApi==null)
        {
            saveLevelReady=false;
            return;
        }
        saveLevelReady=false;
        try
        {
            var status=hostApi.GetStatus();
            saveLevelReady=state==HostSaveSessionState.Available&&
                AlphaRuntimePolicy.IsSinglePlayerStatus(status,Context.IsMultiplayer,Context.ScreenId!=0);
        }
        catch(Exception)
        {
            saveLevelReady=false;
        }
        codexRuntime?.OnHostSaveSessionChanged(state);
        BaseDefinitionKeyMigrationCoordinator.OnHostState(state);
        worldCropTooltip?.OnHostSaveSessionChanged();
        tastingRuntime?.OnHostSaveSessionChanged(state);
        geneBankRuntime?.OnHostSaveSessionChanged(state);
        breedingRuntime?.OnHostSaveSessionChanged(state);
        engineeringRuntime?.OnHostSaveSessionChanged(state);
        varietyRuntime?.OnHostSaveSessionChanged(state);
        commissionRuntime?.OnHostSaveSessionChanged(state);
        Monitor.Log(
            $"Host save session changed: {state}; Base save-level foundation {(saveLevelReady?"ready":"not ready")}.",
            saveLevelReady?LogLevel.Info:LogLevel.Trace);
    }

    private void OnSaveLoaded(object? sender,SaveLoadedEventArgs e)
    {
        saveLevelReady=false;
        BaseDefinitionKeyMigrationCoordinator.Begin(Constants.SaveFolderName??string.Empty);
        geneRecipeSyncInitialized=false;
        lastGeneRecipeSkillLevel=null;
        lastGeneRecipePolicySnapshot=null;
        if(initializationFailed||hostApi==null)
        {
            BaseDefinitionKeyMigrationCoordinator.Fail();
            Monitor.Log("Base save-level features disabled: Host API unavailable or initialization failed.",LogLevel.Trace);
            return;
        }
        try
        {
            codexRuntime?.OnSaveLoaded();
            commissionRuntime?.OnSaveLoaded();
            worldCropTooltip?.OnSaveLoaded();
            tastingRuntime?.OnSaveLoaded();
            geneBankRuntime?.OnSaveLoaded();
            breedingRuntime?.OnSaveLoaded();
            engineeringRuntime?.OnSaveLoaded();
            varietyRuntime?.OnSaveLoaded();
            evaluationService?.NotifySaveChanged(Constants.SaveFolderName);
        }
        catch(Exception ex)
        {
            FailInitialization($"Base save-level runtime initialization failed: {ex}");
            return;
        }
        try
        {
            var check=BaseHostApiContract.Evaluate(hostApi);
            if(!check.Success||check.Status==null)
            {
                FailInitialization($"Base save-level initialization stopped: {check.Failure}: {check.Message}");
                return;
            }
            var status=check.Status;
            if(!runtimeReady)
            {
                BaseDefinitionKeyMigrationCoordinator.Fail();
                Monitor.Log("Base save-level foundation not ready: startup registration is not confirmed.",LogLevel.Warn);
                return;
            }
            if(AlphaRuntimePolicy.IsMultiplayerUnsupported(status,Context.IsMultiplayer,Context.ScreenId!=0)||
                status.Role==HostMultiplayerRole.Guest)
            {
                Monitor.Log(
                    "Base multiplayer session is read-only: Stardew Genetics Alpha supports single-player only; genetic gameplay writes and synchronization are suspended.",
                    LogLevel.Warn);
                return;
            }
            if(!BaseHostApiContract.IsSaveSessionReady(status))
            {
                BaseDefinitionKeyMigrationCoordinator.Fail();
                Monitor.Log(
                    $"Base save-level foundation not ready (hostInitialized={status.IsInitialized}, saveAvailable={status.IsSaveSessionAvailable}).",
                    LogLevel.Warn);
                return;
            }
            saveLevelReady=true;
            // Host 与技能加载时序可能不同；会话就绪后再次补齐实际玩家的配方。
            breedingRuntime?.EnsureRecipeStateSynchronized();
            EnsureGeneEngineeringRecipesUnlocked();
            Monitor.Log(
                $"Base save-level foundation ready (role={status.Role}, canWrite={status.CanWrite}, remoteWrites={status.RemoteWritesEnabled}).",
                LogLevel.Info);
        }
        catch(Exception ex)
        {
            FailInitialization($"Base save-level initialization failed: {ex}");
        }
    }

    // 技能等级经唯一 SpaceCore 适配边界读取；未注册/未就绪/异常一律视为未知并视为未解锁。
    // 轻量轮询仅在等级/技术配置变化或配方实际状态不一致时执行同步，避免每 tick 无意义改写配方集合。
    private void EnsureGeneEngineeringRecipesUnlocked(bool force=false)
    {
        if(initializationFailed||!runtimeReady||!Context.IsWorldReady||Game1.player==null)return;
        try
        {
            var config=finalContent?.GetBreedingConfig();
            int? level=skillRegistrar.Registered?skillRegistrar.ReadLevel():null;
            int required=EngineeringContent.RequiredRecipeUnlockLevel(config);
            var policy=TechnologyUnlockResolver.PolicySnapshot(config?.Progression);
            bool unlocked=EngineeringContent.IsRecipeUnlocked(level,required);
            bool mismatch=TechnologyUnlockResolver.HasKnownSkillLevel(level)&&(unlocked
                ?!WorkbenchContent.IsRecipeKnown(Game1.player,BaseOfficialContent.GeneWorkbenchRecipeId)
                :WorkbenchContent.IsRecipeKnown(Game1.player,BaseOfficialContent.GeneWorkbenchRecipeId));
            bool stateChanged=!geneRecipeSyncInitialized||force||level!=lastGeneRecipeSkillLevel||
                lastGeneRecipePolicySnapshot!=policy||lastGeneRecipeUnlocked!=unlocked;
            if(!stateChanged&&!mismatch)return;
            geneRecipeSyncInitialized=true;
            lastGeneRecipeSkillLevel=level;
            lastGeneRecipePolicySnapshot=policy;
            lastGeneRecipeUnlocked=unlocked;
            WorkbenchContent.EnsureGeneEngineeringRecipesUnlocked(Game1.player,level,required);
            Monitor.Log($"Base gene engineering recipe sync: level={level?.ToString()??"unknown"}, required={required}, unlocked={unlocked}, corrected={mismatch}.",
                unlocked&&mismatch?LogLevel.Info:LogLevel.Trace);
        }
        catch(Exception ex)
        {
            Monitor.Log($"Base gene engineering recipe unlock check failed: {ex.GetType().Name}",LogLevel.Trace);
        }
    }

    private void FailInitialization(string message)
    {
        initializationFailed=true;
        runtimeReady=false;
        saveLevelReady=false;
        startupRegistrationRequested=false;
        startupCallbackInvoked=false;
        var api=hostApi;
        hostApi=null;
        entityInspection=null;
        materialEligibilityApi=null;
        geneBankApi=null;
        breedingApi=null;
        engineeringApi=null;
        gameplayPoliciesApi=null;
        founderSourcesApi=null;
        marketPricingApi=null;
        seedPricingApi=null;
        harvestTraitsApi=null;
        cropEnvironmentApi=null;
        commissionApi=null;
        commissionRuntime?.DetachHost();
        policyRegistrationFailed=false;
        founderSourceRegistered=false;
        pendingGeneBankMenuSwitch=false;
        codexRuntime?.OnReturnedToTitle();
        worldCropTooltip?.OnReturnedToTitle();
        tastingRuntime?.DetachHost();
        npcPreferenceRuntime?.DetachHost();
        geneBankRuntime?.OnReturnedToTitle();
        breedingRuntime?.OnReturnedToTitle();
        engineeringRuntime?.OnReturnedToTitle();
        varietyRuntime?.DetachHost();
        evaluationService?.NotifySaveChanged(null);
        BaseDefinitionKeyMigrationCoordinator.Fail();
        if(api!=null)
        {
            try{api.RegistrationCompleted-=OnHostRegistrationCompleted;}catch{}
            try{api.SaveSessionChanged-=OnHostSaveSessionChanged;}catch{}
        }
        Monitor.Log(message,LogLevel.Error);
    }

    private bool EnsureBrowserUiInitialized()
    {
        if(browserUiInitialized)return browserUi?.IsReady==true;
        browserUiInitialized=true;
        browserUi=new GeneticsBrowserUi(Monitor);
        if(browserUi.Initialize(Helper))return true;
        return false;
    }

    private void OnCodexCommand(string command,string[] args)
    {
        if(!TryOpenCodex(out var message))Monitor.Log($"Genetics codex unavailable: {message}",LogLevel.Warn);
    }

    private void OnGeneBankCommand(string command,string[] args)
    {
        if(!TryOpenGeneBank(out var message))Monitor.Log($"Germplasm bank unavailable: {message}",LogLevel.Warn);
    }

    // Alpha R5 种子繁育价值纯计算回调：仅由 Host 可信售价层以当前材料表型调用，不写物品、金币或存档。
    private double? EvaluateSeedValuePolicy(HostSeedValueRequest? request)
    {
        if(request==null||request.Phenotype==null||request.Phenotype.Count==0)return null;
        try
        {
            var policy=seedPricing?.GetPolicy();
            var applicable=SeedPricingEngine.ApplicableCriteria(policy,seedPricingCatalog,request.SpeciesId);
            return SeedPricingEngine.ResolveMultiplier(policy,request.Phenotype,applicable);
        }
        catch(Exception ex)
        {
            Monitor.Log($"Base seed pricing evaluation failed safely: {ex.GetType().Name}",LogLevel.Trace);
            return null;
        }
    }

    private int ResolveBatchCapacity(int baseMaximum)=>
        GeneticsProfessionEffects.ResolveBatchCapacity(baseMaximum,skillConfig.Effects,
            skillRegistrar.Registered&&skillRegistrar.HasActiveProfession("selection_expert"));

    private int? CurrentGeneticsSkillLevel()
    {
        try{return skillRegistrar.Registered?skillRegistrar.ReadLevel():null;}
        catch(Exception){return null;}
    }

    /// <summary>读取统一技术权限：技能未注册/档案未就绪/等级非法时 fail-closed 拒绝。</summary>
    private bool IsTechnologyUnlocked(TechnologyKey key,out string condition)
    {
        int? level=CurrentGeneticsSkillLevel();
        ProgressionConfig? progression=null;
        try{progression=finalContent?.GetBreedingConfig().Progression;}
        catch(Exception){progression=null;}
        var text=new GeneticsBrowserText(k=>Helper.Translation.Get(k));
        condition=TechnologyUnlockResolver.DescribeRequirement(text,progression,level,key);
        return TechnologyUnlockResolver.IsUnlocked(progression,level,key);
    }

    private IReadOnlyList<string>? ResolveBatchOutputs(string batchId)
    {
        if(string.IsNullOrWhiteSpace(batchId)||breedingApi==null)return null;
        try
        {
            var snapshot=breedingApi.GetBreeding(BaseOfficialContent.OwnerId);
            if(snapshot.Status!=HostBreedingReadStatus.Available||snapshot.Batches==null)return null;
            var batch=snapshot.Batches.FirstOrDefault(item=>
                string.Equals(item.BatchId,batchId,StringComparison.Ordinal));
            if(batch?.Outputs==null)return null;
            return batch.Outputs.Select(output=>output.MaterialId).ToArray();
        }
        catch(Exception)
        {
            return null;
        }
    }

    private void OnGeneticsBrowserCommand(string command,string[] args)
    {
        try
        {
            if(!config.EnableDeveloperDiagnostics)
            {
                Monitor.Log(
                    "The development genetics resource browser is disabled by default. Set EnableDeveloperDiagnostics to true in config.json to use this diagnostic tool; it is separate from the player genetics codex.",
                    LogLevel.Warn);
                return;
            }
            if(browserUi==null)
            {
                Monitor.Log("Genetics browser unavailable: Base UI initialization has not run.",LogLevel.Warn);
                return;
            }
            var text=new GeneticsBrowserText(key=>Helper.Translation.Get(key));
            var result=browserUi.Open(hostApi,initializationFailed,runtimeReady,text);
            if(result.Success)
            {
                Monitor.Log(
                    $"Genetics browser opened with {result.SpeciesCount} registered species (rulesFingerprint={result.RuleFingerprint}).",
                    LogLevel.Info);
                return;
            }
            var level=result.Status==GeneticsBrowserAvailability.MenuAlreadyOpen?LogLevel.Warn:LogLevel.Error;
            Monitor.Log($"Genetics browser unavailable: {result.Message}",level);
        }
        catch(Exception ex)
        {
            Monitor.Log($"Genetics browser command failed: {ex}",LogLevel.Error);
        }
    }

    private void OnReturnedToTitle(object? sender,ReturnedToTitleEventArgs e)
    {
        BaseDefinitionKeyMigrationCoordinator.Reset();
        codexRuntime?.OnReturnedToTitle();
        commissionRuntime?.OnReturnedToTitle();
        worldCropTooltip?.OnReturnedToTitle();
        tastingRuntime?.OnReturnedToTitle();
        geneBankRuntime?.OnReturnedToTitle();
        breedingRuntime?.OnReturnedToTitle();
        engineeringRuntime?.OnReturnedToTitle();
        varietyRuntime?.OnReturnedToTitle();
        evaluationService?.NotifySaveChanged(null);
        pendingGeneBankMenuSwitch=false;
        skillRegistrar.TakeRecipeSyncRequest();
        geneRecipeSyncInitialized=false;
        lastGeneRecipeSkillLevel=null;
        lastGeneRecipePolicySnapshot=null;
        browserUi?.CloseActiveMenu();
        if(saveLevelReady)
            Monitor.Log("Base save-level foundation released on return to title.",LogLevel.Trace);
        saveLevelReady=false;
    }

    private void OnDayStarted(object? sender,DayStartedEventArgs e)
    {
        codexRuntime?.OnDayStarted();
        commissionRuntime?.OnDayStarted();
        tastingRuntime?.OnDayStarted();
        geneBankRuntime?.OnDayStarted();
        breedingRuntime?.OnDayStarted();
        engineeringRuntime?.OnDayStarted();
        varietyRuntime?.OnDayStarted();
        EnsureGeneEngineeringRecipesUnlocked();
    }

    private void OnSaving(object? sender,SavingEventArgs e)
    {
        BaseDefinitionKeyMigrationCoordinator.OnHostState(HostSaveSessionState.Saving);
        codexRuntime?.OnSaving();
        // Codex 保存前可能刚完成经验结算；在玩家配方被序列化前补齐两组技术配方。
        skillRegistrar.TakeRecipeSyncRequest();
        breedingRuntime?.EnsureRecipeStateSynchronized();
        EnsureGeneEngineeringRecipesUnlocked();
        tastingRuntime?.OnSaving();
        geneBankRuntime?.OnSaving();
        breedingRuntime?.OnSaving();
        engineeringRuntime?.OnSaving();
        varietyRuntime?.OnSaving();
    }

    private void OnBaseUpdateTicked(object? sender,UpdateTickedEventArgs e)
    {
        workbenchContent?.OnUpdateTicked();
        codexRuntime?.OnUpdateTicked();
        // 同帧经验结算后立即同步，避免在一秒轮询前打开制作菜单或触发快速保存。
        bool recipeSyncRequested=skillRegistrar.TakeRecipeSyncRequest();
        if(recipeSyncRequested)
        {
            breedingRuntime?.EnsureRecipeStateSynchronized();
            EnsureGeneEngineeringRecipesUnlocked();
        }
        commissionRuntime?.OnUpdateTicked();
        worldCropTooltip?.OnUpdateTicked();
        tastingRuntime?.OnUpdateTicked();
        geneBankRuntime?.OnUpdateTicked();
        breedingRuntime?.OnUpdateTicked();
        engineeringRuntime?.OnUpdateTicked();
        varietyRuntime?.OnUpdateTicked();
        browserUi?.AdvanceBreedingWorkbenchWork();
        browserUi?.AdvanceEngineeringWorkbenchWork();
        if(pendingGeneBankMenuSwitch)CompleteGeneBankMenuSwitch();
        recipeUnlockTickCounter++;
        if(recipeUnlockTickCounter>=nextGeneRecipeUnlockTick)
        {
            nextGeneRecipeUnlockTick=recipeUnlockTickCounter+60;
            if(!recipeSyncRequested)EnsureGeneEngineeringRecipesUnlocked();
        }
    }

    private void OnInventoryChanged(object? sender,InventoryChangedEventArgs e)
    {
        codexRuntime?.OnInventoryChanged(e);
        geneBankRuntime?.OnInventoryChanged(e);
        breedingRuntime?.OnInventoryChanged(e);
        engineeringRuntime?.OnInventoryChanged(e);
        varietyRuntime?.OnInventoryChanged(e);
    }

    private void OnModMessageReceived(object? sender,ModMessageReceivedEventArgs e)
    {
        codexRuntime?.OnModMessageReceived(e);
        geneBankRuntime?.OnModMessageReceived(e);
        breedingRuntime?.OnModMessageReceived(e);
    }

    private void OnPeerConnected(object? sender,PeerConnectedEventArgs e)
    {
        codexRuntime?.OnPeerConnected(e);
        geneBankRuntime?.OnPeerConnected(e);
        breedingRuntime?.OnPeerConnected(e);
    }

    private void OnButtonPressed(object? sender,ButtonPressedEventArgs e)
    {
        if(initializationFailed||!runtimeReady||hostApi==null||!Context.IsWorldReady)return;
        if(!Game1.player.IsLocalPlayer)return;
        // 背包/箱子打开时仅放行遗传详情检视键；世界行为与其他快捷键在菜单打开期间保持原样不触发。
        if(MatchKey(config.InspectKey,BaseConfig.DefaultInspectKey,e.Button))
        {
            if(TryOpenMaterialDetail(out var inspectMessage))
            {
                Helper.Input.Suppress(e.Button);
                Monitor.Log("Material detail opened.",LogLevel.Trace);
            }
            else if(!string.IsNullOrWhiteSpace(inspectMessage))
            {
                Monitor.Log($"Material detail unavailable: {inspectMessage}",LogLevel.Trace);
                Game1.addHUDMessage(new HUDMessage(inspectMessage));
            }
            return;
        }
        if(Game1.activeClickableMenu!=null)return;
        if(MatchKey(config.UprootKey,BaseConfig.DefaultUprootKey,e.Button)&&
            ModifierDown(config.UprootModifier,BaseConfig.DefaultUprootModifier)&&
            breedingRuntime!=null&&breedingRuntime.TryHandleUproot(e,out var uprootMessage))
        {
            Helper.Input.Suppress(e.Button);
            if(!string.IsNullOrWhiteSpace(uprootMessage))
            {
                if(uprootMessage==Helper.Translation.Get("workbench.action.uproot.success"))
                    Game1.addHUDMessage(new HUDMessage(uprootMessage));
                else Game1.showRedMessage(uprootMessage);
            }
            return;
        }
        if(e.Button.IsActionButton()&&WorkbenchContent.TryGetTargetWorkbench(e,out _))
        {
            Helper.Input.Suppress(e.Button);
            if(TryOpenBreedingWorkbench(out var workbenchMessage))
            {
                Monitor.Log("Breeding workbench opened.",LogLevel.Trace);
            }
            else if(!string.IsNullOrWhiteSpace(workbenchMessage))
            {
                Monitor.Log($"Breeding workbench unavailable: {workbenchMessage}",LogLevel.Trace);
                Game1.addHUDMessage(new HUDMessage(workbenchMessage,3500f,fadeIn:true){noIcon=true});
            }
            return;
        }
        if(e.Button.IsActionButton()&&WorkbenchContent.TryGetTargetGeneWorkbench(e,out _))
        {
            Helper.Input.Suppress(e.Button);
            if(TryOpenGeneWorkbench(out var geneMessage))
            {
                Monitor.Log("Gene engineering workbench opened.",LogLevel.Trace);
            }
            else
            {
                string notice=Helper.Translation.Get(EngineeringContent.GeneWorkbenchPendingNoticeKey).ToString();
                if(!string.IsNullOrWhiteSpace(geneMessage)&&!geneMessage.StartsWith("(no translation:",StringComparison.Ordinal))
                    notice=geneMessage;
                if(!string.IsNullOrWhiteSpace(notice))
                    Game1.addHUDMessage(new HUDMessage(notice,3500f,fadeIn:true){noIcon=true});
                if(!string.IsNullOrWhiteSpace(geneMessage))
                    Monitor.Log($"Gene engineering workbench unavailable: {geneMessage}",LogLevel.Trace);
            }
            return;
        }
        if(e.Button.IsActionButton()&&Game1.player.CurrentItem is Item heldSeedling&&
            heldSeedling.ItemId.StartsWith(BaseOfficialContent.SeedlingItemPrefix,StringComparison.Ordinal)&&
            !IsTechnologyUnlocked(TechnologyKey.BreedingWorkbench,out var plantingCondition))
        {
            Helper.Input.Suppress(e.Button);
            string locked=string.Format(System.Globalization.CultureInfo.InvariantCulture,
                Helper.Translation.Get("workbench.error.plant_locked").ToString(),plantingCondition);
            Game1.addHUDMessage(new HUDMessage(locked,3500f,fadeIn:true){noIcon=true});
            return;
        }
        if(MatchKey(config.OpenCodexKey,BaseConfig.DefaultOpenCodexKey,e.Button))
        {
            if(TryOpenCodex(out var message))
            {
                Helper.Input.Suppress(e.Button);
                Monitor.Log("Genetics codex opened.",LogLevel.Trace);
            }
            else if(!string.IsNullOrWhiteSpace(message))
            {
                Monitor.Log($"Genetics codex unavailable: {message}",LogLevel.Trace);
            }
            return;
        }
        if(MatchKey(config.OpenGeneBankKey,BaseConfig.DefaultOpenGeneBankKey,e.Button))
        {
            if(TryOpenGeneBank(out var message))
            {
                Helper.Input.Suppress(e.Button);
                Monitor.Log("Germplasm bank opened.",LogLevel.Trace);
            }
            else if(!string.IsNullOrWhiteSpace(message))
            {
                Monitor.Log($"Germplasm bank unavailable: {message}",LogLevel.Trace);
            }
        }
    }

    private void OnRenderedHud(object? sender,RenderedHudEventArgs e)=>worldCropTooltip?.Draw(e);

    private void OnRendering(object? sender,RenderingEventArgs e)=>TooltipAvoidance.BeginFrame();

    private static bool MatchKey(string? configured,string fallback,SButton button)
    {
        if(Enum.TryParse<SButton>(string.IsNullOrWhiteSpace(configured)?fallback:configured.Trim(),true,out var parsed))
            return parsed==button;
        if(Enum.TryParse<SButton>(fallback,true,out var defaultValue))
            return defaultValue==button;
        return false;
    }

    private bool ModifierDown(string? configured,string fallback)
    {
        string name=string.IsNullOrWhiteSpace(configured)?fallback:configured.Trim();
        if(string.Equals(name,"None",StringComparison.OrdinalIgnoreCase))return true;
        if(!Enum.TryParse<SButton>(name,true,out var button))return false;
        return Helper.Input.IsDown(button);
    }

    private bool TryOpenBreedingWorkbench(out string message)
    {
        message=string.Empty;
        if(initializationFailed||!runtimeReady||hostApi==null||browserUi==null||breedingRuntime==null)
        {
            message="Base runtime or UI is not initialized.";
            return false;
        }
        if(!Context.IsWorldReady)
        {
            message="Open the breeding workbench after a save has been loaded.";
            return false;
        }
        if(!IsTechnologyUnlocked(TechnologyKey.BreedingWorkbench,out var breedingCondition))
        {
            message=string.Format(System.Globalization.CultureInfo.InvariantCulture,
                Helper.Translation.Get("workbench.unlock.locked").ToString(),breedingCondition);
            return false;
        }
        breedingRuntime.EnsureRecipeStateSynchronized();
        var viewModel=breedingRuntime.CreateViewModel();
        var opened=browserUi.OpenBreedingWorkbench(viewModel,Context.IsWorldReady);
        message=opened.Message;
        return opened.Success;
    }

    private bool TryOpenGeneWorkbench(out string message)
    {
        message=string.Empty;
        if(initializationFailed||!runtimeReady||hostApi==null||browserUi==null||engineeringRuntime==null)
        {
            message="Base runtime or UI is not initialized.";
            return false;
        }
        if(!Context.IsWorldReady)
        {
            message="Open the gene engineering workbench after a save has been loaded.";
            return false;
        }
        if(!IsTechnologyUnlocked(TechnologyKey.GeneEngineeringBasic,out var engineeringCondition))
        {
            message=string.Format(System.Globalization.CultureInfo.InvariantCulture,
                Helper.Translation.Get("gene_workbench.interaction.locked").ToString(),engineeringCondition);
            return false;
        }
        EnsureGeneEngineeringRecipesUnlocked(force:true);
        var viewModel=engineeringRuntime.CreateGameteViewModel();
        var opened=browserUi.OpenGameteEngineeringWorkbench(viewModel,Context.IsWorldReady);
        message=opened.Message;
        return opened.Success;
    }

    private bool TryOpenCodex(out string message)
    {
        message=string.Empty;
        if(initializationFailed||!runtimeReady||hostApi==null||browserUi==null)
        {
            message="Base runtime or UI is not initialized.";
            return false;
        }
        if(!Context.IsWorldReady)
        {
            message="Open the genetics codex after a save has been loaded.";
            return false;
        }
        var viewModel=codexRuntime?.CreateCodexViewModel(out message);
        if(viewModel==null)return false;
        var opened=browserUi.OpenCodex(viewModel,Context.IsWorldReady);
        message=opened.Message;
        return opened.Success;
    }

    private bool TryOpenMaterialDetail(out string message)
    {
        message=string.Empty;
        if(initializationFailed||!runtimeReady||hostApi==null||browserUi==null||codexRuntime==null)
        {
            message=Helper.Translation.Get("codex.inspect.not-ready");
            return false;
        }
        if(!Context.IsWorldReady)
        {
            message=Helper.Translation.Get("codex.inspect.requires-save");
            return false;
        }
        var target=codexRuntime.ResolveInspectTarget();
        if(target==null)
        {
            message=Helper.Translation.Get(MaterialInspectDecision.NoTargetMessageKey);
            return false;
        }
        var detail=codexRuntime.BuildMaterialDetail(target,out message);
        if(detail==null)return false;
        // 背包或箱子打开时保留原菜单引用（不调用 exitThisMenu 销毁），关闭详情后恢复原界面。
        var inventoryOpen=CodexRuntime.IsVanillaInspectMenuOpen();
        var opened=browserUi.OpenMaterialDetail(detail,Context.IsWorldReady,replaceExistingMenu:true,
            returnMenu:inventoryOpen?Game1.activeClickableMenu:null);
        message=opened.Message;
        return opened.Success;
    }

    /// <summary>将种质资源库切换延迟到下一次 UpdateTicked，避免在旧菜单点击事件中同步销毁并重建菜单。</summary>
    private void RequestGeneBankMenuSwitch()=>pendingGeneBankMenuSwitch=true;

    private void CompleteGeneBankMenuSwitch()
    {
        pendingGeneBankMenuSwitch=false;
        browserUi?.CloseActiveMenu();
        if(!TryOpenGeneBank(out var bankMessage)&&!string.IsNullOrWhiteSpace(bankMessage))
            Monitor.Log($"Germplasm bank unavailable: {bankMessage}",LogLevel.Trace);
    }

    private bool TryOpenGeneBank(out string message)
    {
        message=string.Empty;
        if(initializationFailed||!runtimeReady||hostApi==null||browserUi==null||geneBankRuntime==null||
            geneBankApi==null)
        {
            message="Base runtime or UI is not initialized.";
            return false;
        }
        if(!Context.IsWorldReady)
        {
            message="Open the germplasm bank after a save has been loaded.";
            return false;
        }
        var viewModel=geneBankRuntime.CreateViewModel();
        var opened=browserUi.OpenGeneBank(viewModel,Context.IsWorldReady);
        message=opened.Message;
        return opened.Success;
    }
}
