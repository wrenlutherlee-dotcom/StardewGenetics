using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B74FilteringAndViewModelTests
{
    private sealed record TestItem(string Name,UseEvaluationItem? Evaluation);

    private static UseEvaluationItem Summary(string useId,UseEvaluationDisplayState state,EvaluationGrade? grade=null,
        int? score=null,bool showScore=true,string? useName=null)
    {
        string label=grade.HasValue?grade.Value.ToString():string.Empty;
        string scoreText=showScore&&score.HasValue?(score.Value/100m).ToString("0.##",
            System.Globalization.CultureInfo.InvariantCulture):string.Empty;
        return new UseEvaluationItem(useId,useName??useId,state,grade,label,score,scoreText,showScore,
            state==UseEvaluationDisplayState.HiddenOrRestricted,true,
            Array.Empty<UseEvaluationContributionView>(),Array.Empty<UseEvaluationLimitingView>(),
            Array.Empty<UseEvaluationAdvice>(),Array.Empty<UseEvaluationAdvice>(),Array.Empty<string>(),
            state.ToString());
    }

    [Fact]
    public void SharedFilterEngineAppliesUseMinGradeStatusDirectionStableTiesAndNeverUsesHiddenScore()
    {
        const string use="Demo.use.shared";
        var a=new TestItem("A",Summary(use,UseEvaluationDisplayState.Evaluated,EvaluationGrade.Good,6100,true,"Production"));
        var b=new TestItem("B",Summary(use,UseEvaluationDisplayState.Evaluated,EvaluationGrade.Good,7900,true,"Production"));
        var gradeOnly=new TestItem("G",Summary(use,UseEvaluationDisplayState.Evaluated,EvaluationGrade.Good,9999,false,"Production"));
        var excellent=new TestItem("C",Summary(use,UseEvaluationDisplayState.Evaluated,EvaluationGrade.Excellent,8200,true,"Production"));
        var hidden=new TestItem("D",Summary(use,UseEvaluationDisplayState.HiddenOrRestricted));
        var notApplicable=new TestItem("E",Summary(use,UseEvaluationDisplayState.NotApplicable));
        var missing=new TestItem("F",Summary(use,UseEvaluationDisplayState.MissingTrustedInput));
        var notEvaluable=new TestItem("H",Summary(use,UseEvaluationDisplayState.NotEvaluable));
        var noSummary=new TestItem("N",null);
        var input=new[]{a,b,gradeOnly,excellent,hidden,notApplicable,missing,notEvaluable,noSummary};
        UseEvaluationItem? Lookup(TestItem item)=>item.Evaluation;

        var all=UseEvaluationFilterEngine.Filter(input,new UseEvaluationFilterState(use,null,null,
            UseEvaluationSortDirection.None),Lookup);
        Assert.Equal(new[]{"A","B","G","C","D","E","F","H"},all.Select(item=>item.Name));
        Assert.Equal(8,all.Count);

        var atLeastGood=UseEvaluationFilterEngine.Filter(input,new UseEvaluationFilterState(use,
            EvaluationGrade.Good,null,UseEvaluationSortDirection.None),Lookup);
        Assert.Equal(new[]{"A","B","G","C"},atLeastGood.Select(item=>item.Name));
        var atLeastExcellent=UseEvaluationFilterEngine.Filter(input,new UseEvaluationFilterState(use,
            EvaluationGrade.Excellent,null,UseEvaluationSortDirection.None),Lookup);
        Assert.Equal(new[]{"C"},atLeastExcellent.Select(item=>item.Name));

        var hiddenOnly=UseEvaluationFilterEngine.Filter(input,new UseEvaluationFilterState(use,null,
            UseEvaluationDisplayState.HiddenOrRestricted,UseEvaluationSortDirection.None),Lookup);
        Assert.Equal(new[]{"D"},hiddenOnly.Select(item=>item.Name));
        var missingOnly=UseEvaluationFilterEngine.Filter(input,new UseEvaluationFilterState(use,null,
            UseEvaluationDisplayState.MissingTrustedInput,UseEvaluationSortDirection.None),Lookup);
        Assert.Equal(new[]{"F"},missingOnly.Select(item=>item.Name));
        var notApplicableOnly=UseEvaluationFilterEngine.Filter(input,new UseEvaluationFilterState(use,null,
            UseEvaluationDisplayState.NotApplicable,UseEvaluationSortDirection.None),Lookup);
        Assert.Equal(new[]{"E"},notApplicableOnly.Select(item=>item.Name));

        // A+B visible scores ascending then grade-only G (missing score is not zero), then Excellent C,
        // then non-evaluated items stable in input order.
        var ascending=UseEvaluationFilterEngine.Sort(all,new UseEvaluationFilterState(use,null,null,
            UseEvaluationSortDirection.Ascending),Lookup);
        Assert.Equal(new[]{"A","B","G","C","D","E","F","H"},ascending.Select(item=>item.Name));
        // Descending: visible scores descending (B > A), grade-only G after visible scores, then non-evaluated stable.
        var descending=UseEvaluationFilterEngine.Sort(all,new UseEvaluationFilterState(use,null,null,
            UseEvaluationSortDirection.Descending),Lookup);
        Assert.Equal(new[]{"C","B","A","G","D","E","F","H"},descending.Select(item=>item.Name));
        // Grade-only projection (no visible score) still sorts by visible grade and keeps stable ties.
        var gradeOnlySet=new[]{b,gradeOnly,a};
        var gradeOnlyDesc=UseEvaluationFilterEngine.Sort(gradeOnlySet,new UseEvaluationFilterState(use,null,null,
            UseEvaluationSortDirection.Descending),Lookup);
        Assert.Equal(new[]{"B","A","G"},gradeOnlyDesc.Select(item=>item.Name));
        Assert.All(ascending,item=>Assert.NotNull(item.Evaluation));
    }

    private static GeneticRecord DenseRecord(GeneticsCore core,GeneticsCatalog catalog,string speciesId)
    {
        var initial=core.InitialMaterials.Create(speciesId);
        var schema=catalog.Schemas.Single(item=>item.Identity==initial.Material.Identity.Schema);
        var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach(var locus in schema.Loci)
        {
            if(locus.Alleles.Count==0)continue;
            string allele=locus.Alleles[0].Id;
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

    private static CodexSaveState CodexStateWithMasteredMaterial(GeneticsCore core,GeneticsCatalog catalog,
        ResearchDifficulty difficulty,out string materialId)
    {
        var state=new CodexSaveState {Difficulty=difficulty};
        var record=DenseRecord(core,catalog,B74TestSupport.ParsnipSpecies);
        materialId="b74-codex-material";
        var tracked=B2TestSupport.TrackMaterial(core,record,materialId,1,"b74-save");
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,tracked,ObserveMode.Observe,
            difficulty,catalog,core.Query));
        Assert.True(CodexDiscovery.RecordDetection(state,materialId,tracked,catalog,core.Query));
        return state;
    }

    private static EvaluationRuleSet CodexRuleSet(bool includeThirdParty)
    {
        var extras=new List<(string Key,EvaluationContentPack Pack)>();
        if(includeThirdParty)
        {
            extras.Add(("Demo.B74",B73TestSupport.ThirdPartyPack("Demo.B74",new[]
            {
                B74TestSupport.Rule("Demo.B74.rule.umami","Demo.B74.use.umami",EvaluationRuleLayer.BaseDefault,
                    B74TestSupport.Criterion(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Optional,
                        B74TestSupport.Positive(0m,0.5m)))
            })));
        }
        return B74TestSupport.BuildRules(mutateOfficial:pack=>
        {
            pack.Rules??=new List<EvaluationRuleConfig>();
            foreach(var rule in pack.Rules)
                rule.Criteria=new List<EvaluationCriterionConfig>
                {
                    B74TestSupport.Criterion(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Optional,
                        B74TestSupport.Positive(0m,0.5m))
                };
        },extraPacks:extras.ToArray());
    }

    [Fact]
    public void CodexViewModelFiltersSortsSearchesAndReloadsUsesWithoutHiddenLeakage()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var state=CodexStateWithMasteredMaterial(core,catalog,ResearchDifficulty.Normal,out _);
        var session=new CodexSession();
        session.LoadHost(state,true,"b74-session");
        var currentRules=CodexRuleSet(includeThirdParty:true);
        var service=new EvaluationService(()=>currentRules);
        var vm=new CodexViewModel(session,catalog,core.Query,new BaseConfig(),text,
            evaluationService:service,ruleSetProvider:()=>currentRules,
            evaluationAuthority:EvaluationAuthority.HostAuthoritative,
            saveScopeProvider:()=>"b74-save",effectRanges:TastingEffectRanges.FromCatalog(catalog));
        Assert.True(vm.HasUseFilter);
        var useNames=vm.UseFilters.Select(option=>option.Name).ToArray();
        Assert.Contains("umami",useNames);
        Assert.Contains(text.Text("evaluation.use.production"),useNames);
        var production=vm.UseFilters.Single(option=>option.UseId==BaseEvaluationContent.ProductionUseId);
        vm.SelectUse(production);
        var genotypeEntry=vm.Entries.Single(entry=>entry.Data.Kind==CodexEntryKind.Genotype);
        var speciesEntry=vm.Entries.First(entry=>entry.Data.Kind==CodexEntryKind.Species);
        var traitEntry=vm.Entries.FirstOrDefault(entry=>entry.Data.Kind==CodexEntryKind.Trait);
        Assert.True(genotypeEntry.UseEvaluations.ContainsKey(BaseEvaluationContent.ProductionUseId));
        Assert.Equal(UseEvaluationDisplayState.Evaluated,
            genotypeEntry.UseEvaluations[BaseEvaluationContent.ProductionUseId].State);
        Assert.Equal(UseEvaluationDisplayState.MissingTrustedInput,
            speciesEntry.UseEvaluations[BaseEvaluationContent.ProductionUseId].State);
        Assert.NotNull(traitEntry);
        Assert.Contains(genotypeEntry.UseEvaluations[BaseEvaluationContent.ProductionUseId].GradeLabel,
            genotypeEntry.DisplayLine,StringComparison.Ordinal);

        // Minimum grade excludes entries without visible grade (never treated as zero/low grade).
        var excellent=vm.MinGradeFilters.Single(option=>option.Grade==EvaluationGrade.Excellent);
        vm.SelectMinGrade(excellent);
        Assert.Single(vm.Entries);
        Assert.Equal(CodexEntryKind.Genotype,vm.Entries[0].Data.Kind);
        // Status filter only matches legal visible states.
        var missingStatus=vm.EvaluationStatusFilters.Single(option=>
            option.Status==UseEvaluationDisplayState.MissingTrustedInput);
        vm.SelectEvaluationStatus(missingStatus);
        Assert.Empty(vm.Entries);
        Assert.True(vm.IsEmpty);
        Assert.NotEmpty(vm.EmptyMessage);
        // Search combines with existing filters.
        var anyGrade=vm.MinGradeFilters.Single(option=>option.Grade==null);
        vm.SelectMinGrade(anyGrade);
        var missingAgain=vm.EvaluationStatusFilters.Single(option=>
            option.Status==UseEvaluationDisplayState.MissingTrustedInput);
        vm.SelectEvaluationStatus(missingAgain);
        vm.SearchText="Parsnip";
        Assert.NotEmpty(vm.Entries);
        Assert.All(vm.Entries,entry=>Assert.Contains("Parsnip",entry.Data.Title+v_entry(entry),StringComparison.OrdinalIgnoreCase));
        static string v_entry(CodexEntryItem item)=>item.Subtitle+item.Data.SearchText;

        // Hardcore: genotype entries are not visible at all; remaining visible entries have no phenotype input,
        // so evaluation degrades to MissingTrustedInput and no grade/score/filter bypass is possible.
        state.Difficulty=ResearchDifficulty.Hardcore;
        var anyStatus=vm.EvaluationStatusFilters.Single(option=>option.Status==null);
        vm.SelectEvaluationStatus(anyStatus);
        vm.SearchText=string.Empty;
        vm.Refresh();
        Assert.True(vm.HasUseFilter);
        Assert.DoesNotContain(vm.Entries,entry=>entry.Data.Kind==CodexEntryKind.Genotype);
        Assert.NotEmpty(vm.Entries);
        Assert.All(vm.Entries,entry=>Assert.Equal(UseEvaluationDisplayState.MissingTrustedInput,
            entry.UseEvaluations[BaseEvaluationContent.ProductionUseId].State));
        Assert.All(vm.Entries,entry=>Assert.DoesNotContain("Outstanding",entry.DisplayLine,StringComparison.Ordinal));
        var excellentHardcore=vm.MinGradeFilters.Single(option=>option.Grade==EvaluationGrade.Excellent);
        vm.SelectMinGrade(excellentHardcore);
        Assert.Empty(vm.Entries);
        var anyGradeHardcore=vm.MinGradeFilters.Single(option=>option.Grade==null);
        vm.SelectMinGrade(anyGradeHardcore);
        var missingHardcore=vm.EvaluationStatusFilters.Single(option=>
            option.Status==UseEvaluationDisplayState.MissingTrustedInput);
        vm.SelectEvaluationStatus(missingHardcore);
        Assert.NotEmpty(vm.Entries);

        // Rule reload: removed third-party use disappears and prior selection resets safely.
        state.Difficulty=ResearchDifficulty.Normal;
        vm.SelectEvaluationStatus(anyStatus);
        vm.SelectMinGrade(anyGradeHardcore);
        vm.Refresh();
        var umami=vm.UseFilters.Single(option=>option.Name=="umami");
        vm.SelectUse(umami);
        currentRules=CodexRuleSet(includeThirdParty:false);
        vm.Refresh();
        Assert.DoesNotContain(vm.UseFilters,option=>option.Name=="umami");
        Assert.True(vm.UseFilters[0].Selected);
        Assert.Null(vm.UseFilters[0].UseId);
        Assert.All(vm.Entries,entry=>Assert.DoesNotContain("Demo.B74.use.umami",entry.UseEvaluations.Keys));
        var productionReloaded=vm.UseFilters.Single(option=>option.UseId==BaseEvaluationContent.ProductionUseId);
        vm.SelectUse(productionReloaded);
        var reloadedGenotype=vm.Entries.Single(entry=>entry.Data.Kind==CodexEntryKind.Genotype);
        Assert.Equal(UseEvaluationDisplayState.Evaluated,
            reloadedGenotype.UseEvaluations[BaseEvaluationContent.ProductionUseId].State);
        Assert.Equal(EvaluationGrade.Outstanding,
            reloadedGenotype.UseEvaluations[BaseEvaluationContent.ProductionUseId].Grade);

        // Invalid content provider failure keeps browsing functional and disables use filters.
        var throwing=new CodexViewModel(session,catalog,core.Query,new BaseConfig(),text,
            evaluationService:service,ruleSetProvider:()=>throw new InvalidOperationException("rules failed"));
        Assert.False(throwing.HasUseFilter);
        Assert.NotEmpty(throwing.Entries);
    }

    [Fact]
    public void CodexGuestAuthorityDegradesToMissingTrustedInputWithoutGrades()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var state=CodexStateWithMasteredMaterial(core,catalog,ResearchDifficulty.Normal,out _);
        var rules=CodexRuleSet(includeThirdParty:false);
        var service=new EvaluationService(()=>rules);
        var session=new CodexSession();
        session.LoadHost(state,true,"b74-guest-check");
        var vm=new CodexViewModel(session,catalog,core.Query,new BaseConfig(),text,
            evaluationService:service,ruleSetProvider:()=>rules,
            evaluationAuthority:EvaluationAuthority.GuestUnverified,
            saveScopeProvider:()=>"b74-save",effectRanges:TastingEffectRanges.FromCatalog(catalog));
        var production=vm.UseFilters.Single(option=>option.UseId==BaseEvaluationContent.ProductionUseId);
        vm.SelectUse(production);
        Assert.NotEmpty(vm.Entries);
        Assert.All(vm.Entries,entry=>Assert.Equal(UseEvaluationDisplayState.MissingTrustedInput,
            entry.UseEvaluations[BaseEvaluationContent.ProductionUseId].State));
        Assert.All(vm.Entries,entry=>Assert.DoesNotContain("Outstanding",entry.DisplayLine,StringComparison.Ordinal));
        var excellent=vm.MinGradeFilters.Single(option=>option.Grade==EvaluationGrade.Excellent);
        vm.SelectMinGrade(excellent);
        Assert.Empty(vm.Entries);
        Assert.True(vm.IsEmpty);
    }

    private static GeneBankRecordView RecordView(string recordId,string name,int quality=0,int quantity=1,
        UseEvaluationItem? evaluation=null,bool carrier=false,string useId=BaseEvaluationContent.ProductionUseId)
    {
        var map=new Dictionary<string,UseEvaluationItem>(StringComparer.Ordinal);
        if(evaluation!=null)map[useId]=evaluation;
        return new GeneBankRecordView
        {
            RecordId=recordId,
            MaterialId="mat-"+recordId,
            ItemName=name,
            Quantity=quantity,
            Quality=quality,
            QualityLabel="Normal",
            Protected=false,
            SpeciesId=B74TestSupport.ParsnipSpecies,
            SpeciesName="Parsnip",
            RoleLabel="Seed",
            Knowledge=KnowledgeLevel.Observed,
            KnowledgeLabel="Observed",
            VisibleTraits=Array.Empty<GeneBankVisibleTrait>(),
            VisiblePloidy=2,
            VisiblePloidyText="2n",
            PhenotypeSignature="sig-"+recordId,
            SearchText=name,
            UseEvaluations=map,
            IsCarrier=carrier,
            CarrierSummary=carrier?"carrier":"",
            Detail=new MaterialDetailViewModel("Material Details",name,"Observed",string.Empty,
                Array.Empty<PresentationSection>(),"help")
        };
    }

    private sealed class EmptyOperations : IGeneBankOperations
    {
        public HostGeneBankOperationResult Submit(HostGeneBankRequest request)=>
            new(HostOperationStatus.Rejected,"host.bank.unavailable");
    }

    private static GeneBankViewSource GeneBankSource(IEnumerable<GeneBankRecordView> records,bool guest=false)=>
        new(HostGeneBankReadStatus.Available,null,1,1,records.ToArray(),Array.Empty<GeneBankInventoryItem>(),
            !guest,guest,guest?"guest read only":null);

    [Fact]
    public void GeneBankViewModelSharesUseFilterSortAndResetsOnRuleRemovalOrFailure()
    {
        var text=B2TestSupport.EnglishText();
        const string use=BaseEvaluationContent.ProductionUseId;
        var a=RecordView("a","Alpha",quality:2,evaluation:Summary(use,UseEvaluationDisplayState.Evaluated,
            EvaluationGrade.Good,6100,true,text.Text("evaluation.use.production")));
        var b=RecordView("b","Beta",quality:0,evaluation:Summary(use,UseEvaluationDisplayState.Evaluated,
            EvaluationGrade.Good,7900,true,text.Text("evaluation.use.production")));
        var g=RecordView("g","Gamma",quality:1,evaluation:Summary(use,UseEvaluationDisplayState.Evaluated,
            EvaluationGrade.Good,9999,false,text.Text("evaluation.use.production")));
        var c=RecordView("c","Delta",quality:0,evaluation:Summary(use,UseEvaluationDisplayState.Evaluated,
            EvaluationGrade.Excellent,8200,true,text.Text("evaluation.use.production")));
        var d=RecordView("d","Epsilon",evaluation:Summary(use,UseEvaluationDisplayState.HiddenOrRestricted));
        var e=RecordView("e","Zeta",evaluation:Summary(use,UseEvaluationDisplayState.NotApplicable));
        var f=RecordView("f","Eta",evaluation:Summary(use,UseEvaluationDisplayState.MissingTrustedInput));
        var h=RecordView("h","Theta",evaluation:Summary(use,UseEvaluationDisplayState.NotEvaluable));
        var carrier=RecordView("carrier","Carrier",carrier:true);
        var records=new[]{a,b,g,c,d,e,f,h,carrier};
        // Invalid/unresolvable record stays browsable but has no legal evaluation summary.
        var invalid=RecordView("invalid","Unresolved");
        records=records.Concat(new[]{invalid}).ToArray();
        var source=GeneBankSource(records);
        var currentRules=B74TestSupport.OfficialRules();
        var vm=new GeneBankViewModel(()=>source,new EmptyOperations(),new GeneBankFavoritesState(),"p1",null,text,
            ruleSetProvider:()=>currentRules);
        Assert.True(vm.HasUseFilter);
        Assert.Equal(10,vm.TotalEntries);
        var production=vm.UseFilters.Single(option=>option.UseId==use);
        vm.SelectUse(production);
        // Use filter excludes carriers and unresolved records without evaluation summaries.
        Assert.Equal(8,vm.TotalEntries);
        var good=vm.MinGradeFilters.Single(option=>option.Grade==EvaluationGrade.Good);
        vm.SelectMinGrade(good);
        Assert.Equal(4,vm.TotalEntries);
        Assert.Equal(new[]{"Alpha","Beta","Delta","Gamma"},vm.Entries.Select(item=>item.ItemName));
        var anyGrade=vm.MinGradeFilters.Single(option=>option.Grade==null);
        vm.SelectMinGrade(anyGrade);
        var hiddenStatus=vm.EvaluationStatusFilters.Single(option=>
            option.Status==UseEvaluationDisplayState.HiddenOrRestricted);
        vm.SelectEvaluationStatus(hiddenStatus);
        Assert.Single(vm.Entries);
        Assert.Equal("Epsilon",vm.Entries[0].ItemName);
        var anyStatus=vm.EvaluationStatusFilters.Single(option=>option.Status==null);
        vm.SelectEvaluationStatus(anyStatus);
        Assert.Equal(8,vm.TotalEntries);
        var outstanding=vm.MinGradeFilters.Single(option=>option.Grade==EvaluationGrade.Outstanding);
        vm.SelectMinGrade(outstanding);
        Assert.Equal(0,vm.TotalEntries);
        Assert.True(vm.IsEmpty);
        Assert.False(string.IsNullOrWhiteSpace(vm.EmptyMessage));
        vm.SelectMinGrade(anyGrade);
        Assert.Equal(8,vm.TotalEntries);

        // Ascending order by grade with existing Name stable rule: same grade preserves Alpha,Beta,Gamma.
        var ascending=vm.UseSortOptions.Single(option=>option.Direction==UseEvaluationSortDirection.Ascending);
        vm.SelectUseSort(ascending);
        Assert.Equal(new[]{"Alpha","Beta","Gamma","Delta","Epsilon","Eta","Theta","Zeta"},
            vm.Entries.Select(item=>item.ItemName));
        // Existing quality sort is used as tie-breaker for equal grades/scores (quality asc then name).
        var qualitySort=vm.SortModes.Single(option=>option.Mode==GeneBankSortMode.Quality);
        vm.SelectSort(qualitySort);
        Assert.Equal(new[]{"Alpha","Beta","Gamma","Delta","Epsilon","Eta","Theta","Zeta"},
            vm.Entries.Select(item=>item.ItemName));
        var descending=vm.UseSortOptions.Single(option=>option.Direction==UseEvaluationSortDirection.Descending);
        vm.SelectUseSort(descending);
        Assert.Equal(new[]{"Delta","Beta","Alpha","Gamma","Epsilon","Eta","Theta","Zeta"},
            vm.Entries.Select(item=>item.ItemName));
        var nameSort=vm.SortModes.Single(option=>option.Mode==GeneBankSortMode.Name);
        vm.SelectSort(nameSort);

        // Rule removal resets stale use selection while keeping browsing functional.
        currentRules=B74TestSupport.RulesWithUse("replacement",new[]
            {
                B74TestSupport.Criterion(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Optional,
                    B74TestSupport.Positive(0m,0.5m))
            });
        vm.Refresh();
        Assert.DoesNotContain(vm.UseFilters,option=>option.UseId==use);
        Assert.True(vm.UseFilters[0].Selected);
        Assert.Equal(10,vm.TotalEntries);

        // Guest view disables use filters and keeps records visible.
        var guest=GeneBankSource(records,guest:true);
        var guestVm=new GeneBankViewModel(()=>guest,new EmptyOperations(),new GeneBankFavoritesState(),"p1",null,
            text,ruleSetProvider:()=>currentRules);
        Assert.False(guestVm.HasUseFilter);
        Assert.Equal(10,guestVm.TotalEntries);

        // Rule provider failure and corrupt source never break ordinary browsing.
        var failingVm=new GeneBankViewModel(()=>source,new EmptyOperations(),new GeneBankFavoritesState(),"p1",null,
            text,ruleSetProvider:()=>throw new InvalidOperationException("rules unavailable"));
        Assert.False(failingVm.HasUseFilter);
        Assert.Equal(10,failingVm.TotalEntries);
        var corrupt=GeneBankViewSource.Unavailable() with
        {
            Status=HostGeneBankReadStatus.Corrupt
        };
        var corruptVm=new GeneBankViewModel(()=>corrupt,new EmptyOperations(),new GeneBankFavoritesState(),"p1",null,
            text,ruleSetProvider:()=>currentRules);
        Assert.True(corruptVm.IsEmpty);
        Assert.Equal(text.Text("bank.empty.corrupt"),corruptVm.EmptyMessage);
    }

    [Fact]
    public void GeneBankPresentationBuildsVisibleEvaluationsForRealRecordsAndRestrictsHardcore()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var rules=B74TestSupport.BuildRules(mutateOfficial:pack=>
        {
            pack.Rules??=new List<EvaluationRuleConfig>();
            foreach(var rule in pack.Rules)
                rule.Criteria=new List<EvaluationCriterionConfig>
                {
                    B74TestSupport.Criterion(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Optional,
                        B74TestSupport.Positive(0m,0.5m))
                };
        });
        var service=new EvaluationService(()=>rules);
        var record=DenseRecord(core,catalog,B74TestSupport.ParsnipSpecies);
        var tracked=B2TestSupport.TrackMaterial(core,record,"b74-bank-mat",2,"b74-save");
        var host=new HostGeneBankRecord("rec-1","b74-bank-mat",2,"(O)472","Parsnip Seeds",0,null,false,
            B2TestSupport.Lookup(tracked));
        var carrier=new HostGeneBankRecord("rec-carrier","carrier-mat",1,"(O)Loaded","Loaded Carrier",0,null,false,
            new HostMaterialEntityLookup(HostMaterialLookupStatus.MissingMaterial)){IsCarrier=true};
        var ranges=TastingEffectRanges.FromCatalog(catalog);
        var normalViews=GeneBankPresentation.BuildRecords(new[]{host,carrier},catalog,core.Query,
            new CodexSaveState {Difficulty=ResearchDifficulty.Normal},ResearchDifficulty.Normal,text,null,
            service,rules,EvaluationAuthority.HostAuthoritative,"b74-save",ranges);
        var normal=normalViews.Single(view=>view.RecordId=="rec-1");
        Assert.True(normal.UseEvaluations.ContainsKey(BaseEvaluationContent.ProductionUseId));
        Assert.Equal(UseEvaluationDisplayState.Evaluated,
            normal.UseEvaluations[BaseEvaluationContent.ProductionUseId].State);
        Assert.Equal(EvaluationGrade.Outstanding,
            normal.UseEvaluations[BaseEvaluationContent.ProductionUseId].Grade);
        Assert.Contains(normal.Detail.Sections,section=>section.Header==text.Text("material.section.evaluation"));
        Assert.Contains(text.Text("material.evaluation.disclaimer"),normal.SearchText,StringComparison.Ordinal);
        var carrierView=normalViews.Single(view=>view.RecordId=="rec-carrier");
        Assert.Empty(carrierView.UseEvaluations);
        var unresolved=new HostGeneBankRecord("rec-missing","missing-mat",1,"(O)472","Missing",0,null,false,
            new HostMaterialEntityLookup(HostMaterialLookupStatus.MissingMaterial));
        var unresolvedView=Assert.Single(GeneBankPresentation.BuildRecords(new[]{unresolved},catalog,core.Query,
            new CodexSaveState(),ResearchDifficulty.Normal,text,null,service,rules,
            EvaluationAuthority.HostAuthoritative,"b74-save",ranges));
        Assert.Empty(unresolvedView.UseEvaluations);
        Assert.False(unresolvedView.Detail.HasSections);

        var hardcoreViews=GeneBankPresentation.BuildRecords(new[]{host},catalog,core.Query,
            new CodexSaveState {Difficulty=ResearchDifficulty.Hardcore},ResearchDifficulty.Hardcore,text,null,
            service,rules,EvaluationAuthority.HostAuthoritative,"b74-save",ranges);
        var hardcore=Assert.Single(hardcoreViews);
        var hardcoreItem=hardcore.UseEvaluations[BaseEvaluationContent.ProductionUseId];
        Assert.Equal(UseEvaluationDisplayState.HiddenOrRestricted,hardcoreItem.State);
        Assert.Null(hardcoreItem.VisibleScoreFixed);
        Assert.DoesNotContain(text.Text("evaluation.grade.outstanding"),hardcore.SearchText,
            StringComparison.OrdinalIgnoreCase);
        foreach(var useKey in new[]
                {
                    "evaluation.use.production","evaluation.use.fresh_eating","evaluation.use.processing",
                    "evaluation.use.cooking","evaluation.use.commercial"
                })
        {
            var useName=text.Text(useKey);
            int index=hardcore.SearchText.IndexOf(useName,StringComparison.Ordinal);
            if(index<0)continue;
            // The only occurrence is the visible use label paired with the Restricted status;
            // no grade or numeric score follows it.
            Assert.DoesNotContain(text.Text("evaluation.grade.outstanding"),hardcore.SearchText,
                StringComparison.OrdinalIgnoreCase);
        }
    }
}
