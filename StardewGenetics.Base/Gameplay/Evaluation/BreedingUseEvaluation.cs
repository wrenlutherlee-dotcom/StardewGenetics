using StardewGenetics.Core.Api;

namespace StardewGenetics.Base;

/// <summary>候选用途评价概率分布条目；概率质量为原始份额，不重新归一化。</summary>
internal sealed record UsePredictionMass(
    UseEvaluationDisplayState State,
    EvaluationGrade? Grade,
    double ProbabilityMass);

/// <summary>
/// 单一用途在候选子代集合上的预测聚合：保留近似/截断/不可评价概率质量，
/// 不把未知质量当作零分，也不输出单一确定性期望值。
/// </summary>
internal sealed class BreedingUsePredictionItem
{
    internal string UseId {get;init;}="";
    internal string UseName {get;init;}="";
    internal IReadOnlyList<UsePredictionMass> Distribution {get;init;}=Array.Empty<UsePredictionMass>();
    internal bool HasVisibleGrades {get;init;}
    internal EvaluationGrade? MinGrade {get;init;}
    internal EvaluationGrade? MaxGrade {get;init;}
    internal double EvaluatedMass {get;init;}
    internal double OtherMass {get;init;}
    internal double UnknownMass {get;init;}
    internal bool IsApproximate {get;init;}
    internal bool IsTruncated {get;init;}
    internal bool IsComplete {get;init;}
    internal int CandidateCount {get;init;}
    internal int EvaluatedCandidateCount {get;init;}
}

/// <summary>
/// 育种/自交预测量化辅助：仅在现有预测契约给出可信候选基因型与概率质量时，
/// 调用既有 Core 表型查询与 EvaluationService 投影聚合候选用途评价；
/// 不重算遗传算法，不补造缺失概率，不将未知概率质量重新归一化。
/// </summary>
internal static class BreedingUseEvaluation
{
    internal const int MaximumCandidateEvaluations=64;
    private const double MassEpsilon=1e-9;

    internal static IReadOnlyList<BreedingUsePredictionItem> Build(
        EvaluationService? service,
        EvaluationRuleSet? ruleSet,
        IGeneticsQuery? query,
        IReadOnlyList<BreedingPredictionCandidate>? candidates,
        string? speciesId,
        string? itemId,
        string? category,
        EvaluationAuthority authority,
        string saveScopeId,
        int displayDecimals,
        ResearchDifficulty difficulty,
        GeneticsBrowserText text,
        bool approximate,
        int maxCandidates=MaximumCandidateEvaluations,
        GeneticsCatalog? catalog=null)
    {
        if(service==null||ruleSet==null||!ruleSet.IsTrusted||query==null||candidates==null||
            candidates.Count==0)return Array.Empty<BreedingUsePredictionItem>();
        var useIds=UseEvaluationPresenter.OrderedUseIds(ruleSet,null,false,text);
        if(useIds.Count==0)return Array.Empty<BreedingUsePredictionItem>();
        int cap=Math.Clamp(maxCandidates,1,MaximumCandidateEvaluations);
        var ordered=candidates.Where(candidate=>candidate!=null&&candidate.Record?.Material!=null)
            .OrderByDescending(candidate=>SanitizeProbability(candidate.Probability))
            .ThenBy(candidate=>candidate.Signature??string.Empty,StringComparer.Ordinal)
            .ThenBy(candidate=>candidate.Record.MaterialId??string.Empty,StringComparer.Ordinal)
            .ToArray();
        if(ordered.Length==0)return Array.Empty<BreedingUsePredictionItem>();
        bool truncated=ordered.Length>cap;
        var taken=ordered.Take(cap).ToArray();
        double takenMass=0;
        foreach(var candidate in taken)takenMass+=SanitizeProbability(candidate.Probability);
        takenMass=Math.Min(1d,takenMass);
        double unknownMass=truncated?Math.Max(0d,1d-takenMass):0d;
        if(!truncated&&1d-takenMass>MassEpsilon)unknownMass=1d-takenMass;
        if(!truncated&&unknownMass<=MassEpsilon)unknownMass=0;
        string scope=string.IsNullOrWhiteSpace(saveScopeId)?"default":saveScopeId;
        int decimals=Math.Clamp(displayDecimals,0,2);
        var subject=EvaluationSubjectFactory.RawMaterial(speciesId,itemId,category);

        var candidatesWithInputs=new List<(BreedingPredictionCandidate Candidate,double Probability,
            EvaluationPhenotypeInput? Input)>();
        foreach(var candidate in taken)
        {
            double probability=SanitizeProbability(candidate.Probability);
            EvaluationPhenotypeInput? input;
            try
            {
                var effects=query.EvaluatePhenotype(candidate.Record);
                input=EvaluationPhenotypeAdapter.FromCore(effects,candidate.Record,catalog);
            }
            catch(Exception)
            {
                input=EvaluationPhenotypeInput.Unavailable();
            }
            candidatesWithInputs.Add((candidate,probability,input));
        }

        var massesByUse=new List<Dictionary<(UseEvaluationDisplayState State,EvaluationGrade? Grade),double>>(useIds.Count);
        var evaluatedByUse=new double[useIds.Count];
        var otherByUse=new double[useIds.Count];
        var evaluatedCandidatesByUse=new int[useIds.Count];
        var minGradeByUse=new EvaluationGrade?[useIds.Count];
        var maxGradeByUse=new EvaluationGrade?[useIds.Count];
        for(int i=0;i<useIds.Count;i++)
            massesByUse.Add(new Dictionary<(UseEvaluationDisplayState,EvaluationGrade?),double>());
        var template=new EvaluationContext(useIds[0],authority,decimals,scope,true);
        foreach(var entry in candidatesWithInputs)
        {
            double probability=entry.Probability;
            if(probability<=0)continue;
            IReadOnlyList<EvaluationProjection> projections;
            try
            {
                projections=service.EvaluateManyProjected(subject,entry.Input,template,useIds,difficulty);
            }
            catch(Exception)
            {
                for(int i=0;i<useIds.Count;i++)
                {
                    AddMass(massesByUse[i],UseEvaluationDisplayState.MissingTrustedInput,null,probability);
                    otherByUse[i]+=probability;
                }
                continue;
            }
            if(projections.Count!=useIds.Count)
            {
                for(int i=0;i<useIds.Count;i++)
                {
                    AddMass(massesByUse[i],UseEvaluationDisplayState.MissingTrustedInput,null,probability);
                    otherByUse[i]+=probability;
                }
                continue;
            }
            for(int i=0;i<useIds.Count;i++)
            {
                var projection=projections[i];
                var state=MapState(projection);
                var grade=state==UseEvaluationDisplayState.Evaluated&&!projection.Restricted
                    ?projection.Grade:null;
                if(state==UseEvaluationDisplayState.Evaluated&&grade.HasValue&&!projection.Restricted)
                {
                    evaluatedByUse[i]+=probability;
                    evaluatedCandidatesByUse[i]++;
                    AddMass(massesByUse[i],state,grade,probability);
                    if(!minGradeByUse[i].HasValue||grade.Value<minGradeByUse[i]!.Value)minGradeByUse[i]=grade.Value;
                    if(!maxGradeByUse[i].HasValue||grade.Value>maxGradeByUse[i]!.Value)maxGradeByUse[i]=grade.Value;
                }
                else
                {
                    otherByUse[i]+=probability;
                    AddMass(massesByUse[i],state,null,probability);
                }
            }
        }
        var results=new List<BreedingUsePredictionItem>(useIds.Count);
        for(int i=0;i<useIds.Count;i++)
        {
            string useId=useIds[i];
            double evaluatedMass=evaluatedByUse[i],otherMass=otherByUse[i];
            int evaluatedCandidates=evaluatedCandidatesByUse[i];
            var distribution=massesByUse[i].Select(pair=>new UsePredictionMass(pair.Key.State,pair.Key.Grade,
                    Math.Round(pair.Value,9)))
                .OrderBy(item=>item.State==UseEvaluationDisplayState.Evaluated?0:1)
                .ThenByDescending(item=>item.State==UseEvaluationDisplayState.Evaluated&&item.Grade.HasValue
                    ?(int)item.Grade.Value:-1)
                .ThenBy(item=>(int)item.State)
                .ToArray();
            bool complete=!truncated&&otherMass<=MassEpsilon&&unknownMass<=MassEpsilon;
            results.Add(new BreedingUsePredictionItem
            {
                UseId=useId,
                UseName=UseEvaluationPresenter.UseDisplayName(useId,text),
                Distribution=distribution,
                HasVisibleGrades=evaluatedCandidates>0,
                MinGrade=minGradeByUse[i],
                MaxGrade=maxGradeByUse[i],
                EvaluatedMass=Math.Round(evaluatedMass,9),
                OtherMass=Math.Round(otherMass,9),
                UnknownMass=Math.Round(unknownMass,9),
                IsApproximate=approximate,
                IsTruncated=truncated,
                IsComplete=complete,
                CandidateCount=taken.Length,
                EvaluatedCandidateCount=evaluatedCandidates
            });
        }
        return results.AsReadOnly();
    }

    private static UseEvaluationDisplayState MapState(EvaluationProjection projection)
    {
        if(projection.Restricted||projection.Status==EvaluationStatus.HiddenOrRestricted)
            return UseEvaluationDisplayState.HiddenOrRestricted;
        return projection.Status switch
        {
            EvaluationStatus.Evaluated=>UseEvaluationDisplayState.Evaluated,
            EvaluationStatus.NotApplicable=>UseEvaluationDisplayState.NotApplicable,
            EvaluationStatus.NotEvaluable=>UseEvaluationDisplayState.NotEvaluable,
            EvaluationStatus.MissingTrustedInput=>UseEvaluationDisplayState.MissingTrustedInput,
            _=>UseEvaluationDisplayState.MissingTrustedInput
        };
    }

    private static void AddMass(Dictionary<(UseEvaluationDisplayState,EvaluationGrade?),double> masses,
        UseEvaluationDisplayState state,EvaluationGrade? grade,double probability)
    {
        var key=(state,grade);
        masses[key]=masses.TryGetValue(key,out double current)?current+probability:probability;
    }

    private static double SanitizeProbability(double value)=>
        double.IsFinite(value)&&value>0?Math.Min(value,1d):0d;
}
