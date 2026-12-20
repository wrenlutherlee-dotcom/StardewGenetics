using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Host;

/// <summary>
/// 自然授粉成功率纯逻辑：基础成功率乘以既有合法修正并封顶；当前生产内容未注册自然授粉成功率性状/职业修正，
/// 因此修正乘积保持 1.0，不擅自新增天气/季节/蜂房/幸运等修正因素。
/// </summary>
internal static class HostNaturalPollinationRules
{
    internal const string SuccessRandomDomain="natural-pollination-success";

    internal static double SuccessRate(HostNaturalPollinationSettings? settings,double existingModifierProduct=1.0)
    {
        double defaultBase=HostNaturalPollinationSettings.Default.BaseSuccessRate;
        double defaultMax=HostNaturalPollinationSettings.Default.MaxSuccessRate;
        double baseRate=settings?.BaseSuccessRate??defaultBase;
        double maxRate=settings?.MaxSuccessRate??defaultMax;
        if(!double.IsFinite(baseRate))baseRate=defaultBase;
        if(!double.IsFinite(maxRate))maxRate=defaultMax;
        baseRate=Math.Clamp(baseRate,0.0,1.0);
        maxRate=Math.Clamp(maxRate,0.0,1.0);
        if(!double.IsFinite(existingModifierProduct)||existingModifierProduct<0)existingModifierProduct=0;
        double modified=baseRate*existingModifierProduct;
        if(!double.IsFinite(modified))modified=0;
        return Math.Clamp(modified,0.0,maxRate);
    }

    internal static bool Succeeds(double roll,double successRate)
    {
        if(!double.IsFinite(roll)||roll<0||roll>=1)return false;
        if(!double.IsFinite(successRate)||successRate<=0)return false;
        if(successRate>=1)return true;
        return roll<successRate;
    }
}

/// <summary>自然授粉规则选择结果；仅选择已注册授粉规则，不执行遗传或事务写入。</summary>
internal sealed record NaturalPollinationRuleSelection(string RuleId,ReproductionMode Mode,double EligibleWeight);

/// <summary>
/// 从多种现有授粉规则中选择本次自然授粉规则：按各规则可用候选权重合并选择，
/// 保留自身候选与九宫格异交候选；不跨物种、不复制 Core 授粉算法。
/// </summary>
internal static class NaturalPollinationRuleSelector
{
    /// <summary>返回物种可用的非克隆授粉规则，按稳定 ID 排序。</summary>
    internal static IReadOnlyList<ReproductionDefinition> PollinationRules(ReproductionRegistry rules,string speciesId)
    {
        ArgumentNullException.ThrowIfNull(rules);
        if(string.IsNullOrWhiteSpace(speciesId))return Array.Empty<ReproductionDefinition>();
        return Array.AsReadOnly(rules.ForSpecies(speciesId)
            .Where(rule=>rule.Transfer==TransferMode.Pollination&&rule.Mode!=ReproductionMode.Clonal)
            .OrderBy(rule=>rule.Id,StringComparer.Ordinal).ToArray());
    }

    /// <summary>
    /// 按候选权重选择本次自然授粉规则；无可用候选时返回排序首条规则以沿用 Core 的无供粉周期凭证。
    /// </summary>
    internal static NaturalPollinationRuleSelection? Select(
        ReproductionRegistry rules,MaterialValidation validation,
        Func<GeneticRecord,bool> isViable,Func<GeneticRecord,bool> isFertile,
        ReproductionParent recipient,IReadOnlyList<PollenCandidate> candidates,Random random)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(validation);
        ArgumentNullException.ThrowIfNull(isViable);
        ArgumentNullException.ThrowIfNull(isFertile);
        ArgumentNullException.ThrowIfNull(recipient);
        ArgumentNullException.ThrowIfNull(random);
        if(string.IsNullOrWhiteSpace(recipient.IndividualId)||recipient.Record==null)
            return null;
        var pollinationRules=PollinationRules(rules,recipient.Record.Material.Identity.SpeciesId);
        if(pollinationRules.Count==0)return null;
        var eligible=new ReproductionEligibility(rules,validation,isViable);
        var viableRecipient=isViable(recipient.Record)&&isFertile(recipient.Record);
        var usableCandidates=candidates==null?Array.Empty<PollenCandidate>():
            candidates.Where(candidate=>IsUsableCandidate(candidate,isFertile)).ToArray();
        var maxWeight=usableCandidates.Length==0?1:usableCandidates.Max(candidate=>candidate.Weight);
        var ruleWeights=new List<(ReproductionDefinition Rule,double Weight)>();
        foreach(var rule in pollinationRules)
        {
            double weight=0;
            if(viableRecipient)
            {
                foreach(var candidate in usableCandidates)
                {
                    if(eligible.Check(rule.Id,recipient,candidate.Donor).Count==0)
                        weight+=candidate.Weight/maxWeight;
                }
            }
            ruleWeights.Add((rule,weight));
        }
        var total=ruleWeights.Sum(item=>item.Weight);
        if(!double.IsFinite(total)||total<=0)
            return new(pollinationRules[0].Id,pollinationRules[0].Mode,0);
        var pick=random.NextDouble()*total;
        foreach(var (rule,weight) in ruleWeights)
        {
            if(weight<=0)continue;
            if(pick<weight)return new(rule.Id,rule.Mode,weight);
            pick-=weight;
        }
        var fallback=ruleWeights.Last(item=>item.Weight>0);
        return new(fallback.Rule.Id,fallback.Rule.Mode,fallback.Weight);
    }

    private static bool IsUsableCandidate(PollenCandidate? candidate,Func<GeneticRecord,bool> isFertile)=>
        candidate!=null&&candidate.Donor!=null&&
        !string.IsNullOrWhiteSpace(candidate.Donor.IndividualId)&&
        candidate.Donor.Record!=null&&
        double.IsFinite(candidate.Weight)&&candidate.Weight>0&&
        isFertile(candidate.Donor.Record);
}
