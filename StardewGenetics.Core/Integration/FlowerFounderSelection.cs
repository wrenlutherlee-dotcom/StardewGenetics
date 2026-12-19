using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Expression;

namespace StardewGenetics.Core.Integration;

/// <summary>筛选内容提供者声明的初始候选；不从颜色猜测唯一基因型，不创建家系或材料。</summary>
public sealed class FlowerFounderSelection
{
    private readonly MaterialValidation validation;
    private readonly PhenotypeService phenotypes;
    private readonly EffectExecution execution;
    public FlowerFounderSelection(MaterialValidation validation,PhenotypeService phenotypes,EffectExecution execution)
    {this.validation=validation;this.phenotypes=phenotypes;this.execution=execution;}

    /// <summary>Select a founder from the registered population conditioned on exact observed color.</summary>
    public GeneticRecord? Select(InitialMaterialFactory factory,string speciesId,FlowerColor observed,Random random)
        =>Select(factory,speciesId,observed,random,null);

    /// <summary>按可选命名始祖群选择与精确观察花色匹配的初始候选；null 使用原有默认群体。</summary>
    public GeneticRecord? Select(InitialMaterialFactory factory,string speciesId,FlowerColor observed,
        Random random,string? populationName)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentNullException.ThrowIfNull(random);
        if(string.IsNullOrWhiteSpace(speciesId)||observed==null)return null;
        return factory.Select(speciesId,random,candidate=>
            Match(speciesId,observed,new[]{candidate}).Count==1,populationName);
    }

    public IReadOnlyList<GeneticRecord> Match(string speciesId,FlowerColor observed,
        IReadOnlyList<GeneticRecord> candidates)
    {
        if(string.IsNullOrWhiteSpace(speciesId)||observed==null||candidates==null||candidates.Count>10000)
            return Array.Empty<GeneticRecord>();
        var matches=new List<GeneticRecord>();
        foreach(var candidate in candidates)
        {
            if(candidate==null||candidate.MaterialId!=null||candidate.Lineage!=null||
                validation.Validate(candidate).Count!=0||candidate.Material.Kind!=GeneticMaterialKind.Individual||
                candidate.Material.Identity.SpeciesId!=speciesId)continue;
            var safe=OperationRegistry.Snapshot(candidate);
            const string subject="core.founder-preview";
            var effects=phenotypes.Evaluate(safe);
            var plan=new PhenotypeEffectPlan(subject,FlowerColorSelection.Trigger,
                effects.Select(effect=>new PlannedPhenotypeEffect(effect,
                    execution.Plan(new(subject,FlowerColorSelection.Trigger,effect)))).ToArray());
            if(FlowerColorSelection.Select(plan)==observed)matches.Add(safe);
        }
        return matches.AsReadOnly();
    }
}
