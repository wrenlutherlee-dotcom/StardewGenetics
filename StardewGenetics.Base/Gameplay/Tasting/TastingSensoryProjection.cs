using StardewGenetics.Core.Api;

namespace StardewGenetics.Base;

/// <summary>合法感官效果的有效数值范围；来源于 Core 冻结目录。</summary>
internal sealed record TastingEffectRange(string EffectId,decimal Minimum,decimal Maximum);

/// <summary>从 Core 冻结目录提取感官分段所需范围；缺失/非法范围跳过，不猜测。</summary>
internal static class TastingEffectRanges
{
    internal static IReadOnlyDictionary<string,TastingEffectRange> FromCatalog(GeneticsCatalog? catalog)
    {
        var result=new Dictionary<string,TastingEffectRange>(StringComparer.Ordinal);
        if(catalog?.Effects==null)return result;
        foreach(var effect in catalog.Effects)
        {
            if(effect==null||string.IsNullOrWhiteSpace(effect.Id)||
                effect.Minimum is not double minimum||effect.Maximum is not double maximum||
                !double.IsFinite(minimum)||!double.IsFinite(maximum)||minimum>=maximum)
                continue;
            try
            {
                decimal min=(decimal)minimum;
                decimal max=(decimal)maximum;
                if(min>=max)continue;
                result[effect.Id]=new TastingEffectRange(effect.Id,min,max);
            }
            catch(OverflowException)
            {
            }
        }
        return result;
    }
}

/// <summary>安全品鉴投影结果；仅包含合法感官观察与合法鲜食结论，不携带基因型或非感官评价内部字段。</summary>
internal sealed record TastingSensoryProjectionResult(
    bool Success,
    TastingOutcomeStatus Status,
    TastingKnowledge? Knowledge=null,
    string? Error=null);

/// <summary>
/// B7.2 感官知识投影：
/// 仅使用评价内容配置声明的合法感官性状数值生成粗粒度档位，并以仅含感官输入的 B7.1 鲜食评价投影等级；
/// 非感官性状（营养/治疗/经济/生产等）永不进入投影或结论，缺失感官性状不虚构描述。
/// </summary>
internal static class TastingSensoryProjector
{
    internal static TastingSensoryProjectionResult Project(EvaluationRuleSet? ruleSet,
        EvaluationPhenotypeInput? phenotype,EvaluationSubject? subject,EvaluationContext? context,
        IReadOnlyDictionary<string,TastingEffectRange>? ranges,EvaluationService? service)
    {
        if(ruleSet==null||!ruleSet.IsTrusted||ruleSet.TastingSensoryEffectIds.Count==0||
            phenotype==null||phenotype.Status!=EvaluationInputStatus.Trusted||
            subject==null||context==null||ranges==null||service==null)
            return new(false,TastingOutcomeStatus.UntrustedInput,Error:"tasting.projection_input_untrusted");
        if(!context.IsValid(out _))
            return new(false,TastingOutcomeStatus.Invalid,Error:"tasting.context_invalid");
        var observations=new List<SensoryObservation>();
        var sensoryEffects=new Dictionary<string,PhenotypeEntry>(StringComparer.Ordinal);
        foreach(var effectId in ruleSet.TastingSensoryEffectIds)
        {
            if(!phenotype.Effects.TryGetValue(effectId,out var entry)||entry==null)continue;
            if(entry.Presence!=PhenotypePresence.PresentNumeric||!entry.NumericValue.HasValue)continue;
            if(!ranges.TryGetValue(effectId,out var range)||range.Minimum>=range.Maximum)continue;
            decimal value=entry.NumericValue.Value;
            var band=ClassifyBand(value,range.Minimum,range.Maximum);
            observations.Add(new SensoryObservation(effectId,band));
            sensoryEffects[effectId]=PhenotypeEntry.Numeric(value);
            if(observations.Count>TastingContract.MaximumSensoryEntriesPerKnowledge)
                return new(false,TastingOutcomeStatus.UntrustedInput,Error:"tasting.too_many_sensory_effects");
        }
        observations.Sort((left,right)=>StringComparer.Ordinal.Compare(left.EffectId,right.EffectId));
        TastingConclusion conclusion=TastingConclusion.None;
        if(observations.Count>0)
        {
            var sensoryInput=EvaluationPhenotypeInput.Trusted(sensoryEffects);
            var evaluationContext=new EvaluationContext(BaseEvaluationContent.FreshEatingUseId,
                context.Authority,2,context.SaveScopeId,false);
            EvaluationResult result;
            try
            {
                result=service.EvaluateAuthoritative(subject,sensoryInput,evaluationContext);
            }
            catch(Exception)
            {
                return new(false,TastingOutcomeStatus.UntrustedInput,Error:"tasting.evaluation_failed");
            }
            if(result.Status==EvaluationStatus.Evaluated&&result.Grade.HasValue)
                conclusion=MapConclusion(result.Grade.Value);
        }
        string knowledgeId=TastingKnowledgeFingerprint.Compute(observations,conclusion);
        var knowledge=new TastingKnowledge(knowledgeId,Array.AsReadOnly(observations.ToArray()),conclusion);
        return new(true,TastingOutcomeStatus.RecordedFirstTime,knowledge);
    }

    /// <summary>将合法数值按固定归一化区间映射到 0—4 粗粒度档位，边界确定且不保存精确值。</summary>
    internal static SensoryBand ClassifyBand(decimal value,decimal minimum,decimal maximum)
    {
        if(maximum<=minimum||value<=minimum)return SensoryBand.None;
        decimal normalized=(value-minimum)/(maximum-minimum);
        if(normalized<=0m)return SensoryBand.None;
        if(normalized<=0.25m)return SensoryBand.Subtle;
        if(normalized<=0.5m)return SensoryBand.Moderate;
        if(normalized<=0.75m)return SensoryBand.Strong;
        return SensoryBand.Intense;
    }

    /// <summary>仅基于合法感官输入的鲜食等级映射到品鉴结论。</summary>
    internal static TastingConclusion MapConclusion(EvaluationGrade grade)=>grade switch
    {
        EvaluationGrade.Unsuitable=>TastingConclusion.Unsuitable,
        EvaluationGrade.Ordinary=>TastingConclusion.Ordinary,
        EvaluationGrade.Good=>TastingConclusion.Good,
        EvaluationGrade.Excellent=>TastingConclusion.Excellent,
        EvaluationGrade.Outstanding=>TastingConclusion.Outstanding,
        _=>TastingConclusion.None
    };
}
