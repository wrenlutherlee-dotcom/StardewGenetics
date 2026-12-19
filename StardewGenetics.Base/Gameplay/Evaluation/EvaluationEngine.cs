namespace StardewGenetics.Base;

internal enum EvaluationRuleResolutionStatus
{
    Resolved=0,
    NotApplicable=1,
    Conflict=2
}

/// <summary>单个用途的规则解析结果；包含冲突诊断与候选规则来源。</summary>
internal sealed record EvaluationRuleResolution(
    EvaluationRuleResolutionStatus Status,
    EvaluationRuleDefinition? Rule,
    IReadOnlyList<string> Diagnostics,
    IReadOnlyList<string> CandidateRuleIds);

/// <summary>按物种/机器/类别匹配与四层优先级解析规则；同层冲突确定性地返回不可评估。</summary>
internal static class EvaluationRuleResolver
{
    private static readonly EvaluationRuleLayer[] LayerPriority=
    {
        EvaluationRuleLayer.PlayerExplicit,
        EvaluationRuleLayer.SpeciesOrMachine,
        EvaluationRuleLayer.Category,
        EvaluationRuleLayer.BaseDefault
    };

    /// <summary>解析指定用途在给定主体下的生效规则。</summary>
    internal static EvaluationRuleResolution Resolve(EvaluationRuleSet ruleSet,EvaluationSubject subject,
        string useId,IReadOnlyList<EvaluationRuleDefinition>? explicitRules)
    {
        var candidates=new List<EvaluationRuleDefinition>();
        if(ruleSet.Rules!=null)
        {
            foreach(var rule in ruleSet.Rules)
                if(string.Equals(rule.UseId,useId,StringComparison.Ordinal)&&Matches(rule,subject))
                    candidates.Add(rule);
        }
        if(explicitRules!=null)
        {
            foreach(var rule in explicitRules)
                if(rule!=null&&rule.Layer==EvaluationRuleLayer.PlayerExplicit&&
                    string.Equals(rule.UseId,useId,StringComparison.Ordinal)&&Matches(rule,subject))
                    candidates.Add(rule);
        }
        if(candidates.Count==0)
            return new(EvaluationRuleResolutionStatus.NotApplicable,null,Array.Empty<string>(),
                Array.Empty<string>());

        foreach(var layer in LayerPriority)
        {
            var layerMatches=candidates.Where(rule=>rule.Layer==layer).ToArray();
            if(layerMatches.Length==0)continue;
            return ResolveLayer(layerMatches,useId,layer);
        }
        return new(EvaluationRuleResolutionStatus.NotApplicable,null,Array.Empty<string>(),
            Array.Empty<string>());
    }

    private static EvaluationRuleResolution ResolveLayer(EvaluationRuleDefinition[] matches,string useId,
        EvaluationRuleLayer layer)
    {
        var groups=matches
            .GroupBy(rule=>EvaluationFingerprint.RuleContent(rule),StringComparer.Ordinal)
            .Select(group=>new
            {
                Fingerprint=group.Key,
                Rules=group.OrderBy(rule=>rule.OwnerId,StringComparer.Ordinal)
                    .ThenBy(rule=>rule.RuleId,StringComparer.Ordinal).ToArray()
            })
            .OrderBy(group=>group.Rules[0].OwnerId,StringComparer.Ordinal)
            .ThenBy(group=>group.Rules[0].RuleId,StringComparer.Ordinal)
            .ToArray();
        var diagnostics=new List<string>();
        var candidateIds=new List<string>();
        foreach(var group in groups)
        {
            foreach(var rule in group.Rules)
                candidateIds.Add(rule.OwnerId+"/"+rule.RuleId);
        }
        candidateIds.Sort(StringComparer.Ordinal);
        if(groups.Length==1)
        {
            var selected=groups[0].Rules[0];
            foreach(var duplicate in groups[0].Rules.Skip(1))
            {
                diagnostics.Add(
                    $"Identical rule '{duplicate.OwnerId}/{duplicate.RuleId}' deduplicated in favor of "+
                    $"'{selected.OwnerId}/{selected.RuleId}'.");
            }
            diagnostics.Sort(StringComparer.Ordinal);
            return new(EvaluationRuleResolutionStatus.Resolved,selected,diagnostics.AsReadOnly(),
                candidateIds.AsReadOnly());
        }
        string sources=string.Join(", ",groups.Select(group=>
            group.Rules[0].OwnerId+"/"+group.Rules[0].RuleId));
        diagnostics.Add($"Conflicting rules at layer '{layer}' for use '{useId}': {sources}.");
        return new(EvaluationRuleResolutionStatus.Conflict,null,diagnostics.AsReadOnly(),
            candidateIds.AsReadOnly());
    }

    /// <summary>判断规则匹配约束是否适用于给定主体；空约束表示不限。</summary>
    internal static bool Matches(EvaluationRuleDefinition rule,EvaluationSubject subject)
    {
        if(rule.SubjectKinds.Count>0&&!rule.SubjectKinds.Contains(subject.Kind))return false;
        if(rule.SpeciesIds.Count>0&&(string.IsNullOrWhiteSpace(subject.SpeciesId)||
            !rule.SpeciesIds.Contains(subject.SpeciesId,StringComparer.Ordinal)))return false;
        if(rule.MachineIds.Count>0&&(string.IsNullOrWhiteSpace(subject.MachineId)||
            !rule.MachineIds.Contains(subject.MachineId,StringComparer.Ordinal)))return false;
        if(rule.Categories.Count>0&&(string.IsNullOrWhiteSpace(subject.Category)||
            !rule.Categories.Contains(subject.Category,StringComparer.Ordinal)))return false;
        if(rule.ItemIds.Count>0&&(string.IsNullOrWhiteSpace(subject.ItemId)||
            !rule.ItemIds.Contains(subject.ItemId,StringComparer.Ordinal)))return false;
        if(rule.ProductKinds.Count>0&&(string.IsNullOrWhiteSpace(subject.ProductKind)||
            !rule.ProductKinds.Contains(subject.ProductKind,StringComparer.Ordinal)))return false;
        return true;
    }
}

/// <summary>确定性用途评分引擎；不读取基因型、位点或等位基因。</summary>
internal static class EvaluationEngine
{
    private const int LimitingScoreThreshold=5000;

    /// <summary>对已解析规则执行评价；缺失必要性状、无有效性状或数值异常时返回不可评估。</summary>
    internal static EvaluationResult Evaluate(EvaluationRuleDefinition rule,EvaluationPhenotypeInput phenotype,
        EvaluationContext context,string rulesFingerprint)
    {
        string ruleFingerprint=EvaluationFingerprint.RuleContent(rule);
        var source=new EvaluationRuleSource(rule.OwnerId,rule.RuleId,rule.PackVersion,rule.Layer,rule.Thresholds);
        var contributions=new List<EvaluationContribution>();
        var limiting=new List<EvaluationLimitingFactor>();
        var diagnostics=new List<string>();
        var scored=new List<(EvaluationCriterionDefinition Criterion,int Score)>();
        bool requiredFailure=false;

        foreach(var criterion in rule.Criteria)
        {
            phenotype.Effects.TryGetValue(criterion.EffectId,out var entry);
            if(entry==null)
            {
                if(criterion.Missing==EvaluationMissingPolicy.Required)
                {
                    requiredFailure=true;
                    contributions.Add(new(criterion.EffectId,criterion.Weight,criterion.Missing,
                        criterion.Curve.Kind,EvaluationContributionStatus.MissingRequired,null));
                    limiting.Add(new(criterion.EffectId,EvaluationLimitingReason.MissingRequired,null));
                    diagnostics.Add($"Missing required trait '{criterion.EffectId}'.");
                }
                else
                {
                    contributions.Add(new(criterion.EffectId,criterion.Weight,criterion.Missing,
                        criterion.Curve.Kind,EvaluationContributionStatus.MissingOptionalOmitted,null));
                }
                continue;
            }
            if(entry.Presence==PhenotypePresence.Blocked)
            {
                if(criterion.Missing==EvaluationMissingPolicy.Required)
                {
                    requiredFailure=true;
                    contributions.Add(new(criterion.EffectId,criterion.Weight,criterion.Missing,
                        criterion.Curve.Kind,EvaluationContributionStatus.BlockedRequired,null));
                    limiting.Add(new(criterion.EffectId,EvaluationLimitingReason.BlockedRequired,null));
                    diagnostics.Add($"Required trait '{criterion.EffectId}' is blocked.");
                }
                else
                {
                    contributions.Add(new(criterion.EffectId,criterion.Weight,criterion.Missing,
                        criterion.Curve.Kind,EvaluationContributionStatus.BlockedOptionalOmitted,null));
                    diagnostics.Add($"Optional trait '{criterion.EffectId}' is blocked and was omitted.");
                }
                continue;
            }
            if(entry.Presence!=PhenotypePresence.PresentNumeric||!entry.NumericValue.HasValue)
            {
                if(criterion.Missing==EvaluationMissingPolicy.Required)
                {
                    requiredFailure=true;
                    contributions.Add(new(criterion.EffectId,criterion.Weight,criterion.Missing,
                        criterion.Curve.Kind,EvaluationContributionStatus.NonNumericRequired,null));
                    limiting.Add(new(criterion.EffectId,EvaluationLimitingReason.NonNumericRequired,null));
                    diagnostics.Add($"Required trait '{criterion.EffectId}' is not numeric-evaluable.");
                }
                else
                {
                    contributions.Add(new(criterion.EffectId,criterion.Weight,criterion.Missing,
                        criterion.Curve.Kind,EvaluationContributionStatus.NonNumericOptionalOmitted,null));
                    diagnostics.Add($"Optional trait '{criterion.EffectId}' is not numeric-evaluable and was omitted.");
                }
                continue;
            }
            int score;
            try
            {
                score=EvaluationMath.EvaluateCurve(criterion.Curve,entry.NumericValue.Value);
            }
            catch(OverflowException)
            {
                requiredFailure=true;
                contributions.Add(new(criterion.EffectId,criterion.Weight,criterion.Missing,
                    criterion.Curve.Kind,EvaluationContributionStatus.BlockedRequired,null));
                limiting.Add(new(criterion.EffectId,EvaluationLimitingReason.BlockedRequired,null));
                diagnostics.Add($"Trait '{criterion.EffectId}' overflowed during curve evaluation.");
                continue;
            }
            scored.Add((criterion,score));
            contributions.Add(new(criterion.EffectId,criterion.Weight,criterion.Missing,
                criterion.Curve.Kind,EvaluationContributionStatus.Scored,score));
        }

        if(requiredFailure)
        {
            diagnostics.Sort(StringComparer.Ordinal);
            return new(rule.UseId,EvaluationStatus.NotEvaluable,null,null,null,null,context.DisplayDecimals,
                contributions.AsReadOnly(),limiting.AsReadOnly(),diagnostics.AsReadOnly(),source,
                rulesFingerprint,ruleFingerprint,true);
        }
        if(scored.Count==0)
        {
            diagnostics.Add("No valid traits were available for evaluation.");
            diagnostics.Sort(StringComparer.Ordinal);
            return new(rule.UseId,EvaluationStatus.NotEvaluable,null,null,null,null,context.DisplayDecimals,
                contributions.AsReadOnly(),limiting.AsReadOnly(),diagnostics.AsReadOnly(),source,
                rulesFingerprint,ruleFingerprint,true);
        }

        decimal totalWeight=0m;
        decimal weighted=0m;
        try
        {
            foreach(var (criterion,score) in scored)
            {
                totalWeight+=criterion.Weight;
                weighted+=criterion.Weight*score;
            }
            if(totalWeight<=0m)
            {
                diagnostics.Add("Total criterion weight is invalid.");
                return new(rule.UseId,EvaluationStatus.NotEvaluable,null,null,null,null,context.DisplayDecimals,
                    contributions.AsReadOnly(),limiting.AsReadOnly(),diagnostics.AsReadOnly(),source,
                    rulesFingerprint,ruleFingerprint,true);
            }
            int rawScore=Math.Clamp(EvaluationMath.RoundAwayFromZero(weighted/totalWeight),0,
                EvaluationMath.MaxScore);
            int displayFixed=EvaluationMath.RoundToDisplayFixed(rawScore,context.DisplayDecimals);
            var grade=rule.Thresholds.Classify(displayFixed);
            string displayText=EvaluationMath.FormatDisplayScore(displayFixed,context.DisplayDecimals);
            foreach(var (criterion,score) in scored)
            {
                if(score<LimitingScoreThreshold)
                    limiting.Add(new(criterion.EffectId,EvaluationLimitingReason.LowScore,score));
            }
            limiting.Sort((left,right)=>
            {
                int compare=(left.CriterionScoreFixed??int.MaxValue).CompareTo(right.CriterionScoreFixed??int.MaxValue);
                return compare!=0?compare:StringComparer.Ordinal.Compare(left.EffectId,right.EffectId);
            });
            diagnostics.Sort(StringComparer.Ordinal);
            return new(rule.UseId,EvaluationStatus.Evaluated,rawScore,displayFixed,grade,displayText,
                context.DisplayDecimals,contributions.AsReadOnly(),limiting.AsReadOnly(),
                diagnostics.AsReadOnly(),source,rulesFingerprint,ruleFingerprint,true);
        }
        catch(OverflowException)
        {
            diagnostics.Add("Weighted score calculation overflowed.");
            diagnostics.Sort(StringComparer.Ordinal);
            return new(rule.UseId,EvaluationStatus.NotEvaluable,null,null,null,null,context.DisplayDecimals,
                contributions.AsReadOnly(),limiting.AsReadOnly(),diagnostics.AsReadOnly(),source,
                rulesFingerprint,ruleFingerprint,true);
        }
    }
}

/// <summary>按 GeneticsVisibility 四级契约裁剪评价结果，防止通过分值、贡献或诊断泄露受限信息。</summary>
internal static class EvaluationVisibilityProjector
{
    /// <summary>将权威内部结果投影为当前玩家允许看到的只读评价。</summary>
    internal static EvaluationProjection Project(EvaluationResult result,ResearchDifficulty difficulty)
    {
        ArgumentNullException.ThrowIfNull(result);
        if(result.Status==EvaluationStatus.MissingTrustedInput)
        {
            return new(result.UseId,EvaluationStatus.MissingTrustedInput,null,null,null,
                Array.Empty<EvaluationContribution>(),Array.Empty<EvaluationLimitingFactor>(),
                Array.Empty<string>(),false,false);
        }
        bool canSeeValues=GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.PhenotypeValues);
        if(result.Status==EvaluationStatus.NotApplicable)
        {
            return new(result.UseId,EvaluationStatus.NotApplicable,null,null,null,
                Array.Empty<EvaluationContribution>(),Array.Empty<EvaluationLimitingFactor>(),
                Array.Empty<string>(),false,result.IsAuthoritative);
        }
        if(!canSeeValues)
        {
            return new(result.UseId,EvaluationStatus.HiddenOrRestricted,null,null,null,
                Array.Empty<EvaluationContribution>(),Array.Empty<EvaluationLimitingFactor>(),
                Array.Empty<string>(),true,result.IsAuthoritative);
        }
        if(result.Status==EvaluationStatus.Evaluated)
        {
            return new(result.UseId,EvaluationStatus.Evaluated,result.Grade,result.DisplayScoreFixed,
                result.DisplayScoreText,result.Contributions,result.LimitingFactors,result.Diagnostics,
                false,result.IsAuthoritative);
        }
        return new(result.UseId,result.Status,null,null,null,result.Contributions,
            result.LimitingFactors,result.Diagnostics,false,result.IsAuthoritative);
    }
}
