using System.Diagnostics.CodeAnalysis;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Diagnostics;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Core.Runtime;

/// <summary>Alpha 内部组合根；所有服务共享同一套定义。尚非稳定公共 API。</summary>
public sealed class GeneticsCore
{
    public bool RulesFrozen {get;private set;}
    public string? EffectiveRuleFingerprint {get;private set;}
    public EffectiveReproductionSettings? FrozenReproductionSettings {get;private set;}
    public void FreezeRules()
    {
        if(RulesFrozen)return;
        ValidateExpressionRules();
        var settings=EffectiveReproductionSettings.Capture(Definitions.ExportSpecies(),ReproductionRules.Export(),segregationOptions,birthMutationTrigger);
        var fingerprint=EffectiveRuleRevision.Compute(this,settings);
        Definitions.Freeze();
        ReproductionRules.Freeze();
        Development.Freeze();
        Permissions.Freeze();
        Engineering.Freeze();
        InheritanceDefinitions.Freeze();
        DefinitionMigrations.Freeze();
        Carriers.Freeze();
        Recipes.Freeze();
        Mutations.Freeze();
        Interactions.Freeze();
        Traits.Freeze();
        Dosage.Freeze();
        Phenotypes.Freeze();
        Bindings.Freeze();Effects.Freeze();
        LifecycleDefinitions.Freeze();
        FrozenReproductionSettings=settings;
        EffectiveRuleFingerprint=fingerprint;
        RulesFrozen=true;
    }
    public IGeneticsQuery Query {get;}
    public IGeneticsLogger Logger {get;}
    public SpeciesBindings Bindings {get;}
    public TraitEffectHandlers EffectHandlers {get;}=new();
    public EffectExecution Effects {get;}
    public DefinitionRegistry Definitions {get;}=new();
    /// <summary>单等位基因遗传承载物定义、物种能力与跨物种兼容规则注册表。</summary>
    public InheritanceDefinitionRegistry InheritanceDefinitions {get;}
    /// <summary>Core 提取/编辑纯规划与权威状态应用入口；不处理库存、金币或游戏时钟。</summary>
    public InheritanceEngineeringService InheritanceEngineering {get;}
    /// <summary>核心级生命周期状态与转换定义注册表。</summary>
    public LifecycleRegistry LifecycleDefinitions {get;}=new();
    private readonly Dictionary<string,SpeciesKernelRegistration> speciesKernels=new(StringComparer.Ordinal);
    public MaterialValidation Validation {get;}
    public InitialMaterialFactory InitialMaterials {get;}
    public ReproductionRegistry ReproductionRules {get;}
    public DevelopmentRules Development {get;}
    public GametePermissions Permissions {get;}=new();
    public GeneInteractions Interactions {get;}
    public MutationService Mutations {get;}
    /// <summary>明确支持的旧定义指纹与本次新增位点；仅用于加载兼容边界和领域验证。</summary>
    internal DefinitionMigrationRegistry DefinitionMigrations {get;}
    public TraitExpression Traits {get;}
    public DosageTraits Dosage {get;}
    public PhenotypeService Phenotypes {get;}
    public ChromosomeSegregation Segregation {get;}
    public GameteFusion Fusion {get;}
    public OperationRegistry Engineering {get;}
    public CarrierService Carriers {get;}
    public OperationRecipes Recipes {get;}
    public GeneticEquivalence Equivalence {get;}
    public MaterialMergeService Merge {get;}
    private readonly Func<Random> randomFactory;
    private readonly CalculationRandom? calculationRandom;
    private readonly Func<string,SegregationOptions> segregationOptions;
    private readonly Func<string,string?>? birthMutationTrigger;

    public GeneticsCore(Func<Random>? randomFactory=null,Func<string,SegregationOptions>? segregationOptions=null,
        Func<string,string?>? birthMutationTrigger=null,IGeneticsLogger? logger=null,CalculationRandom? calculationRandom=null)
    {
        this.calculationRandom=calculationRandom;
        Logger=logger??NullGeneticsLogger.Instance;
        InheritanceDefinitions=new(Definitions);
        DefinitionMigrations=new(Definitions);
        Carriers=new(Definitions);
        Bindings=new(Definitions,Carriers);
        Effects=new(EffectHandlers,Logger);
        this.randomFactory=randomFactory??(()=>new Random());
        this.segregationOptions=segregationOptions??(_=>new(SegregationMode.SingleGamete));
        this.birthMutationTrigger=birthMutationTrigger;
        Validation=new(Definitions);InitialMaterials=new(Definitions);
        InheritanceEngineering=new(Definitions,InheritanceDefinitions,Validation,()=>EffectiveRuleFingerprint);
        ReproductionRules=new(Definitions);Development=new(Definitions);
        Interactions=new(Definitions);Mutations=new(Definitions);
        Traits=new(Definitions);Dosage=new(Definitions);
        Phenotypes=new(Definitions,Traits,Dosage,Interactions);
        Segregation=new(Definitions,Interactions);Fusion=new(Definitions,Permissions);
        Engineering=new(Definitions);
        BasicOperations.Register(Engineering,Permissions);
        new ChromosomeEditing(Definitions,Permissions).Register(Engineering);
        new SparseLocusEditing(Definitions,Permissions).Register(Engineering);
        new LocusEditing(Definitions,Mutations,Permissions).Register(Engineering,this.randomFactory());
        if(!SegregationOperations.Register(Engineering,Segregation,this.randomFactory()))
            throw new InvalidOperationException("Built-in segregation registration failed.");
        Recipes=new(Engineering);
        Equivalence=new(Definitions);Merge=new(Definitions);
        Predictor=new(this);
        Query=new GeneticsQuery(this);
        Logger.Write(GeneticsLogLevel.Info,"Genetics core initialized (Alpha).");
    }

    private void ValidateExpressionRules()
    {
        var effects=Phenotypes.Export().ToDictionary(e=>e.Id,StringComparer.Ordinal);
        var traitRules=Traits.Export().ToDictionary(r=>r.Id,StringComparer.Ordinal);
        foreach(var rule in traitRules.Values)
        {
            if(!effects.TryGetValue(rule.EffectId,out var effect))
                throw new InvalidOperationException($"Trait rule '{rule.Id}' references unregistered effect '{rule.EffectId}'.");
            bool discrete=effect.Aggregation==EffectAggregation.DiscreteSet;
            if(discrete && rule.DiscreteValue==null)
                throw new InvalidOperationException($"Trait rule '{rule.Id}' requires a discrete value for effect '{rule.EffectId}'.");
            if(!discrete && rule.NumericValue==null)
                throw new InvalidOperationException($"Trait rule '{rule.Id}' requires a numeric value for effect '{rule.EffectId}'.");
        }
        foreach(var rule in Dosage.Export())
        {
            if(!effects.TryGetValue(rule.EffectId,out var effect))
                throw new InvalidOperationException($"Dosage rule '{rule.Id}' references unregistered effect '{rule.EffectId}'.");
            if(effect.Aggregation==EffectAggregation.DiscreteSet)
                throw new InvalidOperationException($"Dosage rule '{rule.Id}' cannot target discrete effect '{rule.EffectId}'.");
            if(traitRules.TryGetValue(rule.Id,out var duplicate) && duplicate.EffectId==rule.EffectId)
                throw new InvalidOperationException($"Duplicate trait contribution ID '{rule.Id}' for effect '{rule.EffectId}'.");
        }
    }

    internal bool RegisterSpeciesKernel(SpeciesKernelRegistration? registration)
    {
        if(RulesFrozen || registration==null || registration.Create==null ||
            string.IsNullOrWhiteSpace(registration.Id) || string.IsNullOrWhiteSpace(registration.SpeciesId) ||
            string.IsNullOrWhiteSpace(registration.Version) ||
            !Definitions.TryGetSpecies(registration.SpeciesId,out _) ||
            speciesKernels.ContainsKey(registration.SpeciesId) ||
            speciesKernels.Values.Any(existing=>existing.Id==registration.Id))return false;
        return speciesKernels.TryAdd(registration.SpeciesId,registration);
    }

    internal IReadOnlyList<SpeciesKernelDescriptor> ExportSpeciesKernels()=>Array.AsReadOnly(
        speciesKernels.Values.OrderBy(k=>k.SpeciesId,StringComparer.Ordinal).ThenBy(k=>k.Id,StringComparer.Ordinal)
            .Select(k=>new SpeciesKernelDescriptor(k.Id,k.SpeciesId,k.Version)).ToArray());

    internal SegregationOptions SegregationOptionsFor(string species)=>
        FrozenReproductionSettings?.GetSegregation(species)??segregationOptions(species);

    /// <summary>只读取得物种当前冻结的天然分离参数；未知物种返回 null，不修改规则或随机状态。</summary>
    public SegregationOptions? GetSegregationOptions(string speciesId)=>
        !string.IsNullOrWhiteSpace(speciesId)&&Definitions.TryGetSpecies(speciesId,out _)
            ?SegregationOptionsFor(speciesId):null;

    internal string? BirthTriggerFor(string ruleId)=>
        RulesFrozen?FrozenReproductionSettings!.GetBirthTrigger(ruleId):birthMutationTrigger?.Invoke(ruleId);

    internal IGeneticKernel? ResolveKernel(string species,Random random)
    {
        if(!Definitions.TryGetSpecies(species,out var definition) ||
            !Definitions.TryGetSchema(definition!.Schema,out var schema))return null;
        var options=SegregationOptionsFor(species);
        var defaultKernel=new ContractGeneticKernel(Definitions,Segregation,options,random);
        if(!speciesKernels.TryGetValue(species,out var registration))return defaultKernel;
        var context=new GeneticKernelContext(species,schema!,definition,options,defaultKernel);
        return registration.Create(random,context);
    }

    private Func<string,IGeneticKernel?> KernelResolver(Random random)=>species=>ResolveKernel(species,random);

    private OffspringDevelopment Birth()=>new(Development,Mutations,BirthTriggerFor);
    internal ReproductionPipeline CreateReproductionPipeline(Random random)=>Pipeline(random);
    internal OffspringDevelopment CreateDeterministicOffspringDevelopment()=>new(Development);
    internal ReproductionPredictor Predictor {get;}
    private PollinationService CreatePollination(string saveId)
    {
        var random=randomFactory();
        return new(Definitions,ReproductionRules,Development,Permissions,KernelResolver(random),random,Birth(),
            calculationRandom==null?null:(domain,id,fingerprint)=>calculationRandom.Create(saveId,domain,id,fingerprint),
            (draw,species)=>KernelResolver(draw)(species),
            ()=>EffectiveRuleFingerprint??throw new InvalidOperationException("Freeze rules before deterministic pollination."));
    }
    private ReproductionPipeline Pipeline(Random random)=>new(Definitions,ReproductionRules,Development,Permissions,
        KernelResolver(random),random,Birth());

    /// <summary>
    /// 仅按已注册的 Clonal 规则执行无性克隆计算；使用存档确定性随机源记录计算日志。
    /// 不提交材料或库存状态，调用方须在隔离候选中登记结果。
    /// </summary>
    public ReproductionOutcome CreateClonalOutcome(string saveId,string requestId,string fingerprint,
        string ruleId,string individualId,GeneticRecord parent)
    {
        if(string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(requestId)||
            string.IsNullOrWhiteSpace(fingerprint)||string.IsNullOrWhiteSpace(ruleId)||
            string.IsNullOrWhiteSpace(individualId)||parent==null||
            !ReproductionRules.TryGet(ruleId,out var rule)||
            rule?.Mode!=ReproductionMode.Clonal)
            return new(ReproductionStatus.Rejected);
        var random=calculationRandom?.Create(saveId,"reproduction",requestId,fingerprint)??randomFactory();
        return Pipeline(random).Execute(ruleId,new ReproductionParent(individualId,parent));
    }
    private JournaledReproduction CreateReproduction(string saveId)=>new(Pipeline(randomFactory()),
        calculationRandom==null?null:(id,fingerprint)=>Pipeline(calculationRandom.Create(saveId,"reproduction",id,fingerprint)));
    private JournaledOperations CreateOperations(string saveId)=>new(Engineering,randomFactory,
        calculationRandom==null?null:(id,fingerprint)=>calculationRandom.Create(saveId,"engineering",id,fingerprint));

    private Action<LifecycleService>? LifecycleConfiguration(Action<LifecycleService>? configure)=>
        configure==null&&!LifecycleDefinitions.HasCustom?null:
        lifecycle=>{LifecycleDefinitions.Apply(lifecycle);configure?.Invoke(lifecycle);};

    public CoreSaveState CreateSave(string saveId,Action<LifecycleService>? configureLifecycle=null)=>
        CoreSaveState.Create(Definitions,saveId,LifecycleConfiguration(configureLifecycle),()=>CreatePollination(saveId),()=>CreateOperations(saveId),()=>CreateReproduction(saveId),InheritanceDefinitions);

    public bool TryRestoreSave(string saveId,CoreSaveSnapshot snapshot,[NotNullWhen(true)] out CoreSaveState? state,
        Action<LifecycleService>? configureLifecycle=null)=>
        CoreSaveState.TryRestore(Definitions,saveId,snapshot,out state,LifecycleConfiguration(configureLifecycle),
            ()=>CreatePollination(saveId),()=>CreateOperations(saveId),()=>CreateReproduction(saveId),InheritanceDefinitions);

    public ProtectedLoadResult LoadSave(string saveId,string raw,Action<LifecycleService>? configureLifecycle=null)=>
        ProtectedSaveLoader.Load(Definitions,saveId,raw,LifecycleConfiguration(configureLifecycle),
            ()=>CreatePollination(saveId),()=>CreateOperations(saveId),()=>CreateReproduction(saveId),InheritanceDefinitions);
}
