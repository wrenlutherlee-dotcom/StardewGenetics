using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Core.Api;

/// <summary>Alpha 查询契约：不提供注册、随机运算或存档写入能力。</summary>
public interface IGeneticsQuery
{
    IReadOnlyList<MaterialError> Validate(GeneticRecord record);
    StructureReport AssessStructure(GeneticRecord record);
    DevelopmentAssessment AssessDevelopment(GeneticRecord record);
    IReadOnlyList<PhenotypeEffect> EvaluatePhenotype(GeneticRecord record);
    LocusExpression EvaluateExpression(GeneticRecord record,string locusId,
        AlleleExpressionMode mode=AlleleExpressionMode.Dominance,DosageBasis basis=DosageBasis.ChromosomeCopies);
    bool Equivalent(GeneticRecord first,GeneticRecord second);
    /// <summary>返回当前公共查询能力位、API 版本与规则冻结状态。</summary>
    GeneticsCapabilities Capabilities {get;}
    /// <summary>返回已注册定义、规则、映射及生命周期定义的不可变快照。</summary>
    GeneticsCatalog GetCatalog();
    /// <summary>判断亲本对指定繁殖规则的兼容性与所需传递方式；不消耗随机状态。</summary>
    ReproductionCompatibility CheckReproduction(string ruleId,ReproductionParent first,ReproductionParent? second=null);
    /// <summary>
    /// 使用显式随机源模拟已确认传递后的遗传结果；不写入计算日志、存档或正式材料身份。
    /// </summary>
    ReproductionOutcome SimulateReproduction(string ruleId,ReproductionParent first,ReproductionParent? second,
        Random random,Func<GeneticRecord,GeneticRecord,string?>? resolveOffspring=null);
    /// <summary>
    /// 纯繁殖预测：在可低成本精确枚举时返回完整概率分布；
    /// 对复杂随机规则或超限组合返回明确能力限制，不无限枚举。
    /// </summary>
    ReproductionPrediction PredictReproduction(string ruleId,ReproductionParent first,ReproductionParent? second=null,
        Func<GeneticRecord,GeneticRecord,string?>? resolveOffspring=null,
        int maxCombinations=GeneticsApiVersion.DefaultMaxPredictionCombinations);
    /// <summary>查询指定触发的自然突变稳定性门槛；不消耗随机状态或写入日志。</summary>
    StabilityAssessment EvaluateStability(GeneticRecord record,string triggerId);
}

internal sealed class GeneticsQuery : IGeneticsQuery
{
    private static readonly GeneticsCapability AllCapabilities=
        GeneticsCapability.MaterialValidation|GeneticsCapability.StructureAssessment|
        GeneticsCapability.DevelopmentAssessment|GeneticsCapability.PhenotypeEvaluation|
        GeneticsCapability.LocusExpression|GeneticsCapability.GeneticEquivalence|
        GeneticsCapability.DefinitionCatalog|GeneticsCapability.ReproductionCompatibility|
        GeneticsCapability.ReproductionSimulation|GeneticsCapability.ReproductionPrediction|
        GeneticsCapability.StabilityEvaluation|GeneticsCapability.InheritanceEngineering;
    private readonly GeneticsCore core;
    private readonly StructureAssessment structure;
    private readonly AlleleExpression expression;
    internal GeneticsQuery(GeneticsCore core)
    {
        this.core=core;
        structure=new(core.Definitions);
        expression=new(core.Definitions);
    }
    public IReadOnlyList<MaterialError> Validate(GeneticRecord record)=>
        Array.AsReadOnly(core.Validation.Validate(record).ToArray());

    public StructureReport AssessStructure(GeneticRecord record)
    {
        var result=structure.Evaluate(record);
        return result with {Issues=Array.AsReadOnly(result.Issues.ToArray())};
    }

    public DevelopmentAssessment AssessDevelopment(GeneticRecord record)
    {
        var result=core.Development.Evaluate(record);
        return result with {
            Abnormalities=Array.AsReadOnly(result.Abnormalities.ToArray()),
            Reasons=Array.AsReadOnly(result.Reasons.ToArray())
        };
    }

    public IReadOnlyList<PhenotypeEffect> EvaluatePhenotype(GeneticRecord record)=>
        Array.AsReadOnly(core.Phenotypes.Evaluate(record).Select(e=>e with {
            DiscreteValues=Array.AsReadOnly(e.DiscreteValues.ToArray()),
            Contributors=Array.AsReadOnly(e.Contributors.ToArray()),
            Interactions=Array.AsReadOnly(e.Interactions.ToArray())
        }).ToArray());

    public LocusExpression EvaluateExpression(GeneticRecord record,string locusId,
        AlleleExpressionMode mode=AlleleExpressionMode.Dominance,DosageBasis basis=DosageBasis.ChromosomeCopies)
    {
        var result=expression.Evaluate(record,locusId,mode,basis);
        return result with {Alleles=Array.AsReadOnly(result.Alleles.ToArray())};
    }

    public bool Equivalent(GeneticRecord first,GeneticRecord second)=>core.Equivalence.Equivalent(first,second);

    public GeneticsCapabilities Capabilities=>new(GeneticsApiVersion.Current,AllCapabilities,
        core.RulesFrozen,core.EffectiveRuleFingerprint);

    public GeneticsCatalog GetCatalog()=>new(
        core.RulesFrozen,
        core.EffectiveRuleFingerprint,
        core.Definitions.ExportSchemas(),
        core.Definitions.ExportSpecies(),
        core.Bindings.Export(),
        core.ReproductionRules.Export(),
        core.Development.Export(),
        core.Mutations.Export(),
        core.Mutations.ExportStabilityRules(),
        core.Interactions.Export(),
        core.Traits.Export(),
        core.Dosage.Export(),
        core.Phenotypes.Export(),
        core.Carriers.Export(),
        core.Engineering.ExportSignatures(),
        core.Recipes.Export(),
        core.Permissions.Export(),
        Array.AsReadOnly(Integration.MaterialRoles.All.ToArray()),
        core.ExportSpeciesKernels(),
        core.LifecycleDefinitions.ExportStates(),
        core.LifecycleDefinitions.ExportTransitions())
    {
        InheritanceCarriers=core.InheritanceDefinitions.ExportCarriers(),
        InheritanceCapabilities=core.InheritanceDefinitions.ExportCapabilities(),
        InheritanceCompatibility=core.InheritanceDefinitions.ExportCompatibility()
    };

    public ReproductionCompatibility CheckReproduction(string ruleId,ReproductionParent first,
        ReproductionParent? second=null)=>core.Predictor.CheckCompatibility(ruleId,first,second);

    public ReproductionOutcome SimulateReproduction(string ruleId,ReproductionParent first,
        ReproductionParent? second,Random random,
        Func<GeneticRecord,GeneticRecord,string?>? resolveOffspring=null)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(random);
        if(string.IsNullOrWhiteSpace(ruleId))throw new ArgumentException("Rule ID required.",nameof(ruleId));
        return core.CreateReproductionPipeline(random).ExecuteGenetic(ruleId,first,second,false,resolveOffspring);
    }

    public ReproductionPrediction PredictReproduction(string ruleId,ReproductionParent first,
        ReproductionParent? second=null,Func<GeneticRecord,GeneticRecord,string?>? resolveOffspring=null,
        int maxCombinations=GeneticsApiVersion.DefaultMaxPredictionCombinations)=>
        core.Predictor.Predict(ruleId,first,second,resolveOffspring,maxCombinations);

    public StabilityAssessment EvaluateStability(GeneticRecord record,string triggerId)
    {
        bool configured=core.Mutations.TryEvaluateStabilityChance(record,triggerId,out double chance);
        return new(triggerId,configured,chance);
    }
}
