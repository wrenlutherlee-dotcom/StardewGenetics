using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using StardewGenetics.Host;
using Xunit.Abstractions;

namespace StardewGenetics.Base.Tests;

public sealed class B74R1PerformanceTests
{
    private readonly ITestOutputHelper output;
    public B74R1PerformanceTests(ITestOutputHelper output)=>this.output=output;

    private static GeneBankRecordView RuntimeBankView(int index)
    {
        var phenotype=B74TestSupport.Pheno(
            (B74TestSupport.Yield,0.1m+(index%50)*0.01m),
            (B74TestSupport.Processing,0.1m+(index%40)*0.01m),
            (B74TestSupport.Market,1.0m+(index%30)*0.01m),
            (B74TestSupport.Stability,0.2m+(index%70)*0.01m),
            (B74TestSupport.Sweetness,0.1m+(index%80)*0.01m),
            (B74TestSupport.Aroma,0.1m+(index%60)*0.01m));
        string name="Material "+index.ToString("D6",CultureInfo.InvariantCulture);
        return new GeneBankRecordView
        {
            RecordId="rec-"+index.ToString("D6",CultureInfo.InvariantCulture),
            MaterialId="mat-"+index.ToString("D6",CultureInfo.InvariantCulture),
            ItemName=name,
            Quantity=1,
            Quality=index%3,
            QualityLabel="Normal",
            Protected=false,
            SpeciesId=B74TestSupport.ParsnipSpecies,
            SpeciesName="Parsnip",
            RoleLabel="Seed",
            Knowledge=KnowledgeLevel.Observed,
            KnowledgeLabel="Observed",
            VisiblePloidy=2,
            VisiblePloidyText="2n",
            PhenotypeSignature="sig-"+index.ToString(CultureInfo.InvariantCulture),
            SearchText=name,
            EvaluationItemId="(O)"+(1000+index).ToString(CultureInfo.InvariantCulture),
            EvaluationCategory=index%2==0?"fruit":"vegetable",
            EvaluationPhenotype=phenotype,
            Detail=new MaterialDetailViewModel("Material Details",name,"Observed",string.Empty,
                Array.Empty<PresentationSection>(),"help")
        };
    }

    private sealed class NoOpBankOperations : IGeneBankOperations
    {
        public HostGeneBankOperationResult Submit(HostGeneBankRequest request)=>
            new(HostOperationStatus.Rejected,"host.bank.unavailable");
    }

    private static EvaluationRuleSet AlternativeRules()=>B74TestSupport.BuildRules(mutateOfficial:pack=>
    {
        pack.Rules??=new List<EvaluationRuleConfig>();
        foreach(var rule in pack.Rules)
            rule.Criteria=new List<EvaluationCriterionConfig>
            {
                B74TestSupport.Criterion(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Optional,
                    B74TestSupport.Positive(0m,1m))
            };
    });

    [Fact]
    public void OnDemandEvaluationPerformanceAndCacheBoundariesAreMeasuredAndBounded()
    {
        output.WriteLine($"Environment: {RuntimeInformation.FrameworkDescription}; {RuntimeInformation.OSDescription}; "+
            $"arch={RuntimeInformation.ProcessArchitecture}; CPUs={Environment.ProcessorCount}");
        var text=B2TestSupport.EnglishText();
        var rules=B74TestSupport.OfficialRules();
        var alternative=AlternativeRules();
        var useCount=rules.UseIds.Count;
        var production=BaseEvaluationContent.ProductionUseId;
        var processing=BaseEvaluationContent.ProcessingUseId;
        var watch=new Stopwatch();
        foreach(int size in new[]{100,1000,10000})
        {
            var views=new GeneBankRecordView[size];
            for(int i=0;i<size;i++)views[i]=RuntimeBankView(i);
            var source=new GeneBankViewSource(HostGeneBankReadStatus.Available,null,1,1,views,
                Array.Empty<GeneBankInventoryItem>(),true,false,null)
            {
                Difficulty=ResearchDifficulty.Normal
            };
            var currentRules=rules;
            string scope="save-perf-a";
            var service=new EvaluationService(()=>currentRules,cacheCapacity:512);

            long allocBefore=GC.GetAllocatedBytesForCurrentThread();
            long missesBefore=service.Cache.Misses;
            long hitsBefore=service.Cache.Hits;
            watch.Restart();
            var vm=new GeneBankViewModel(()=>source,new NoOpBankOperations(),new GeneBankFavoritesState(),
                "perf-player",null,text,ruleSetProvider:()=>currentRules,evaluationService:service,
                evaluationAuthority:EvaluationAuthority.HostAuthoritative,saveScopeProvider:()=>scope,
                effectRangesProvider:()=>TastingEffectRanges.FromCatalog(B2TestSupport.LoadOfficial().Catalog));
            vm.SelectSort(vm.SortModes.Single(option=>option.Mode==GeneBankSortMode.Quality));
            vm.SearchText="Material 000010";
            vm.SearchText=string.Empty;
            vm.SelectView(vm.Views.Single(option=>option.Mode==GeneBankViewMode.All));
            vm.NextPage();
            vm.PreviousPage();
            watch.Stop();
            long browseAlloc=GC.GetAllocatedBytesForCurrentThread()-allocBefore;
            long browseMisses=service.Cache.Misses-missesBefore;
            long browseHits=service.Cache.Hits-hitsBefore;
            Assert.Equal(0,browseMisses+browseHits);
            output.WriteLine($"size={size} ordinaryBrowse: {watch.Elapsed.TotalMilliseconds:0.###} ms, "+
                $"alloc={browseAlloc} B, evaluationCalls=0, missesDelta={browseMisses}, hitsDelta={browseHits}");

            // First enable use filter: only selected use evaluated for all evaluable materials.
            var useOption=vm.UseFilters.Single(option=>option.UseId==production);
            allocBefore=GC.GetAllocatedBytesForCurrentThread();
            missesBefore=service.Cache.Misses;
            hitsBefore=service.Cache.Hits;
            watch.Restart();
            vm.SelectUse(useOption);
            watch.Stop();
            long firstUseAlloc=GC.GetAllocatedBytesForCurrentThread()-allocBefore;
            long firstUseMisses=service.Cache.Misses-missesBefore;
            long firstUseHits=service.Cache.Hits-hitsBefore;
            Assert.Equal(size,firstUseMisses);
            Assert.Equal(0,firstUseHits);
            Assert.Equal(size,vm.TotalEntries);
            output.WriteLine($"size={size} firstUse({production}): {watch.Elapsed.TotalMilliseconds:0.###} ms, "+
                $"alloc={firstUseAlloc} B, calls={firstUseMisses+firstUseHits}, misses={firstUseMisses}, "+
                $"hits={firstUseHits}, evictions={service.Cache.Evictions}, usesEvaluated=1/{useCount}");

            // Repeat filters/sort/search/page on same selected use: no further evaluation calls.
            allocBefore=GC.GetAllocatedBytesForCurrentThread();
            missesBefore=service.Cache.Misses;
            hitsBefore=service.Cache.Hits;
            watch.Restart();
            vm.SelectMinGrade(vm.MinGradeFilters.Single(option=>option.Grade==EvaluationGrade.Good));
            vm.SelectUseSort(vm.UseSortOptions.Single(option=>option.Direction==UseEvaluationSortDirection.Descending));
            vm.SearchText="Material 0001";
            vm.SearchText=string.Empty;
            vm.SelectMinGrade(vm.MinGradeFilters.Single(option=>option.Grade==null));
            vm.SelectUseSort(vm.UseSortOptions.Single(option=>option.Direction==UseEvaluationSortDirection.Ascending));
            vm.NextPage();
            vm.PreviousPage();
            watch.Stop();
            long repeatAlloc=GC.GetAllocatedBytesForCurrentThread()-allocBefore;
            long repeatMisses=service.Cache.Misses-missesBefore;
            long repeatHits=service.Cache.Hits-hitsBefore;
            Assert.Equal(0,repeatMisses+repeatHits);
            output.WriteLine($"size={size} repeatFilterSort: {watch.Elapsed.TotalMilliseconds:0.###} ms, "+
                $"alloc={repeatAlloc} B, evaluationCalls=0, missesDelta={repeatMisses}, hitsDelta={repeatHits}");

            // Switch use: only the new use evaluated.
            var processingOption=vm.UseFilters.Single(option=>option.UseId==processing);
            allocBefore=GC.GetAllocatedBytesForCurrentThread();
            missesBefore=service.Cache.Misses;
            hitsBefore=service.Cache.Hits;
            watch.Restart();
            vm.SelectUse(processingOption);
            watch.Stop();
            long switchAlloc=GC.GetAllocatedBytesForCurrentThread()-allocBefore;
            long switchMisses=service.Cache.Misses-missesBefore;
            long switchHits=service.Cache.Hits-hitsBefore;
            Assert.Equal(size,switchMisses);
            Assert.Equal(0,switchHits);
            output.WriteLine($"size={size} switchUse({processing}): {watch.Elapsed.TotalMilliseconds:0.###} ms, "+
                $"alloc={switchAlloc} B, calls={switchMisses+switchHits}, misses={switchMisses}, "+
                $"hits={switchHits}, evictions={service.Cache.Evictions}");

            // Material detail on demand: only selected record's all uses evaluated.
            var selected=vm.Entries.First();
            vm.SelectRecord(selected);
            allocBefore=GC.GetAllocatedBytesForCurrentThread();
            missesBefore=service.Cache.Misses;
            hitsBefore=service.Cache.Hits;
            watch.Restart();
            var sections=vm.SelectedSections;
            watch.Stop();
            long detailAlloc=GC.GetAllocatedBytesForCurrentThread()-allocBefore;
            long detailCalls=(service.Cache.Misses-missesBefore)+(service.Cache.Hits-hitsBefore);
            Assert.Contains(sections,section=>section.Header==text.Text("material.section.evaluation"));
            Assert.InRange(detailCalls,1,useCount);
            output.WriteLine($"size={size} detailOnDemand(selected): {watch.Elapsed.TotalMilliseconds:0.###} ms, "+
                $"alloc={detailAlloc} B, calls={detailCalls}, uses={useCount} (single record only)");

            // Rule fingerprint change clears cache and recomputes selected use only.
            currentRules=alternative;
            missesBefore=service.Cache.Misses;
            hitsBefore=service.Cache.Hits;
            watch.Restart();
            vm.Refresh();
            watch.Stop();
            long reloadMisses=service.Cache.Misses-missesBefore;
            long reloadHits=service.Cache.Hits-hitsBefore;
            Assert.Equal(size,reloadMisses);
            Assert.Equal(0,reloadHits);
            output.WriteLine($"size={size} ruleReload: {watch.Elapsed.TotalMilliseconds:0.###} ms, "+
                $"misses={reloadMisses}, hits={reloadHits}, usesEvaluated=1/{useCount}");

            // Difficulty switch: projection must be re-created for selected use; Hardcore hides grades.
            source=source with {Difficulty=ResearchDifficulty.Hardcore};
            missesBefore=service.Cache.Misses;
            hitsBefore=service.Cache.Hits;
            watch.Restart();
            vm.Refresh();
            vm.SelectMinGrade(vm.MinGradeFilters.Single(option=>option.Grade==EvaluationGrade.Good));
            int hardcoreVisible=vm.TotalEntries;
            vm.SelectMinGrade(vm.MinGradeFilters.Single(option=>option.Grade==null));
            watch.Stop();
            long difficultyMisses=service.Cache.Misses-missesBefore;
            long difficultyHits=service.Cache.Hits-hitsBefore;
            Assert.Equal(0,hardcoreVisible);
            Assert.Equal(size,vm.TotalEntries);
            output.WriteLine($"size={size} difficultySwitch(hardcore): {watch.Elapsed.TotalMilliseconds:0.###} ms, "+
                $"misses={difficultyMisses}, hits={difficultyHits}, visibleGrades=0");

            // Save scope switch clears cache and isolates evaluation context.
            source=source with {Difficulty=ResearchDifficulty.Normal};
            scope="save-perf-b";
            missesBefore=service.Cache.Misses;
            hitsBefore=service.Cache.Hits;
            watch.Restart();
            vm.Refresh();
            watch.Stop();
            long scopeMisses=service.Cache.Misses-missesBefore;
            long scopeHits=service.Cache.Hits-hitsBefore;
            Assert.Equal(size,scopeMisses);
            Assert.Equal(0,scopeHits);
            output.WriteLine($"size={size} saveScopeSwitch: {watch.Elapsed.TotalMilliseconds:0.###} ms, "+
                $"misses={scopeMisses}, hits={scopeHits}, usesEvaluated=1/{useCount}");
        }
    }
}
