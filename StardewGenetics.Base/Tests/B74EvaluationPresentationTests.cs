using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B74EvaluationPresentationTests
{
    [Fact]
    public void MaterialDetailShowsDefaultAndThirdPartyUsesDynamicallyWithConsistentGradesAndNoAggregateScore()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var thirdParty=B73TestSupport.ThirdPartyPack("Demo.B74",new[]
        {
            B74TestSupport.Rule("Demo.B74.rule.umami","Demo.B74.use.umami",EvaluationRuleLayer.BaseDefault,
                B74TestSupport.Criterion(B74TestSupport.Stability,2m,EvaluationMissingPolicy.Optional,
                    B74TestSupport.Positive(0m,1m)))
        });
        var ruleSet=B74TestSupport.BuildRules(mutateOfficial:pack=>
        {
            pack.Rules??=new List<EvaluationRuleConfig>();
            foreach(var rule in pack.Rules)
                rule.Criteria=new List<EvaluationCriterionConfig>
                {
                    B74TestSupport.Criterion(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Optional,
                        B74TestSupport.Positive(0m,1m))
                };
        },extraPacks:("Demo.B74",thirdParty));
        var service=new EvaluationService(()=>ruleSet);
        var effectRanges=TastingEffectRanges.FromCatalog(catalog);
        var record=core.InitialMaterials.Create(B74TestSupport.ParsnipSpecies);
        var tracked=B2TestSupport.TrackMaterial(core,record,"b74-parsnip",1,"b74-save");
        var lookup=B2TestSupport.Lookup(tracked);
        var state=new CodexSaveState();
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,tracked,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        var options=new MaterialEvaluationPresentationOptions(service,ruleSet,EvaluationAuthority.HostAuthoritative,
            "b74-save",null,effectRanges,1);
        var presentation=CodexPresentation.BuildMaterial(lookup,"Parsnip Seeds",catalog,core.Query,state,
            ResearchDifficulty.Normal,text,null,options);
        Assert.True(presentation.Available);
        var evaluationSection=Assert.Single(presentation.Detail.Sections,
            section=>section.Header==text.Text("material.section.evaluation"));
        var rowLabels=evaluationSection.Rows.Select(row=>row.Label).ToArray();
        foreach(var key in new[]
                {
                    "evaluation.use.production","evaluation.use.fresh_eating","evaluation.use.processing",
                    "evaluation.use.cooking","evaluation.use.commercial"
                })
            Assert.Contains(text.Text(key),rowLabels);
        // Parsnip is not a flower: ornamental rule is not applicable and is hidden rather than shown as zero.
        Assert.DoesNotContain(text.Text("evaluation.use.ornamental"),rowLabels);
        // Third-party legal use appears dynamically without changing engine code.
        Assert.Contains("umami",rowLabels);
        Assert.Contains(evaluationSection.Rows,row=>row.Value.Contains(
            text.Text("material.evaluation.disclaimer"),StringComparison.Ordinal));
        Assert.DoesNotContain(evaluationSection.Rows,row=>
            row.Label.Contains("total",StringComparison.OrdinalIgnoreCase)||
            row.Label.Contains("overall",StringComparison.OrdinalIgnoreCase));

        var subject=EvaluationSubjectFactory.RawMaterial(B74TestSupport.ParsnipSpecies,lookup.ObjectId,null);
        var phenotype=EvaluationPhenotypeAdapter.FromHostLookup(lookup,core.Query,catalog);
        var projected=service.EvaluateAllProjected(subject,phenotype,
            new EvaluationContext(BaseEvaluationContent.ProductionUseId,EvaluationAuthority.HostAuthoritative,1,
                "b74-save"),ResearchDifficulty.Normal);
        var production=projected.Single(item=>item.UseId==BaseEvaluationContent.ProductionUseId);
        var rendered=UseEvaluationPresenter.EvaluateAll(service,ruleSet,subject,phenotype,
            EvaluationAuthority.HostAuthoritative,1,"b74-save",true,null,ResearchDifficulty.Normal,text,effectRanges)
            .Single(item=>item.UseId==BaseEvaluationContent.ProductionUseId);
        Assert.Equal(UseEvaluationDisplayState.Evaluated,rendered.State);
        Assert.Equal(production.Grade,rendered.Grade);
        Assert.Equal(production.VisibleScoreFixed,rendered.VisibleScoreFixed);
        Assert.Equal(projectionText(production),rendered.DisplayScoreText);
        Assert.Equal(UseEvaluationPresenter.GradeLabel(production.Grade,text),rendered.GradeLabel);
        var productionRow=evaluationSection.Rows.First(row=>row.Label==rendered.UseName);
        Assert.Contains(rendered.GradeLabel,productionRow.Value,StringComparison.Ordinal);
        Assert.Contains(rendered.DisplayScoreText,productionRow.Value,StringComparison.Ordinal);

        static string projectionText(EvaluationProjection projection)=>
            projection.DisplayScoreText??string.Empty;
    }

    [Fact]
    public void EvaluationStatesDistinguishNotApplicableNotEvaluableMissingInputAndRestricted()
    {
        var text=B2TestSupport.EnglishText();
        string useId=BaseOfficialContent.OwnerId+".use.state_test";
        var ruleSet=B74TestSupport.RulesWithUse("state_test",new[]
            {
                B74TestSupport.Criterion(B74TestSupport.Yield,1m,EvaluationMissingPolicy.Required,
                    B74TestSupport.Positive(0m,1m))
            },species:new[]{B74TestSupport.ParsnipSpecies});
        var service=new EvaluationService(()=>ruleSet);
        var subject=EvaluationSubjectFactory.RawMaterial(B74TestSupport.ParsnipSpecies,null,null);
        var context=new EvaluationContext(useId,EvaluationAuthority.HostAuthoritative,1,"save-a");
        var good=B74TestSupport.Pheno((B74TestSupport.Yield,0.8m));
        var notApplicableSubject=EvaluationSubject.RawMaterial("Other.species",null,null);
        var evaluated=service.EvaluateProjected(subject,good,context,ResearchDifficulty.Normal);
        Assert.Equal(EvaluationStatus.Evaluated,evaluated.Status);
        var notApplicable=service.EvaluateProjected(notApplicableSubject,good,context,ResearchDifficulty.Normal);
        Assert.Equal(EvaluationStatus.NotApplicable,notApplicable.Status);
        var notEvaluable=service.EvaluateProjected(subject,B74TestSupport.Pheno(),
            context,ResearchDifficulty.Normal);
        Assert.Equal(EvaluationStatus.NotEvaluable,notEvaluable.Status);
        var missingInput=service.EvaluateProjected(subject,EvaluationPhenotypeInput.Unavailable(),
            context,ResearchDifficulty.Normal);
        Assert.Equal(EvaluationStatus.MissingTrustedInput,missingInput.Status);
        var restricted=service.EvaluateProjected(subject,good,context,ResearchDifficulty.Hardcore);
        Assert.Equal(EvaluationStatus.HiddenOrRestricted,restricted.Status);

        var all=UseEvaluationPresenter.EvaluateAll(service,ruleSet,EvaluationSubject.RawMaterial(
                B74TestSupport.ParsnipSpecies,null,null),B74TestSupport.Pheno(),
            EvaluationAuthority.HostAuthoritative,1,"save-a",true,null,ResearchDifficulty.Normal,text);
        var item=Assert.Single(all);
        Assert.Equal(UseEvaluationDisplayState.NotEvaluable,item.State);
        Assert.Contains(item.MissingNotes,note=>note.Contains(text.Text("trait.effect.yield_bonus"),
            StringComparison.Ordinal));
        Assert.Null(item.VisibleScoreFixed);
        var rows=UseEvaluationText.BuildMaterialRows(all,text);
        Assert.Contains(rows,row=>row.Value==text.Text("evaluation.status.not-evaluable"));
        Assert.Contains(rows,row=>row.Value.Contains(text.Text("trait.effect.yield_bonus"),StringComparison.Ordinal));

        var restrictedAll=UseEvaluationPresenter.EvaluateAll(service,ruleSet,
            EvaluationSubject.RawMaterial(B74TestSupport.ParsnipSpecies,null,null),good,
            EvaluationAuthority.HostAuthoritative,1,"save-a",true,null,ResearchDifficulty.Hardcore,text);
        var restrictedItem=Assert.Single(restrictedAll);
        Assert.Equal(UseEvaluationDisplayState.HiddenOrRestricted,restrictedItem.State);
        Assert.True(restrictedItem.Restricted);
        Assert.Null(restrictedItem.VisibleScoreFixed);
        Assert.Empty(restrictedItem.Contributions);
        Assert.Empty(restrictedItem.LimitingFactors);
        Assert.Empty(restrictedItem.Advantages);
        Assert.Empty(restrictedItem.Improvements);
        var restrictedRows=UseEvaluationText.BuildMaterialRows(restrictedAll,text);
        Assert.Single(restrictedRows);
        Assert.Equal(text.Text("evaluation.status.hidden-restricted"),restrictedRows[0].Value);
        Assert.DoesNotContain(restrictedRows,row=>row.Value.Contains("80",StringComparison.Ordinal)||
            row.Value.Contains(text.Text("evaluation.grade.outstanding"),StringComparison.Ordinal));

        var missingAll=UseEvaluationPresenter.EvaluateAll(service,ruleSet,
            EvaluationSubject.RawMaterial(B74TestSupport.ParsnipSpecies,null,null),EvaluationPhenotypeInput.Unavailable(),
            EvaluationAuthority.HostAuthoritative,1,"save-a",true,null,ResearchDifficulty.Normal,text);
        Assert.Equal(UseEvaluationDisplayState.MissingTrustedInput,Assert.Single(missingAll).State);
    }

    [Fact]
    public void InvalidContentAndServiceFailuresDegradeSafelyWithoutBreakingMaterialBrowsing()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var record=core.InitialMaterials.Create(B74TestSupport.ParsnipSpecies);
        var tracked=B2TestSupport.TrackMaterial(core,record,"b74-invalid",1);
        var lookup=B2TestSupport.Lookup(tracked);
        var state=new CodexSaveState();
        var untrusted=EvaluationContentValidator.Validate(new Dictionary<string,EvaluationContentPack>
        {
            [BaseOfficialContent.OwnerId]=BaseEvaluationContent.DefaultPack()
        },Array.Empty<string>()).RuleSet;
        Assert.False(untrusted.IsTrusted);
        var invalidOptions=new MaterialEvaluationPresentationOptions(new EvaluationService(()=>untrusted),
            untrusted,EvaluationAuthority.HostAuthoritative,"save-a");
        var invalidPresentation=CodexPresentation.BuildMaterial(lookup,"Parsnip Seeds",catalog,core.Query,state,
            ResearchDifficulty.Normal,text,null,invalidOptions);
        Assert.True(invalidPresentation.Available);
        Assert.Contains(invalidPresentation.Detail.Sections,section=>section.Header==text.Text("material.section.phenotype"));
        Assert.DoesNotContain(invalidPresentation.Detail.Sections,
            section=>section.Header==text.Text("material.section.evaluation"));

        var trusted=B74TestSupport.OfficialRules();
        var throwing=new EvaluationService(()=>throw new InvalidOperationException("service failure"));
        var brokenOptions=new MaterialEvaluationPresentationOptions(throwing,trusted,
            EvaluationAuthority.HostAuthoritative,"save-a");
        var brokenPresentation=CodexPresentation.BuildMaterial(lookup,"Parsnip Seeds",catalog,core.Query,state,
            ResearchDifficulty.Normal,text,null,brokenOptions);
        Assert.True(brokenPresentation.Available);
        var rows=brokenPresentation.Detail.Sections.First(section=>section.Header==
            text.Text("material.section.evaluation")).Rows;
        Assert.NotEmpty(rows);
        Assert.All(rows,row=>Assert.Equal(text.Text("evaluation.status.missing-trusted-input"),row.Value));
        // Tooltip remains concise and does not include evaluation sections even when evaluation is configured.
        Assert.NotNull(brokenPresentation.TooltipSuffix);
        Assert.DoesNotContain(text.Text("material.evaluation.disclaimer"),brokenPresentation.TooltipSuffix,
            StringComparison.Ordinal);
        Assert.DoesNotContain(text.Text("evaluation.status.missing-trusted-input"),brokenPresentation.TooltipSuffix,
            StringComparison.Ordinal);
    }

    [Fact]
    public void AdvisorCoversFourCurvesOptimalSidesThresholdDirectionsReachabilityAndOptimalSilence()
    {
        var text=B2TestSupport.EnglishText();
        var thresholds=new EvaluationGradeThresholds();
        var criteria=new[]
        {
            new EvaluationCriterionDefinition("eff.positive",1m,EvaluationMissingPolicy.Required,
                new EvaluationCurveDefinition(EvaluationCurveKind.Positive,0m,1m)),
            new EvaluationCriterionDefinition("eff.inverse",1m,EvaluationMissingPolicy.Required,
                new EvaluationCurveDefinition(EvaluationCurveKind.Inverse,0m,1m)),
            new EvaluationCriterionDefinition("eff.optimal",1m,EvaluationMissingPolicy.Required,
                new EvaluationCurveDefinition(EvaluationCurveKind.Optimal,Min:0m,Max:1m,IdealMin:0.3m,IdealMax:0.6m)),
            new EvaluationCriterionDefinition("eff.threshold-up",1m,EvaluationMissingPolicy.Required,
                new EvaluationCurveDefinition(EvaluationCurveKind.Threshold,null,null,null,null,
                    new[]{new EvaluationThresholdPoint(0.2m,3000),new EvaluationThresholdPoint(0.5m,6000),
                        new EvaluationThresholdPoint(null,9500)})),
            new EvaluationCriterionDefinition("eff.threshold-down",1m,EvaluationMissingPolicy.Required,
                new EvaluationCurveDefinition(EvaluationCurveKind.Threshold,null,null,null,null,
                    new[]{new EvaluationThresholdPoint(0.2m,9500),new EvaluationThresholdPoint(0.5m,6000),
                        new EvaluationThresholdPoint(null,3000)}))
        };
        var rule=new EvaluationRuleDefinition(BaseOfficialContent.OwnerId,"1.0.0","rule.advisor","use.advisor",
            EvaluationRuleLayer.BaseDefault,new[]{EvaluationSubjectKind.RawMaterial},Array.Empty<string>(),
            Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>(),criteria,
            thresholds);
        EvaluationAdvisor.Summary Build(params (string Id,decimal Value)[] values)=>EvaluationAdvisor.Build(rule,
            B74TestSupport.Pheno(values),text,null,3,9);

        var improving=Build(("eff.positive",0.5m),("eff.inverse",0.5m),("eff.optimal",0.2m),
            ("eff.threshold-up",0.4m),("eff.threshold-down",0.8m));
        var advice=improving.Improvements.ToDictionary(item=>item.EffectId);
        Assert.Equal("increase",advice["eff.positive"].Direction);
        Assert.Contains("1",advice["eff.positive"].Text,StringComparison.Ordinal);
        Assert.Equal("decrease",advice["eff.inverse"].Direction);
        Assert.Contains("0",advice["eff.inverse"].Text,StringComparison.Ordinal);
        Assert.Equal("increase",advice["eff.optimal"].Direction);
        Assert.Contains("0.3",advice["eff.optimal"].Text,StringComparison.Ordinal);
        Assert.Contains("0.6",advice["eff.optimal"].Text,StringComparison.Ordinal);
        Assert.Equal("increase",advice["eff.threshold-up"].Direction);
        Assert.Contains("above 0.5",advice["eff.threshold-up"].Text,StringComparison.OrdinalIgnoreCase);
        Assert.Equal("decrease",advice["eff.threshold-down"].Direction);
        Assert.Contains("0.5",advice["eff.threshold-down"].Text,StringComparison.Ordinal);
        Assert.Contains("below",advice["eff.threshold-down"].Text,StringComparison.OrdinalIgnoreCase);

        // Best interval upper side moves downward; already in ideal interval has no advice.
        var upperSide=Build(("eff.positive",1m),("eff.inverse",0m),("eff.optimal",0.8m),
            ("eff.threshold-up",0.8m),("eff.threshold-down",0.1m));
        var upperAdvice=upperSide.Improvements.ToDictionary(item=>item.EffectId);
        Assert.Equal("decrease",upperAdvice["eff.optimal"].Direction);
        Assert.False(upperAdvice.ContainsKey("eff.positive"));
        Assert.False(upperAdvice.ContainsKey("eff.inverse"));
        Assert.False(upperAdvice.ContainsKey("eff.threshold-up"));
        Assert.False(upperAdvice.ContainsKey("eff.threshold-down"));
        var ideal=Build(("eff.positive",1m),("eff.inverse",0m),("eff.optimal",0.45m),
            ("eff.threshold-up",0.8m),("eff.threshold-down",0.1m));
        Assert.Empty(ideal.Improvements);

        // Effect range reachability: a threshold step beyond the legal effect maximum is not suggested.
        var ranges=new Dictionary<string,TastingEffectRange>
        {
            ["eff.threshold-up"]=new("eff.threshold-up",0m,0.5m),
            ["eff.optimal"]=new("eff.optimal",0m,0.25m)
        };
        var limitedRule=rule with
        {
            Criteria=criteria.Where(item=>item.EffectId is "eff.threshold-up" or "eff.optimal").ToArray()
        };
        var limited=EvaluationAdvisor.Build(limitedRule,B74TestSupport.Pheno(
            ("eff.threshold-up",0.4m),("eff.optimal",0.2m)),text,ranges,3,3);
        Assert.DoesNotContain(limited.Improvements,item=>item.EffectId=="eff.threshold-up");
        var limitedOptimal=Assert.Single(limited.Improvements,item=>item.EffectId=="eff.optimal");
        Assert.Contains("0.25",limitedOptimal.Text,StringComparison.Ordinal);
    }

    [Fact]
    public void AdvisorPriorityLimitsMissingNotesAndDeterminismAreStable()
    {
        var text=B2TestSupport.EnglishText();
        var criteria=new[]
        {
            new EvaluationCriterionDefinition("eff.a",4m,EvaluationMissingPolicy.Required,
                new EvaluationCurveDefinition(EvaluationCurveKind.Positive,0m,1m)),
            new EvaluationCriterionDefinition("eff.b",1m,EvaluationMissingPolicy.Optional,
                new EvaluationCurveDefinition(EvaluationCurveKind.Positive,0m,1m)),
            new EvaluationCriterionDefinition("eff.c",2m,EvaluationMissingPolicy.Optional,
                new EvaluationCurveDefinition(EvaluationCurveKind.Inverse,0m,1m)),
            new EvaluationCriterionDefinition("eff.d",3m,EvaluationMissingPolicy.Required,
                new EvaluationCurveDefinition(EvaluationCurveKind.Optimal,Min:0m,Max:1m,IdealMin:0.4m,IdealMax:0.6m)),
            new EvaluationCriterionDefinition("eff.missing",5m,EvaluationMissingPolicy.Required,
                new EvaluationCurveDefinition(EvaluationCurveKind.Positive,0m,1m)),
            new EvaluationCriterionDefinition("eff.blocked",1m,EvaluationMissingPolicy.Optional,
                new EvaluationCurveDefinition(EvaluationCurveKind.Positive,0m,1m))
        };
        var rule=new EvaluationRuleDefinition(BaseOfficialContent.OwnerId,"1.0.0","rule.priority","use.priority",
            EvaluationRuleLayer.BaseDefault,new[]{EvaluationSubjectKind.RawMaterial},Array.Empty<string>(),
            Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>(),criteria,
            new EvaluationGradeThresholds());
        var effects=new Dictionary<string,PhenotypeEntry>(StringComparer.Ordinal)
        {
            ["eff.a"]=PhenotypeEntry.Numeric(0.7m),
            ["eff.b"]=PhenotypeEntry.Numeric(0.8m),
            ["eff.c"]=PhenotypeEntry.Numeric(0.9m),
            ["eff.d"]=PhenotypeEntry.Numeric(0.7m),
            ["eff.blocked"]=PhenotypeEntry.Blocked()
        };
        var phenotype=EvaluationPhenotypeInput.Trusted(effects);
        var first=EvaluationAdvisor.Build(rule,phenotype,text,null,3,3);
        var second=EvaluationAdvisor.Build(rule,phenotype,text,null,3,3);
        Assert.Equal(first.Improvements.Select(item=>item.EffectId),second.Improvements.Select(item=>item.EffectId));
        Assert.Equal(3,first.Improvements.Count);
        Assert.Equal("eff.c",first.Improvements[0].EffectId);
        Assert.True(first.Improvements.Select(item=>item.EffectId).SequenceEqual(new[]{"eff.c","eff.a","eff.d"}),
            string.Join("|",first.Improvements.Select(item=>$"{item.EffectId}:{item.ImprovementFixed}:{item.Weight}:{item.Direction}")));
        Assert.Equal(3,first.Advantages.Count);
        Assert.All(first.Advantages,item=>Assert.Equal("strength",item.Direction));
        // Missing trait is never treated as zero and receives a data note instead of a numeric suggestion.
        Assert.DoesNotContain(first.Improvements,item=>item.EffectId=="eff.missing");
        Assert.Contains(first.MissingNotes,note=>note.Contains("Missing required trait",StringComparison.Ordinal));
        Assert.Contains(first.MissingNotes,note=>note.Contains("blocked",StringComparison.OrdinalIgnoreCase));
        var limited=EvaluationAdvisor.Build(rule,phenotype,text,null,1,2);
        Assert.Single(limited.Advantages);
        Assert.Equal(2,limited.Improvements.Count);
    }

    [Fact]
    public void HardcoreMaterialDetailRestrictsEvaluationAndTooltipStaysConcise()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var ruleSet=B74TestSupport.OfficialRules();
        var service=new EvaluationService(()=>ruleSet);
        var record=core.InitialMaterials.Create(B74TestSupport.TulipSpecies);
        var tracked=B2TestSupport.TrackMaterial(core,record,"b74-hardcore-tulip",1);
        var lookup=B2TestSupport.Lookup(tracked);
        var state=new CodexSaveState {Difficulty=ResearchDifficulty.Hardcore};
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,tracked,ObserveMode.Observe,
            ResearchDifficulty.Hardcore,catalog,core.Query));
        Assert.True(CodexDiscovery.RecordDetection(state,"b74-hardcore-tulip",tracked,catalog,core.Query));
        var options=new MaterialEvaluationPresentationOptions(service,ruleSet,
            EvaluationAuthority.HostAuthoritative,"b74-save","flower",TastingEffectRanges.FromCatalog(catalog),1);
        var presentation=CodexPresentation.BuildMaterial(lookup,"Tulip Seeds",catalog,core.Query,state,
            ResearchDifficulty.Hardcore,text,"F8",options);
        var evaluationSection=Assert.Single(presentation.Detail.Sections,
            section=>section.Header==text.Text("material.section.evaluation"));
        Assert.All(evaluationSection.Rows,row=>Assert.Equal(text.Text("evaluation.status.hidden-restricted"),row.Value));
        var sectionText=B74TestSupport.SectionText(new[]{evaluationSection});
        foreach(var effect in new[]
                {
                    B74TestSupport.Yield,B74TestSupport.Growth,B74TestSupport.Sweetness,B74TestSupport.Acidity,
                    B74TestSupport.Aroma,B74TestSupport.Spiciness,B74TestSupport.Nutrition,B74TestSupport.Healing,
                    B74TestSupport.Processing,B74TestSupport.Market,B74TestSupport.Gloss
                })
            Assert.DoesNotContain(text.EffectName(effect),sectionText,StringComparison.OrdinalIgnoreCase);
        foreach(var forbidden in new[]
                {
                    text.Text("evaluation.grade.good"),text.Text("evaluation.grade.excellent"),
                    text.Text("evaluation.grade.outstanding"),text.Text("material.evaluation.disclaimer")
                })
            Assert.DoesNotContain(forbidden,sectionText,StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(presentation.TooltipSuffix);
        foreach(var useKey in new[]
                {
                    "evaluation.use.production","evaluation.use.fresh_eating","evaluation.use.processing",
                    "evaluation.use.cooking","evaluation.use.commercial"
                })
            Assert.DoesNotContain(text.Text(useKey),presentation.TooltipSuffix,StringComparison.Ordinal);
        Assert.DoesNotContain(text.Text("material.evaluation.disclaimer"),presentation.TooltipSuffix,
            StringComparison.Ordinal);
        var direct=UseEvaluationPresenter.EvaluateAll(service,ruleSet,
            EvaluationSubjectFactory.RawMaterial(B74TestSupport.TulipSpecies,lookup.ObjectId,"flower"),
            EvaluationPhenotypeAdapter.FromHostLookup(lookup,core.Query,catalog),
            EvaluationAuthority.HostAuthoritative,1,"b74-save",true,null,ResearchDifficulty.Hardcore,text);
        var applicable=direct.Where(item=>item.State!=UseEvaluationDisplayState.NotApplicable).ToArray();
        Assert.NotEmpty(applicable);
        Assert.All(applicable,item=>
        {
            Assert.Equal(UseEvaluationDisplayState.HiddenOrRestricted,item.State);
            Assert.Null(item.VisibleScoreFixed);
            Assert.Empty(item.Contributions);
            Assert.Empty(item.LimitingFactors);
            Assert.Empty(item.Advantages);
            Assert.Empty(item.Improvements);
        });
    }

    [Fact]
    public void ExistingPlayerExplicitRulePriorityFlowsThroughPresenterAndMaterialOptionsWhenProvided()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var ruleSet=B74TestSupport.BuildRules(mutateOfficial:pack=>
        {
            pack.Rules??=new List<EvaluationRuleConfig>();
            foreach(var rule in pack.Rules)
                rule.Criteria=new List<EvaluationCriterionConfig>
                {
                    B74TestSupport.Criterion(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Optional,
                        B74TestSupport.Positive(0m,0.5m))
                };
        });
        var service=new EvaluationService(()=>ruleSet);
        var explicitRule=new EvaluationRuleDefinition("StardewGenetics.Player","player",
            "StardewGenetics.Player.production",BaseEvaluationContent.ProductionUseId,
            EvaluationRuleLayer.PlayerExplicit,new[]{EvaluationSubjectKind.RawMaterial},Array.Empty<string>(),
            Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>(),
            new[]
            {
                new EvaluationCriterionDefinition(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Required,
                    new EvaluationCurveDefinition(EvaluationCurveKind.Threshold,null,null,null,null,
                        new[]{new EvaluationThresholdPoint(null,2500)}))
            },new EvaluationGradeThresholds());
        var record=core.InitialMaterials.Create(B74TestSupport.ParsnipSpecies);
        var tracked=B2TestSupport.TrackMaterial(core,record,"b74-explicit",1);
        var lookup=B2TestSupport.Lookup(tracked);
        var state=new CodexSaveState();
        var subject=EvaluationSubjectFactory.RawMaterial(B74TestSupport.ParsnipSpecies,lookup.ObjectId,null);
        var phenotype=EvaluationPhenotypeAdapter.FromHostLookup(lookup,core.Query,catalog);
        var baseItems=UseEvaluationPresenter.EvaluateAll(service,ruleSet,subject,phenotype,
            EvaluationAuthority.HostAuthoritative,1,"save-a",true,null,ResearchDifficulty.Normal,text);
        var explicitItems=UseEvaluationPresenter.EvaluateAll(service,ruleSet,subject,phenotype,
            EvaluationAuthority.HostAuthoritative,1,"save-a",true,new[]{explicitRule},ResearchDifficulty.Normal,text);
        var baseProduction=baseItems.Single(item=>item.UseId==BaseEvaluationContent.ProductionUseId);
        var explicitProduction=explicitItems.Single(item=>item.UseId==BaseEvaluationContent.ProductionUseId);
        Assert.Equal(EvaluationGrade.Outstanding,baseProduction.Grade);
        Assert.Equal(EvaluationGrade.Unsuitable,explicitProduction.Grade);
        Assert.Equal(2500,explicitProduction.VisibleScoreFixed);
        var options=new MaterialEvaluationPresentationOptions(service,ruleSet,
            EvaluationAuthority.HostAuthoritative,"save-a",null,TastingEffectRanges.FromCatalog(catalog),1,
            new[]{explicitRule},true);
        var presentation=CodexPresentation.BuildMaterial(lookup,"Parsnip Seeds",catalog,core.Query,state,
            ResearchDifficulty.Normal,text,null,options);
        var section=presentation.Detail.Sections.Single(item=>item.Header==text.Text("material.section.evaluation"));
        var productionRow=section.Rows.First(row=>row.Label==explicitProduction.UseName);
        Assert.Contains(text.Text("evaluation.grade.unsuitable"),productionRow.Value,StringComparison.Ordinal);
        Assert.Contains("25",productionRow.Value,StringComparison.Ordinal);
        var disabled=new MaterialEvaluationPresentationOptions(service,ruleSet,
            EvaluationAuthority.HostAuthoritative,"save-a",null,TastingEffectRanges.FromCatalog(catalog),1,
            new[]{explicitRule},false);
        var disabledProduction=UseEvaluationPresenter.EvaluateAll(service,ruleSet,subject,phenotype,
            EvaluationAuthority.HostAuthoritative,1,"save-a",false,new[]{explicitRule},ResearchDifficulty.Normal,
            text).Single(item=>item.UseId==BaseEvaluationContent.ProductionUseId);
        Assert.Equal(EvaluationGrade.Outstanding,disabledProduction.Grade);
        _=disabled;
    }

    [Fact]
    public void TastingReadOnlyQueryReturnsPersonalAndSharedKnowledgeWithoutMutatingStateOrLeakingNonSensoryData()
    {
        var text=B2TestSupport.EnglishText();
        var (state,identity,ownKnowledge)=B74TestSupport.StateWithTasting("1001",12);
        string encodedBefore=TastingSaveStateCodec.Encode(state);
        var personal=TastingReadOnlyQuery.Find(state,"1001",identity);
        Assert.NotNull(personal);
        Assert.True(personal!.PersonalRecord);
        Assert.Equal(12,personal.FirstTastedDay);
        Assert.Equal(ownKnowledge.KnowledgeId,personal.Knowledge.KnowledgeId);
        var shared=TastingReadOnlyQuery.Find(state,"2002",identity);
        Assert.NotNull(shared);
        Assert.False(shared!.PersonalRecord);
        Assert.Equal(ownKnowledge.KnowledgeId,shared.Knowledge.KnowledgeId);
        var unknown=new TastingStackIdentity(TastingContract.StackFingerprintVersion,new string('A',64));
        Assert.Null(TastingReadOnlyQuery.Find(state,"1001",unknown));
        Assert.Null(TastingReadOnlyQuery.Find(null,"1001",identity));
        Assert.Equal(encodedBefore,TastingSaveStateCodec.Encode(state));

        var (core,catalog)=B2TestSupport.LoadOfficial();
        var record=core.InitialMaterials.Create(B74TestSupport.ParsnipSpecies);
        var tracked=B2TestSupport.TrackMaterial(core,record,"b74-tasting-detail",1);
        var lookup=B2TestSupport.Lookup(tracked);
        var codexState=new CodexSaveState {Difficulty=ResearchDifficulty.Hardcore};
        var ruleSet=B74TestSupport.OfficialRules();
        var service=new EvaluationService(()=>ruleSet);
        var options=new MaterialEvaluationPresentationOptions(service,ruleSet,
            EvaluationAuthority.HostAuthoritative,"b74-save",null,TastingEffectRanges.FromCatalog(catalog),1);
        var untasted=CodexPresentation.BuildMaterial(lookup,"Parsnip Seeds",catalog,core.Query,codexState,
            ResearchDifficulty.Hardcore,text,null,options,null,true);
        var untastedSection=untasted.Detail.Sections.Single(section=>section.Header==
            text.Text("material.section.tasting"));
        Assert.Contains(untastedSection.Rows,row=>row.Value==text.Text("tasting.status.untasted"));

        var tasted=CodexPresentation.BuildMaterial(lookup,"Parsnip Seeds",catalog,core.Query,codexState,
            ResearchDifficulty.Hardcore,text,null,options,personal,true);
        var tastingSection=tasted.Detail.Sections.Single(section=>section.Header==
            text.Text("material.section.tasting"));
        var tastingText=B74TestSupport.SectionText(new[]{tastingSection});
        Assert.Contains(text.Text("tasting.status.personal"),tastingText,StringComparison.Ordinal);
        Assert.Contains(text.Text("tasting.sensory.sweetness.strong"),tastingText,StringComparison.Ordinal);
        var sensoryTemplate=text.Text("tasting.conclusion.sensory");
        int placeholder=sensoryTemplate.IndexOf("{0}",StringComparison.Ordinal);
        string sensoryPrefix=placeholder>0?sensoryTemplate[..placeholder]:sensoryTemplate;
        Assert.Contains(sensoryPrefix,tastingText,StringComparison.Ordinal);
        Assert.Contains(text.Text("tasting.disclaimer"),tastingText,StringComparison.Ordinal);
        var observationAndConclusion=string.Join("\n",tastingSection.Rows
            .Where(row=>row.Label!=text.Text("tasting.field.scope"))
            .SelectMany(row=>new[]{row.Label,row.Value}));
        foreach(var effect in new[]
                {
                    B74TestSupport.Nutrition,B74TestSupport.Healing,B74TestSupport.Yield,
                    B74TestSupport.Processing,B74TestSupport.Market,
                    B74TestSupport.Growth,B74TestSupport.Stability
                })
            Assert.DoesNotContain(text.EffectName(effect),observationAndConclusion,
                StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Genotype:",observationAndConclusion,StringComparison.OrdinalIgnoreCase);
        // Hardcore still keeps legally obtained sensory tasting knowledge while full evaluation remains restricted.
        var evaluationSection=tasted.Detail.Sections.Single(section=>section.Header==
            text.Text("material.section.evaluation"));
        Assert.All(evaluationSection.Rows,row=>Assert.Equal(text.Text("evaluation.status.hidden-restricted"),row.Value));
    }
}
