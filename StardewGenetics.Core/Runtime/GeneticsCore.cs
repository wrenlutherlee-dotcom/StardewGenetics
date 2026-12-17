using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Diagnostics;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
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
        var settings=EffectiveReproductionSettings.Capture(Definitions.ExportSpecies(),ReproductionRules.Export(),segregationOptions,birthMutationTrigger);
        var fingerprint=EffectiveRuleRevision.Compute(this,settings);
        Definitions.Freeze();
        ReproductionRules.Freeze();
        Development.Freeze();
        Permissions.Freeze();
        Engineering.Freeze();
        Carriers.Freeze();
        Recipes.Freeze();
        Mutations.Freeze();
        Interactions.Freeze();
        Traits.Freeze();
        Dosage.Freeze();
        Phenotypes.Freeze();
        Bindings.Freeze();Effects.Freeze();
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
    public MaterialValidation Validation {get;}
    public InitialMaterialFactory InitialMaterials {get;}
    public ReproductionRegistry ReproductionRules {get;}
    public DevelopmentRules Development {get;}
    public GametePermissions Permissions {get;}=new();
    public GeneInteractions Interactions {get;}
    public MutationService Mutations {get;}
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
        Carriers=new(Definitions);
        Bindings=new(Definitions,Carriers);
        Effects=new(EffectHandlers,Logger);
        this.randomFactory=randomFactory??(()=>new Random());
        this.segregationOptions=segregationOptions??(_=>new(SegregationMode.SingleGamete));
        this.birthMutationTrigger=birthMutationTrigger;
        Validation=new(Definitions);InitialMaterials=new(Definitions);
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
        Query=new GeneticsQuery(this);
        Logger.Write(GeneticsLogLevel.Info,"Genetics core initialized (Alpha).");
    }

    private Func<string,IGeneticKernel?> KernelResolver(Random random)=>species=>
        Definitions.TryGetSpecies(species,out _)
            ?new ContractGeneticKernel(Definitions,Segregation,(FrozenReproductionSettings?.GetSegregation(species)??segregationOptions(species)),random):null;

    private OffspringDevelopment Birth()=>new(Development,Mutations,rule=>RulesFrozen?FrozenReproductionSettings!.GetBirthTrigger(rule):birthMutationTrigger?.Invoke(rule));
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

    public CoreSaveState CreateSave(string saveId,Action<LifecycleService>? configureLifecycle=null)=>
        CoreSaveState.Create(Definitions,saveId,configureLifecycle,()=>CreatePollination(saveId),()=>CreateOperations(saveId),()=>CreateReproduction(saveId));

    public bool TryRestoreSave(string saveId,CoreSaveSnapshot snapshot,out CoreSaveState? state,
        Action<LifecycleService>? configureLifecycle=null)=>
        CoreSaveState.TryRestore(Definitions,saveId,snapshot,out state,configureLifecycle,
            ()=>CreatePollination(saveId),()=>CreateOperations(saveId),()=>CreateReproduction(saveId));

    public ProtectedLoadResult LoadSave(string saveId,string raw,Action<LifecycleService>? configureLifecycle=null)=>
        ProtectedSaveLoader.Load(Definitions,saveId,raw,configureLifecycle,
            ()=>CreatePollination(saveId),()=>CreateOperations(saveId),()=>CreateReproduction(saveId));
}
