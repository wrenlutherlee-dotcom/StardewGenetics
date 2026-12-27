using StardewGenetics.Core.Api;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>启动回调按所有者排序执行；失败时不发布候选核心。</summary>
public sealed class StartupApi : IGeneticsHostApi, IGeneticsHostEntityInspection, IGeneticsHostMaterialEligibility,
    IGeneticsHostGeneBank, IGeneticsHostBreeding,
    IGeneticsHostGameplayPolicies, IGeneticsHostEngineering, IGeneticsHostFounderSources, IGeneticsHostMarketPricing,
    IGeneticsHostHarvestTraits, IGeneticsHostSeedPricing, IGeneticsHostCommissions, IGeneticsHostCropEnvironment
{
    private const HostApiCapabilities SupportedCapabilities=
        HostApiCapabilities.Query|HostApiCapabilities.Definitions|HostApiCapabilities.StartupRegistration|
        HostApiCapabilities.AuthorizedInventoryView|HostApiCapabilities.EventSubscription|
        HostApiCapabilities.SaveStatus|HostApiCapabilities.HostOperations|HostApiCapabilities.Resources|
        HostApiCapabilities.EntityInspection|HostApiCapabilities.GeneBank|HostApiCapabilities.Breeding|
        HostApiCapabilities.GameplayPolicies|HostApiCapabilities.Engineering|
        HostApiCapabilities.EngineeringCarrierProjection|HostApiCapabilities.EngineeringPhenotypePrediction|
        HostApiCapabilities.FounderSources|HostApiCapabilities.MarketPricing|HostApiCapabilities.HarvestTraits|
        HostApiCapabilities.MaterialEligibility|HostApiCapabilities.SeedPricing|HostApiCapabilities.Commissions|
        HostApiCapabilities.GameteEngineering|HostApiCapabilities.CropEnvironment;
    private readonly Func<string,bool> installed;
    private readonly Func<HostAuthorizedInventoryView?>? authorizedView;
    private readonly Func<bool>? requestViewRefresh;
    private readonly Func<bool>? isInitialized;
    private readonly Func<bool>? saveSessionAvailable;
    private readonly Func<bool>? canWrite;
    private readonly Func<HostMultiplayerRole>? role;
    private readonly Func<HostOperationRequest,HostOperationResult>? submitOperation;
    private readonly Func<string,IGeneticsResources?>? resourcesForOwner;
    private readonly Func<string,object?,HostMaterialEntityLookup>? inspectEntity;
    private readonly Func<string,object?,HostMaterialUse,HostMaterialEligibility>? materialEligibility;
    private readonly Func<string,string,HostMaterialUse,HostMaterialEligibility>? geneBankMaterialEligibility;
    private readonly Func<long>? inspectionRevision;
    private readonly Func<string,HostGeneBankSnapshot>? geneBankSnapshot;
    private readonly Func<string,HostGeneBankRequest,HostGeneBankOperationResult>? geneBankOperation;
    private readonly Func<string,HostGeneBankCarrierFilter?,HostGeneBankCarrierQueryResult>? geneBankCarrierQuery;
    private readonly Func<string,HostBreedingSnapshot>? breedingSnapshot;
    private readonly Func<string,HostBreedingRequest,HostBreedingOperationResult>? breedingOperation;
    private readonly Func<string,HostGameplayPreviewRequest?,HostGameplayQuoteResult>? gameplayPreview;
    private readonly Func<string,HostEngineeringRequest?,HostEngineeringPreviewResult>? engineeringPreview;
    private readonly Func<string,HostEngineeringRequest?,HostEngineeringOperationResult>? engineeringOperation;
    private readonly Func<HostEngineeringCarrierFilter?,HostEngineeringCarrierQueryResult>? playerCarrierQuery;
    private readonly Func<string,HostCommissionConsumeRequest?,HostCommissionConsumeResult>? commissionConsume;
    private readonly Func<string,HostCommissionDepositRequest?,HostCommissionDepositResult>? commissionDeposit;
    private readonly Func<string,HostCommissionEscrowRequest?,HostCommissionEscrowResult>? commissionEscrow;
    private readonly Dictionary<string,(string Key,HostEngineeringOperationResult Result)> engineeringResults=new(StringComparer.Ordinal);
    private readonly HostGameplayPolicyRegistry policies=new();
    private readonly HostGameplayPolicyAccess policyAccess;
    private readonly HostFounderSourceRegistry founderSources=new();
    private readonly HostMarketPricingRegistry marketPricing=new();
    private readonly HostHarvestTraitRegistry harvestTraits=new();
    private readonly HostCropEnvironmentRegistry cropEnvironment=new();
    private readonly HostSeedValueRegistry seedPricing=new();
    private readonly HostNaturalPollinationSettingsRegistry naturalPollination=new();
    private readonly Action<string>? policyLog;
    private HostGameplayPolicyEngine? gameplayEngine;
    private readonly SortedDictionary<string,Action<IGeneticsRegistry>> callbacks=new(StringComparer.Ordinal);
    private readonly Dictionary<string,(string Key,HostOperationResult Result)> operationResults=new(StringComparer.Ordinal);
    private readonly Dictionary<string,(string Key,HostGeneBankOperationResult Result)> geneBankResults=new(StringComparer.Ordinal);
    private readonly Dictionary<string,(string Key,HostBreedingOperationResult Result)> breedingResults=new(StringComparer.Ordinal);
    private Action? authorizedInventoryViewChanged;
    private Action? registrationCompleted;
    private Action<HostSaveSessionState>? saveSessionChanged;
    private bool closed;
    private IGeneticsQuery? query;
    private GeneticEventDispatcher? eventDispatcher;
    private EventSession? eventSession;
    private bool eventActive;

    internal StartupApi(Func<string,bool> installed,
        Func<HostAuthorizedInventoryView?>? authorizedView=null,
        Func<bool>? requestViewRefresh=null,
        Func<bool>? isInitialized=null,
        Func<bool>? saveSessionAvailable=null,
        Func<bool>? canWrite=null,
        Func<HostMultiplayerRole>? role=null,
        Func<HostOperationRequest,HostOperationResult>? submitOperation=null,
        Func<string,IGeneticsResources?>? resourcesForOwner=null,
        Func<string,object?,HostMaterialEntityLookup>? inspectEntity=null,
        Func<long>? inspectionRevision=null,
        Func<string,HostGeneBankSnapshot>? geneBankSnapshot=null,
        Func<string,HostGeneBankRequest,HostGeneBankOperationResult>? geneBankOperation=null,
        Func<string,HostBreedingSnapshot>? breedingSnapshot=null,
        Func<string,HostBreedingRequest,HostBreedingOperationResult>? breedingOperation=null,
        Func<string,HostGameplayPreviewRequest?,HostGameplayQuoteResult>? gameplayPreview=null,
        Action<string>? policyLog=null,
        Func<string,HostEngineeringRequest?,HostEngineeringPreviewResult>? engineeringPreview=null,
        Func<string,HostEngineeringRequest?,HostEngineeringOperationResult>? engineeringOperation=null,
        Func<string,HostGeneBankCarrierFilter?,HostGeneBankCarrierQueryResult>? geneBankCarrierQuery=null,
        Func<HostEngineeringCarrierFilter?,HostEngineeringCarrierQueryResult>? playerCarrierQuery=null,
        Func<string,object?,HostMaterialUse,HostMaterialEligibility>? materialEligibility=null,
        Func<string,string,HostMaterialUse,HostMaterialEligibility>? geneBankMaterialEligibility=null,
        Func<string,HostCommissionConsumeRequest?,HostCommissionConsumeResult>? commissionConsume=null,
        Func<string,HostCommissionDepositRequest?,HostCommissionDepositResult>? commissionDeposit=null,
        Func<string,HostCommissionEscrowRequest?,HostCommissionEscrowResult>? commissionEscrow=null)
    {
        this.installed=installed;
        this.commissionConsume=commissionConsume;
        this.commissionDeposit=commissionDeposit;
        this.commissionEscrow=commissionEscrow;
        this.gameplayPreview=gameplayPreview;
        this.engineeringPreview=engineeringPreview;
        this.engineeringOperation=engineeringOperation;
        this.playerCarrierQuery=playerCarrierQuery;
        this.policyLog=policyLog;
        policyAccess=new HostGameplayPolicyAccess(policies,installed);
        this.authorizedView=authorizedView;
        this.requestViewRefresh=requestViewRefresh;
        this.isInitialized=isInitialized;
        this.saveSessionAvailable=saveSessionAvailable;
        this.canWrite=canWrite;
        this.role=role;
        this.submitOperation=submitOperation;
        this.resourcesForOwner=resourcesForOwner;
        this.inspectEntity=inspectEntity;
        this.materialEligibility=materialEligibility;
        this.geneBankMaterialEligibility=geneBankMaterialEligibility;
        this.inspectionRevision=inspectionRevision;
        this.geneBankSnapshot=geneBankSnapshot;
        this.geneBankOperation=geneBankOperation;
        this.geneBankCarrierQuery=geneBankCarrierQuery;
        this.breedingSnapshot=breedingSnapshot;
        this.breedingOperation=breedingOperation;
    }
    /// <summary>只读实体解析当前代次；读取失败时返回零以迫使调用方丢弃缓存。</summary>
    public long InspectionRevision
    {
        get
        {
            try{return inspectionRevision?.Invoke()??0;}
            catch{return 0;}
        }
    }
    /// <summary>按已安装所有者权限只读检查实体；未授权、未初始化或无处理器时安全拒绝。</summary>
    public HostMaterialEntityLookup InspectEntity(string ownerId,object? entity)
    {
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))
            return new(HostMaterialLookupStatus.Unauthorized);
        if(!IsInitialized)return new(HostMaterialLookupStatus.Unavailable);
        if(inspectEntity==null)return new(HostMaterialLookupStatus.UnsupportedEntity);
        try{return inspectEntity(ownerId,entity)??new(HostMaterialLookupStatus.Unavailable);}
        catch(InvalidOperationException){return new(HostMaterialLookupStatus.Unavailable);}
        catch(ArgumentException){return new(HostMaterialLookupStatus.Unavailable);}
    }
    /// <summary>只读查询本地实体对指定玩法用途的材料资格；无写入、事务授权或跨玩家权限。</summary>
    public HostMaterialEligibility QueryMaterialEligibility(string ownerId,object? entity,HostMaterialUse use)
    {
        HostMaterialEligibility Fail(HostMaterialLookupStatus status,string reason)=>
            HostMaterialEligibilityLogic.Fail(new HostMaterialEntityLookup(status),false,reason);
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))
            return Fail(HostMaterialLookupStatus.Unauthorized,"host.owner.unauthorized");
        if(!IsInitialized)return Fail(HostMaterialLookupStatus.Unavailable,"host.api.uninitialized");
        if(!Enum.IsDefined(typeof(HostMaterialUse),use))
            return Fail(HostMaterialLookupStatus.Unavailable,HostMaterialEligibilityLogic.ReasonInvalidRequest);
        if(materialEligibility==null)
            return Fail(HostMaterialLookupStatus.UnsupportedEntity,HostMaterialEligibilityLogic.ReasonUnsupportedEntity);
        try
        {
            return materialEligibility(ownerId,entity,use)??
                Fail(HostMaterialLookupStatus.Unavailable,HostMaterialEligibilityLogic.ReasonUnavailable);
        }
        catch(InvalidOperationException)
        {
            return Fail(HostMaterialLookupStatus.Unavailable,HostMaterialEligibilityLogic.ReasonUnavailable);
        }
        catch(ArgumentException)
        {
            return Fail(HostMaterialLookupStatus.Unavailable,HostMaterialEligibilityLogic.ReasonUnavailable);
        }
    }
    /// <summary>只读查询当前存档种质库记录对指定玩法用途的材料资格；无写入或跨玩家权限。</summary>
    public HostMaterialEligibility QueryGeneBankMaterialEligibility(string ownerId,string recordId,HostMaterialUse use)
    {
        HostMaterialEligibility Fail(HostMaterialLookupStatus status,string reason)=>
            HostMaterialEligibilityLogic.Fail(new HostMaterialEntityLookup(status),false,reason);
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))
            return Fail(HostMaterialLookupStatus.Unauthorized,"host.owner.unauthorized");
        if(!IsInitialized)return Fail(HostMaterialLookupStatus.Unavailable,"host.api.uninitialized");
        if(!Enum.IsDefined(typeof(HostMaterialUse),use)||string.IsNullOrWhiteSpace(recordId))
            return Fail(HostMaterialLookupStatus.Unavailable,HostMaterialEligibilityLogic.ReasonInvalidRequest);
        if(geneBankMaterialEligibility==null)
            return Fail(HostMaterialLookupStatus.Unavailable,HostMaterialEligibilityLogic.ReasonUnavailable);
        try
        {
            return geneBankMaterialEligibility(ownerId,recordId,use)??
                Fail(HostMaterialLookupStatus.Unavailable,HostMaterialEligibilityLogic.ReasonUnavailable);
        }
        catch(InvalidOperationException)
        {
            return Fail(HostMaterialLookupStatus.Unavailable,HostMaterialEligibilityLogic.ReasonUnavailable);
        }
        catch(ArgumentException)
        {
            return Fail(HostMaterialLookupStatus.Unavailable,HostMaterialEligibilityLogic.ReasonUnavailable);
        }
    }
    public string ApiVersion=>GeneticsApiVersion.Current;
    public HostApiStatus GetStatus()
    {
        bool initialized=IsInitialized;
        bool saveAvailable=initialized&&(saveSessionAvailable?.Invoke()??false);
        bool write=initialized&&(canWrite?.Invoke()??false);
        return new(ApiVersion,SupportedCapabilities,initialized,saveAvailable,write,
            role?.Invoke()??HostMultiplayerRole.Unknown,false);
    }
    public bool RegisterStartup(string ownerId,Action<IGeneticsRegistry> register)
    {
        if(closed||string.IsNullOrWhiteSpace(ownerId)||register==null||!installed(ownerId))return false;
        return callbacks.TryAdd(ownerId,register);
    }
    /// <summary>注册唯一来源映射解析器；仅已安装所有者可注册，重复注册或中止后明确失败，不覆盖既有解析器。</summary>
    public HostFounderSourceRegistrationStatus RegisterFounderSourceResolver(string ownerId,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolve)=>
        founderSources.Register(ownerId,resolve,installed);
    /// <summary>Host 内部调用已注册来源解析器；无解析器或无匹配返回 Default，异常/非法结果返回 Failed。</summary>
    internal HostFounderSourceResolution ResolveFounderSource(HostFounderSourceRequest? request)=>
        founderSources.Resolve(request);
    /// <summary>B9.4 注册市场价值效果策略；仅启动冻结前有效，不覆盖既有策略。</summary>
    public HostMarketPricingRegistrationStatus RegisterMarketValuePolicy(string ownerId,
        HostMarketValuePolicyDefinition? policy)=>
        marketPricing.Register(ownerId,policy,installed);
    /// <summary>B9.4 读取已注册市场价值效果策略快照；未安装所有者返回 null。</summary>
    public HostMarketValuePolicySnapshot? GetMarketValuePolicies(string ownerId)
    {
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))return null;
        return marketPricing.Snapshot();
    }
    /// <summary>冻结后的市场价值效果 ID 集合；供 Host 售价读取层单次解析使用。</summary>
    internal IReadOnlySet<string> MarketValueEffectIds=>marketPricing.EffectIds;
    /// <summary>Alpha R5 注册种子繁育价值策略；仅启动冻结前有效，全局最多一个策略。</summary>
    public HostMarketPricingRegistrationStatus RegisterSeedValuePolicy(string ownerId,
        HostSeedValuePolicyDefinition? policy,Func<HostSeedValueRequest,double?>? evaluate,
        Func<long>? revisionProvider=null)=>
        seedPricing.Register(ownerId,policy,evaluate,revisionProvider,installed);
    /// <summary>Alpha R5 读取已冻结的种子繁育价值策略快照；未安装所有者返回 null。</summary>
    public HostSeedValuePolicySnapshot? GetSeedValuePolicy(string ownerId)
    {
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))return null;
        return seedPricing.Snapshot();
    }
    /// <summary>冻结后的种子繁育价值纯计算回调；供 Host 售价读取层使用。</summary>
    internal Func<HostSeedValueRequest,double?>? SeedValueResolver=>seedPricing.Resolver;
    /// <summary>冻结后的种子繁育价值策略修订读取器；变化时使售价缓存失效。</summary>
    internal Func<long>? SeedValueRevisionProvider=>seedPricing.RevisionProvider;
    /// <summary>B9.5 注册收获遗传性状策略；仅启动冻结前有效，不覆盖既有策略。</summary>
    public HostHarvestTraitRegistrationStatus RegisterHarvestTraitPolicy(string ownerId,
        HostHarvestTraitPolicyDefinition? policy)=>
        harvestTraits.Register(ownerId,policy,installed);
    /// <summary>B9.5 读取已注册收获遗传性状策略快照；未安装所有者返回 null。</summary>
    public HostHarvestTraitPolicySnapshot? GetHarvestTraitPolicies(string ownerId)
    {
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))return null;
        return harvestTraits.Snapshot();
    }
    /// <summary>冻结后的额外产量效果 ID 集合；供 Host 收获预检单次解析使用。</summary>
    internal IReadOnlySet<string> YieldBonusEffectIds=>harvestTraits.YieldEffectIds;
    /// <summary>冻结后的再生速度效果 ID 集合；供 Host 收获预检单次解析使用。</summary>
    internal IReadOnlySet<string> RegrowthSpeedEffectIds=>harvestTraits.RegrowthEffectIds;
    /// <summary>冻结后的持续收获效果 ID 集合；供 Host 收获预检单次解析使用。</summary>
    internal IReadOnlySet<string> ContinuousHarvestEffectIds=>harvestTraits.ContinuousHarvestEffectIds;
    /// <summary>冻结后的抗鸟害效果 ID 集合；供 Host 乌鸦侵害分支单次解析使用。</summary>
    internal IReadOnlySet<string> BirdResistanceEffectIds=>harvestTraits.BirdResistanceEffectIds;
    /// <summary>Alpha.5-C 注册作物环境策略；仅启动冻结前有效，每所有者单策略且效果 ID 全局唯一。</summary>
    public HostCropEnvironmentRegistrationStatus RegisterCropEnvironmentPolicy(string ownerId,
        HostCropEnvironmentPolicyDefinition? policy)=>
        cropEnvironment.Register(ownerId,policy,installed);
    /// <summary>Alpha.5-C 读取已注册作物环境策略快照；未安装所有者返回 null。</summary>
    public HostCropEnvironmentPolicySnapshot? GetCropEnvironmentPolicies(string ownerId)
    {
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))return null;
        return cropEnvironment.Snapshot();
    }
    /// <summary>冻结后的作物环境策略集合；供 Host 季节、种植与每日水分路径复用同一规则来源。</summary>
    internal IReadOnlyList<HostCropEnvironmentPolicyDefinition> CropEnvironmentPolicies=>cropEnvironment.Policies;
    /// <summary>Alpha R2 注册自然授粉基础成功率与最终上限；仅启动冻结前有效，不覆盖既有设置。</summary>
    public HostNaturalPollinationSettingsRegistrationStatus RegisterNaturalPollinationSettings(string ownerId,
        HostNaturalPollinationSettings? settings)=>
        naturalPollination.Register(ownerId,settings,installed);
    /// <summary>Alpha R2 读取已注册的自然授粉设置副本；未注册或未授权返回 null。</summary>
    public HostNaturalPollinationSettings? GetNaturalPollinationSettings(string ownerId)
    {
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))return null;
        return naturalPollination.Get(ownerId);
    }
    /// <summary>当前生效的自然授粉设置副本；无注册时回退内置默认 15% / 50%。</summary>
    internal HostNaturalPollinationSettings NaturalPollinationSettings=>naturalPollination.Effective;
    /// <summary>按已安装所有者权限读取当前存档权威种质库快照；客机、未初始化或无存档时安全拒绝。</summary>
    public HostGeneBankSnapshot GetGeneBank(string ownerId)
    {
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))
            return new(HostGeneBankReadStatus.Unauthorized,"host.owner.unauthorized");
        if(!IsInitialized)return new(HostGeneBankReadStatus.Uninitialized,"host.api.uninitialized");
        var currentRole=role?.Invoke()??HostMultiplayerRole.Unknown;
        if(currentRole==HostMultiplayerRole.Guest)
            return new(HostGeneBankReadStatus.Unauthorized,"host.main_player_required");
        if(currentRole==HostMultiplayerRole.Unknown)
            return new(HostGeneBankReadStatus.Unavailable,"host.world.unavailable");
        if(saveSessionAvailable?.Invoke()!=true)
            return new(HostGeneBankReadStatus.Unavailable,"host.save.unavailable");
        if(geneBankSnapshot==null)
            return new(HostGeneBankReadStatus.Unavailable,"host.bank.unsupported");
        try{return geneBankSnapshot(ownerId)??new(HostGeneBankReadStatus.Unavailable,"host.bank.unavailable");}
        catch(InvalidOperationException){return new(HostGeneBankReadStatus.Unavailable,"host.bank.unavailable");}
        catch(ArgumentException){return new(HostGeneBankReadStatus.Unavailable,"host.bank.unavailable");}
    }
    /// <summary>B6.3 按可见性档位只读查询/筛选种质库已装载载体；客机/未授权/未就绪安全拒绝。</summary>
    public HostGeneBankCarrierQueryResult QueryGeneBankCarriers(string ownerId,HostGeneBankCarrierFilter? filter)
    {
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))
            return new(HostGeneBankReadStatus.Unauthorized,"host.owner.unauthorized");
        if(!IsInitialized)return new(HostGeneBankReadStatus.Uninitialized,"host.api.uninitialized");
        var currentRole=role?.Invoke()??HostMultiplayerRole.Unknown;
        if(currentRole==HostMultiplayerRole.Guest)
            return new(HostGeneBankReadStatus.Unauthorized,"host.main_player_required");
        if(currentRole==HostMultiplayerRole.Unknown)
            return new(HostGeneBankReadStatus.Unavailable,"host.world.unavailable");
        if(saveSessionAvailable?.Invoke()!=true)
            return new(HostGeneBankReadStatus.Unavailable,"host.save.unavailable");
        if(geneBankCarrierQuery==null)
            return new(HostGeneBankReadStatus.Unavailable,"host.bank.unsupported");
        try{return geneBankCarrierQuery(ownerId,filter)??new(HostGeneBankReadStatus.Unavailable,"host.bank.unavailable");}
        catch(InvalidOperationException){return new(HostGeneBankReadStatus.Unavailable,"host.bank.unavailable");}
        catch(ArgumentException){return new(HostGeneBankReadStatus.Unavailable,"host.bank.unavailable");}
    }
    /// <summary>
    /// B6.5 只读查询当前主机玩家背包已装载载体；客机、未安装所有者、未初始化、无存档或未支持时安全拒绝。
    /// </summary>
    public HostEngineeringCarrierQueryResult QueryPlayerCarriers(string ownerId,HostEngineeringCarrierFilter? filter)
    {
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))
            return new(HostEngineeringCarrierQueryStatus.Unauthorized,"host.owner.unauthorized");
        if(!IsInitialized)
            return new(HostEngineeringCarrierQueryStatus.Uninitialized,"host.api.uninitialized");
        var currentRole=role?.Invoke()??HostMultiplayerRole.Unknown;
        if(currentRole==HostMultiplayerRole.Guest)
            return new(HostEngineeringCarrierQueryStatus.Unauthorized,"host.main_player_required");
        if(currentRole==HostMultiplayerRole.Unknown)
            return new(HostEngineeringCarrierQueryStatus.Unavailable,"host.world.unavailable");
        if(saveSessionAvailable?.Invoke()!=true)
            return new(HostEngineeringCarrierQueryStatus.Unavailable,"host.save.unavailable");
        if(playerCarrierQuery==null)
            return new(HostEngineeringCarrierQueryStatus.Unavailable,
                "host.engineering.carrier_query.unsupported");
        try
        {
            return playerCarrierQuery(filter)??new HostEngineeringCarrierQueryResult(
                HostEngineeringCarrierQueryStatus.Unavailable,"host.engineering.carrier_unavailable");
        }
        catch(InvalidOperationException)
        {
            return new HostEngineeringCarrierQueryResult(HostEngineeringCarrierQueryStatus.Unavailable,
                "host.engineering.carrier_unavailable");
        }
        catch(ArgumentException)
        {
            return new HostEngineeringCarrierQueryResult(HostEngineeringCarrierQueryStatus.Unavailable,
                "host.engineering.carrier_unavailable");
        }
    }

    /// <summary>提交受验证的种质库操作；重复请求按请求标识与规范化内容幂等。</summary>
    public HostGeneBankOperationResult SubmitGeneBankOperation(string ownerId,HostGeneBankRequest? request)
    {
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))
            return new(HostOperationStatus.Unauthorized,"host.owner.unauthorized");
        if(request==null||string.IsNullOrWhiteSpace(request.RequestId))
            return new(HostOperationStatus.InvalidRequest,"host.request.invalid");
        if(!IsInitialized)return new(HostOperationStatus.Uninitialized,"host.api.uninitialized");
        var currentRole=role?.Invoke()??HostMultiplayerRole.Unknown;
        if(currentRole==HostMultiplayerRole.Guest)
            return new(HostOperationStatus.Unauthorized,"host.main_player_required");
        if(currentRole==HostMultiplayerRole.Unknown)
            return new(HostOperationStatus.Unavailable,"host.world.unavailable");
        if(saveSessionAvailable?.Invoke()!=true)
            return new(HostOperationStatus.Unavailable,"host.save.unavailable");
        if(canWrite?.Invoke()!=true)
            return new(HostOperationStatus.Unavailable,"host.write.unavailable");
        string key=HostGeneBankRequestFingerprint.Compute(request);
        if(geneBankResults.TryGetValue(request.RequestId,out var previous))
        {
            if(previous.Key!=key)
                return new(HostOperationStatus.Rejected,"host.request.conflict");
            return previous.Result.Status==HostOperationStatus.Completed
                ?previous.Result with {Status=HostOperationStatus.Reused}
                :previous.Result;
        }
        if(geneBankOperation==null)
            return new(HostOperationStatus.Unsupported,"host.operation.unsupported");
        HostGeneBankOperationResult result;
        try
        {
            result=geneBankOperation(ownerId,request)??new(HostOperationStatus.Rejected,"host.operation.empty_result");
        }
        catch(Exception)
        {
            return new(HostOperationStatus.Rejected,"host.operation.failed");
        }
        if(result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused or
            HostOperationStatus.Rejected or HostOperationStatus.RecoveryRequired)
        {
            if(geneBankResults.Count>=1024)geneBankResults.Clear();
            geneBankResults[request.RequestId]=(key,result);
        }
        return result;
    }
    /// <summary>按已安装所有者权限读取当前存档权威育种快照；客机、未初始化或无存档时安全拒绝。</summary>
    public HostBreedingSnapshot GetBreeding(string ownerId)
    {
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))
            return new(HostBreedingReadStatus.Unauthorized,"host.owner.unauthorized");
        if(!IsInitialized)return new(HostBreedingReadStatus.Uninitialized,"host.api.uninitialized");
        var currentRole=role?.Invoke()??HostMultiplayerRole.Unknown;
        if(currentRole==HostMultiplayerRole.Guest)
            return new(HostBreedingReadStatus.Unauthorized,"host.main_player_required");
        if(currentRole==HostMultiplayerRole.Unknown)
            return new(HostBreedingReadStatus.Unavailable,"host.world.unavailable");
        if(saveSessionAvailable?.Invoke()!=true)
            return new(HostBreedingReadStatus.Unavailable,"host.save.unavailable");
        if(breedingSnapshot==null)
            return new(HostBreedingReadStatus.Unavailable,"host.breeding.unsupported");
        try{return breedingSnapshot(ownerId)??new(HostBreedingReadStatus.Unavailable,"host.breeding.unavailable");}
        catch(InvalidOperationException){return new(HostBreedingReadStatus.Unavailable,"host.breeding.unavailable");}
        catch(ArgumentException){return new(HostBreedingReadStatus.Unavailable,"host.breeding.unavailable");}
    }
    /// <summary>提交受验证的育种操作；重复请求按请求标识与规范化内容幂等。</summary>
    public HostBreedingOperationResult SubmitBreedingOperation(string ownerId,HostBreedingRequest? request)
    {
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))
            return new(HostOperationStatus.Unauthorized,"host.owner.unauthorized");
        if(request==null||string.IsNullOrWhiteSpace(request.RequestId))
            return new(HostOperationStatus.InvalidRequest,"host.request.invalid");
        if(!IsInitialized)return new(HostOperationStatus.Uninitialized,"host.api.uninitialized");
        var currentRole=role?.Invoke()??HostMultiplayerRole.Unknown;
        if(currentRole==HostMultiplayerRole.Guest)
            return new(HostOperationStatus.Unauthorized,"host.main_player_required");
        if(currentRole==HostMultiplayerRole.Unknown)
            return new(HostOperationStatus.Unavailable,"host.world.unavailable");
        if(saveSessionAvailable?.Invoke()!=true)
            return new(HostOperationStatus.Unavailable,"host.save.unavailable");
        if(canWrite?.Invoke()!=true)
            return new(HostOperationStatus.Unavailable,"host.write.unavailable");
        string key=HostBreedingRequestFingerprint.Compute(request);
        if(breedingResults.TryGetValue(request.RequestId,out var previous))
        {
            if(previous.Key!=key)
                return new(HostOperationStatus.Rejected,"host.request.conflict");
            return previous.Result.Status==HostOperationStatus.Completed
                ?previous.Result with {Status=HostOperationStatus.Reused}
                :previous.Result;
        }
        if(breedingOperation==null)
            return new(HostOperationStatus.Unsupported,"host.operation.unsupported");
        HostBreedingOperationResult result;
        try
        {
            result=breedingOperation(ownerId,request)??new(HostOperationStatus.Rejected,"host.operation.empty_result");
        }
        catch(Exception)
        {
            return new(HostOperationStatus.Rejected,"host.operation.failed");
        }
        if(result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused or
            HostOperationStatus.Rejected or HostOperationStatus.RecoveryRequired)
        {
            if(breedingResults.Count>=1024)breedingResults.Clear();
            breedingResults[request.RequestId]=(key,result);
        }
        return result;
    }
    private HostOperationStatus? CommissionAccessStatus(string? ownerId,out string? error)
    {
        error=null;
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))
        {
            error="host.owner.unauthorized";
            return HostOperationStatus.Unauthorized;
        }
        if(!IsInitialized)
        {
            error="host.api.uninitialized";
            return HostOperationStatus.Uninitialized;
        }
        var currentRole=role?.Invoke()??HostMultiplayerRole.Unknown;
        if(currentRole==HostMultiplayerRole.Guest)
        {
            error="host.main_player_required";
            return HostOperationStatus.Unauthorized;
        }
        if(currentRole!=HostMultiplayerRole.SinglePlayer)
        {
            error="host.world.unavailable";
            return HostOperationStatus.Unavailable;
        }
        if(saveSessionAvailable?.Invoke()!=true)
        {
            error="host.save.unavailable";
            return HostOperationStatus.Unavailable;
        }
        if(canWrite?.Invoke()!=true)
        {
            error="host.write.unavailable";
            return HostOperationStatus.Unavailable;
        }
        return null;
    }

    /// <summary>Alpha R6 普通育种委托精确消耗；仅已验证的单人主机主玩家可用，失败不产生进度或副作用</summary>
    public HostCommissionConsumeResult ConsumeCommissionMaterial(string ownerId,HostCommissionConsumeRequest? request)
    {
        if(CommissionAccessStatus(ownerId,out var accessError) is { } access)
            return new(access,accessError);
        if(request==null||string.IsNullOrWhiteSpace(request.RequestId))
            return new(HostOperationStatus.InvalidRequest,"host.request.invalid");
        if(commissionConsume==null)
            return new(HostOperationStatus.Unsupported,"host.operation.unsupported");
        try{return commissionConsume(ownerId,request)??new(HostOperationStatus.Rejected,"host.commission.empty_result");}
        catch(Exception){return new(HostOperationStatus.Rejected,"host.commission.failed");}
    }

    /// <summary>Alpha R6 特别订单托管交付；仅已验证的单人主机主玩家可用，材料完整身份进入原版 donatedItems</summary>
    public HostCommissionDepositResult DepositCommissionToSpecialOrder(string ownerId,HostCommissionDepositRequest? request)
    {
        if(CommissionAccessStatus(ownerId,out var accessError) is { } access)
            return new(access,accessError);
        if(request==null||string.IsNullOrWhiteSpace(request.RequestId))
            return new(HostOperationStatus.InvalidRequest,"host.request.invalid");
        if(commissionDeposit==null)
            return new(HostOperationStatus.Unsupported,"host.operation.unsupported");
        try{return commissionDeposit(ownerId,request)??new(HostOperationStatus.Rejected,"host.commission.empty_result");}
        catch(Exception){return new(HostOperationStatus.Rejected,"host.commission.failed");}
    }

    /// <summary>Alpha R6 已完成特别订单托管消耗；仅已验证的单人主机主玩家可用，全部消耗成功后返回 Completed</summary>
    public HostCommissionEscrowResult ConsumeCompletedSpecialOrderEscrow(string ownerId,HostCommissionEscrowRequest? request)
    {
        if(CommissionAccessStatus(ownerId,out var accessError) is { } access)
            return new(access,accessError);
        if(request==null||string.IsNullOrWhiteSpace(request.OrderKey))
            return new(HostOperationStatus.InvalidRequest,"host.request.invalid");
        if(commissionEscrow==null)
            return new(HostOperationStatus.Unsupported,"host.operation.unsupported");
        try{return commissionEscrow(ownerId,request)??new(HostOperationStatus.Rejected,"host.commission.empty_result");}
        catch(Exception){return new(HostOperationStatus.Rejected,"host.commission.failed");}
    }
    public IGeneticsQuery? GetQuery()=>query;
    public IGeneticsResources? GetResources(string ownerId)
    {
        if(!IsInitialized||string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))return null;
        try{return resourcesForOwner?.Invoke(ownerId);}
        catch(InvalidOperationException){return null;}
        catch(ArgumentException){return null;}
    }
    public IReadOnlyList<SpeciesBinding>? GetMappings()=>query?.GetCatalog().Bindings;
    public IGeneticsEvents? GetEvents(string ownerId)
    {
        if(!IsInitialized||string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId)||
            eventSession==null||eventSession.IsClosed)return null;
        try{return eventSession.ForOwner(ownerId);}
        catch(InvalidOperationException){return null;}
    }
    public HostOperationResult SubmitOperation(HostOperationRequest request)
    {
        if(request==null||string.IsNullOrWhiteSpace(request.RequestId))
            return new(HostOperationStatus.InvalidRequest,"host.request.invalid");
        if(!IsInitialized)return new(HostOperationStatus.Uninitialized,"host.api.uninitialized");
        var currentRole=role?.Invoke()??HostMultiplayerRole.Unknown;
        if(currentRole==HostMultiplayerRole.Guest)
            return new(HostOperationStatus.Unauthorized,"host.main_player_required");
        if(currentRole==HostMultiplayerRole.Unknown)
            return new(HostOperationStatus.Unavailable,"host.world.unavailable");
        if(saveSessionAvailable?.Invoke()!=true)
            return new(HostOperationStatus.Unavailable,"host.save.unavailable");
        if(canWrite?.Invoke()!=true)
            return new(HostOperationStatus.Unavailable,"host.write.unavailable");
        bool hasSource=request.FounderSourceType!=null||request.FounderSourceId!=null;
        if(request.FounderPopulation!=null&&(request.Kind!=HostOperationKind.RegisterInventoryFounder||
            string.IsNullOrWhiteSpace(request.FounderPopulation)))
            return new(HostOperationStatus.InvalidRequest,"host.request.invalid");
        if(hasSource&&(request.Kind!=HostOperationKind.RegisterInventoryFounder||
            !HostFounderSourceIdentifier.TryNormalizeOptional(request.FounderSourceType,
                request.FounderSourceId,out _,out _)))
            return new(HostOperationStatus.InvalidRequest,"host.request.invalid");
        string key=RequestKey(request);
        if(operationResults.TryGetValue(request.RequestId,out var previous))
        {
            if(previous.Key!=key)return new(HostOperationStatus.Rejected,"host.request.conflict");
            return previous.Result.Status==HostOperationStatus.Completed
                ?previous.Result with {Status=HostOperationStatus.Reused}
                :previous.Result;
        }
        if(submitOperation==null)return new(HostOperationStatus.Unsupported,"host.operation.unsupported");
        HostOperationResult result;
        try{result=submitOperation(request)??new(HostOperationStatus.Rejected,"host.operation.empty_result");}
        catch(Exception){return new(HostOperationStatus.Rejected,"host.operation.failed");}
        if(result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused or
            HostOperationStatus.Rejected or HostOperationStatus.RecoveryRequired)
        {
            if(operationResults.Count>=1024)operationResults.Clear();
            operationResults[request.RequestId]=(key,result);
        }
        return result;
    }
    private static string RequestKey(HostOperationRequest request)
    {
        string key=$"{(int)request.Kind}|{request.SourceSlot}|{request.TargetSlot}|{request.Quantity}|"+
            (request.FounderPopulation==null?"-":
                "+"+request.FounderPopulation.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)+
                ":"+request.FounderPopulation);
        // 无来源旧请求保持原有键格式；来源上下文属于调用方请求语义，不包含运行时解析结果。
        if(request.FounderSourceType==null&&request.FounderSourceId==null)return key;
        string sourceType=request.FounderSourceType??string.Empty;
        return key+"|src|"+
            sourceType.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)+":"+sourceType+"|"+
            (request.FounderSourceId==null?"-":
                "+"+request.FounderSourceId.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)+
                ":"+request.FounderSourceId);
    }
    public HostAuthorizedInventoryView? GetAuthorizedInventoryView()=>authorizedView?.Invoke();
    public bool RequestAuthorizedInventoryViewRefresh()=>requestViewRefresh?.Invoke()==true;
    public event Action? AuthorizedInventoryViewChanged
    {
        add=>authorizedInventoryViewChanged+=value;
        remove=>authorizedInventoryViewChanged-=value;
    }
    /// <summary>启动注册、规则冻结及 Host 运行时初始化全部完成通知；只发布一次。</summary>
    public event Action? RegistrationCompleted
    {
        add=>registrationCompleted+=value;
        remove=>registrationCompleted-=value;
    }
    public event Action<HostSaveSessionState>? SaveSessionChanged
    {
        add=>saveSessionChanged+=value;
        remove=>saveSessionChanged-=value;
    }
    /// <summary>当前已冻结的玩法策略计算引擎；启动尚未完成或失败时为 null。</summary>
    internal HostGameplayPolicyEngine? GameplayPolicyEngine=>gameplayEngine;
    /// <summary>读取已注册基础规则与策略摘要；未授权返回 null。</summary>
    public HostGameplayPolicySnapshot? GetGameplayPolicies(string ownerId)
    {
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))return null;
        return policies.Snapshot();
    }
    /// <summary>在规则冻结前注册绑定所有者命名空间的基础规则与调整策略；冻结或中止后拒绝。</summary>
    public bool RegisterGameplayPolicies(string ownerId,Action<IGeneticsHostPolicyRegistry> register)=>
        policyAccess.Register(ownerId,register);
    /// <summary>按 Host 权威上下文无副作用预览玩法费用/消耗/产出；客机、未初始化或无存档安全拒绝。</summary>
    public HostGameplayQuoteResult PreviewGameplayOperation(string ownerId,HostGameplayPreviewRequest? request)
    {
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))
            return new(HostGameplayQuoteStatus.Unauthorized,"host.owner.unauthorized");
        if(request==null)
            return new(HostGameplayQuoteStatus.InvalidRequest,"host.request.invalid");
        if(!IsInitialized)
            return new(HostGameplayQuoteStatus.Uninitialized,"host.api.uninitialized");
        var currentRole=role?.Invoke()??HostMultiplayerRole.Unknown;
        if(currentRole==HostMultiplayerRole.Guest)
            return new(HostGameplayQuoteStatus.Unauthorized,"host.main_player_required");
        if(currentRole==HostMultiplayerRole.Unknown)
            return new(HostGameplayQuoteStatus.Unavailable,"host.world.unavailable");
        if(saveSessionAvailable?.Invoke()!=true)
            return new(HostGameplayQuoteStatus.Unavailable,"host.save.unavailable");
        if(gameplayPreview==null)
            return new(HostGameplayQuoteStatus.Unavailable,"host.gameplay_policy.unsupported");
        try
        {
            return gameplayPreview(ownerId,request)??new(HostGameplayQuoteStatus.Unavailable,
                "host.gameplay_policy.unavailable");
        }
        catch(InvalidOperationException){return new(HostGameplayQuoteStatus.Unavailable,"host.gameplay_policy.unavailable");}
        catch(ArgumentException){return new(HostGameplayQuoteStatus.Unavailable,"host.gameplay_policy.unavailable");}
    }
    /// <summary>B6.2 工程权威无副作用预览；客机、未安装所有者、未初始化或无存档安全拒绝</summary>
    public HostEngineeringPreviewResult PreviewEngineering(string ownerId,HostEngineeringRequest? request)
    {
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unauthorized,"host.owner.unauthorized");
        if(request==null||string.IsNullOrWhiteSpace(request.RequestId))
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.InvalidRequest,"host.request.invalid");
        if(!IsInitialized)
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Uninitialized,"host.api.uninitialized");
        var currentRole=role?.Invoke()??HostMultiplayerRole.Unknown;
        if(currentRole==HostMultiplayerRole.Guest)
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unauthorized,"host.main_player_required");
        if(currentRole==HostMultiplayerRole.Unknown)
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable,"host.world.unavailable");
        if(saveSessionAvailable?.Invoke()!=true)
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable,"host.save.unavailable");
        if(engineeringPreview==null)
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable,"host.engineering.unsupported");
        try
        {
            return engineeringPreview(ownerId,request)??new HostEngineeringPreviewResult(
                HostEngineeringPreviewStatus.Unavailable,"host.engineering.unavailable");
        }
        catch(InvalidOperationException)
        {
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable,"host.engineering.unavailable");
        }
        catch(ArgumentException)
        {
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable,"host.engineering.unavailable");
        }
    }

    /// <summary>B6.2 工程即时执行；同请求 ID 相同载荷复用已完成回执，不同载荷冲突拒绝</summary>
    public HostEngineeringOperationResult ExecuteEngineering(string ownerId,HostEngineeringRequest? request)
    {
        if(string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))
            return new HostEngineeringOperationResult(HostOperationStatus.Unauthorized,"host.owner.unauthorized");
        if(request==null||string.IsNullOrWhiteSpace(request.RequestId))
            return new HostEngineeringOperationResult(HostOperationStatus.InvalidRequest,"host.request.invalid");
        if(!IsInitialized)
            return new HostEngineeringOperationResult(HostOperationStatus.Uninitialized,"host.api.uninitialized");
        var currentRole=role?.Invoke()??HostMultiplayerRole.Unknown;
        if(currentRole==HostMultiplayerRole.Guest)
            return new HostEngineeringOperationResult(HostOperationStatus.Unauthorized,"host.main_player_required");
        if(currentRole==HostMultiplayerRole.Unknown)
            return new HostEngineeringOperationResult(HostOperationStatus.Unavailable,"host.world.unavailable");
        if(saveSessionAvailable?.Invoke()!=true)
            return new HostEngineeringOperationResult(HostOperationStatus.Unavailable,"host.save.unavailable");
        if(canWrite?.Invoke()!=true)
            return new HostEngineeringOperationResult(HostOperationStatus.Unavailable,"host.write.unavailable");
        string key=HostEngineeringRequestFingerprint.Compute(request);
        lock(engineeringResults)
        {
            if(engineeringResults.TryGetValue(request.RequestId,out var previous))
            {
                if(previous.Key!=key)
                    return new HostEngineeringOperationResult(HostOperationStatus.Rejected,"host.request.conflict");
                return previous.Result with {Status=HostOperationStatus.Reused};
            }
        }
        if(engineeringOperation==null)
            return new HostEngineeringOperationResult(HostOperationStatus.Unsupported,"host.operation.unsupported");
        HostEngineeringOperationResult result;
        try
        {
            result=engineeringOperation(ownerId,request)??new HostEngineeringOperationResult(
                HostOperationStatus.Rejected,"host.operation.empty_result");
        }
        catch(Exception)
        {
            return new HostEngineeringOperationResult(HostOperationStatus.Rejected,"host.operation.failed");
        }
        if(result.Status==HostOperationStatus.Completed)
        {
            lock(engineeringResults)
            {
                if(engineeringResults.Count>=1024)engineeringResults.Clear();
                engineeringResults[request.RequestId]=(key,result);
            }
        }
        return result;
    }

    private bool IsInitialized=>query!=null||(isInitialized?.Invoke()??false);
    internal void NotifyAuthorizedInventoryViewChanged()
    {
        if(authorizedInventoryViewChanged is null)return;
        foreach(var handler in authorizedInventoryViewChanged.GetInvocationList().Cast<Action>())
        {
            try{handler();}catch{}
        }
    }
    internal void NotifySaveSessionChanged(HostSaveSessionState state)
    {
        if(saveSessionChanged is null)return;
        foreach(var handler in saveSessionChanged.GetInvocationList().Cast<Action<HostSaveSessionState>>())
        {
            try{handler(state);}catch{}
        }
    }
    internal void NotifyRegistrationCompleted()
    {
        if(registrationCompleted is null)return;
        foreach(var handler in registrationCompleted.GetInvocationList().Cast<Action>())
        {
            try{handler();}catch{}
        }
    }
    internal bool OpenEvents(string saveId)
    {
        CloseEvents();
        operationResults.Clear();
        geneBankResults.Clear();
        breedingResults.Clear();
        lock(engineeringResults)engineeringResults.Clear();
        if(string.IsNullOrWhiteSpace(saveId))return false;
        eventDispatcher=new GeneticEventDispatcher();
        eventSession=new EventSession(eventDispatcher,
            (owner,_)=>eventActive&&!string.IsNullOrWhiteSpace(owner)&&installed(owner));
        eventActive=true;
        return true;
    }
    internal void CloseEvents()
    {
        eventActive=false;
        try{eventSession?.Close();}catch{}
        eventSession=null;
        eventDispatcher=null;
        operationResults.Clear();
        geneBankResults.Clear();
        breedingResults.Clear();
        lock(engineeringResults)engineeringResults.Clear();
    }
    internal bool PublishCommitted(TransactionResult? result)
    {
        if(!eventActive||eventDispatcher==null||result==null||
            result.Status!=TransactionStatus.Committed||result.Receipt==null)return false;
        try{eventDispatcher.Dispatch(result);return true;}
        catch{return false;}
    }
    internal bool PublishCommitted(TransactionReceipt? receipt)=>receipt!=null&&
        PublishCommitted(new TransactionResult(TransactionStatus.Committed,receipt));
    /// <summary>
    /// 执行启动注册回调并冻结规则；可选回调用于在规则冻结后完成 Host 实际运行时初始化，
    /// 只有该回调成功后才发布查询与完成通知，避免冻结后初始化失败留下虚假就绪状态。
    /// </summary>
    internal void Complete(GeneticsCore candidate,Action? onRulesFrozen=null,
        Action<RegistrationSession>? registerFallbacks=null)
    {
        if(closed)throw new InvalidOperationException("Startup already closed.");
        closed=true;
        var session=new RegistrationSession(candidate);
        try
        {
            HostEffectContracts.Register(candidate);
            foreach(var pair in callbacks)pair.Value(session.ForOwner(pair.Key));
            registerFallbacks?.Invoke(session);
            var frozenEngine=policies.TryFreeze(policyLog);
            marketPricing.Freeze();
            harvestTraits.Freeze();
            cropEnvironment.Freeze();
            seedPricing.Freeze();
            naturalPollination.Freeze();
            candidate.FreezeRules();
            if(!candidate.RulesFrozen||string.IsNullOrWhiteSpace(candidate.EffectiveRuleFingerprint))
                throw new InvalidOperationException("Rules must be frozen with an effective fingerprint before publishing startup completion.");
            onRulesFrozen?.Invoke();
            gameplayEngine=frozenEngine;
            query=candidate.Query;
            NotifyRegistrationCompleted();
        }
        catch
        {
            policies.Close();
            marketPricing.Close();
            harvestTraits.Close();
            cropEnvironment.Close();
            seedPricing.Close();
            naturalPollination.Close();
            gameplayEngine=null;
            query=null;
            registrationCompleted=null;
            saveSessionChanged=null;
            throw;
        }
        finally{session.Close();callbacks.Clear();}
    }
    internal void Abort()
    {
        closed=true;query=null;gameplayEngine=null;policies.Close();founderSources.Close();marketPricing.Close();harvestTraits.Close();cropEnvironment.Close();seedPricing.Close();naturalPollination.Close();callbacks.Clear();CloseEvents();
        registrationCompleted=null;
        saveSessionChanged=null;
        authorizedInventoryViewChanged=null;
    }
}
