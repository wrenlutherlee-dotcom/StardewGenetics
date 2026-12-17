using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Host;

/// <summary>正式人工繁殖的纯 Core 调用组织：选择物种规则并按独立尝试执行真实遗传流水线。</summary>
internal static class HostBreedingReproduction
{
    internal static string? SelectRule(GeneticsCatalog? catalog,IGeneticsQuery? query,string species,
        ReproductionMode mode,ReproductionParent first,ReproductionParent? second,
        out ReproductionCompatibility? lastCompatibility,out string? error)
    {
        lastCompatibility=null;
        error=null;
        if(catalog==null||query==null||string.IsNullOrWhiteSpace(species))
        {
            error="host.breeding.rule_missing";
            return null;
        }
        var rules=catalog.ReproductionRules.Where(rule=>rule!=null&&rule.SpeciesId==species&&rule.Mode==mode)
            .OrderBy(rule=>rule.Id,StringComparer.Ordinal).ToArray();
        if(rules.Length==0)
        {
            error="host.breeding.rule_missing";
            return null;
        }
        foreach(var rule in rules)
        {
            var compatibility=query.CheckReproduction(rule.Id,first,second);
            lastCompatibility=compatibility;
            if(compatibility.Compatible)return rule.Id;
        }
        var final=lastCompatibility;
        if(final!=null&&final.BlockingStatus==ReproductionStatus.ParentInfertile)
            error="host.breeding.parent_infertile";
        else if(final!=null&&final.Errors.Contains(ReproductionError.ParentNotViable))
            error="host.breeding.parent_not_viable";
        else if(final!=null&&final.Errors.Count==0)
            error="host.breeding.incompatible";
        else
            error="host.breeding.incompatible_parents";
        return null;
    }

    internal static IReadOnlyList<HostBreedingComputedAttempt> Compute(IGeneticsQuery query,string ruleId,
        ReproductionParent first,ReproductionParent? second,int attempts,Random random)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(random);
        if(attempts<1||attempts>HostBreeding.MaximumAttemptsPerBatch)
            throw new ArgumentOutOfRangeException(nameof(attempts));
        var result=new List<HostBreedingComputedAttempt>(attempts);
        for(int i=0;i<attempts;i++)
        {
            var outcome=query.SimulateReproduction(ruleId,first,second,random);
            DevelopmentAssessment? assessment=outcome.Assessment;
            if(outcome.Offspring!=null&&assessment==null)
                assessment=query.AssessDevelopment(outcome.Offspring);
            result.Add(new HostBreedingComputedAttempt(outcome.Status,outcome.Fusion,outcome.Offspring,assessment));
        }
        return result.AsReadOnly();
    }

    internal static ReproductionParent? SecondParent(ReproductionMode mode,ReproductionParent first,
        ReproductionParent? other)=>mode==ReproductionMode.SelfFertilization?first:other;
}
