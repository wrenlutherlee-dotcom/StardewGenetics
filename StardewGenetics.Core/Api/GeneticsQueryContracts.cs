using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Core.Api;

/// <summary>公共查询能力位；某一能力位存在表示当前程序集提供对应契约实现。</summary>
[Flags]
public enum GeneticsCapability
{
    None=0,
    MaterialValidation=1<<0,
    StructureAssessment=1<<1,
    DevelopmentAssessment=1<<2,
    PhenotypeEvaluation=1<<3,
    LocusExpression=1<<4,
    GeneticEquivalence=1<<5,
    DefinitionCatalog=1<<6,
    ReproductionCompatibility=1<<7,
    ReproductionSimulation=1<<8,
    ReproductionPrediction=1<<9,
    StabilityEvaluation=1<<10,
    InheritanceEngineering=1<<11
}

/// <summary>公共查询版本、能力与规则冻结状态；规则指纹仅在冻结后提供。</summary>
public sealed record GeneticsCapabilities(string ApiVersion,GeneticsCapability Features,
    bool RulesFrozen,string? EffectiveRuleFingerprint);

/// <summary>
/// 已注册定义与规则的不可变查询快照；所有集合为只读包装，不暴露注册器内部集合。
/// 资源变更后须重新冻结并重建存档会话，不支持运行期间修改已冻结规则。
/// </summary>
public sealed record GeneticsCatalog(
    bool RulesFrozen,
    string? EffectiveRuleFingerprint,
    IReadOnlyList<GenomeSchema> Schemas,
    IReadOnlyList<SpeciesDefinition> Species,
    IReadOnlyList<SpeciesBinding> Bindings,
    IReadOnlyList<ReproductionDefinition> ReproductionRules,
    IReadOnlyList<DevelopmentRule> DevelopmentRules,
    IReadOnlyList<MutationDefinition> Mutations,
    IReadOnlyList<MutationStabilityRule> MutationStabilityRules,
    IReadOnlyList<GeneInteractionRule> Interactions,
    IReadOnlyList<TraitRule> Traits,
    IReadOnlyList<DosageTraitRule> DosageTraits,
    IReadOnlyList<EffectDefinition> Effects,
    IReadOnlyList<CarrierDefinition> Carriers,
    IReadOnlyList<OperationSignature> Operations,
    IReadOnlyList<OperationRecipe> Recipes,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<string> MaterialRoles,
    IReadOnlyList<SpeciesKernelDescriptor> SpeciesKernels,
    IReadOnlyList<LifecycleState> LifecycleStates,
    IReadOnlyList<LifecycleTransition> LifecycleTransitions)
{
    public IReadOnlyList<InheritanceCarrierDefinition> InheritanceCarriers {get;init;}=Array.Empty<InheritanceCarrierDefinition>();
    public IReadOnlyList<SpeciesInheritanceCapability> InheritanceCapabilities {get;init;}=Array.Empty<SpeciesInheritanceCapability>();
    public IReadOnlyList<CrossSpeciesInheritanceRule> InheritanceCompatibility {get;init;}=Array.Empty<CrossSpeciesInheritanceRule>();
}

/// <summary>亲本兼容性判断结果；TransferRequired 仅表示需要先完成花粉传递，不否定遗传兼容。</summary>
public sealed record ReproductionCompatibility(string RuleId,bool Compatible,
    ReproductionMode? Mode,TransferMode? Transfer,bool TransferRequired,bool Clonal,
    IReadOnlyList<ReproductionError> Errors,ReproductionStatus? BlockingStatus);

/// <summary>纯繁殖概率预测能力状态；Unsupported/LimitExceeded 不返回部分概率分布。</summary>
public enum ReproductionPredictionCapability { Exact, Unsupported, LimitExceeded }

/// <summary>预测结果条目；每项概率为概率质量，全部条目之和为 1。</summary>
public sealed record ReproductionPredictionOutcome(double Probability,ReproductionStatus Status,
    GeneticRecord? Offspring=null,DevelopmentAssessment? Assessment=null,FusionStatus? Fusion=null);

/// <summary>
/// 纯繁殖分布预测。Exact 表示按受限规则精确枚举；Unsupported 表示包含当前无法低成本精确枚举的随机规则，
/// LimitExceeded 表示组合数超过调用上限。两种非 Exact 状态都不构造子代记录。
/// </summary>
public sealed record ReproductionPrediction(ReproductionPredictionCapability Capability,
    string? Limitation,IReadOnlyList<ReproductionPredictionOutcome> Outcomes,
    long TotalCombinations,int MaxCombinations);

/// <summary>独立稳定性门槛查询结果；不消耗随机状态或写入计算日志。</summary>
public sealed record StabilityAssessment(string TriggerId,bool RuleConfigured,double StabilityGateChance);
