using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Reproduction;

public enum ReproductionStatus { Rejected, ParentInfertile, TransferRequired, KernelUnavailable, NoGamete, FusionFailed, DevelopmentUnresolved, Formed }

public sealed record ReproductionOutcome(ReproductionStatus Status,
    GeneticRecord? Offspring = null, DevelopmentAssessment? Assessment = null,
    FusionStatus? Fusion = null, IReadOnlyList<ReproductionError>? Errors = null);

/// <summary>直接生殖入口；授粉必须经 PollinationService 保存花粉后受精。</summary>
public sealed class ReproductionPipeline
{
    private readonly ReproductionRegistry rules;
    private readonly ReproductionEligibility eligibility;
    private readonly DevelopmentRules development;
    private readonly GameteFusion fusion;
    private readonly Func<string,IGeneticKernel?> kernel;
    private readonly Random random;
    private readonly OffspringDevelopment offspring;
    private readonly MaterialCompatibilityCompletion compatibility;

    public ReproductionPipeline(DefinitionRegistry definitions, ReproductionRegistry rules,
        DevelopmentRules development, GametePermissions permissions,
        Func<string,IGeneticKernel?> kernel, Random random, OffspringDevelopment? offspring=null)
    {
        this.rules = rules;
        this.development = development;
        this.kernel = kernel;
        this.random = random;
        this.offspring=offspring??new OffspringDevelopment(development);
        eligibility = new(rules,new MaterialValidation(definitions),r => development.Evaluate(r).Viable);
        fusion = new(definitions,permissions);
        compatibility = new(definitions);
    }

    public ReproductionOutcome Execute(string ruleId, ReproductionParent first,
        ReproductionParent? second = null, bool transferConfirmed = false,
        Func<GeneticRecord,GeneticRecord,string?>? resolveOffspring = null)
        =>ExecuteGenetic(ruleId,first,second,true,resolveOffspring);

    /// <summary>纯查询模拟可跳过传递方式门槛，直接计算配子、融合与发育结果。</summary>
    internal ReproductionOutcome ExecuteGenetic(string ruleId, ReproductionParent first,
        ReproductionParent? second,bool requireTransferConfirmed,
        Func<GeneticRecord,GeneticRecord,string?>? resolveOffspring = null)
    {
        var errors = eligibility.Check(ruleId,first,second);
        if (errors.Count != 0) return new(ReproductionStatus.Rejected,Errors:errors);
        rules.TryGet(ruleId,out var rule);
        bool clonal = rule!.Mode == ReproductionMode.Clonal;
        if (!clonal && (!development.Evaluate(first.Record).Fertile ||
            second != null && !development.Evaluate(second.Record).Fertile))
            return new(ReproductionStatus.ParentInfertile);
        if (requireTransferConfirmed && rule.Transfer == TransferMode.Pollination)
            return new(ReproductionStatus.TransferRequired);
        var a = kernel(first.Record.Material.Identity.SpeciesId);
        var b = second == null ? null : kernel(second.Record.Material.Identity.SpeciesId);
        if (a == null || !clonal && b == null) return new(ReproductionStatus.KernelUnavailable);
        if (!compatibility.TryComplete(first.Record, out var completedFirst))
            return new(ReproductionStatus.Rejected,Errors:new[]{ReproductionError.InvalidParent});
        GeneticRecord? completedSecond = null;
        if (!clonal && rule.Mode != ReproductionMode.SelfFertilization)
        {
            if (second == null || !compatibility.TryComplete(second.Record, out completedSecond))
                return new(ReproductionStatus.Rejected,Errors:new[]{ReproductionError.InvalidParent});
        }
        GeneticRecord child;
        if (clonal)
        {
            child = a.CloneGeneticContent(completedFirst);
        }
        else
        {
            // 自交使用同一亲本快照，避免同 ID 的两份不同基因组被当作自交。
            var donor = rule.Mode == ReproductionMode.SelfFertilization ? completedFirst : completedSecond!;
            var ga = a.Extract(completedFirst);
            var gb = b!.Extract(donor);
            if (ga.Material.Genes.Count == 0 || gb.Material.Genes.Count == 0)
                return new(ReproductionStatus.NoGamete);
            var result = fusion.Combine(ga,gb,resolveOffspring,
                (x,y) => x == rule.SpeciesId && rule.CompatibleSpecies.Contains(y,StringComparer.Ordinal),rule.Fusion);
            if (result.Status != FusionStatus.Formed)
                return new(ReproductionStatus.FusionFailed,Fusion:result.Status);
            child = result.Offspring!;
        }
        return offspring.Complete(child,rule.Id,second==null?new[]{first.IndividualId}:
            new[]{first.IndividualId,second.IndividualId},random,rule.ParentPloidy,
            first.Record.Material.Ploidy,rule.Mode==ReproductionMode.SelfFertilization?first.Record.Material.Ploidy:
            second?.Record.Material.Ploidy??first.Record.Material.Ploidy);
    }
}
