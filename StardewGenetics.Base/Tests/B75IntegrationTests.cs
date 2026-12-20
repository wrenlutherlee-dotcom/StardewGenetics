using System.Globalization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B75IntegrationTests
{
    private const string ProductionUse=BaseEvaluationContent.ProductionUseId;
    private const string HeritageUse="Demo.B75.use.heritage";

    private sealed class CountingQuery : IGeneticsQuery
    {
        private readonly IGeneticsQuery inner;
        internal CountingQuery(IGeneticsQuery inner)=>this.inner=inner;
        internal int PhenotypeCalls {get;private set;}

        public IReadOnlyList<MaterialError> Validate(GeneticRecord record)=>inner.Validate(record);
        public StructureReport AssessStructure(GeneticRecord record)=>inner.AssessStructure(record);
        public DevelopmentAssessment AssessDevelopment(GeneticRecord record)=>inner.AssessDevelopment(record);
        public IReadOnlyList<PhenotypeEffect> EvaluatePhenotype(GeneticRecord record)
        {
            PhenotypeCalls++;
            return inner.EvaluatePhenotype(record);
        }
        public LocusExpression EvaluateExpression(GeneticRecord record,string locusId,
            AlleleExpressionMode mode=AlleleExpressionMode.Dominance,DosageBasis basis=DosageBasis.ChromosomeCopies)=>
            inner.EvaluateExpression(record,locusId,mode,basis);
        public bool Equivalent(GeneticRecord first,GeneticRecord second)=>inner.Equivalent(first,second);
        public GeneticsCapabilities Capabilities=>inner.Capabilities;
        public GeneticsCatalog GetCatalog()=>inner.GetCatalog();
        public ReproductionCompatibility CheckReproduction(string ruleId,ReproductionParent first,
            ReproductionParent? second=null)=>inner.CheckReproduction(ruleId,first,second);
        public ReproductionOutcome SimulateReproduction(string ruleId,ReproductionParent first,
            ReproductionParent? second,Random random,Func<GeneticRecord,GeneticRecord,string?>? resolveOffspring=null)=>
            inner.SimulateReproduction(ruleId,first,second,random,resolveOffspring);
        public ReproductionPrediction PredictReproduction(string ruleId,ReproductionParent first,
            ReproductionParent? second=null,Func<GeneticRecord,GeneticRecord,string?>? resolveOffspring=null,
            int maxCombinations=GeneticsApiVersion.DefaultMaxPredictionCombinations)=>
            inner.PredictReproduction(ruleId,first,second,resolveOffspring,maxCombinations);
        public StabilityAssessment EvaluateStability(GeneticRecord record,string triggerId)=>
            inner.EvaluateStability(record,triggerId);
    }

    private sealed class NoOpBankOperations : IGeneBankOperations
    {
        public HostGeneBankOperationResult Submit(HostGeneBankRequest request)=>
            new(HostOperationStatus.Rejected,"host.bank.unavailable");
    }

    private static GeneticRecord DenseRecord(GeneticsCore core,GeneticsCatalog catalog,string speciesId,
        int alleleChoice=0)
    {
        var initial=core.InitialMaterials.Create(speciesId);
        var schema=catalog.Schemas.Single(item=>item.Identity==initial.Material.Identity.Schema);
        var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach(var locus in schema.Loci)
        {
            if(locus.Alleles.Count==0)continue;
            string allele=locus.Alleles[Math.Min(alleleChoice,locus.Alleles.Count-1)].Id;
            genes[locus.Id]=Array.AsReadOnly(Enumerable.Repeat(allele,initial.Material.Ploidy).ToArray());
        }
        var chromosomes=new Dictionary<int,int>();
        foreach(var chromosome in schema.Chromosomes)chromosomes[chromosome.Number]=initial.Material.Ploidy;
        var record=initial with
        {
            Material=initial.Material with
            {
                Chromosomes=chromosomes,
                Genes=genes,
                CopyIndices=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal)
            }
        };
        Assert.Empty(core.Query.Validate(record));
        return record;
    }

    private static EvaluationRuleSet ThresholdRules(int score,int? inverseScore=null)=>
        B74TestSupport.BuildRules(mutateOfficial:pack=>
        {
            pack.Rules??=new List<EvaluationRuleConfig>();
            foreach(var rule in pack.Rules)
                rule.Criteria=new List<EvaluationCriterionConfig>
                {
                    B74TestSupport.Criterion(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Optional,
                        inverseScore.HasValue&&rule.UseId==ProductionUse
                            ?B74TestSupport.Threshold((null,inverseScore.Value))
                            :B74TestSupport.Threshold((null,score)))
                };
        });

    private static CodexSaveState MasteredState(GeneticsCore core,GeneticsCatalog catalog,GeneticRecord record,
        string materialId,string saveId,out TrackedMaterial tracked)
    {
        var state=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        tracked=B2TestSupport.TrackMaterial(core,record,materialId,1,saveId);
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,tracked,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        Assert.True(CodexDiscovery.RecordDetection(state,materialId,tracked,catalog,core.Query));
        return state;
    }

    private static string EvaluationRowValue(UseEvaluationItem item,GeneticsBrowserText text)
    {
        string value=item.ShowScore&&!string.IsNullOrWhiteSpace(item.DisplayScoreText)
            ?string.Concat(item.GradeLabel,text.Text("tooltip.separator"),item.DisplayScoreText)
            :item.GradeLabel;
        return value;
    }

    private static EvaluationRuleSet B4Rules(bool includeB4Use)
    {
        var known=new HashSet<string>(BaseEvaluationContent.OfficialKnownEffectIds(),StringComparer.Ordinal)
        {
            B4PredictionEnv.EffectA,B4PredictionEnv.EffectB
        };
        var extras=new List<(string Key,EvaluationContentPack Pack)>();
        if(includeB4Use)
        {
            extras.Add(("Demo.B74",B73TestSupport.ThirdPartyPack("Demo.B74",new[]
            {
                B74TestSupport.Rule("Demo.B74.rule.b4",B4PreviewUse,EvaluationRuleLayer.BaseDefault,
                    B74TestSupport.Criterion(B4PredictionEnv.EffectA,1m,EvaluationMissingPolicy.Required,
                        B74TestSupport.Positive(0m,1m)),
                    B74TestSupport.Criterion(B4PredictionEnv.EffectB,1m,EvaluationMissingPolicy.Optional,
                        B74TestSupport.Positive(0m,1m)))
            })));
        }
        return B74TestSupport.BuildRules(known,extraPacks:extras.ToArray());
    }

    private const string B4PreviewUse="Demo.B74.use.b4_eval";

    [Fact]
    public void BreedingWorkbenchRuleRecoveryClearsStalePredictionAndRecomputesUseDistribution()
    {
        var env=new B4PredictionEnv();
        var record=env.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"}));
        var tracked=B2TestSupport.TrackMaterial(env.Core,record,"p1",1,"b75-b4");
        var item=B4ViewModelHarness.Item(0,"Seedling",1,false,true,"p1",tracked,
            qualifiedItemId:"(O)DemoB4Seedling");
        var state=env.MasterState(ResearchDifficulty.Normal,("p1",record));
        var source=new BreedingViewSource(HostBreedingReadStatus.Available,null,1,1,5,true,false,null,
            Array.Empty<HostBreedingBatchView>(),new[]{item},state,ResearchDifficulty.Normal,1,2);
        EvaluationRuleSet? currentRules=null;
        var service=new EvaluationService(()=>currentRules??throw new InvalidOperationException("rules unavailable"));
        var vm=new BreedingWorkbenchViewModel(()=>source,env.Core.Query,env.Catalog,env.Config,
            B2TestSupport.EnglishText(),new B4FakeBreedingOperations(),evaluationService:service,
            evaluationRuleSetProvider:()=>currentRules,saveScopeProvider:()=>"b75-b4",skillLevelProvider:()=>10);
        vm.SelectPage(vm.Pages[3]);
        vm.SelectFirst(vm.Entries.Single());
        vm.RunPrediction();
        Assert.NotNull(vm.CurrentPrediction);
        Assert.False(vm.HasPredictionUses);

        // 规则从不可用恢复为可用时必须清除旧预测与旧缓存，而不是保留无用途评价的旧结果。
        currentRules=B4Rules(includeB4Use:true);
        vm.Refresh();
        Assert.Null(vm.CurrentPrediction);
        vm.RunPrediction();
        Assert.NotNull(vm.CurrentPrediction);
        Assert.True(vm.HasPredictionUses);
        var row=vm.PredictionUseRows.Single(item=>item.UseName=="b4 eval");
        Assert.Contains("b4 eval",row.DisplayLine,StringComparison.Ordinal);
        Assert.Contains("%",row.DisplayLine,StringComparison.Ordinal);

        // 反向切换为不可用规则同样清理预测，恢复后再次可计算。
        currentRules=null;
        vm.Refresh();
        Assert.Null(vm.CurrentPrediction);
        vm.RunPrediction();
        Assert.False(vm.HasPredictionUses);
    }

    [Fact]
    public void GeneBankPresentationQueriesEachRecordPhenotypeOnceAndSupportsEagerOrLazyEvaluation()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var rules=ThresholdRules(7500);
        var service=new EvaluationService(()=>rules);
        var ranges=TastingEffectRanges.FromCatalog(catalog);
        var state=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        var records=new List<HostGeneBankRecord>();
        for(int i=0;i<2;i++)
        {
            var record=DenseRecord(core,catalog,B74TestSupport.ParsnipSpecies,i);
            string materialId="b75-bank-"+i.ToString(CultureInfo.InvariantCulture);
            var tracked=B2TestSupport.TrackMaterial(core,record,materialId,1,"b75-bank-save");
            var lookup=B2TestSupport.Lookup(tracked);
            records.Add(new HostGeneBankRecord("rec-"+i,materialId,1,"(O)472","Parsnip Seeds",0,null,false,lookup));
        }
        var counting=new CountingQuery(core.Query);

        var lazyViews=GeneBankPresentation.BuildRecords(records,catalog,counting,state,
            ResearchDifficulty.Normal,text,categoryResolver:_=>null);
        Assert.Equal(records.Count,counting.PhenotypeCalls);
        Assert.Equal(records.Count,lazyViews.Count);
        Assert.All(lazyViews,view=>Assert.Empty(view.UseEvaluations));
        Assert.All(lazyViews,view=>Assert.NotNull(view.EvaluationPhenotype));

        counting=new CountingQuery(core.Query);
        var eagerViews=GeneBankPresentation.BuildRecords(records,catalog,counting,state,
            ResearchDifficulty.Normal,text,null,service,rules,EvaluationAuthority.HostAuthoritative,
            "b75-bank-save",ranges,1,categoryResolver:_=>null);
        Assert.Equal(records.Count,counting.PhenotypeCalls);
        Assert.All(eagerViews,view=>Assert.Equal(UseEvaluationDisplayState.Evaluated,
            view.UseEvaluations[ProductionUse].State));
        Assert.All(eagerViews,view=>Assert.Contains(view.Detail.Sections,
            section=>section.Header==text.Text("material.section.evaluation")));
    }

    [Fact]
    public void EvaluationPhenotypeInputFactoryCopiesSourceReadOnlyAndKeepsFingerprintCacheConsistent()
    {
        var rules=B74TestSupport.RulesWithUse("b75_immutability",new[]
            {
                B74TestSupport.Criterion(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Required,
                    B74TestSupport.Positive(0m,1m))
            });
        var service=new EvaluationService(()=>rules);
        var context=new EvaluationContext(BaseOfficialContent.OwnerId+".use.b75_immutability",
            EvaluationAuthority.HostAuthoritative,2,"b75-save");
        var subject=EvaluationSubject.RawMaterial(B74TestSupport.ParsnipSpecies,"(O)472",null);
        var source=new Dictionary<string,PhenotypeEntry>(StringComparer.Ordinal)
        {
            [B74TestSupport.Stability]=PhenotypeEntry.Numeric(0.5m)
        };
        var input=EvaluationPhenotypeInput.Trusted(source);
        string fingerprint=EvaluationFingerprint.Phenotype(input);
        Assert.NotSame(source,input.Effects);
        Assert.IsNotType<Dictionary<string,PhenotypeEntry>>(input.Effects);
        Assert.Throws<NotSupportedException>(()=>
            ((IDictionary<string,PhenotypeEntry>)input.Effects)[B74TestSupport.Stability]=PhenotypeEntry.Numeric(1m));
        source[B74TestSupport.Stability]=PhenotypeEntry.Numeric(1m);
        source["Demo.B75.extra"]=PhenotypeEntry.Numeric(1m);
        Assert.Equal(fingerprint,EvaluationFingerprint.Phenotype(input));
        Assert.Equal(0.5m,input.Effects[B74TestSupport.Stability].NumericValue);
        Assert.False(input.Effects.ContainsKey("Demo.B75.extra"));
        Assert.Throws<NotSupportedException>(()=>
            ((IDictionary<string,PhenotypeEntry>)EvaluationPhenotypeInput.Unavailable().Effects)["x"]=
                PhenotypeEntry.Numeric(1m));

        var first=service.EvaluateAuthoritative(subject,input,context);
        Assert.Equal(5000,first.RawScoreFixed);
        long misses=service.Cache.Misses;
        var cached=service.EvaluateAuthoritative(subject,input,context);
        Assert.Equal(5000,cached.RawScoreFixed);
        Assert.Equal(misses,service.Cache.Misses);
        var changed=EvaluationPhenotypeInput.Trusted(source);
        var second=service.EvaluateAuthoritative(subject,changed,context);
        Assert.Equal(10000,second.RawScoreFixed);
        Assert.Equal(misses+1,service.Cache.Misses);
        Assert.Equal(EvaluationFingerprint.CacheKey(rules.Fingerprint,"none",subject,input,context),
            EvaluationFingerprint.CacheKeyPrepared(rules.Fingerprint,"none",EvaluationFingerprint.Subject(subject),
                EvaluationFingerprint.Phenotype(input),context));
    }

    [Fact]
    public void ContentReloadRefreshesDetailCodexGeneBankFilteringAndCrossInterfaceConsistency()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var ranges=TastingEffectRanges.FromCatalog(catalog);
        var record=DenseRecord(core,catalog,B74TestSupport.ParsnipSpecies);
        var state=MasteredState(core,catalog,record,"b75-reload-mat","b75-save",out var tracked);
        var lookup=B2TestSupport.Lookup(tracked);
        var phenotype=EvaluationPhenotypeAdapter.FromHostLookup(lookup,core.Query,catalog);
        var session=new CodexSession();
        session.LoadHost(state,true,"b75-session");
        var rulesA=ThresholdRules(3000);
        var rulesB=ThresholdRules(9000);
        var currentRules=rulesA;
        var service=new EvaluationService(()=>currentRules);
        var codexVm=new CodexViewModel(session,catalog,core.Query,new BaseConfig(),text,
            evaluationService:service,ruleSetProvider:()=>currentRules,
            evaluationAuthority:EvaluationAuthority.HostAuthoritative,saveScopeProvider:()=>"b75-save",
            effectRanges:ranges);
        var host=new HostGeneBankRecord("rec-b75","b75-reload-mat",1,"(O)472","Parsnip Seeds",0,null,false,lookup);
        var views=GeneBankPresentation.BuildRecords(new[]{host},catalog,core.Query,state,
            ResearchDifficulty.Normal,text,categoryResolver:_=>null);
        var source=new GeneBankViewSource(HostGeneBankReadStatus.Available,null,1,1,views,
            Array.Empty<GeneBankInventoryItem>(),true,false,null){Difficulty=ResearchDifficulty.Normal};
        var bankVm=new GeneBankViewModel(()=>source,new NoOpBankOperations(),new GeneBankFavoritesState(),
            "b75-player",null,text,ruleSetProvider:()=>currentRules,evaluationService:service,
            evaluationAuthority:EvaluationAuthority.HostAuthoritative,saveScopeProvider:()=>"b75-save",
            effectRangesProvider:()=>ranges);
        var productionOption=codexVm.UseFilters.Single(option=>option.UseId==ProductionUse);
        codexVm.SelectUse(productionOption);
        bankVm.SelectUse(bankVm.UseFilters.Single(option=>option.UseId==ProductionUse));

        void AssertConsistent(EvaluationRuleSet rules,EvaluationGrade expectedGrade,int expectedScore)
        {
            var options=new MaterialEvaluationPresentationOptions(service,rules,
                EvaluationAuthority.HostAuthoritative,"b75-save",null,ranges,1);
            var presentation=CodexPresentation.BuildMaterial(lookup,"Parsnip Seeds",catalog,core.Query,state,
                ResearchDifficulty.Normal,text,null,options);
            var detailSection=presentation.Detail.Sections.Single(section=>
                section.Header==text.Text("material.section.evaluation"));
            var expected=UseEvaluationPresenter.EvaluateAll(service,rules,
                EvaluationSubjectFactory.RawMaterial(B74TestSupport.ParsnipSpecies,lookup.ObjectId,null),phenotype,
                EvaluationAuthority.HostAuthoritative,1,"b75-save",true,null,ResearchDifficulty.Normal,text,ranges)
                .Single(item=>item.UseId==ProductionUse);
            Assert.Equal(expectedGrade,expected.Grade);
            Assert.Equal(expectedScore,expected.VisibleScoreFixed);
            string expectedValue=EvaluationRowValue(expected,text);
            var detailRow=detailSection.Rows.Single(row=>row.Label==expected.UseName);
            Assert.Equal(expectedValue,detailRow.Value);

            var genotype=codexVm.Entries.Single(entry=>entry.Data.Kind==CodexEntryKind.Genotype);
            var codexItem=genotype.UseEvaluations[ProductionUse];
            Assert.Equal(expectedGrade,codexItem.Grade);
            Assert.Equal(expectedScore,codexItem.VisibleScoreFixed);
            Assert.Contains(expectedValue,genotype.DisplayLine,StringComparison.Ordinal);

            var bankSection=bankVm.SelectedSections.Single(section=>
                section.Header==text.Text("material.section.evaluation"));
            var bankRow=bankSection.Rows.Single(row=>row.Label==expected.UseName);
            Assert.Equal(expectedValue,bankRow.Value);
        }

        AssertConsistent(rulesA,EvaluationGrade.Unsuitable,3000);
        service.NotifyRulesChanged();
        Assert.Equal(0,service.Cache.Count);
        currentRules=rulesB;
        codexVm.Refresh();
        bankVm.Refresh();
        Assert.True(codexVm.UseFilters.Single(option=>option.UseId==ProductionUse).Selected);
        Assert.True(bankVm.UseFilters.Single(option=>option.UseId==ProductionUse).Selected);
        AssertConsistent(rulesB,EvaluationGrade.Excellent,9000);

        // 排序/最低等级筛选使用重载后的摘要，而不是旧分数。
        bankVm.SelectMinGrade(bankVm.MinGradeFilters.Single(option=>option.Grade==EvaluationGrade.Ordinary));
        Assert.Single(bankVm.Entries);
        var descending=bankVm.UseSortOptions.Single(option=>option.Direction==UseEvaluationSortDirection.Descending);
        bankVm.SelectUseSort(descending);
        var updatedSection=bankVm.SelectedSections.Single(section=>
            section.Header==text.Text("material.section.evaluation"));
        var updatedRow=updatedSection.Rows.Single(row=>row.Label==
            UseEvaluationPresenter.UseDisplayName(ProductionUse,text));
        Assert.Contains(UseEvaluationPresenter.GradeLabel(EvaluationGrade.Excellent,text),
            updatedRow.Value,StringComparison.Ordinal);
        Assert.Contains("90",updatedRow.Value,StringComparison.Ordinal);
    }

    [Fact]
    public void BatchEvaluationMatchesSingleEvaluationForUsesExplicitRulesConflictsAndHardcoreProjection()
    {
        var known=new HashSet<string>(BaseEvaluationContent.OfficialKnownEffectIds(),StringComparer.Ordinal);
        var extra=B73TestSupport.ThirdPartyPack("Demo.B75",new[]
        {
            B74TestSupport.Rule("Demo.B75.rule.custom","Demo.B75.use.custom",EvaluationRuleLayer.BaseDefault,
                B74TestSupport.Criterion(B74TestSupport.Sweetness,1m,EvaluationMissingPolicy.Optional,
                    B74TestSupport.Positive(0m,1m)))
        });
        var rules=B74TestSupport.BuildRules(known,extraPacks:("Demo.B75",extra));
        var conflictPack=B73TestSupport.ThirdPartyPack("Demo.Conflict",new[]
        {
            B74TestSupport.Rule("Demo.Conflict.rule.production",ProductionUse,EvaluationRuleLayer.BaseDefault,
                B74TestSupport.Criterion(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Optional,
                    B74TestSupport.Threshold((null,1234))))
        });
        var conflictRules=B74TestSupport.BuildRules(known,extraPacks:("Demo.Conflict",conflictPack));
        var explicitRule=new EvaluationRuleDefinition("StardewGenetics.Player","player",
            "StardewGenetics.Player.production.b75",ProductionUse,EvaluationRuleLayer.PlayerExplicit,
            new[]{EvaluationSubjectKind.RawMaterial},Array.Empty<string>(),Array.Empty<string>(),
            Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>(),new[]
            {
                new EvaluationCriterionDefinition(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Optional,
                    new EvaluationCurveDefinition(EvaluationCurveKind.Threshold,null,null,null,null,
                        new[]{new EvaluationThresholdPoint(null,2500)}))
            },new EvaluationGradeThresholds());
        var subject=EvaluationSubjectFactory.RawMaterial(B74TestSupport.ParsnipSpecies,"(O)472",null);
        var phenotype=B74TestSupport.Pheno(
            (B74TestSupport.Yield,0.3m),(B74TestSupport.Stability,0.4m),(B74TestSupport.Sweetness,0.6m),
            (B74TestSupport.Acidity,0.3m),(B74TestSupport.Aroma,0.5m),(B74TestSupport.Spiciness,0.2m),
            (B74TestSupport.Processing,0.3m),(B74TestSupport.Market,1.2m),(B74TestSupport.Nutrition,1.2m),
            (B74TestSupport.Healing,1.2m),(B74TestSupport.Growth,1.1m));
        var context=new EvaluationContext(ProductionUse,EvaluationAuthority.HostAuthoritative,2,"b75-batch-save");

        void Compare(EvaluationRuleSet set,ResearchDifficulty difficulty)
        {
            var useIds=set.UseIds.Append("Demo.B75.use.custom").Distinct(StringComparer.Ordinal).ToArray();
            var batchService=new EvaluationService(()=>set);
            var singleService=new EvaluationService(()=>set);
            var batch=batchService.EvaluateManyAuthoritative(subject,phenotype,context,useIds,new[]{explicitRule});
            var batchProjected=batchService.EvaluateManyProjected(subject,phenotype,context,useIds,difficulty,
                new[]{explicitRule});
            Assert.Equal(useIds.Length,batch.Count);
            Assert.Equal(useIds.Length,batchProjected.Count);
            for(int i=0;i<useIds.Length;i++)
            {
                var single=singleService.EvaluateAuthoritative(subject,phenotype,
                    context with {UseId=useIds[i]},new[]{explicitRule});
                Assert.Equal(single.Status,batch[i].Status);
                Assert.Equal(single.RawScoreFixed,batch[i].RawScoreFixed);
                Assert.Equal(single.DisplayScoreFixed,batch[i].DisplayScoreFixed);
                Assert.Equal(single.Grade,batch[i].Grade);
                Assert.Equal(single.DisplayScoreText,batch[i].DisplayScoreText);
                Assert.Equal(single.Contributions.Select(item=>(item.EffectId,item.Status,item.CriterionScoreFixed)),
                    batch[i].Contributions.Select(item=>(item.EffectId,item.Status,item.CriterionScoreFixed)));
                Assert.Equal(single.LimitingFactors.Select(item=>(item.EffectId,item.Reason,item.CriterionScoreFixed)),
                    batch[i].LimitingFactors.Select(item=>(item.EffectId,item.Reason,item.CriterionScoreFixed)));
                Assert.Equal(single.Diagnostics,batch[i].Diagnostics);
                var projected=singleService.EvaluateProjected(subject,phenotype,
                    context with {UseId=useIds[i]},difficulty,new[]{explicitRule});
                Assert.Equal(projected.Status,batchProjected[i].Status);
                Assert.Equal(projected.Grade,batchProjected[i].Grade);
                Assert.Equal(projected.VisibleScoreFixed,batchProjected[i].VisibleScoreFixed);
                Assert.Equal(projected.Restricted,batchProjected[i].Restricted);
                Assert.Equal(projected.Contributions.Count,batchProjected[i].Contributions.Count);
                Assert.Equal(projected.LimitingFactors.Count,batchProjected[i].LimitingFactors.Count);
            }
        }

        Compare(rules,ResearchDifficulty.Normal);
        Compare(rules,ResearchDifficulty.Hardcore);
        Compare(conflictRules,ResearchDifficulty.Normal);
        var conflictService=new EvaluationService(()=>conflictRules);
        var conflictResult=conflictService.EvaluateAuthoritative(subject,phenotype,
            context with {UseId=ProductionUse},new[]{explicitRule});
        Assert.Equal(EvaluationStatus.Evaluated,conflictResult.Status);
        var conflictOnly=conflictService.EvaluateAuthoritative(subject,phenotype,
            context with {UseId=ProductionUse});
        Assert.Equal(EvaluationStatus.NotEvaluable,conflictOnly.Status);
        Assert.Contains(conflictOnly.Diagnostics,message=>message.Contains("Conflicting rules",StringComparison.Ordinal));
        var explicitNoRules=conflictService.EvaluateAuthoritative(subject,phenotype,
            context with {UseId=ProductionUse},new[]{explicitRule});
        Assert.Equal(EvaluationStatus.Evaluated,explicitNoRules.Status);
        Assert.Equal(2500,explicitNoRules.RawScoreFixed);
    }

    [Fact]
    public void ThirdPartyUseFlowsThroughDetailAdviceCodexGeneBankPredictionAndEngineeringPreview()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var ranges=TastingEffectRanges.FromCatalog(catalog);
        var known=new HashSet<string>(BaseEvaluationContent.OfficialKnownEffectIds(),StringComparer.Ordinal)
        {
            B4PredictionEnv.EffectA,B4PredictionEnv.EffectB
        };
        var heritage=B73TestSupport.ThirdPartyPack("Demo.B75",new[]
        {
            B74TestSupport.Rule("Demo.B75.rule.heritage",HeritageUse,EvaluationRuleLayer.BaseDefault,
                B74TestSupport.Criterion(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Optional,
                    B74TestSupport.Positive(0m,10m)),
                B74TestSupport.Criterion(B4PredictionEnv.EffectA,1m,EvaluationMissingPolicy.Optional,
                    B74TestSupport.Positive(0m,2m)))
        });
        var rules=B74TestSupport.BuildRules(known,extraPacks:("Demo.B75",heritage));
        var service=new EvaluationService(()=>rules);
        var record=DenseRecord(core,catalog,B74TestSupport.ParsnipSpecies);
        var state=MasteredState(core,catalog,record,"b75-heritage-mat","b75-save",out var tracked);
        var lookup=B2TestSupport.Lookup(tracked);

        var options=new MaterialEvaluationPresentationOptions(service,rules,
            EvaluationAuthority.HostAuthoritative,"b75-save",null,null,1);
        var presentation=CodexPresentation.BuildMaterial(lookup,"Parsnip Seeds",catalog,core.Query,state,
            ResearchDifficulty.Normal,text,null,options);
        var detailSection=presentation.Detail.Sections.Single(section=>
            section.Header==text.Text("material.section.evaluation"));
        var heritageRow=detailSection.Rows.Single(row=>row.Label=="heritage");
        Assert.DoesNotContain(UseEvaluationPresenter.StatusLabel(UseEvaluationDisplayState.NotEvaluable,text),
            heritageRow.Value,StringComparison.Ordinal);
        var adviceRow=detailSection.Rows.Single(row=>
            row.Label==text.Format("material.evaluation.improvements","heritage"));
        Assert.Contains(text.EffectName(B74TestSupport.Stability),adviceRow.Value,StringComparison.Ordinal);

        var session=new CodexSession();
        session.LoadHost(state,true,"b75-heritage-session");
        var codexVm=new CodexViewModel(session,catalog,core.Query,new BaseConfig(),text,
            evaluationService:service,ruleSetProvider:()=>rules,
            evaluationAuthority:EvaluationAuthority.HostAuthoritative,saveScopeProvider:()=>"b75-save",
            effectRanges:ranges);
        Assert.Contains(codexVm.UseFilters,option=>option.Name=="heritage");
        codexVm.SelectUse(codexVm.UseFilters.Single(option=>option.UseId==HeritageUse));
        var genotype=codexVm.Entries.Single(entry=>entry.Data.Kind==CodexEntryKind.Genotype);
        Assert.Equal(UseEvaluationDisplayState.Evaluated,genotype.UseEvaluations[HeritageUse].State);

        var host=new HostGeneBankRecord("rec-heritage","b75-heritage-mat",1,"(O)472","Parsnip Seeds",0,null,false,lookup);
        var views=GeneBankPresentation.BuildRecords(new[]{host},catalog,core.Query,state,
            ResearchDifficulty.Normal,text,categoryResolver:_=>null);
        var source=new GeneBankViewSource(HostGeneBankReadStatus.Available,null,1,1,views,
            Array.Empty<GeneBankInventoryItem>(),true,false,null){Difficulty=ResearchDifficulty.Normal};
        var bankVm=new GeneBankViewModel(()=>source,new NoOpBankOperations(),new GeneBankFavoritesState(),
            "b75-player",null,text,ruleSetProvider:()=>rules,evaluationService:service,
            evaluationAuthority:EvaluationAuthority.HostAuthoritative,saveScopeProvider:()=>"b75-save",
            effectRangesProvider:()=>ranges);
        Assert.Contains(bankVm.UseFilters,option=>option.Name=="heritage");
        bankVm.SelectUse(bankVm.UseFilters.Single(option=>option.UseId==HeritageUse));
        Assert.Single(bankVm.Entries);
        var bankSection=bankVm.SelectedSections.Single(section=>
            section.Header==text.Text("material.section.evaluation"));
        Assert.Contains(bankSection.Rows,row=>row.Label=="heritage");

        // 育种子代预测：同一第三方用途按候选可信表型参与等级概率分布。
        var predictionEnv=new B4PredictionEnv();
        var candidateRecord=predictionEnv.Record(("A",new[]{"A","A"}),("B",new[]{"B","B"}));
        var predictions=BreedingUseEvaluation.Build(new EvaluationService(()=>rules),rules,
            predictionEnv.Core.Query,new[] {new BreedingPredictionCandidate(candidateRecord,1d,"sig-1")},
            B4PredictionEnv.SpeciesId,null,null,EvaluationAuthority.LocalAuthoritative,"b75-save",1,
            ResearchDifficulty.Normal,predictionEnv.Text,false);
        var heritagePrediction=predictions.Single(item=>item.UseId==HeritageUse);
        Assert.True(heritagePrediction.HasVisibleGrades);
        Assert.Equal(1d,heritagePrediction.EvaluatedMass,6);
        Assert.Equal(0d,heritagePrediction.UnknownMass,6);

        // 基因工程预览：Host Known 前后表型直接映射到第三方用途等级变化，且不执行真实编辑。
        var engineeringEnv=new B64Env();
        var target=engineeringEnv.AddMaterial("0","mat-heritage",engineeringEnv.Record("parsnip",
            ("GrowthRate",new[]{"A", "a"}),("Yield",new[]{"B","b"})),"parsnip","seed","(O)472",1);
        engineeringEnv.AddGeneBankCarrier("rec-growth","carrier-growth","parsnip","GrowthRate","a",1,
            displayName:"Growth Carrier");
        engineeringEnv.AddGeneBankCarrier("rec-yield","carrier-yield","parsnip","Yield","b",1,
            displayName:"Yield Carrier");
        var harness=new B64Harness(engineeringEnv);
        var engineeringVm=new EngineeringWorkbenchViewModel(()=>harness.Source,engineeringEnv.Core.Query,
            engineeringEnv.Catalog,harness.Config,harness.SkillConfig,engineeringEnv.Text,
            harness.Operations,null,service,()=>rules,()=>"b75-save");
        engineeringVm.SelectTab(engineeringVm.Tabs.Single(tab=>tab.Tab==EngineeringWorkbenchTab.Editing));
        engineeringVm.SelectEntry(engineeringVm.PickerEntries.Single(row=>row.EntryKey==target.Key));
        engineeringVm.SelectLocusAddress(engineeringVm.AddressRows.Single(row=>
            row.LocusId=="GrowthRate"&&row.CopyPosition==0));
        var hostPrediction=new HostEngineeringPhenotypePrediction(HostEngineeringPhenotypePredictionStatus.Known,null,
            new[]
            {
                new HostEngineeringPhenotypeEffect(B4PredictionEnv.EffectA,
                    new HostEngineeringPhenotypeValue(0.5,null,false),
                    new HostEngineeringPhenotypeValue(1.5,null,false),true)
            });
        harness.Operations.PreviewHandler=request=>B64FakeOperations.EditPreview(request,new[]
        {
            new HostEngineeringChangePreview("GrowthRate",0,"A","a")
        },prediction:hostPrediction);
        engineeringVm.Preview();
        var previewRow=engineeringVm.PreviewUseRows.Single(row=>row.UseName=="heritage");
        Assert.Contains(UseEvaluationPresenter.GradeLabel(EvaluationGrade.Unsuitable,text),
            previewRow.DisplayLine,StringComparison.Ordinal);
        Assert.Contains(UseEvaluationPresenter.GradeLabel(EvaluationGrade.Good,text),
            previewRow.DisplayLine,StringComparison.Ordinal);
        Assert.Empty(harness.Operations.ExecuteRequests);
    }

    [Fact]
    public void HardcoreDifficultySwitchClearsHiddenSortKeysAndAdviceWithoutLeakingScores()
    {
        var text=B2TestSupport.EnglishText();
        var rules=ThresholdRules(8500);
        var service=new EvaluationService(()=>rules);
        var ranges=TastingEffectRanges.FromCatalog(B2TestSupport.LoadOfficial().Catalog);
        var viewsNormal=new[]
        {
            SyntheticBankView("a","Alpha",UseEvaluationDisplayState.Evaluated,EvaluationGrade.Outstanding,9990,true),
            SyntheticBankView("b","Beta",UseEvaluationDisplayState.Evaluated,EvaluationGrade.Good,6100,true),
            SyntheticBankView("c","Gamma",UseEvaluationDisplayState.Evaluated,EvaluationGrade.Good,7900,true)
        };
        var source=new GeneBankViewSource(HostGeneBankReadStatus.Available,null,1,1,viewsNormal,
            Array.Empty<GeneBankInventoryItem>(),true,false,null){Difficulty=ResearchDifficulty.Normal};
        var vm=new GeneBankViewModel(()=>source,new NoOpBankOperations(),new GeneBankFavoritesState(),"b75-player",
            null,text,ruleSetProvider:()=>rules);
        vm.SelectUse(vm.UseFilters.Single(option=>option.UseId==ProductionUse));
        vm.SelectUseSort(vm.UseSortOptions.Single(option=>option.Direction==UseEvaluationSortDirection.Descending));
        Assert.Equal(new[]{"Alpha","Gamma","Beta"},vm.Entries.Select(item=>item.ItemName));

        source=source with
        {
            Difficulty=ResearchDifficulty.Hardcore,
            Records=new[]
            {
                SyntheticBankView("a","Alpha",UseEvaluationDisplayState.HiddenOrRestricted,null,null,false),
                SyntheticBankView("b","Beta",UseEvaluationDisplayState.HiddenOrRestricted,null,null,false),
                SyntheticBankView("c","Gamma",UseEvaluationDisplayState.HiddenOrRestricted,null,null,false)
            }
        };
        vm.Refresh();
        // 同等级排序键与隐藏分数不再参与，保持既有名称稳定顺序且无分值/等级/建议泄露。
        Assert.Equal(new[]{"Alpha","Beta","Gamma"},vm.Entries.Select(item=>item.ItemName));
        Assert.All(vm.Entries,item=>Assert.Empty(item.View.Detail.Sections));
        vm.SelectMinGrade(vm.MinGradeFilters.Single(option=>option.Grade==EvaluationGrade.Good));
        Assert.Empty(vm.Entries);
        // 恢复普通难度后再次按可见分值重排。
        vm.SelectMinGrade(vm.MinGradeFilters.Single(option=>option.Grade==null));
        source=source with {Difficulty=ResearchDifficulty.Normal,Records=viewsNormal};
        vm.Refresh();
        Assert.Equal(new[]{"Alpha","Gamma","Beta"},vm.Entries.Select(item=>item.ItemName));
    }

    private static GeneBankRecordView SyntheticBankView(string id,string name,UseEvaluationDisplayState state,
        EvaluationGrade? grade,int? score,bool showScore)
    {
        var evaluation=showScore&&grade.HasValue&&score.HasValue
            ?new UseEvaluationItem(ProductionUse,"Production",state,grade,grade.Value.ToString(),score,
                (score.Value/100m).ToString("0.##",CultureInfo.InvariantCulture),true,false,true,
                Array.Empty<UseEvaluationContributionView>(),Array.Empty<UseEvaluationLimitingView>(),
                Array.Empty<UseEvaluationAdvice>(),Array.Empty<UseEvaluationAdvice>(),Array.Empty<string>(),
                "Evaluated")
            :new UseEvaluationItem(ProductionUse,"Production",state,grade,grade?.ToString()??string.Empty,null,
                string.Empty,false,state==UseEvaluationDisplayState.HiddenOrRestricted,true,
                Array.Empty<UseEvaluationContributionView>(),Array.Empty<UseEvaluationLimitingView>(),
                Array.Empty<UseEvaluationAdvice>(),Array.Empty<UseEvaluationAdvice>(),Array.Empty<string>(),
                state.ToString());
        return new GeneBankRecordView
        {
            RecordId=id,
            MaterialId="mat-"+id,
            ItemName=name,
            Quantity=1,
            Quality=0,
            QualityLabel="Normal",
            SpeciesId=B74TestSupport.ParsnipSpecies,
            SpeciesName="Parsnip",
            RoleLabel="Seed",
            Knowledge=KnowledgeLevel.Observed,
            KnowledgeLabel="Observed",
            PhenotypeSignature="sig-"+id,
            SearchText=name,
            UseEvaluations=new Dictionary<string,UseEvaluationItem>(StringComparer.Ordinal){[ProductionUse]=evaluation},
            Detail=new MaterialDetailViewModel("Material Details",name,"Observed",string.Empty,
                Array.Empty<PresentationSection>(),"help")
        };
    }

    [Fact]
    public void TastingKnowledgeSurvivesRuleReloadAndHardcoreEvaluationRemainsSeparated()
    {
        var text=B2TestSupport.EnglishText();
        var (state,identity,knowledge)=B74TestSupport.StateWithTasting("1001",12);
        string encodedBefore=TastingSaveStateCodec.Encode(state);
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var record=core.InitialMaterials.Create(B74TestSupport.ParsnipSpecies);
        var tracked=B2TestSupport.TrackMaterial(core,record,"b75-tasting-detail",1);
        var lookup=B2TestSupport.Lookup(tracked);
        var rulesA=B74TestSupport.OfficialRules();
        var rulesB=ThresholdRules(9000);
        var service=new EvaluationService(()=>rulesA);
        // 模拟评价规则更新与缓存失效：历史品鉴知识不得被删除或改写。
        service.NotifyRulesChanged();
        var current=rulesB;
        var reloadedService=new EvaluationService(()=>current);
        var personal=TastingReadOnlyQuery.Find(state,"1001",identity);
        Assert.NotNull(personal);
        Assert.True(personal!.PersonalRecord);
        Assert.Equal(knowledge.KnowledgeId,personal.Knowledge.KnowledgeId);
        var shared=TastingReadOnlyQuery.Find(state,"2002",identity);
        Assert.NotNull(shared);
        Assert.False(shared!.PersonalRecord);
        Assert.Equal(knowledge.KnowledgeId,shared.Knowledge.KnowledgeId);
        Assert.Null(TastingReadOnlyQuery.Find(new TastingSaveState(),"1001",identity));
        Assert.Equal(encodedBefore,TastingSaveStateCodec.Encode(state));

        var codexState=new CodexSaveState {Difficulty=ResearchDifficulty.Hardcore};
        var options=new MaterialEvaluationPresentationOptions(reloadedService,rulesB,
            EvaluationAuthority.HostAuthoritative,"b75-save",null,TastingEffectRanges.FromCatalog(catalog),1);
        var presentation=CodexPresentation.BuildMaterial(lookup,"Parsnip Seeds",catalog,core.Query,codexState,
            ResearchDifficulty.Hardcore,text,null,options,personal,true);
        var tastingSection=presentation.Detail.Sections.Single(section=>
            section.Header==text.Text("material.section.tasting"));
        var tastingText=B74TestSupport.SectionText(new[]{tastingSection});
        Assert.Contains(text.Text("tasting.sensory.sweetness.strong"),tastingText,StringComparison.Ordinal);
        Assert.Contains(text.Text("tasting.disclaimer"),tastingText,StringComparison.Ordinal);
        var evaluationSection=presentation.Detail.Sections.Single(section=>
            section.Header==text.Text("material.section.evaluation"));
        Assert.All(evaluationSection.Rows,row=>Assert.Equal(text.Text("evaluation.status.hidden-restricted"),row.Value));
        Assert.Equal(encodedBefore,TastingSaveStateCodec.Encode(state));
    }

    [Fact]
    public void AdvisorTargetTextUsesExactConfiguredBoundariesWithoutDisplayRounding()
    {
        var text=B2TestSupport.EnglishText();
        var criteria=new[]
        {
            new EvaluationCriterionDefinition("Demo.B75.eff.precise_positive",1m,
                EvaluationMissingPolicy.Required,new EvaluationCurveDefinition(EvaluationCurveKind.Positive,
                    0m,1.234567m)),
            new EvaluationCriterionDefinition("Demo.B75.eff.precise_threshold",1m,
                EvaluationMissingPolicy.Required,new EvaluationCurveDefinition(EvaluationCurveKind.Threshold,
                    null,null,null,null,new[]
                    {
                        new EvaluationThresholdPoint(0.123456m,3000),
                        new EvaluationThresholdPoint(0.5m,6000),
                        new EvaluationThresholdPoint(null,9000)
                    }))
        };
        var rule=new EvaluationRuleDefinition("Demo.B75","1.0.0","Demo.B75.rule.precise","Demo.B75.use.precise",
            EvaluationRuleLayer.BaseDefault,new[]{EvaluationSubjectKind.RawMaterial},Array.Empty<string>(),
            Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>(),criteria,
            new EvaluationGradeThresholds());
        var summary=EvaluationAdvisor.Build(rule,B74TestSupport.Pheno(
            ("Demo.B75.eff.precise_positive",0.2m),("Demo.B75.eff.precise_threshold",0.4m)),text,null,3,3);
        var advice=summary.Improvements.ToDictionary(item=>item.EffectId);
        Assert.Contains("1.234567",advice["Demo.B75.eff.precise_positive"].Text,StringComparison.Ordinal);
        Assert.Contains("0.5",advice["Demo.B75.eff.precise_threshold"].Text,StringComparison.Ordinal);
        Assert.DoesNotContain("0.5000",advice["Demo.B75.eff.precise_threshold"].Text,StringComparison.Ordinal);

        var downwardRule=rule with
        {
            Criteria=new[]
            {
                new EvaluationCriterionDefinition("Demo.B75.eff.precise_threshold",1m,
                    EvaluationMissingPolicy.Required,new EvaluationCurveDefinition(EvaluationCurveKind.Threshold,
                        null,null,null,null,new[]
                        {
                            new EvaluationThresholdPoint(0.123456m,9000),
                            new EvaluationThresholdPoint(0.5m,6000),
                            new EvaluationThresholdPoint(null,3000)
                        }))
            }
        };
        var downward=EvaluationAdvisor.Build(downwardRule,
            B74TestSupport.Pheno(("Demo.B75.eff.precise_threshold",0.4m)),text,null,3,3);
        var downAdvice=Assert.Single(downward.Improvements);
        Assert.Contains("0.123456",downAdvice.Text,StringComparison.Ordinal);
        Assert.DoesNotContain("0.1235",downAdvice.Text,StringComparison.Ordinal);
    }

    [Fact]
    public void ValidationKeepsOfficialPackWhenThirdPartyPackCountReachesLimit()
    {
        var packs=new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
        {
            [BaseOfficialContent.OwnerId]=BaseEvaluationContent.DefaultPack()
        };
        for(int i=0;i<EvaluationContentValidator.MaxPacks;i++)
        {
            string owner="AAA.Pack."+i.ToString("D3",CultureInfo.InvariantCulture);
            packs[owner]=B73TestSupport.ThirdPartyPack(owner,new[]
            {
                B74TestSupport.Rule(owner+".rule.default",owner+".use.default",
                    EvaluationRuleLayer.BaseDefault,
                    B74TestSupport.Criterion(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Optional,
                        B74TestSupport.Positive(0m,1m)))
            });
        }
        var validation=EvaluationContentValidator.Validate(packs,
            BaseEvaluationContent.OfficialKnownEffectIds());
        Assert.True(validation.RuleSet.IsTrusted);
        Assert.Contains(BaseOfficialContent.OwnerId,validation.ValidOwners);
        Assert.Contains(ProductionUse,validation.RuleSet.UseIds);
        Assert.Contains(validation.Diagnostics,message=>
            message.Contains("maximum count",StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void InvalidThirdPartyPackAndProviderFailureKeepOrdinaryCodexAndGeneBankBrowsingUsable()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var goodPack=B73TestSupport.ThirdPartyPack("Demo.Good",new[]
        {
            B74TestSupport.Rule("Demo.Good.rule.special","Demo.Good.use.special",EvaluationRuleLayer.BaseDefault,
                B74TestSupport.Criterion(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Optional,
                    B74TestSupport.Positive(0m,0.5m)))
        });
        var badPack=B73TestSupport.ThirdPartyPack("Demo.Bad",new[]
        {
            B74TestSupport.Rule("Demo.Bad.rule.bad","Demo.Bad.use.bad",EvaluationRuleLayer.BaseDefault,
                B74TestSupport.Criterion("Demo.Bad.effect.missing",1m,EvaluationMissingPolicy.Optional,
                    B74TestSupport.Positive(0m,1m)))
        });
        Dictionary<string,EvaluationContentPack>? asset=new(StringComparer.Ordinal)
        {
            [BaseOfficialContent.OwnerId]=BaseEvaluationContent.DefaultPack(),
            ["Demo.Good"]=goodPack,
            ["Demo.Bad"]=badPack
        };
        var warnings=new List<string>();
        var provider=new EvaluationContentProvider(()=>asset,BaseEvaluationContent.OfficialKnownEffectIds,
            warnings.Add);
        var ruleSet=provider.GetRuleSet();
        Assert.True(ruleSet.IsTrusted);
        Assert.Contains("Demo.Good.use.special",ruleSet.UseIds);
        Assert.DoesNotContain("Demo.Bad.use.bad",ruleSet.UseIds);
        Assert.Contains(ruleSet.Diagnostics,message=>message.Contains("Demo.Bad",StringComparison.Ordinal));
        var service=new EvaluationService(provider);
        var record=DenseRecord(core,catalog,B74TestSupport.ParsnipSpecies);
        var state=MasteredState(core,catalog,record,"b75-fallback-mat","b75-save",out var tracked);
        var session=new CodexSession();
        session.LoadHost(state,true,"b75-fallback-session");
        Func<EvaluationRuleSet?> rulesProvider=()=>provider.GetRuleSet();
        var codexVm=new CodexViewModel(session,catalog,core.Query,new BaseConfig(),text,
            evaluationService:service,ruleSetProvider:rulesProvider,
            evaluationAuthority:EvaluationAuthority.HostAuthoritative,saveScopeProvider:()=>"b75-save");
        Assert.True(codexVm.HasUseFilter);
        Assert.Contains(codexVm.UseFilters,option=>option.UseId=="Demo.Good.use.special");
        Assert.DoesNotContain(codexVm.UseFilters,option=>option.UseId=="Demo.Bad.use.bad");
        Assert.NotEmpty(codexVm.Entries);

        var host=new HostGeneBankRecord("rec-fallback","b75-fallback-mat",1,"(O)472","Parsnip Seeds",0,null,false,
            B2TestSupport.Lookup(tracked));
        var views=GeneBankPresentation.BuildRecords(new[]{host},catalog,core.Query,state,
            ResearchDifficulty.Normal,text,categoryResolver:_=>null);
        var source=new GeneBankViewSource(HostGeneBankReadStatus.Available,null,1,1,views,
            Array.Empty<GeneBankInventoryItem>(),true,false,null){Difficulty=ResearchDifficulty.Normal};
        var bankVm=new GeneBankViewModel(()=>source,new NoOpBankOperations(),new GeneBankFavoritesState(),
            "b75-player",null,text,ruleSetProvider:rulesProvider,evaluationService:service,
            evaluationAuthority:EvaluationAuthority.HostAuthoritative,saveScopeProvider:()=>"b75-save");
        Assert.Contains(bankVm.UseFilters,option=>option.UseId=="Demo.Good.use.special");
        Assert.Single(bankVm.Entries);

        // 内容读取整体失败时回退官方默认规则，现有图鉴/种质库普通浏览继续可用。
        asset=null;
        provider.Invalidate();
        var fallback=provider.GetRuleSet();
        Assert.True(fallback.IsTrusted);
        Assert.DoesNotContain("Demo.Good.use.special",fallback.UseIds);
        Assert.NotEmpty(warnings);
        Assert.True(codexVm.HasUseFilter);
        codexVm.Refresh();
        bankVm.Refresh();
        Assert.DoesNotContain(codexVm.UseFilters,option=>option.UseId=="Demo.Good.use.special");
        Assert.DoesNotContain(bankVm.UseFilters,option=>option.UseId=="Demo.Good.use.special");
        Assert.NotEmpty(codexVm.Entries);
        Assert.Single(bankVm.Entries);
    }
}
