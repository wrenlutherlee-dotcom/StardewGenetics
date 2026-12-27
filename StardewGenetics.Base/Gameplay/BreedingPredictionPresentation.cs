namespace StardewGenetics.Base;

/// <summary>
/// 育种预测难度策略：仅由现有四档可见性契约决定是否允许精确/统计预测及各结果字段可见性，
/// 不再要求不存在的检测玩法或永久 Mastered 材料结论。
/// </summary>
internal sealed class BreedingPredictionPolicy
{
    internal bool ExactAllowed {get;init;}
    internal bool ShowGenotype {get;init;}
    internal bool ShowAlleles {get;init;}
    internal bool ShowChromosome {get;init;}
    internal bool ShowPloidy {get;init;}
    internal bool ShowPhenotype {get;init;}
    internal bool ShowTargets {get;init;}
    internal string? RestrictedReasonCode {get;init;}
    internal string? RestrictedReasonKey {get;init;}

    /// <summary>按科研难度评估预测能力与结果展示权限；受限难度给出明确限制原因。</summary>
    internal static BreedingPredictionPolicy Evaluate(ResearchDifficulty difficulty)
    {
        if(difficulty==ResearchDifficulty.Hardcore)
        {
            return new BreedingPredictionPolicy
            {
                RestrictedReasonCode="difficulty_hardcore",
                RestrictedReasonKey="breeding.prediction.reason.difficulty_hardcore"
            };
        }
        if(difficulty==ResearchDifficulty.Hard)
        {
            return new BreedingPredictionPolicy
            {
                RestrictedReasonCode="difficulty_hard",
                RestrictedReasonKey="breeding.prediction.reason.difficulty_hard"
            };
        }
        if(!GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ExactOffspringPrediction))
        {
            return new BreedingPredictionPolicy
            {
                RestrictedReasonCode="difficulty_restricted",
                RestrictedReasonKey="breeding.prediction.reason.difficulty_restricted"
            };
        }
        bool showGenotype=GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualGenotype);
        bool showPhenotype=GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ObservablePhenotype);
        return new BreedingPredictionPolicy
        {
            ExactAllowed=true,
            ShowGenotype=showGenotype,
            ShowAlleles=GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualAlleles),
            ShowChromosome=GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ChromosomeStructure),
            ShowPloidy=GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.MaterialPloidy),
            ShowPhenotype=showPhenotype,
            ShowTargets=showPhenotype
        };
    }
}

/// <summary>
/// 预测结果展示过滤：计算结果仅包含原始统计，最终可见字段与行由策略统一裁剪，
/// 防止受限难度通过概率、行、计数或排序间接泄露隐藏遗传信息。
/// </summary>
internal static class BreedingPredictionPresentation
{
    internal static BreedingPredictionResult Apply(BreedingPredictionResult raw,BreedingPredictionPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(raw);
        ArgumentNullException.ThrowIfNull(policy);
        if(!policy.ExactAllowed)
        {
            return new BreedingPredictionResult
            {
                Mode=BreedingPredictionMode.Restricted,
                IsComplete=false,
                StrategyLabel=raw.StrategyLabel,
                ReasonCode=policy.RestrictedReasonCode??"difficulty_restricted",
                ReasonText=raw.ReasonText,
                Compatible=raw.Compatible,
                BlockingStatus=raw.BlockingStatus,
                CompatibilityStatus=raw.CompatibilityStatus,
                RequestedSamples=raw.RequestedSamples,
                ParentSummary=raw.ParentSummary,
                DenominatorAttemptsLabel=raw.DenominatorAttemptsLabel,
                DenominatorOffspringLabel=raw.DenominatorOffspringLabel
            };
        }
        return new BreedingPredictionResult
        {
            Mode=raw.Mode,
            IsComplete=raw.IsComplete,
            StrategyLabel=raw.StrategyLabel,
            ReasonCode=raw.ReasonCode,
            ReasonText=raw.ReasonText,
            Compatible=raw.Compatible,
            BlockingStatus=raw.BlockingStatus,
            CompatibilityStatus=raw.CompatibilityStatus,
            RequestedSamples=raw.RequestedSamples,
            ValidSamples=raw.ValidSamples,
            TotalCombinations=raw.TotalCombinations,
            MaxCombinations=raw.MaxCombinations,
            ShowGenotype=policy.ShowGenotype,
            ShowAlleles=policy.ShowAlleles,
            ShowChromosome=policy.ShowChromosome,
            ShowPloidy=policy.ShowPloidy,
            ShowPhenotype=policy.ShowPhenotype,
            ShowViability=raw.ShowViability,
            ShowFertility=raw.ShowFertility,
            ShowTargets=raw.ShowTargets&&policy.ShowTargets,
            ViableRate=raw.ViableRate,
            FertilityRate=raw.FertilityRate,
            TargetCombinationProbability=policy.ShowTargets?raw.TargetCombinationProbability:null,
            ViableRateText=raw.ViableRateText,
            FertilityRateText=raw.FertilityRateText,
            TargetCombinationText=policy.ShowTargets?raw.TargetCombinationText:string.Empty,
            UncertaintyNote=raw.UncertaintyNote,
            OutcomeRows=raw.OutcomeRows,
            GenotypeRows=policy.ShowGenotype?raw.GenotypeRows:Array.Empty<BreedingPredictionRow>(),
            PhenotypeRows=policy.ShowPhenotype?raw.PhenotypeRows:Array.Empty<BreedingPredictionRow>(),
            ResistanceRows=policy.ShowPhenotype?raw.ResistanceRows:Array.Empty<BreedingPredictionRow>(),
            PloidyRows=policy.ShowPloidy?raw.PloidyRows:Array.Empty<BreedingPredictionRow>(),
            ChromosomeRows=policy.ShowChromosome?raw.ChromosomeRows:Array.Empty<BreedingPredictionRow>(),
            LinkageRows=policy.ShowChromosome?raw.LinkageRows:Array.Empty<BreedingPredictionRow>(),
            TargetRows=policy.ShowTargets?raw.TargetRows:Array.Empty<BreedingPredictionRow>(),
            ParentSummary=raw.ParentSummary,
            DenominatorAttemptsLabel=raw.DenominatorAttemptsLabel,
            DenominatorOffspringLabel=raw.DenominatorOffspringLabel,
            Candidates=raw.Candidates
        };
    }
}
