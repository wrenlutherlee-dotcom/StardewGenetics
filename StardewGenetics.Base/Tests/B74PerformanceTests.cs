using System.Diagnostics;
using System.Runtime.InteropServices;
using StardewGenetics.Host;
using Xunit.Abstractions;

namespace StardewGenetics.Base.Tests;

public sealed class B74PerformanceTests
{
    private readonly ITestOutputHelper output;
    public B74PerformanceTests(ITestOutputHelper output)=>this.output=output;

    private static (string UseId,UseEvaluationItem Item) Summary(int index,string useId,string useName)
    {
        EvaluationGrade grade=(EvaluationGrade)(index%5);
        int score=(int)grade*2000+100+(index%100);
        return (useId,new UseEvaluationItem(useId,useName,UseEvaluationDisplayState.Evaluated,grade,
            grade.ToString(),score,(score/100m).ToString("0.##",System.Globalization.CultureInfo.InvariantCulture),
            true,false,true,Array.Empty<UseEvaluationContributionView>(),
            Array.Empty<UseEvaluationLimitingView>(),Array.Empty<UseEvaluationAdvice>(),
            Array.Empty<UseEvaluationAdvice>(),Array.Empty<string>(),"Evaluated"));
    }

    private static GeneBankRecordView BankView(int index,string useId,string productionName)
    {
        var (_,item)=Summary(index,useId,productionName);
        return new GeneBankRecordView
        {
            RecordId="rec-"+index.ToString("D6",System.Globalization.CultureInfo.InvariantCulture),
            MaterialId="mat-"+index.ToString("D6",System.Globalization.CultureInfo.InvariantCulture),
            ItemName="Material "+index.ToString("D6",System.Globalization.CultureInfo.InvariantCulture),
            Quantity=1+(index%9),
            Quality=index%3,
            QualityLabel="Normal",
            SpeciesId=B74TestSupport.ParsnipSpecies,
            SpeciesName="Parsnip",
            RoleLabel="Seed",
            Knowledge=KnowledgeLevel.Observed,
            KnowledgeLabel="Observed",
            VisiblePloidy=2,
            VisiblePloidyText="2n",
            SearchText="Material "+index.ToString("D6",System.Globalization.CultureInfo.InvariantCulture),
            UseEvaluations=new Dictionary<string,UseEvaluationItem>(StringComparer.Ordinal){[useId]=item},
            Detail=new MaterialDetailViewModel("Material Details",
                "Material "+index.ToString("D6",System.Globalization.CultureInfo.InvariantCulture),
                "Observed",string.Empty,Array.Empty<PresentationSection>(),"help")
        };
    }

    [Fact]
    public void PerformanceMeasurementsCoverLargeMaterialSetsCachingSortingAndBoundedPrediction()
    {
        output.WriteLine($"Environment: {RuntimeInformation.FrameworkDescription}; {RuntimeInformation.OSDescription}; "+
            $"arch={RuntimeInformation.ProcessArchitecture}; CPUs={Environment.ProcessorCount}; "+
            $"stopwatchHighResolution={Stopwatch.IsHighResolution}");
        var text=B2TestSupport.EnglishText();
        var rules=B74TestSupport.OfficialRules();
        var effectRanges=TastingEffectRanges.FromCatalog(B2TestSupport.LoadOfficial().Catalog);
        var productionUse=BaseEvaluationContent.ProductionUseId;
        var productionName=text.Text("evaluation.use.production");
        var watch=new Stopwatch();
        foreach(int size in new[]{100,1000,10000})
        {
            var service=new EvaluationService(()=>rules,cacheCapacity:512);
            var subjects=new EvaluationSubject[size];
            var phenotypes=new EvaluationPhenotypeInput[size];
            for(int i=0;i<size;i++)
            {
                subjects[i]=EvaluationSubjectFactory.RawMaterial(B74TestSupport.ParsnipSpecies,
                    "(O)"+(1000+i).ToString(System.Globalization.CultureInfo.InvariantCulture),null);
                phenotypes[i]=B74TestSupport.Pheno(
                    (B74TestSupport.Yield,0.1m+(i%50)*0.01m),
                    (B74TestSupport.Processing,0.1m+(i%40)*0.01m),
                    (B74TestSupport.Market,1.0m+(i%30)*0.01m),
                    (B74TestSupport.Stability,0.2m+(i%70)*0.01m),
                    (B74TestSupport.Sweetness,0.1m+(i%80)*0.01m),
                    (B74TestSupport.Aroma,0.1m+(i%60)*0.01m));
            }
            long allocBefore=GC.GetAllocatedBytesForCurrentThread();
            long missesBefore=service.Cache.Misses;
            watch.Restart();
            for(int i=0;i<size;i++)
                UseEvaluationPresenter.EvaluateAll(service,rules,subjects[i],phenotypes[i],
                    EvaluationAuthority.HostAuthoritative,1,"save-perf",true,null,ResearchDifficulty.Normal,text,
                    effectRanges);
            watch.Stop();
            long alloc=GC.GetAllocatedBytesForCurrentThread()-allocBefore;
            long misses=service.Cache.Misses-missesBefore;
            output.WriteLine($"size={size} EvaluateAll cold: {watch.Elapsed.TotalMilliseconds:0.##} ms, "+
                $"alloc={alloc} B, misses={misses}, hits={service.Cache.Hits}, evictions={service.Cache.Evictions}, "+
                $"cacheCount={service.Cache.Count}");

            int hotCount=Math.Min(size,50);
            for(int i=0;i<hotCount;i++)
                UseEvaluationPresenter.EvaluateAll(service,rules,subjects[i],phenotypes[i],
                    EvaluationAuthority.HostAuthoritative,1,"save-perf",true,null,ResearchDifficulty.Normal,text,
                    effectRanges);
            long hotAllocBefore=GC.GetAllocatedBytesForCurrentThread();
            long hotMissBefore=service.Cache.Misses;
            long hotHitBefore=service.Cache.Hits;
            watch.Restart();
            for(int i=0;i<hotCount;i++)
                UseEvaluationPresenter.EvaluateAll(service,rules,subjects[i],phenotypes[i],
                    EvaluationAuthority.HostAuthoritative,1,"save-perf",true,null,ResearchDifficulty.Normal,text,
                    effectRanges);
            watch.Stop();
            long hotAlloc=GC.GetAllocatedBytesForCurrentThread()-hotAllocBefore;
            output.WriteLine($"size={size} EvaluateAll hot({hotCount}): {watch.Elapsed.TotalMilliseconds:0.##} ms, "+
                $"alloc={hotAlloc} B, missDelta={service.Cache.Misses-hotMissBefore}, "+
                $"hitDelta={service.Cache.Hits-hotHitBefore}, cacheCapacity={service.Cache.Capacity}");

            // Precomputed evaluation summaries: filter/sort never invokes the evaluation service again.
            var views=new GeneBankRecordView[size];
            for(int i=0;i<size;i++)views[i]=BankView(i,productionUse,productionName);
            int providerCalls=0;
            var source=new GeneBankViewSource(HostGeneBankReadStatus.Available,null,1,1,views,
                Array.Empty<GeneBankInventoryItem>(),true,false,null);
            var vm=new GeneBankViewModel(()=>source,new NoOpOperations(),new GeneBankFavoritesState(),"perf-player",null,
                text,ruleSetProvider:()=>{providerCalls++;return rules;});
            long buildAllocBefore=GC.GetAllocatedBytesForCurrentThread();
            watch.Restart();
            vm.Refresh();
            watch.Stop();
            double refreshMs=watch.Elapsed.TotalMilliseconds;
            long buildAlloc=GC.GetAllocatedBytesForCurrentThread()-buildAllocBefore;
            long providerAfterRefresh=providerCalls;
            var useOption=vm.UseFilters.Single(option=>option.UseId==productionUse);
            long filterAllocBefore=GC.GetAllocatedBytesForCurrentThread();
            watch.Restart();
            vm.SelectUse(useOption);
            watch.Stop();
            double selectUseMs=watch.Elapsed.TotalMilliseconds;
            long filterAlloc=GC.GetAllocatedBytesForCurrentThread()-filterAllocBefore;
            int totalAfterUse=vm.TotalEntries;
            var gradeOption=vm.MinGradeFilters.Single(option=>option.Grade==EvaluationGrade.Good);
            watch.Restart();
            vm.SelectMinGrade(gradeOption);
            watch.Stop();
            double minGradeMs=watch.Elapsed.TotalMilliseconds;
            int filteredCount=vm.TotalEntries;
            var desc=vm.UseSortOptions.Single(option=>option.Direction==UseEvaluationSortDirection.Descending);
            long sortAllocBefore=GC.GetAllocatedBytesForCurrentThread();
            watch.Restart();
            vm.SelectUseSort(desc);
            watch.Stop();
            double sortMs=watch.Elapsed.TotalMilliseconds;
            long sortAlloc=GC.GetAllocatedBytesForCurrentThread()-sortAllocBefore;
            var page=vm.Entries.ToArray();
            bool descendingOrder=page.Zip(page.Skip(1),(left,right)=>
                left.View.UseEvaluations[productionUse].Grade!.Value>=
                right.View.UseEvaluations[productionUse].Grade!.Value).All(ok=>ok);
            output.WriteLine($"size={size} GeneBank VM: refresh={refreshMs:0.###} ms/{buildAlloc} B, "+
                $"selectUse={selectUseMs:0.###} ms/{filterAlloc} B (use-filtered total={totalAfterUse}), "+
                $"minGrade={minGradeMs:0.###} ms (filtered={filteredCount}), "+
                $"sortDesc={sortMs:0.###} ms/{sortAlloc} B, pageOrderValid={descendingOrder}, "+
                $"providerCallsDuringFilterSort={(providerCalls-providerAfterRefresh)}");
            Assert.Equal(size,totalAfterUse);
            Assert.True(providerCalls==providerAfterRefresh);
            Assert.True(descendingOrder);
            Assert.True(filteredCount<=totalAfterUse);
        }

        // Rule update invalidation: fingerprint change clears cache and recomputes once.
        var currentRules=rules;
        var invalidationService=new EvaluationService(()=>currentRules);
        var subject=EvaluationSubjectFactory.RawMaterial(B74TestSupport.ParsnipSpecies,"(O)1",null);
        var phenotype=B74TestSupport.Pheno((B74TestSupport.Yield,0.4m),(B74TestSupport.Stability,0.5m));
        UseEvaluationPresenter.EvaluateAll(invalidationService,currentRules,subject,phenotype,
            EvaluationAuthority.HostAuthoritative,1,"save-perf",true,null,ResearchDifficulty.Normal,text,effectRanges);
        int entriesBefore=invalidationService.Cache.Count;
        long missesBeforeReload=invalidationService.Cache.Misses;
        currentRules=B74TestSupport.BuildRules(extraPacks:("Demo.Perf",B73TestSupport.ThirdPartyPack("Demo.Perf",
            new[]
            {
                B74TestSupport.Rule("Demo.Perf.rule.cache","Demo.Perf.use.cache",EvaluationRuleLayer.BaseDefault,
                    B74TestSupport.Criterion(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Optional,
                        B74TestSupport.Positive(0m,0.5m)))
            })));
        UseEvaluationPresenter.EvaluateAll(invalidationService,currentRules,subject,phenotype,
            EvaluationAuthority.HostAuthoritative,1,"save-perf",true,null,ResearchDifficulty.Normal,text,effectRanges);
        long reloadMisses=invalidationService.Cache.Misses-missesBeforeReload;
        int useCount=currentRules.UseIds.Count;
        Assert.Equal(useCount,reloadMisses);
        Assert.True(entriesBefore<=512);
        invalidationService.NotifyRulesChanged();
        Assert.Equal(0,invalidationService.Cache.Count);
        output.WriteLine($"ruleReload: usesBefore=6 usesAfter={useCount}, reloadMisses={reloadMisses}, "+
            $"cacheEntries={invalidationService.Cache.Count} after NotifyRulesChanged");

        // Bounded candidate prediction: 1000 candidates are capped to 64 evaluations regardless of input size.
        var env=new B4PredictionEnv();
        var present=env.Record(("A",new[]{"A","A"}),("B",new[]{"B","B"}));
        var absent=env.Record(("A",new[]{"a","a"}),("B",new[]{"B","B"}));
        var predictionRules=B74TestSupport.BuildRules(
            new HashSet<string>(BaseEvaluationContent.OfficialKnownEffectIds(),StringComparer.Ordinal)
            {
                B4PredictionEnv.EffectA,B4PredictionEnv.EffectB
            },
            mutateOfficial:pack=>
            {
                pack.Rules=new List<EvaluationRuleConfig>
                {
                    B74TestSupport.Rule(BaseOfficialContent.OwnerId+".rule.perf",
                        BaseOfficialContent.OwnerId+".use.perf",EvaluationRuleLayer.BaseDefault,
                        B74TestSupport.Criterion(B4PredictionEnv.EffectA,1m,EvaluationMissingPolicy.Required,
                            B74TestSupport.Positive(0m,1m)))
                };
            });
        var predictionService=new EvaluationService(()=>predictionRules,cacheCapacity:512);
        var candidates=new List<BreedingPredictionCandidate>();
        for(int i=0;i<1000;i++)
            candidates.Add(new BreedingPredictionCandidate(i%2==0?present:absent,0.001,$"sig-{i:0000}"));
        long predictedAllocBefore=GC.GetAllocatedBytesForCurrentThread();
        long predictedMissBefore=predictionService.Cache.Misses;
        watch.Restart();
        var uses=BreedingUseEvaluation.Build(predictionService,predictionRules,env.Core.Query,candidates,
            B4PredictionEnv.SpeciesId,null,null,EvaluationAuthority.LocalAuthoritative,"save-perf",1,
            ResearchDifficulty.Normal,env.Text,false);
        watch.Stop();
        long predictedAlloc=GC.GetAllocatedBytesForCurrentThread()-predictedAllocBefore;
        long predictedMisses=predictionService.Cache.Misses-predictedMissBefore;
        var bounded=uses.Single(item=>item.UseId==BaseOfficialContent.OwnerId+".use.perf");
        Assert.Equal(BreedingUseEvaluation.MaximumCandidateEvaluations,bounded.CandidateCount);
        Assert.True(bounded.IsTruncated);
        Assert.Equal(0.064,bounded.Distribution.Sum(mass=>mass.ProbabilityMass),6);
        Assert.Equal(0.936,bounded.UnknownMass,6);
        Assert.True(predictedMisses<=BreedingUseEvaluation.MaximumCandidateEvaluations*
            predictionRules.UseIds.Count);
        output.WriteLine($"boundedPrediction: inputCandidates=1000 evaluatedCandidates={bounded.CandidateCount}, "+
            $"useCount={predictionRules.UseIds.Count}, evaluationMisses={predictedMisses}, "+
            $"time={watch.Elapsed.TotalMilliseconds:0.##} ms, alloc={predictedAlloc} B, "+
            $"unknownMass={bounded.UnknownMass:0.###}");
    }

    private sealed class NoOpOperations : IGeneBankOperations
    {
        public HostGeneBankOperationResult Submit(HostGeneBankRequest request)=>
            new(HostOperationStatus.Rejected,"host.bank.unavailable");
    }
}
