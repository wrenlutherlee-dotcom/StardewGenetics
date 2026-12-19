namespace StardewGenetics.Base;

/// <summary>面向玩家的用途评价展示状态；由 B7.1 可见性投影映射得到。</summary>
internal enum UseEvaluationDisplayState
{
    Evaluated=0,
    NotApplicable=1,
    NotEvaluable=2,
    MissingTrustedInput=3,
    HiddenOrRestricted=4
}

/// <summary>可见评价贡献项的本地化展示视图；仅在投影允许时填充。</summary>
internal sealed record UseEvaluationContributionView(
    string EffectId,
    string EffectName,
    EvaluationContributionStatus Status,
    string StatusText,
    int? CriterionScoreFixed);

/// <summary>可见限制因素的本地化展示视图；仅在投影允许时填充。</summary>
internal sealed record UseEvaluationLimitingView(
    string EffectId,
    string EffectName,
    EvaluationLimitingReason Reason,
    string ReasonText,
    int? CriterionScoreFixed);

/// <summary>性状级改良建议或优势说明；只包含性状名称与方向，不包含位点、等位基因或条件。</summary>
internal sealed record UseEvaluationAdvice(
    string EffectId,
    string EffectName,
    string Direction,
    string Text,
    decimal Weight,
    int ImprovementFixed,
    decimal? TargetMin,
    decimal? TargetMax);

/// <summary>
/// 当前玩家可见的单一用途评价展示模型：只保存投影后的状态、等级、可见分值与建议，
/// 受限状态下不携带分值、贡献、限制因素、缺失提示或建议。
/// </summary>
internal sealed record UseEvaluationItem(
    string UseId,
    string UseName,
    UseEvaluationDisplayState State,
    EvaluationGrade? Grade,
    string GradeLabel,
    int? VisibleScoreFixed,
    string DisplayScoreText,
    bool ShowScore,
    bool Restricted,
    bool IsAuthoritative,
    IReadOnlyList<UseEvaluationContributionView> Contributions,
    IReadOnlyList<UseEvaluationLimitingView> LimitingFactors,
    IReadOnlyList<UseEvaluationAdvice> Advantages,
    IReadOnlyList<UseEvaluationAdvice> Improvements,
    IReadOnlyList<string> MissingNotes,
    string StateLabel)
{
    /// <summary>玩家可见状态文本；当前未表达等友好状态优先于通用枚举标签，不改变筛选语义。</summary>
    internal string DisplayStateText {get;init;}="";

    /// <summary>当前是否拥有合法可见的等级（可用于筛选与稳定排序）。</summary>
    internal bool HasVisibleGrade=>
        State==UseEvaluationDisplayState.Evaluated&&Grade.HasValue&&!Restricted;
}

/// <summary>材料详情/种质库展示评价所需的只读选项；不修改评价引擎或可见性契约。</summary>
internal sealed record MaterialEvaluationPresentationOptions(
    EvaluationService? Service,
    EvaluationRuleSet? RuleSet,
    EvaluationAuthority Authority=EvaluationAuthority.HostAuthoritative,
    string SaveScopeId="default",
    string? SubjectCategory=null,
    IReadOnlyDictionary<string,TastingEffectRange>? EffectRanges=null,
    int DisplayDecimals=1,
    IReadOnlyList<EvaluationRuleDefinition>? ExplicitRules=null,
    bool AllowPlayerExplicitRules=true);

/// <summary>用途评价主体构造辅助：官方花卉物种在缺少物品分类时使用已知花卉类别。</summary>
internal static class EvaluationSubjectFactory
{
    /// <summary>构造原材料评价主体；仅在分类缺失时对官方花卉物种使用 flower 类别。</summary>
    internal static EvaluationSubject RawMaterial(string? speciesId,string? itemId,string? category)
    {
        string? resolved=category;
        if(string.IsNullOrWhiteSpace(resolved)&&!string.IsNullOrWhiteSpace(speciesId))
        {
            foreach(var slug in BaseOfficialContent.FlowerSpeciesSlugs)
            {
                if(string.Equals(BaseOfficialContent.SpeciesIdFor(slug),speciesId,StringComparison.Ordinal))
                {
                    resolved="flower";
                    break;
                }
            }
        }
        return EvaluationSubject.RawMaterial(speciesId,itemId,resolved);
    }

    /// <summary>将物品分类数值映射为评价主体类别键；未知分类返回 null。</summary>
    internal static string? CategoryForItemCategory(int category)=>category switch
    {
        -80=>"flower",
        -79=>"fruit",
        -75=>"vegetable",
        -81=>"greens",
        _=>null
    };
}

/// <summary>用途评价展示构建器：复用 EvaluationService 投影与曲线计算，不建立平行评分引擎。</summary>
internal static class UseEvaluationPresenter
{
    private static readonly string[] OfficialUseOrder=
    {
        BaseEvaluationContent.ProductionUseId,
        BaseEvaluationContent.FreshEatingUseId,
        BaseEvaluationContent.ProcessingUseId,
        BaseEvaluationContent.CookingUseId,
        BaseEvaluationContent.OrnamentalUseId,
        BaseEvaluationContent.CommercialUseId
    };

    private const int LimitingScoreThreshold=5000;

    /// <summary>取得用途本地化名称；优先短 ID 键，其次完整 ID 键，最后可读回退。</summary>
    internal static string UseDisplayName(string useId,GeneticsBrowserText text)
    {
        if(string.IsNullOrWhiteSpace(useId))return string.Empty;
        string shortId=GeneticsBrowserText.ShortId(useId);
        string primary=text.Text("evaluation.use."+shortId);
        if(!string.Equals(primary,"evaluation.use."+shortId,StringComparison.Ordinal))return primary;
        string full=text.Text("evaluation.use."+useId);
        if(!string.Equals(full,"evaluation.use."+useId,StringComparison.Ordinal))return full;
        return string.IsNullOrWhiteSpace(shortId)?useId:shortId.Replace('_',' ');
    }

    /// <summary>取得评价等级本地化名称。</summary>
    internal static string GradeLabel(EvaluationGrade? grade,GeneticsBrowserText text)
    {
        if(!grade.HasValue)return string.Empty;
        string suffix=grade.Value switch
        {
            EvaluationGrade.Unsuitable=>"unsuitable",
            EvaluationGrade.Ordinary=>"ordinary",
            EvaluationGrade.Good=>"good",
            EvaluationGrade.Excellent=>"excellent",
            EvaluationGrade.Outstanding=>"outstanding",
            _=>"ordinary"
        };
        string key="evaluation.grade."+suffix;
        string value=text.Text(key);
        return string.Equals(value,key,StringComparison.Ordinal)?suffix:value;
    }

    /// <summary>取得评价状态本地化名称。</summary>
    internal static string StatusLabel(UseEvaluationDisplayState state,GeneticsBrowserText text)
    {
        string key=state switch
        {
            UseEvaluationDisplayState.Evaluated=>"evaluation.status.evaluated",
            UseEvaluationDisplayState.NotApplicable=>"evaluation.status.not-applicable",
            UseEvaluationDisplayState.NotEvaluable=>"evaluation.status.not-evaluable",
            UseEvaluationDisplayState.MissingTrustedInput=>"evaluation.status.missing-trusted-input",
            UseEvaluationDisplayState.HiddenOrRestricted=>"evaluation.status.hidden-restricted",
            _=>"evaluation.status.not-evaluable"
        };
        string value=text.Text(key);
        return string.Equals(value,key,StringComparison.Ordinal)?state.ToString():value;
    }

    /// <summary>按规则集动态取得用途 ID 列表；官方六用途优先，第三方合法用途自动追加。</summary>
    internal static IReadOnlyList<string> OrderedUseIds(EvaluationRuleSet? ruleSet,
        IReadOnlyList<EvaluationRuleDefinition>? explicitRules,bool allowExplicit,GeneticsBrowserText text)
    {
        if(ruleSet==null||!ruleSet.IsTrusted)return Array.Empty<string>();
        var ids=new SortedSet<string>(ruleSet.UseIds,StringComparer.Ordinal);
        if(allowExplicit&&explicitRules!=null)
        {
            foreach(var rule in explicitRules)
            {
                if(rule!=null&&rule.Layer==EvaluationRuleLayer.PlayerExplicit&&
                    !string.IsNullOrWhiteSpace(rule.UseId))ids.Add(rule.UseId);
            }
        }
        var officialRank=new Dictionary<string,int>(StringComparer.Ordinal);
        for(int i=0;i<OfficialUseOrder.Length;i++)officialRank[OfficialUseOrder[i]]=i;
        return ids.OrderBy(id=>officialRank.TryGetValue(id,out int rank)?rank:OfficialUseOrder.Length)
            .ThenBy(id=>UseDisplayName(id,text),StringComparer.Ordinal)
            .ThenBy(id=>id,StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>
    /// 对全部用途执行独立评价并转换为主角可见展示模型；任何异常均降级为缺少可信输入，
    /// 不向调用方暴露原始权威结果或隐藏字段。
    /// </summary>
    internal static IReadOnlyList<UseEvaluationItem> EvaluateAll(
        EvaluationService? service,
        EvaluationRuleSet? ruleSet,
        EvaluationSubject subject,
        EvaluationPhenotypeInput? phenotype,
        EvaluationAuthority authority,
        int displayDecimals,
        string saveScopeId,
        bool allowPlayerExplicitRules,
        IReadOnlyList<EvaluationRuleDefinition>? explicitRules,
        ResearchDifficulty difficulty,
        GeneticsBrowserText text,
        IReadOnlyDictionary<string,TastingEffectRange>? effectRanges=null)
    {
        if(service==null||ruleSet==null||!ruleSet.IsTrusted||subject==null)return Array.Empty<UseEvaluationItem>();
        var useIds=OrderedUseIds(ruleSet,explicitRules,allowPlayerExplicitRules,text);
        if(useIds.Count==0)return Array.Empty<UseEvaluationItem>();
        int decimals=Math.Clamp(displayDecimals,0,2);
        string scope=string.IsNullOrWhiteSpace(saveScopeId)?"default":saveScopeId;
        var results=new List<UseEvaluationItem>(useIds.Count);
        IReadOnlyList<EvaluationProjection> projections;
        try
        {
            var template=new EvaluationContext(useIds[0],authority,decimals,scope,allowPlayerExplicitRules);
            projections=service.EvaluateManyProjected(subject,phenotype,template,useIds,difficulty,explicitRules);
        }
        catch(Exception)
        {
            projections=Array.Empty<EvaluationProjection>();
        }
        if(projections.Count!=useIds.Count)
        {
            foreach(var useId in useIds)
                results.Add(UnavailableItem(useId,UseDisplayName(useId,text),text));
            return results.AsReadOnly();
        }
        for(int i=0;i<useIds.Count;i++)
        {
            string useId=useIds[i];
            string useName=UseDisplayName(useId,text);
            var context=new EvaluationContext(useId,authority,decimals,scope,allowPlayerExplicitRules);
            results.Add(Project(projections[i],useId,useName,subject,phenotype,ruleSet,context,difficulty,text,
                effectRanges,explicitRules));
        }
        return results.AsReadOnly();
    }

    /// <summary>
    /// 轻量单用途评价摘要：仅生成筛选/排序/列表摘要所需的合法投影状态、等级与可见分值，
    /// 不生成贡献/限制因素/改良建议等完整详情；用于列表按需筛选与排序。
    /// </summary>
    internal static UseEvaluationItem EvaluateSummary(
        EvaluationService? service,
        EvaluationRuleSet? ruleSet,
        EvaluationSubject subject,
        EvaluationPhenotypeInput? phenotype,
        string useId,
        EvaluationAuthority authority,
        int displayDecimals,
        string saveScopeId,
        bool allowPlayerExplicitRules,
        IReadOnlyList<EvaluationRuleDefinition>? explicitRules,
        ResearchDifficulty difficulty,
        GeneticsBrowserText text)
    {
        if(string.IsNullOrWhiteSpace(useId))
            return EmptyState(string.Empty,string.Empty,UseEvaluationDisplayState.MissingTrustedInput,false,false,text);
        string useName=UseDisplayName(useId,text);
        if(ruleSet==null||!ruleSet.IsTrusted||service==null)
            return UnavailableItem(useId,useName,text);
        if(phenotype==null||phenotype.Status!=EvaluationInputStatus.Trusted||
            authority==EvaluationAuthority.GuestUnverified)
            return EmptyState(useId,useName,UseEvaluationDisplayState.MissingTrustedInput,false,false,text);
        int decimals=Math.Clamp(displayDecimals,0,2);
        string scope=string.IsNullOrWhiteSpace(saveScopeId)?"default":saveScopeId;
        var context=new EvaluationContext(useId,authority,decimals,scope,allowPlayerExplicitRules);
        EvaluationProjection projection;
        try
        {
            projection=service.EvaluateProjected(subject,phenotype,context,difficulty,explicitRules);
        }
        catch(Exception)
        {
            return UnavailableItem(useId,useName,text);
        }
        return ProjectSummary(projection,useId,useName,context,text);
    }

    private static UseEvaluationItem ProjectSummary(EvaluationProjection projection,string useId,string useName,
        EvaluationContext context,GeneticsBrowserText text)
    {
        if(projection.Status==EvaluationStatus.NotApplicable)
            return EmptyState(useId,useName,UseEvaluationDisplayState.NotApplicable,false,projection.IsAuthoritative,text);
        if(projection.Status==EvaluationStatus.HiddenOrRestricted||projection.Restricted)
            return EmptyState(useId,useName,UseEvaluationDisplayState.HiddenOrRestricted,true,projection.IsAuthoritative,text);
        if(projection.Status==EvaluationStatus.MissingTrustedInput)
            return EmptyState(useId,useName,UseEvaluationDisplayState.MissingTrustedInput,false,projection.IsAuthoritative,text);
        if(projection.Status==EvaluationStatus.NotEvaluable)
            return EmptyState(useId,useName,UseEvaluationDisplayState.NotEvaluable,false,projection.IsAuthoritative,text);
        var grade=projection.Grade;
        string gradeLabel=GradeLabel(grade,text);
        bool showScore=projection.VisibleScoreFixed.HasValue&&!projection.Restricted;
        int? visibleScore=showScore?projection.VisibleScoreFixed:null;
        string scoreText=showScore
            ?(string.IsNullOrWhiteSpace(projection.DisplayScoreText)
                ?EvaluationMath.FormatDisplayScore(visibleScore!.Value,context.DisplayDecimals)
                :projection.DisplayScoreText!)
            :string.Empty;
        return new(useId,useName,UseEvaluationDisplayState.Evaluated,grade,gradeLabel,visibleScore,scoreText,
            showScore,false,projection.IsAuthoritative,Array.Empty<UseEvaluationContributionView>(),
            Array.Empty<UseEvaluationLimitingView>(),Array.Empty<UseEvaluationAdvice>(),
            Array.Empty<UseEvaluationAdvice>(),Array.Empty<string>(),
            StatusLabel(UseEvaluationDisplayState.Evaluated,text));
    }

    private static UseEvaluationItem UnavailableItem(string useId,string useName,GeneticsBrowserText text)=>
        new(useId,useName,UseEvaluationDisplayState.MissingTrustedInput,null,string.Empty,null,string.Empty,false,
            false,false,Array.Empty<UseEvaluationContributionView>(),
            Array.Empty<UseEvaluationLimitingView>(),Array.Empty<UseEvaluationAdvice>(),
            Array.Empty<UseEvaluationAdvice>(),Array.Empty<string>(),
            StatusLabel(UseEvaluationDisplayState.MissingTrustedInput,text));

    private static UseEvaluationItem Project(
        EvaluationProjection projection,
        string useId,
        string useName,
        EvaluationSubject subject,
        EvaluationPhenotypeInput? phenotype,
        EvaluationRuleSet ruleSet,
        EvaluationContext context,
        ResearchDifficulty difficulty,
        GeneticsBrowserText text,
        IReadOnlyDictionary<string,TastingEffectRange>? effectRanges,
        IReadOnlyList<EvaluationRuleDefinition>? explicitRules)
    {
        if(projection.Status==EvaluationStatus.NotApplicable)
            return EmptyState(useId,useName,UseEvaluationDisplayState.NotApplicable,false,projection.IsAuthoritative,text);
        if(projection.Status==EvaluationStatus.HiddenOrRestricted||projection.Restricted)
            return EmptyState(useId,useName,UseEvaluationDisplayState.HiddenOrRestricted,true,projection.IsAuthoritative,text);
        if(projection.Status==EvaluationStatus.MissingTrustedInput)
            return EmptyState(useId,useName,UseEvaluationDisplayState.MissingTrustedInput,false,projection.IsAuthoritative,text);

        var contributions=projection.Contributions.Select(item=>new UseEvaluationContributionView(
            item.EffectId,text.EffectName(item.EffectId),item.Status,
            ContributionStatusText(item.Status,text),item.CriterionScoreFixed)).ToArray();
        var limitations=projection.LimitingFactors.Select(item=>new UseEvaluationLimitingView(
            item.EffectId,text.EffectName(item.EffectId),item.Reason,
            LimitingReasonText(item.Reason,text),item.CriterionScoreFixed)).ToArray();
        bool hasAvailability=phenotype?.TraitAvailability!=null&&phenotype.TraitAvailability.Count>0;

        if(projection.Status==EvaluationStatus.NotEvaluable)
        {
            if(hasAvailability)
            {
                var classified=ClassifyNotEvaluable(projection.Contributions,phenotype!,text);
                if(classified.NotApplicable)
                    return EmptyState(useId,useName,UseEvaluationDisplayState.NotApplicable,false,
                        projection.IsAuthoritative,text);
                return new(useId,useName,UseEvaluationDisplayState.NotEvaluable,null,string.Empty,null,string.Empty,
                    false,false,projection.IsAuthoritative,contributions,limitations,
                    Array.Empty<UseEvaluationAdvice>(),Array.Empty<UseEvaluationAdvice>(),classified.Notes,
                    StatusLabel(UseEvaluationDisplayState.NotEvaluable,text))
                {
                    DisplayStateText=classified.NotExpressed?text.Text("evaluation.status.not-expressed"):string.Empty
                };
            }
            var missing=BuildMissingNotes(contributions,text);
            return new(useId,useName,UseEvaluationDisplayState.NotEvaluable,null,string.Empty,null,string.Empty,
                false,false,projection.IsAuthoritative,contributions,limitations,
                Array.Empty<UseEvaluationAdvice>(),Array.Empty<UseEvaluationAdvice>(),missing,
                StatusLabel(UseEvaluationDisplayState.NotEvaluable,text));
        }

        var grade=projection.Grade;
        string gradeLabel=GradeLabel(grade,text);
        bool showScore=projection.VisibleScoreFixed.HasValue&&!projection.Restricted;
        int? visibleScore=showScore?projection.VisibleScoreFixed:null;
        string scoreText=showScore
            ?(string.IsNullOrWhiteSpace(projection.DisplayScoreText)
                ?EvaluationMath.FormatDisplayScore(visibleScore!.Value,context.DisplayDecimals)
                :projection.DisplayScoreText!)
            :string.Empty;
        IReadOnlyList<UseEvaluationAdvice> advantages=Array.Empty<UseEvaluationAdvice>();
        IReadOnlyList<UseEvaluationAdvice> improvements=Array.Empty<UseEvaluationAdvice>();
        var notes=new List<string>();
        foreach(var contribution in contributions)
        {
            if(contribution.EffectName.Length==0)continue;
            if(contribution.Status is EvaluationContributionStatus.MissingOptionalOmitted or
                EvaluationContributionStatus.BlockedOptionalOmitted or
                EvaluationContributionStatus.NonNumericOptionalOmitted)
            {
                if(hasAvailability)
                {
                    var availability=AvailabilityOf(phenotype,contribution.EffectId);
                    if(availability==EvaluationTraitAvailability.SpeciesLacks)continue;
                    if(availability==EvaluationTraitAvailability.ExistsNotExpressed)
                    {
                        notes.Add(NotExpressedNote(contribution.EffectId,contribution.EffectName,text));
                        continue;
                    }
                    if(availability==EvaluationTraitAvailability.ConfigIncomplete)
                    {
                        notes.Add(ConfigIncompleteNote(contribution.EffectId,contribution.EffectName,text));
                        continue;
                    }
                }
                notes.Add(OptionalOmissionNote(contribution.Status,contribution.EffectName,text));
            }
        }
        if(showScore&&phenotype!=null&&phenotype.Status==EvaluationInputStatus.Trusted&&
            GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.UseEvaluationValues))
        {
            EvaluationRuleResolution resolution;
            try
            {
                resolution=EvaluationRuleResolver.Resolve(ruleSet,subject,useId,
                    context.AllowPlayerExplicitRules?explicitRules:null);
            }
            catch(Exception)
            {
                resolution=new(EvaluationRuleResolutionStatus.Conflict,null,Array.Empty<string>(),
                    Array.Empty<string>());
            }
            if(resolution.Status==EvaluationRuleResolutionStatus.Resolved&&resolution.Rule!=null)
            {
                try
                {
                    var advice=EvaluationAdvisor.Build(resolution.Rule,phenotype,text,effectRanges,
                        useName:useName);
                    advantages=advice.Advantages;
                    improvements=advice.Improvements;
                    if(!hasAvailability)
                        foreach(var note in advice.MissingNotes)notes.Add(note);
                }
                catch(Exception)
                {
                    advantages=Array.Empty<UseEvaluationAdvice>();
                    improvements=Array.Empty<UseEvaluationAdvice>();
                }
            }
        }
        var distinctNotes=notes.Where(note=>!string.IsNullOrWhiteSpace(note)).Distinct(StringComparer.Ordinal)
            .Take(6).ToArray();
        return new(useId,useName,UseEvaluationDisplayState.Evaluated,grade,gradeLabel,visibleScore,scoreText,
            showScore,false,projection.IsAuthoritative,contributions,limitations,advantages,improvements,
            distinctNotes,StatusLabel(UseEvaluationDisplayState.Evaluated,text));
    }

    private static UseEvaluationItem EmptyState(string useId,string useName,UseEvaluationDisplayState state,
        bool restricted,bool authoritative,GeneticsBrowserText text)=>
        new(useId,useName,state,null,string.Empty,null,string.Empty,false,restricted,authoritative,
            Array.Empty<UseEvaluationContributionView>(),Array.Empty<UseEvaluationLimitingView>(),
            Array.Empty<UseEvaluationAdvice>(),Array.Empty<UseEvaluationAdvice>(),Array.Empty<string>(),
            StatusLabel(state,text));

    private readonly record struct NotEvaluableClassification(bool NotApplicable,bool NotExpressed,
        IReadOnlyList<string> Notes);

    private static NotEvaluableClassification ClassifyNotEvaluable(IReadOnlyList<EvaluationContribution> contributions,
        EvaluationPhenotypeInput phenotype,GeneticsBrowserText text)
    {
        var required=contributions.Where(item=>item.Status is EvaluationContributionStatus.MissingRequired or
            EvaluationContributionStatus.BlockedRequired or
            EvaluationContributionStatus.NonNumericRequired).ToArray();
        if(required.Length>0)
        {
            if(required.Any(item=>AvailabilityOf(phenotype,item.EffectId)==EvaluationTraitAvailability.SpeciesLacks))
                return new(true,false,Array.Empty<string>());
            var config=required.Where(item=>
                AvailabilityOf(phenotype,item.EffectId)==EvaluationTraitAvailability.ConfigIncomplete).ToArray();
            if(config.Length>0)
                return new(false,false,ConfigNotes(config,text));
            if(required.All(item=>AvailabilityOf(phenotype,item.EffectId)==
                    EvaluationTraitAvailability.ExistsNotExpressed))
            {
                var notes=new List<string>();
                bool notExpressed=false;
                foreach(var item in required)
                {
                    string name=EffectLabel(item.EffectId,text);
                    if(item.Status==EvaluationContributionStatus.MissingRequired)
                    {
                        notes.Add(text.Format("evaluation.missing.not-expressed",name));
                        notExpressed=true;
                    }
                    else
                    {
                        notes.Add(RequiredFailureNote(item.Status,name,text));
                    }
                }
                return new(false,notExpressed,notes.Distinct(StringComparer.Ordinal).Take(6).ToArray());
            }
            var legacy=new List<string>();
            foreach(var item in required)
                legacy.Add(RequiredFailureNote(item.Status,EffectLabel(item.EffectId,text),text));
            return new(false,false,legacy.Distinct(StringComparer.Ordinal).Take(6).ToArray());
        }
        var availability=contributions.Select(item=>AvailabilityOf(phenotype,item.EffectId)).ToArray();
        if(availability.Length>0&&availability.All(value=>value==EvaluationTraitAvailability.SpeciesLacks))
            return new(true,false,Array.Empty<string>());
        var incomplete=contributions.Where(item=>
            AvailabilityOf(phenotype,item.EffectId)==EvaluationTraitAvailability.ConfigIncomplete).ToArray();
        if(incomplete.Length>0)return new(false,false,ConfigNotes(incomplete,text));
        var unexpressed=contributions.Where(item=>
            AvailabilityOf(phenotype,item.EffectId)==EvaluationTraitAvailability.ExistsNotExpressed).ToArray();
        if(unexpressed.Length>0&&contributions.All(item=>AvailabilityOf(phenotype,item.EffectId) is
                EvaluationTraitAvailability.ExistsNotExpressed or EvaluationTraitAvailability.SpeciesLacks))
        {
            var notes=unexpressed.Select(item=>text.Format("evaluation.missing.not-expressed",
                    EffectLabel(item.EffectId,text)))
                .Distinct(StringComparer.Ordinal).Take(6).ToArray();
            return new(false,true,notes);
        }
        return new(false,false,Array.Empty<string>());
    }

    private static IReadOnlyList<string> ConfigNotes(IEnumerable<EvaluationContribution> contributions,
        GeneticsBrowserText text)=>
        contributions.Select(item=>text.Format("evaluation.missing.config-incomplete",
                EffectLabel(item.EffectId,text)))
            .Distinct(StringComparer.Ordinal).Take(6).ToArray();

    private static EvaluationTraitAvailability AvailabilityOf(EvaluationPhenotypeInput? phenotype,string effectId)
    {
        if(string.IsNullOrWhiteSpace(effectId)||phenotype?.TraitAvailability==null||
            phenotype.TraitAvailability.Count==0)return EvaluationTraitAvailability.Unknown;
        return phenotype.TraitAvailability.TryGetValue(effectId,out var value)
            ?value:EvaluationTraitAvailability.ConfigIncomplete;
    }

    private static string EffectLabel(string effectId,GeneticsBrowserText text)
    {
        string name=text.EffectName(effectId);
        return string.IsNullOrWhiteSpace(name)?GeneticsBrowserText.ShortId(effectId):name;
    }

    private static IReadOnlyList<string> BuildMissingNotes(
        IReadOnlyList<UseEvaluationContributionView> contributions,GeneticsBrowserText text)
    {
        var notes=new List<string>();
        foreach(var contribution in contributions)
        {
            if(contribution.EffectName.Length==0)continue;
            if(contribution.Status is EvaluationContributionStatus.MissingRequired or
                EvaluationContributionStatus.BlockedRequired or
                EvaluationContributionStatus.NonNumericRequired)
                notes.Add(RequiredFailureNote(contribution.Status,contribution.EffectName,text));
        }
        return notes.Distinct(StringComparer.Ordinal).Take(6).ToArray();
    }

    internal static string ContributionStatusText(EvaluationContributionStatus status,GeneticsBrowserText text)
    {
        string key=status switch
        {
            EvaluationContributionStatus.Scored=>"evaluation.contribution.scored",
            EvaluationContributionStatus.MissingOptionalOmitted=>"evaluation.contribution.missing-optional",
            EvaluationContributionStatus.BlockedOptionalOmitted=>"evaluation.contribution.blocked-optional",
            EvaluationContributionStatus.NonNumericOptionalOmitted=>"evaluation.contribution.non-numeric-optional",
            EvaluationContributionStatus.MissingRequired=>"evaluation.contribution.missing-required",
            EvaluationContributionStatus.BlockedRequired=>"evaluation.contribution.blocked-required",
            EvaluationContributionStatus.NonNumericRequired=>"evaluation.contribution.non-numeric-required",
            _=>"evaluation.contribution.missing-required"
        };
        return text.Text(key);
    }

    internal static string LimitingReasonText(EvaluationLimitingReason reason,GeneticsBrowserText text)
    {
        string key=reason switch
        {
            EvaluationLimitingReason.MissingRequired=>"evaluation.limiting.missing-required",
            EvaluationLimitingReason.BlockedRequired=>"evaluation.limiting.blocked-required",
            EvaluationLimitingReason.NonNumericRequired=>"evaluation.limiting.non-numeric-required",
            EvaluationLimitingReason.LowScore=>"evaluation.limiting.low-score",
            _=>"evaluation.limiting.low-score"
        };
        return text.Text(key);
    }

    private static string RequiredFailureNote(EvaluationContributionStatus status,string effectName,
        GeneticsBrowserText text)
    {
        string key=status switch
        {
            EvaluationContributionStatus.BlockedRequired=>"evaluation.missing.blocked",
            EvaluationContributionStatus.NonNumericRequired=>"evaluation.missing.non-numeric",
            _=>"evaluation.missing.required"
        };
        return text.Format(key,effectName);
    }

    private static string OptionalOmissionNote(EvaluationContributionStatus status,string effectName,
        GeneticsBrowserText text)
    {
        string key=status switch
        {
            EvaluationContributionStatus.BlockedOptionalOmitted=>"evaluation.missing.blocked",
            EvaluationContributionStatus.NonNumericOptionalOmitted=>"evaluation.missing.non-numeric",
            _=>"evaluation.missing.optional"
        };
        return text.Format(key,effectName);
    }

    private static string NotExpressedNote(string effectId,string effectName,GeneticsBrowserText text)=>
        text.Format("evaluation.missing.not-expressed",
            string.IsNullOrWhiteSpace(effectName)?EffectLabel(effectId,text):effectName);

    private static string ConfigIncompleteNote(string effectId,string effectName,GeneticsBrowserText text)=>
        text.Format("evaluation.missing.config-incomplete",
            string.IsNullOrWhiteSpace(effectName)?EffectLabel(effectId,text):effectName);
}

/// <summary>
/// 性状级改良建议：直接复用 EvaluationMath.EvaluateCurve 与规则权重，
/// 只输出可见性状名称、方向和目标说明，不暴露位点/等位基因/条件/互作。
/// </summary>
internal static class EvaluationAdvisor
{
    internal sealed record Summary(
        IReadOnlyList<UseEvaluationAdvice> Advantages,
        IReadOnlyList<UseEvaluationAdvice> Improvements,
        IReadOnlyList<string> MissingNotes);

    private sealed record Improvement(
        string Direction,
        decimal? TargetMin,
        decimal? TargetMax,
        int ImprovementFixed,
        string Text);

    /// <summary>基于已解析规则与可信表型生成确定性排序的优势、改良方向与缺失提示。</summary>
    internal static Summary Build(
        EvaluationRuleDefinition rule,
        EvaluationPhenotypeInput phenotype,
        GeneticsBrowserText text,
        IReadOnlyDictionary<string,TastingEffectRange>? effectRanges=null,
        int maxAdvantages=3,
        int maxImprovements=3,
        string? useName=null)
    {
        const int strengthThreshold=5000;
        var advantages=new List<(UseEvaluationAdvice Advice,decimal Priority)>();
        var improvements=new List<(UseEvaluationAdvice Advice,decimal Priority)>();
        var missing=new List<string>();
        if(rule==null||phenotype==null||phenotype.Status!=EvaluationInputStatus.Trusted)
            return new(Array.Empty<UseEvaluationAdvice>(),Array.Empty<UseEvaluationAdvice>(),
                Array.Empty<string>());
        foreach(var criterion in rule.Criteria)
        {
            var effectName=text.EffectName(criterion.EffectId);
            if(string.IsNullOrWhiteSpace(effectName))effectName=GeneticsBrowserText.ShortId(criterion.EffectId);
            phenotype.Effects.TryGetValue(criterion.EffectId,out var entry);
            if(entry==null)
            {
                missing.Add(text.Format(criterion.Missing==EvaluationMissingPolicy.Required
                    ?"evaluation.missing.required":"evaluation.missing.optional",effectName));
                continue;
            }
            if(entry.Presence==PhenotypePresence.Blocked)
            {
                missing.Add(text.Format("evaluation.missing.blocked",effectName));
                continue;
            }
            if(entry.Presence!=PhenotypePresence.PresentNumeric||!entry.NumericValue.HasValue)
            {
                missing.Add(text.Format("evaluation.missing.non-numeric",effectName));
                continue;
            }
            decimal value=entry.NumericValue.Value;
            int score;
            try{score=EvaluationMath.EvaluateCurve(criterion.Curve,value);}
            catch(Exception)
            {
                missing.Add(text.Format("evaluation.missing.unavailable",effectName));
                continue;
            }
            if(score>=strengthThreshold)
            {
                string strength=text.Format("evaluation.advice.strength",effectName);
                var advice=new UseEvaluationAdvice(criterion.EffectId,effectName,"strength",strength,
                    criterion.Weight,score,null,null);
                advantages.Add((advice,criterion.Weight*score));
            }
            var improvement=ComputeImprovement(criterion,value,score,effectName,text,effectRanges);
            if(improvement!=null&&improvement.ImprovementFixed>0)
            {
                var advice=new UseEvaluationAdvice(criterion.EffectId,effectName,improvement.Direction,
                    improvement.Text,criterion.Weight,improvement.ImprovementFixed,
                    improvement.TargetMin,improvement.TargetMax);
                improvements.Add((advice,criterion.Weight*improvement.ImprovementFixed));
            }
        }
        var orderedAdvantages=advantages
            .OrderByDescending(item=>item.Priority)
            .ThenBy(item=>item.Advice.EffectId,StringComparer.Ordinal)
            .ThenBy(item=>item.Advice.Direction,StringComparer.Ordinal)
            .Take(Math.Max(0,maxAdvantages))
            .Select(item=>item.Advice).ToArray();
        var orderedImprovements=improvements
            .OrderByDescending(item=>item.Priority)
            .ThenBy(item=>item.Advice.EffectId,StringComparer.Ordinal)
            .ThenBy(item=>item.Advice.Direction,StringComparer.Ordinal)
            .Take(Math.Max(0,maxImprovements))
            .Select(item=>item.Advice).ToArray();
        var notes=missing.Where(note=>!string.IsNullOrWhiteSpace(note))
            .Distinct(StringComparer.Ordinal).Take(6).ToArray();
        return new(orderedAdvantages,orderedImprovements,notes);
    }

    private static Improvement? ComputeImprovement(EvaluationCriterionDefinition criterion,decimal value,
        int currentScore,string effectName,GeneticsBrowserText text,
        IReadOnlyDictionary<string,TastingEffectRange>? effectRanges)
    {
        TastingEffectRange? range=null;
        if(effectRanges!=null)effectRanges.TryGetValue(criterion.EffectId,out range);
        var curve=criterion.Curve;
        try
        {
            switch(curve.Kind)
            {
                case EvaluationCurveKind.Positive:
                {
                    if(!curve.Min.HasValue||!curve.Max.HasValue)return null;
                    decimal target=curve.Max.Value;
                    if(range!=null)target=Math.Min(target,range.Maximum);
                    if(target<=value)return null;
                    int targetScore=EvaluationMath.EvaluateCurve(curve,target);
                    int improvement=targetScore-currentScore;
                    if(improvement<=0)return null;
                    return new("increase",target,null,improvement,
                        text.Format("evaluation.advice.increase",effectName,FormatNumber(target)));
                }
                case EvaluationCurveKind.Inverse:
                {
                    if(!curve.Min.HasValue||!curve.Max.HasValue)return null;
                    decimal target=curve.Min.Value;
                    if(range!=null)target=Math.Max(target,range.Minimum);
                    if(target>=value)return null;
                    int targetScore=EvaluationMath.EvaluateCurve(curve,target);
                    int improvement=targetScore-currentScore;
                    if(improvement<=0)return null;
                    return new("decrease",null,target,improvement,
                        text.Format("evaluation.advice.decrease",effectName,FormatNumber(target)));
                }
                case EvaluationCurveKind.Optimal:
                {
                    if(!curve.Min.HasValue||!curve.Max.HasValue||!curve.IdealMin.HasValue||
                        !curve.IdealMax.HasValue)return null;
                    decimal idealMin=curve.IdealMin.Value,idealMax=curve.IdealMax.Value;
                    if(value>=idealMin&&value<=idealMax)return null;
                    if(value<idealMin)
                    {
                        decimal target=idealMin;
                        if(range!=null)target=Math.Min(target,range.Maximum);
                        if(target<=value)return null;
                        int targetScore=EvaluationMath.EvaluateCurve(curve,target);
                        int improvement=targetScore-currentScore;
                        if(improvement<=0)return null;
                        string adviceText=target<idealMin
                            ?text.Format("evaluation.advice.increase",effectName,FormatNumber(target))
                            :text.Format("evaluation.advice.enter-range",effectName,FormatNumber(idealMin),
                                FormatNumber(idealMax));
                        return new("increase",target,null,improvement,adviceText);
                    }
                    else
                    {
                        decimal target=idealMax;
                        if(range!=null)target=Math.Max(target,range.Minimum);
                        if(target>=value)return null;
                        int targetScore=EvaluationMath.EvaluateCurve(curve,target);
                        int improvement=targetScore-currentScore;
                        if(improvement<=0)return null;
                        string adviceText=target>idealMax
                            ?text.Format("evaluation.advice.decrease",effectName,FormatNumber(target))
                            :text.Format("evaluation.advice.enter-range",effectName,FormatNumber(idealMin),
                                FormatNumber(idealMax));
                        return new("decrease",null,target,improvement,adviceText);
                    }
                }
                case EvaluationCurveKind.Threshold:
                    return ComputeThresholdImprovement(criterion,curve,value,currentScore,effectName,text,range);
                default:
                    return null;
            }
        }
        catch(OverflowException)
        {
            return null;
        }
        catch(InvalidOperationException)
        {
            return null;
        }
    }

    private static Improvement? ComputeThresholdImprovement(EvaluationCriterionDefinition criterion,
        EvaluationCurveDefinition curve,decimal value,int currentScore,string effectName,GeneticsBrowserText text,
        TastingEffectRange? range)
    {
        var points=curve.Thresholds;
        if(points==null||points.Count==0)return null;
        int currentIndex=-1;
        for(int i=0;i<points.Count;i++)
        {
            var point=points[i];
            if(!point.UpTo.HasValue||value<=point.UpTo.Value)
            {
                currentIndex=i;
                break;
            }
        }
        if(currentIndex<0)return null;
        Improvement? best=null;
        decimal bestDistance=decimal.MaxValue;
        int currentBucketScore=points[currentIndex].Score;
        void Consider(int bucketIndex,bool upward,decimal boundary,decimal distance)
        {
            int bucketScore=points[bucketIndex].Score;
            if(bucketScore<=currentScore)return;
            int improvement=bucketScore-currentScore;
            string adviceText=upward
                ?text.Format("evaluation.advice.threshold-up",effectName,FormatNumber(boundary))
                :text.Format("evaluation.advice.threshold-down",effectName,FormatNumber(boundary));
            var candidate=new Improvement(upward?"increase":"decrease",
                upward?boundary:null,upward?null:boundary,improvement,adviceText);
            if(best==null||improvement>best.ImprovementFixed||
                improvement==best.ImprovementFixed&&distance<bestDistance)
            {
                best=candidate;
                bestDistance=distance;
            }
        }
        // 向上：找下一可到达且改善评分的较高数值桶；需要严格大于前一桶上界，并受效果范围上界约束。
        for(int j=currentIndex+1;j<points.Count;j++)
        {
            decimal? lower=points[j-1].UpTo;
            if(!lower.HasValue)continue;
            if(range!=null&&range.Maximum<=lower.Value)continue;
            decimal upper=points[j].UpTo??(range!=null?range.Maximum:lower.Value+1m);
            if(range!=null&&upper<range.Minimum)continue;
            if(points[j].Score<=currentScore)continue;
            Consider(j,true,lower.Value,Math.Abs(lower.Value-value));
            break;
        }
        // 向下：找下一可到达且改善评分的较低数值桶；需要小于等于该桶上界，并受效果范围下界约束。
        for(int j=currentIndex-1;j>=0;j--)
        {
            decimal? upper=points[j].UpTo;
            if(!upper.HasValue)continue;
            if(range!=null&&range.Minimum>upper.Value)continue;
            decimal lower=j==0?(range!=null?range.Minimum:upper.Value-1m):points[j-1].UpTo??upper.Value-1m;
            if(range!=null&&lower>=range.Maximum)continue;
            if(points[j].Score<=currentScore)continue;
            Consider(j,false,upper.Value,Math.Abs(value-upper.Value));
            break;
        }
        _=currentBucketScore;
        return best;
    }

    private static string FormatNumber(decimal value)=>EvaluationFingerprint.NormalizeDecimal(value);
}

/// <summary>评价展示相关的通用格式化辅助。</summary>
internal static class UseEvaluationText
{
    /// <summary>将评价展示模型转换为材料详情分组行；不适用项隐藏，受限项仅显示状态文本。</summary>
    internal static IReadOnlyList<PresentationRow> BuildMaterialRows(
        IReadOnlyList<UseEvaluationItem>? items,GeneticsBrowserText text,
        string? subjectCategory=null)
    {
        if(items==null||items.Count==0)return Array.Empty<PresentationRow>();
        var rows=new List<PresentationRow>();
        bool anyEvaluated=false;
        foreach(var item in items)
        {
            if(item==null||item.State==UseEvaluationDisplayState.NotApplicable)continue;
            switch(item.State)
            {
                case UseEvaluationDisplayState.Evaluated:
                {
                    anyEvaluated=true;
                    string value=item.ShowScore&&!string.IsNullOrWhiteSpace(item.DisplayScoreText)
                        ?string.Concat(item.GradeLabel,text.Text("tooltip.separator"),item.DisplayScoreText)
                        :item.GradeLabel;
                    rows.Add(new PresentationRow(item.UseName,value));
                    if(item.Advantages.Count>0)
                        rows.Add(new PresentationRow(
                            text.Format("material.evaluation.advantages",item.UseName),
                            string.Join(text.Text("tooltip.list-separator"),
                                item.Advantages.Select(advice=>advice.Text))));
                    if(item.Improvements.Count>0)
                        rows.Add(new PresentationRow(
                            text.Format("material.evaluation.improvements",item.UseName),
                            string.Join(text.Text("tooltip.list-separator"),
                                item.Improvements.Select(advice=>advice.Text))));
                    if(item.MissingNotes.Count>0)
                        rows.Add(new PresentationRow(
                            text.Format("material.evaluation.missing",item.UseName),
                            string.Join(text.Text("tooltip.list-separator"),item.MissingNotes)));
                    break;
                }
                case UseEvaluationDisplayState.NotEvaluable:
                {
                    string stateText=string.IsNullOrWhiteSpace(item.DisplayStateText)
                        ?item.StateLabel:item.DisplayStateText;
                    rows.Add(new PresentationRow(item.UseName,stateText));
                    if(item.MissingNotes.Count>0)
                        rows.Add(new PresentationRow(
                            text.Format("material.evaluation.missing",item.UseName),
                            string.Join(text.Text("tooltip.list-separator"),item.MissingNotes)));
                    break;
                }
                default:
                    rows.Add(new PresentationRow(item.UseName,item.StateLabel));
                    break;
            }
        }
        if(rows.Count==0)return Array.Empty<PresentationRow>();
        if(anyEvaluated)
        {
            rows.Add(new PresentationRow(text.Text("material.evaluation.disclaimer-label"),
                text.Text("material.evaluation.disclaimer")));
        }
        return rows.AsReadOnly();
    }
}
