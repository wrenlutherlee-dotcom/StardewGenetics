using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B74PredictionAndEngineeringTests
{
    private const string B4Use="Demo.B74.use.b4_eval";

    private static EvaluationRuleSet B4Rules(bool includeB4Use=true)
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
                B74TestSupport.Rule("Demo.B74.rule.b4",B4Use,EvaluationRuleLayer.BaseDefault,
                    B74TestSupport.Criterion(B4PredictionEnv.EffectA,1m,EvaluationMissingPolicy.Required,
                        B74TestSupport.Positive(0m,1m)),
                    B74TestSupport.Criterion(B4PredictionEnv.EffectB,1m,EvaluationMissingPolicy.Optional,
                        B74TestSupport.Positive(0m,1m)))
            })));
        }
        return B74TestSupport.BuildRules(known,mutateOfficial:pack=>
        {
            pack.Rules??=new List<EvaluationRuleConfig>();
            foreach(var rule in pack.Rules)
                rule.Criteria=new List<EvaluationCriterionConfig>
                {
                    B74TestSupport.Criterion(B4PredictionEnv.EffectA,1m,EvaluationMissingPolicy.Required,
                        B74TestSupport.Positive(0m,1m))
                };
        },extraPacks:extras.ToArray());
    }

    private static BreedingPredictionEngine EngineWithEvaluation(B4PredictionEnv env,EvaluationRuleSet rules,
        EvaluationService service,string scope="b74-save")=>
        new(env.Core.Query,env.Catalog,env.Config,env.Text,service,()=>rules,
            EvaluationAuthority.LocalAuthoritative,()=>scope);

    [Fact]
    public void ExactBreedingPredictionAggregatesCandidateUseGradesWithoutRenormalizingUnusableMass()
    {
        var env=new B4PredictionEnv();
        var record=env.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"}));
        var parent=new ReproductionParent("parent-1",record);
        var state=env.MasterState(ResearchDifficulty.Normal,("mat-1",record));
        string stateBefore=CodexSaveStateCodec.Encode(state);
        var rules=B4Rules();
        var service=new EvaluationService(()=>rules);
        var engine=EngineWithEvaluation(env,rules,service);
        var productionRandom=new Random(12345);
        int first=productionRandom.Next();
        var randomAgain=new Random(12345);
        Assert.Equal(first,randomAgain.Next());
        int expectedSecond=randomAgain.Next();

        var result=engine.Analyze(env.Input(B4PredictionEnv.SelfRule,parent,parent,state,
            ResearchDifficulty.Normal,"mat-1",random:new Random(7)));
        Assert.Equal(BreedingPredictionMode.Exact,result.Mode);
        Assert.True(result.IsComplete);
        Assert.NotEmpty(result.Candidates);
        Assert.All(result.Candidates,candidate=>Assert.Null(candidate.Record.MaterialId));
        var prediction=result.UsePredictions.Single(item=>item.UseId==B4Use);
        Assert.True(prediction.HasVisibleGrades);
        Assert.Equal(EvaluationGrade.Outstanding,prediction.MinGrade);
        Assert.Equal(EvaluationGrade.Outstanding,prediction.MaxGrade);
        Assert.False(prediction.IsApproximate);
        Assert.False(prediction.IsTruncated);
        Assert.Equal(0d,prediction.UnknownMass,6);
        // 75% of offspring express the required trait; 25% do not and are NotEvaluable (never zero-score).
        Assert.Equal(0.75,prediction.EvaluatedMass,6);
        Assert.Equal(0.25,prediction.OtherMass,6);
        Assert.False(prediction.IsComplete);
        var outstanding=prediction.Distribution.Single(mass=>
            mass.State==UseEvaluationDisplayState.Evaluated&&mass.Grade==EvaluationGrade.Outstanding);
        var notEvaluable=prediction.Distribution.Single(mass=>
            mass.State==UseEvaluationDisplayState.NotEvaluable);
        Assert.Equal(0.75,outstanding.ProbabilityMass,6);
        Assert.Equal(0.25,notEvaluable.ProbabilityMass,6);
        // Distribution is not renormalized to force a complete grade-only distribution.
        Assert.Equal(1d,prediction.Distribution.Sum(mass=>mass.ProbabilityMass),6);
        Assert.Equal(stateBefore,CodexSaveStateCodec.Encode(state));
        Assert.Equal(expectedSecond,productionRandom.Next());
        Assert.Equal(record.Lineage,parent.Record.Lineage);
        Assert.Equal(record.Material.Genes["A"],parent.Record.Material.Genes["A"]);

        // Restricted difficulties never receive candidate records or use predictions.
        var hardcoreState=env.MasterState(ResearchDifficulty.Hardcore,("mat-1",record));
        var restricted=engine.Analyze(env.Input(B4PredictionEnv.SelfRule,parent,parent,hardcoreState,
            ResearchDifficulty.Hardcore,"mat-1"));
        Assert.Equal(BreedingPredictionMode.Restricted,restricted.Mode);
        Assert.Empty(restricted.Candidates);
        Assert.Empty(restricted.UsePredictions);
    }

    [Fact]
    public void ApproximatePredictionClonalPredictionAndContractGapsAreHandledHonestly()
    {
        var env=new B4PredictionEnv(randomFailure:true,defaultSamples:512,highSamples:1024);
        var record=env.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"}));
        var parent=new ReproductionParent("parent-1",record);
        var state=env.MasterState(ResearchDifficulty.Normal,("mat-1",record));
        var rules=B4Rules();
        var service=new EvaluationService(()=>rules);
        var engine=EngineWithEvaluation(env,rules,service);
        var approximate=engine.Analyze(env.Input(B4PredictionEnv.SelfRule,parent,parent,state,
            ResearchDifficulty.Normal,"mat-1",samples:512,random:new Random(19)));
        Assert.Equal(BreedingPredictionMode.Approximate,approximate.Mode);
        var approxUse=approximate.UsePredictions.Single(item=>item.UseId==B4Use);
        Assert.True(approxUse.IsApproximate);
        Assert.False(approxUse.IsTruncated);
        Assert.Equal(0d,approxUse.UnknownMass,6);
        Assert.Equal(1d,approxUse.Distribution.Sum(mass=>mass.ProbabilityMass),6);
        Assert.True(approxUse.EvaluatedMass>0);
        Assert.True(approxUse.OtherMass>0);

        // Clonal reproduction continues to use the existing prediction contract rather than assuming determinism.
        var cloneEnv=new B4PredictionEnv(sexualOnlyRules:false);
        var cloneRecord=cloneEnv.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"}));
        var cloneParent=new ReproductionParent("clone-parent",cloneRecord);
        var cloneState=cloneEnv.MasterState(ResearchDifficulty.Normal,("clone-1",cloneRecord));
        var cloneEngine=EngineWithEvaluation(cloneEnv,rules,service);
        var cloneResult=cloneEngine.Analyze(cloneEnv.Input("Demo.B4.reproduction.clone",cloneParent,null,
            cloneState,ResearchDifficulty.Normal,"clone-1",random:new Random(3)));
        if(cloneResult.Mode is BreedingPredictionMode.Exact or BreedingPredictionMode.Approximate)
        {
            Assert.NotEmpty(cloneResult.UsePredictions);
            var cloneUse=cloneResult.UsePredictions.Single(item=>item.UseId==B4Use);
            Assert.Equal(1d,cloneUse.Distribution.Sum(mass=>mass.ProbabilityMass)+cloneUse.UnknownMass,6);
        }
        else
        {
            Assert.Empty(cloneResult.UsePredictions);
        }

        // Missing evaluation contract (no service or no trusted rules) degrades to no use predictions, never fabricated.
        var noEvaluation=new BreedingPredictionEngine(env.Core.Query,env.Catalog,env.Config,env.Text);
        var noService=noEvaluation.Analyze(env.Input(B4PredictionEnv.SelfRule,parent,parent,state,
            ResearchDifficulty.Normal,"mat-1",samples:128,random:new Random(5)));
        Assert.NotEqual(BreedingPredictionMode.Restricted,noService.Mode);
        Assert.Empty(noService.UsePredictions);
        var throwingService=new EvaluationService(()=>rules);
        var throwingEngine=new BreedingPredictionEngine(env.Core.Query,env.Catalog,env.Config,env.Text,
            throwingService,()=>throw new InvalidOperationException("rules unavailable"),
            EvaluationAuthority.LocalAuthoritative,()=>"b74-save");
        var noRules=throwingEngine.Analyze(env.Input(B4PredictionEnv.SelfRule,parent,parent,state,
            ResearchDifficulty.Normal,"mat-1",samples:128,random:new Random(6)));
        Assert.Empty(noRules.UsePredictions);
    }

    [Fact]
    public void CandidateEvaluationCapAndIncompleteProbabilityMassAreExplicitAndBounded()
    {
        var env=new B4PredictionEnv();
        var present=env.Record(("A",new[]{"A","A"}),("B",new[]{"B","B"}));
        var absent=env.Record(("A",new[]{"a","a"}),("B",new[]{"B","B"}));
        var rules=B4Rules();
        var service=new EvaluationService(()=>rules);
        var candidates=new List<BreedingPredictionCandidate>();
        for(int i=0;i<80;i++)
        {
            var record=i%2==0?present:absent;
            candidates.Add(new BreedingPredictionCandidate(record,0.01,$"sig-{i:000}"));
        }
        var capped=BreedingUseEvaluation.Build(service,rules,env.Core.Query,candidates,
            B4PredictionEnv.SpeciesId,null,null,EvaluationAuthority.LocalAuthoritative,"b74-save",1,
            ResearchDifficulty.Normal,env.Text,false,maxCandidates:1000);
        var item=capped.Single(entry=>entry.UseId==B4Use);
        Assert.Equal(BreedingUseEvaluation.MaximumCandidateEvaluations,item.CandidateCount);
        Assert.True(item.IsTruncated);
        Assert.Equal(0.64,item.Distribution.Sum(mass=>mass.ProbabilityMass),6);
        Assert.Equal(0.36,item.UnknownMass,6);
        Assert.Equal(0.32,item.EvaluatedMass,6);
        Assert.Equal(0.32,item.OtherMass,6);
        Assert.Equal(1d,item.Distribution.Sum(mass=>mass.ProbabilityMass)+item.UnknownMass,6);
        Assert.False(item.IsComplete);

        // Non-truncated but incomplete candidate probability mass keeps explicit unknown share.
        var partialCandidates=new List<BreedingPredictionCandidate>
        {
            new(present,0.15,"p1"),new(present,0.15,"p2"),new(absent,0.15,"p3"),new(absent,0.15,"p4")
        };
        var partial=BreedingUseEvaluation.Build(service,rules,env.Core.Query,partialCandidates,
            B4PredictionEnv.SpeciesId,null,null,EvaluationAuthority.LocalAuthoritative,"b74-save",1,
            ResearchDifficulty.Normal,env.Text,false).Single(entry=>entry.UseId==B4Use);
        Assert.False(partial.IsTruncated);
        Assert.Equal(0.6,partial.Distribution.Sum(mass=>mass.ProbabilityMass),6);
        Assert.Equal(0.4,partial.UnknownMass,6);
        Assert.False(partial.IsComplete);
        Assert.Equal(0.3,partial.EvaluatedMass,6);
        Assert.Equal(0.3,partial.OtherMass,6);
        Assert.Equal(1d,partial.Distribution.Sum(mass=>mass.ProbabilityMass)+partial.UnknownMass,6);

        // No candidates / missing dependency yields empty result without invented probabilities.
        Assert.Empty(BreedingUseEvaluation.Build(service,rules,env.Core.Query,
            Array.Empty<BreedingPredictionCandidate>(),B4PredictionEnv.SpeciesId,null,null,
            EvaluationAuthority.LocalAuthoritative,"b74-save",1,ResearchDifficulty.Normal,env.Text,false));
        Assert.Empty(BreedingUseEvaluation.Build(null,rules,env.Core.Query,partialCandidates,
            B4PredictionEnv.SpeciesId,null,null,EvaluationAuthority.LocalAuthoritative,"b74-save",1,
            ResearchDifficulty.Normal,env.Text,false));
    }

    [Fact]
    public void BreedingWorkbenchShowsUseDistributionsRestrictedNoticeAndReactToRuleReload()
    {
        var env=new B4PredictionEnv();
        var record=env.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"}));
        var tracked=B2TestSupport.TrackMaterial(env.Core,record,"p1",1,"b74-b4");
        var item=B4ViewModelHarness.Item(0,"Seedling",1,false,true,"p1",tracked,
            qualifiedItemId:"(O)DemoB4Seedling");
        var state=env.MasterState(ResearchDifficulty.Normal,("p1",record));
        var source=new BreedingViewSource(HostBreedingReadStatus.Available,null,1,1,5,true,false,null,
            Array.Empty<HostBreedingBatchView>(),new[]{item},state,ResearchDifficulty.Normal,1,2);
        var rules=B4Rules();
        var service=new EvaluationService(()=>rules);
        var operations=new B4FakeBreedingOperations();
        var vm=new BreedingWorkbenchViewModel(()=>source,env.Core.Query,env.Catalog,env.Config,
            B2TestSupport.EnglishText(),operations,evaluationService:service,
            evaluationRuleSetProvider:()=>rules,saveScopeProvider:()=>"b74-save",skillLevelProvider:()=>10);
        vm.SelectPage(vm.Pages[3]);
        vm.SelectFirst(vm.Entries.Single());
        vm.RunPrediction();
        Assert.True(vm.HasPrediction);
        Assert.True(vm.HasPredictionUses);
        var row=vm.PredictionUseRows.Single(item=>item.UseName=="b4 eval");
        Assert.Contains(textGrade(vm,B2TestSupport.EnglishText(),EvaluationGrade.Outstanding),row.DisplayLine,
            StringComparison.Ordinal);
        Assert.Contains("75%",row.DisplayLine,StringComparison.Ordinal);
        Assert.Contains("Not evaluable 25%",row.DisplayLine,StringComparison.Ordinal);
        Assert.Contains("Outstanding",row.DetailLine,StringComparison.Ordinal);
        Assert.True(vm.ShowPredictionUsesNotice);
        Assert.Contains("no single deterministic expected value",vm.PredictionUsesNotice,
            StringComparison.OrdinalIgnoreCase);
        Assert.Empty(operations.Requests);
        static string textGrade(BreedingWorkbenchViewModel model,GeneticsBrowserText text,EvaluationGrade grade)=>
            UseEvaluationPresenter.GradeLabel(grade,text);

        // Hardcore restricts prediction entirely; no use probability distribution leaks.
        source=source with
        {
            Difficulty=ResearchDifficulty.Hardcore,
            CodexState=env.MasterState(ResearchDifficulty.Hardcore,("p1",record))
        };
        vm.Refresh();
        vm.RunPrediction();
        Assert.NotNull(vm.CurrentPrediction);
        Assert.Equal(BreedingPredictionMode.Restricted,vm.CurrentPrediction!.Mode);
        Assert.False(vm.HasPredictionUses);
        Assert.True(vm.ShowPredictionUsesNotice);
        Assert.Contains("restricted",vm.PredictionUsesNotice,StringComparison.OrdinalIgnoreCase);
        Assert.Empty(vm.PredictionUseRows);

        // Rule reload clears cached prediction and recomputes with the new rules.
        source=source with
        {
            Difficulty=ResearchDifficulty.Normal,
            CodexState=env.MasterState(ResearchDifficulty.Normal,("p1",record))
        };
        vm.Refresh();
        vm.RunPrediction();
        Assert.True(vm.HasPredictionUses);
        rules=B4Rules(includeB4Use:false);
        vm.Refresh();
        Assert.Null(vm.CurrentPrediction);
        vm.RunPrediction();
        Assert.NotNull(vm.CurrentPrediction);
        Assert.DoesNotContain(vm.PredictionUseRows,item=>item.UseName=="b4 eval");
        Assert.NotEmpty(vm.PredictionUseRows);
    }

    private static (B64Env Env,EngineeringMaterialEntry Target,EngineeringMaterialEntry GrowthCarrier,
        EngineeringMaterialEntry YieldCarrier) EditingEnv()
    {
        var env=new B64Env();
        var target=env.AddMaterial("0","mat-target",env.Record("parsnip",
            ("GrowthRate",new[]{"A","a"}),("Yield",new[]{"B","b"})),
            "parsnip","seed","(O)472",1);
        var growthCarrier=env.AddGeneBankCarrier("rec-growth","carrier-growth","parsnip","GrowthRate","a",1,
            displayName:"Growth Carrier");
        var yieldCarrier=env.AddGeneBankCarrier("rec-yield","carrier-yield","parsnip","Yield","b",1,
            displayName:"Yield Carrier");
        return (env,target,growthCarrier,yieldCarrier);
    }

    private static EvaluationRuleSet EngineeringRules()
    {
        return B74TestSupport.BuildRules(mutateOfficial:pack=>
        {
            pack.Rules??=new List<EvaluationRuleConfig>();
            foreach(var rule in pack.Rules)
                rule.Criteria=new List<EvaluationCriterionConfig>
                {
                    B74TestSupport.Criterion(B74TestSupport.Growth,1m,EvaluationMissingPolicy.Optional,
                        B74TestSupport.Positive(1.0m,1.3m))
                };
        });
    }

    private static EngineeringWorkbenchViewModel EngineeringVm(B64Harness harness,
        EvaluationService service,Func<EvaluationRuleSet?> rules)=>new(()=>harness.Source,harness.Env.Core.Query,
            harness.Catalog,harness.Config,harness.SkillConfig,harness.Env.Text,harness.Operations,null,service,
            rules,()=>"b74-save");

    private static void PrepareEditingPreview(EngineeringWorkbenchViewModel vm,B64Harness harness,
        EngineeringMaterialEntry target)
    {
        vm.SelectTab(vm.Tabs.Single(tab=>tab.Tab==EngineeringWorkbenchTab.Editing));
        vm.SelectEntry(vm.PickerEntries.Single(row=>row.EntryKey==target.Key));
        var growthAddress=vm.AddressRows.Single(row=>row.LocusId=="GrowthRate"&&row.CopyPosition==0);
        vm.SelectLocusAddress(growthAddress);
    }

    [Fact]
    public void EngineeringPreviewComparesKnownUseGradesAndScoresWhilePreservingRisksAndReadOnlyContract()
    {
        var (env,target,_,_)=EditingEnv();
        var harness=new B64Harness(env);
        var rules=EngineeringRules();
        var service=new EvaluationService(()=>rules);
        var vm=EngineeringVm(harness,service,()=>rules);
        PrepareEditingPreview(vm,harness,target);
        harness.Operations.PreviewHandler=request=>B64FakeOperations.EditPreview(request,new[]
            {
                new HostEngineeringChangePreview("GrowthRate",0,"A","a")
            },goldBase:2000,surcharge:1000,multiplier:1m,goldCost:3000,
            policies:new[]
            {
                new HostGameplayPolicyLine(GameplayProfessionPolicies.GeneEngineerEditFeePolicyId,
                    BaseOfficialContent.OwnerId,HostGameplayPolicyKind.GoldFee,"Gene Engineer: gene editing fee",
                    "Lowers total editing fee",1,1m,true,true,null)
            },prediction:B64FakeOperations.DefaultEditPrediction());
        vm.Preview();
        Assert.True(vm.IsPreviewAvailable);
        Assert.True(vm.HasPreviewUseRows);
        Assert.True(vm.ShowPreviewUsesSection);
        Assert.Contains(vm.PreviewUseRows,row=>row.DisplayLine.Contains("Grade",StringComparison.Ordinal)||
            row.DisplayLine.Contains("等级",StringComparison.Ordinal));
        Assert.Contains(vm.PreviewUseRows,row=>row.DisplayLine.Contains("removed:",StringComparison.Ordinal)||
            row.DisplayLine.Contains("已解除限制",StringComparison.Ordinal));
        Assert.Contains(vm.PreviewUseRows,row=>row.DisplayLine.Contains("Unsuitable",StringComparison.Ordinal)&&
            row.DisplayLine.Contains("Good",StringComparison.Ordinal)&&
            row.DisplayLine.Contains("66.7",StringComparison.Ordinal));
        Assert.Contains("not guaranteed",vm.PreviewUsesNotice,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("risks remain",vm.PreviewUsesNotice,StringComparison.OrdinalIgnoreCase);
        // Existing risk, policy and cost information remain intact.
        Assert.NotEmpty(vm.PreviewTraits);
        Assert.Contains("Deterministic genetic expression only",vm.PreviewTraitsNotice,StringComparison.Ordinal);
        Assert.NotEmpty(vm.PreviewPolicies);
        Assert.Contains("3000g",vm.PreviewGoldFinalText,StringComparison.Ordinal);
        vm.BeginExecute();
        Assert.True(vm.ShowExecuteConfirmation);
        Assert.Contains("irreversible",vm.ExecuteConfirmationText,StringComparison.OrdinalIgnoreCase);
        Assert.Empty(harness.Operations.ExecuteRequests);
        Assert.Single(harness.Operations.PreviewRequests);

        // Rule reload recomputes visible use comparison on refresh without re-planning Host resources.
        rules=B74TestSupport.BuildRules(mutateOfficial:pack=>
        {
            pack.Rules??=new List<EvaluationRuleConfig>();
            foreach(var rule in pack.Rules)
                rule.Criteria=new List<EvaluationCriterionConfig>
                {
                    B74TestSupport.Criterion(B74TestSupport.Growth,1m,EvaluationMissingPolicy.Optional,
                        B74TestSupport.Inverse(1.0m,1.3m))
                };
        });
        vm.Refresh();
        Assert.Single(harness.Operations.PreviewRequests);
        Assert.Contains(vm.PreviewUseRows,row=>row.DisplayLine.Contains("Outstanding",StringComparison.Ordinal)&&
            row.DisplayLine.Contains("Unsuitable",StringComparison.Ordinal));

        // Restricted Host prediction shows a clear restricted notice with no use rows.
        var hardHarness=new B64Harness(env);
        var hardVm=EngineeringVm(hardHarness,service,()=>rules);
        PrepareEditingPreview(hardVm,hardHarness,target);
        hardHarness.Operations.PreviewHandler=request=>B64FakeOperations.EditPreview(request,
            Array.Empty<HostEngineeringChangePreview>(),
            policies:new[]
            {
                new HostGameplayPolicyLine(GameplayProfessionPolicies.GeneEngineerEditFeePolicyId,
                    BaseOfficialContent.OwnerId,HostGameplayPolicyKind.GoldFee,"Gene Engineer: gene editing fee",
                    "Lowers total editing fee",1,1m,true,true,null)
            },
            prediction:new HostEngineeringPhenotypePrediction(HostEngineeringPhenotypePredictionStatus.Restricted,
                "visibility_restricted"));
        hardVm.Preview();
        Assert.False(hardVm.HasPreviewUseRows);
        Assert.True(hardVm.ShowPreviewUsesNotice);
        Assert.Contains("restricted",hardVm.PreviewUsesNotice,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("restricted",hardVm.PreviewTraitsNotice,StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(hardVm.PreviewPolicies);
        Assert.Empty(hardHarness.Operations.ExecuteRequests);

        // Unknown Host prediction also degrades honestly.
        var unknownHarness=new B64Harness(env);
        var unknownVm=EngineeringVm(unknownHarness,service,()=>rules);
        PrepareEditingPreview(unknownVm,unknownHarness,target);
        unknownHarness.Operations.PreviewHandler=request=>B64FakeOperations.EditPreview(request,
            Array.Empty<HostEngineeringChangePreview>(),
            prediction:new HostEngineeringPhenotypePrediction(HostEngineeringPhenotypePredictionStatus.Unknown,
                "prediction_unavailable"));
        unknownVm.Preview();
        Assert.False(unknownVm.HasPreviewUseRows);
        Assert.True(unknownVm.ShowPreviewUsesNotice);
        Assert.Contains("unknown",unknownVm.PreviewUsesNotice,StringComparison.OrdinalIgnoreCase);

        // Without evaluation wiring the legacy workbench behavior is unchanged.
        var legacyHarness=new B64Harness(env);
        var legacyVm=legacyHarness.Vm;
        PrepareEditingPreview(legacyVm,legacyHarness,target);
        legacyHarness.Operations.PreviewHandler=request=>B64FakeOperations.EditPreview(request,
            Array.Empty<HostEngineeringChangePreview>(),prediction:B64FakeOperations.DefaultEditPrediction());
        legacyVm.Preview();
        Assert.False(legacyVm.HasPreviewUseRows);
        Assert.False(legacyVm.ShowPreviewUsesNotice);
        Assert.NotEmpty(legacyVm.PreviewTraits);
    }
}
