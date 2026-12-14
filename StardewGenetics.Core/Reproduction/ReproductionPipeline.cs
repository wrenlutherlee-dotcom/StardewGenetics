using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Reproduction;

public enum ReproductionStatus { Rejected, ParentInfertile, TransferRequired, KernelUnavailable, NoGamete, FusionFailed, DevelopmentUnresolved, Formed }

public sealed record ReproductionOutcome(ReproductionStatus Status,
    GeneticRecord? Offspring = null, DevelopmentAssessment? Assessment = null,
    FusionStatus? Fusion = null, IReadOnlyList<ReproductionError>? Errors = null);

/// <summary>宿主提供授粉传递确认；核心不负责地图、时间或物品消耗。</summary>
public sealed class ReproductionPipeline
{
    private readonly ReproductionRegistry rules;
    private readonly ReproductionEligibility eligibility;
    private readonly DevelopmentRules development;
    private readonly GameteFusion fusion;
    private readonly Func<string,GeneticKernelAdapter?> kernel;
    private readonly Random random;

    public ReproductionPipeline(DefinitionRegistry definitions, ReproductionRegistry rules,
        DevelopmentRules development, GametePermissions permissions,
        Func<string,GeneticKernelAdapter?> kernel, Random random)
    {
        this.rules = rules;
        this.development = development;
        this.kernel = kernel;
        this.random = random;
        eligibility = new(rules,new MaterialValidation(definitions),r => development.Evaluate(r).Viable);
        fusion = new(definitions,permissions);
    }

    public ReproductionOutcome Execute(string ruleId, ReproductionParent first,
        ReproductionParent? second = null, bool transferConfirmed = false,
        Func<GeneticRecord,GeneticRecord,string?>? resolveOffspring = null)
    {
        var errors = eligibility.Check(ruleId,first,second);
        if (errors.Count != 0) return new(ReproductionStatus.Rejected,Errors:errors);
        rules.TryGet(ruleId,out var rule);
        bool clonal = rule!.Mode == ReproductionMode.Clonal;
        if (!development.Evaluate(first.Record).Fertile ||
            second != null && !development.Evaluate(second.Record).Fertile)
            return new(ReproductionStatus.ParentInfertile);
        if (rule.Transfer == TransferMode.Pollination && !transferConfirmed)
            return new(ReproductionStatus.TransferRequired);
        var a = kernel(first.Record.Material.Identity.SpeciesId);
        var b = second == null ? null : kernel(second.Record.Material.Identity.SpeciesId);
        if (a == null || !clonal && b == null) return new(ReproductionStatus.KernelUnavailable);
        GeneticRecord child;
        if (clonal)
        {
            child = a.CloneGeneticContent(first.Record);
        }
        else
        {
            // 自交使用同一亲本快照，避免同 ID 的两份不同基因组被当作自交。
            var donor = rule.Mode == ReproductionMode.SelfFertilization ? first.Record : second!.Record;
            var ga = a.Extract(first.Record);
            var gb = b!.Extract(donor);
            if (ga.Material.Genes.Count == 0 || gb.Material.Genes.Count == 0)
                return new(ReproductionStatus.NoGamete);
            var result = fusion.Combine(ga,gb,resolveOffspring,
                (x,y) => x == rule.SpeciesId && rule.CompatibleSpecies.Contains(y,StringComparer.Ordinal));
            if (result.Status != FusionStatus.Formed)
                return new(ReproductionStatus.FusionFailed,Fusion:result.Status);
            child = result.Offspring!;
        }
        child = child with { Annotations = child.Annotations with {
            Origin = new GeneticOrigin(rule.Id,Array.AsReadOnly(second == null ?
                new[] { first.IndividualId } : new[] { first.IndividualId,second.IndividualId }))
        }};
        if (!development.Evaluate(child).Valid)
            return new(ReproductionStatus.DevelopmentUnresolved,child);
        child = development.RecordBirthOutcome(child,random);
        return new(ReproductionStatus.Formed,child,development.Evaluate(child));
    }
}
