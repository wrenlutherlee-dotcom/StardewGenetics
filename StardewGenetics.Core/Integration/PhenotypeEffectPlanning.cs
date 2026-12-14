using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;

namespace StardewGenetics.Core.Integration;

public sealed record PlannedPhenotypeEffect(PhenotypeEffect Effect,EffectPlanResult Result);
public sealed record PhenotypeEffectPlan(string MaterialId,string TriggerId,IReadOnlyList<PlannedPhenotypeEffect> Effects)
{
    public bool CanApply=>Effects.All(e=>e.Result.Status is EffectPlanStatus.Planned or EffectPlanStatus.Blocked or EffectPlanStatus.NotTriggered or EffectPlanStatus.MissingContract);
    public IReadOnlyList<TraitEffectIntent> Intents=>CanApply
        ?Array.AsReadOnly(Effects.SelectMany(e=>e.Result.Intents).ToArray())
        :Array.Empty<TraitEffectIntent>();
}

/// <summary>从权威个体记录生成完整性状效果计划，不执行游戏写入。</summary>
public sealed class PhenotypeEffectPlanning
{
    private readonly PhenotypeService phenotypes;
    private readonly EffectExecution execution;
    public PhenotypeEffectPlanning(PhenotypeService phenotypes,EffectExecution execution)
    {this.phenotypes=phenotypes;this.execution=execution;}
    public PhenotypeEffectPlan? Plan(string materialId,string triggerId,Func<string,TrackedMaterial?> find)
    {
        if(string.IsNullOrWhiteSpace(materialId)||string.IsNullOrWhiteSpace(triggerId)||find==null)return null;
        var material=find(materialId);
        if(material==null||material.Record.MaterialId!=materialId||material.State!="core.active"||
            material.Quantity!=1||material.Record.Material.Kind!=GeneticMaterialKind.Individual)return null;
        return Build(materialId,triggerId,material);
    }

    /// <summary>Plan effects for a homogeneous tracked harvest batch from authoritative candidate state.</summary>
    public PhenotypeEffectPlan? PlanHarvest(string materialId,string triggerId,Func<string,TrackedMaterial?> find)
    {
        if(string.IsNullOrWhiteSpace(materialId)||string.IsNullOrWhiteSpace(triggerId)||find==null)return null;
        var material=find(materialId);
        if(material==null||material.Record.MaterialId!=materialId||material.State!="core.active"||
            material.Quantity<=0||material.Record.Material.Kind!=GeneticMaterialKind.Individual)return null;
        return Build(materialId,triggerId,material);
    }

    private PhenotypeEffectPlan Build(string materialId,string triggerId,TrackedMaterial material)
    {
        var effects=phenotypes.Evaluate(material.Record);
        return new(materialId,triggerId,Array.AsReadOnly(effects.Select(effect=>
            new PlannedPhenotypeEffect(effect,execution.Plan(new(materialId,triggerId,effect)))).ToArray()));
    }
}
