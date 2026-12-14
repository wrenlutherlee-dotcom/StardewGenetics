using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Expression;

namespace StardewGenetics.Core.Reproduction;

/// <summary>直接繁殖及授粉共享的子代发育流程。触发器由拓展显式配置。</summary>
public sealed class OffspringDevelopment
{
    private readonly DevelopmentRules development;
    private readonly MutationService? mutations;
    private readonly Func<string,string?>? triggerForRule;
    public OffspringDevelopment(DevelopmentRules development,MutationService? mutations=null,
        Func<string,string?>? triggerForRule=null)
    { this.development=development; this.mutations=mutations; this.triggerForRule=triggerForRule; }

    public ReproductionOutcome Complete(GeneticRecord child,string ruleId,IReadOnlyList<string> parents,Random random,
        ParentPloidyPolicy? ploidyPolicy=null,int firstPloidy=0,int secondPloidy=0)
    {
        if(!development.Evaluate(child).Valid) return new(ReproductionStatus.DevelopmentUnresolved,child);
        const string completed="core.development.birth_evaluated";
        if(child.Annotations.Modifications.Any(m=>m.OperationId==completed))
            return new(ReproductionStatus.Formed,child,development.Evaluate(child));
        child=child with { Annotations=child.Annotations with {
            Origin=new GeneticOrigin(ruleId,Array.AsReadOnly(parents.ToArray()))
        }};
        var trigger=triggerForRule?.Invoke(ruleId);
        if(mutations!=null && !string.IsNullOrWhiteSpace(trigger))
        {
            var outcome=mutations.Apply(child,trigger,random);
            child=outcome.Record with { Annotations=outcome.Record.Annotations with {
                Modifications=Array.AsReadOnly(outcome.Record.Annotations.Modifications.Concat(
                    outcome.Events.Select(e=>new GeneticModification(e.RuleId))).ToArray())
            }};
        }
        if(ploidyPolicy!=null && !ploidyPolicy.Allows(child.Material.Ploidy,firstPloidy,secondPloidy))
            child=child with { Annotations=child.Annotations with {
                Abnormalities=Array.AsReadOnly(child.Annotations.Abnormalities.Append(
                    new GeneticAbnormality("core.development.parent_ploidy","parent_ploidy_outside_window","birth")).ToArray())
            }};
        child=development.RecordBirthOutcome(child,random);
        return new(ReproductionStatus.Formed,child,development.Evaluate(child));
    }
}
