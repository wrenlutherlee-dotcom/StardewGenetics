using System.Globalization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B74R1Tests
{
    private const string ProductionUse=BaseEvaluationContent.ProductionUseId;

    private static EvaluationRuleSet CategoryRules(int categoryScore,int fallbackScore,int? speciesScore=null,
        string useSuffix="cat_use")
    {
        string useId=BaseOfficialContent.OwnerId+".use."+useSuffix;
        return B74TestSupport.BuildRules(mutateOfficial:pack=>
        {
            var list=new List<EvaluationRuleConfig>
            {
                B74TestSupport.Rule(BaseOfficialContent.OwnerId+".rule.cat_base",useId,
                    EvaluationRuleLayer.BaseDefault,B74TestSupport.Criterion(B74TestSupport.Stability,1m,
                        EvaluationMissingPolicy.Optional,B74TestSupport.Threshold((null,fallbackScore)))),
                new EvaluationRuleConfig
                {
                    RuleId=BaseOfficialContent.OwnerId+".rule.cat_fruit",UseId=useId,
                    Layer=EvaluationRuleLayer.Category,
                    SubjectKinds=new List<EvaluationSubjectKind>{EvaluationSubjectKind.RawMaterial},
                    Categories=new List<string>{"fruit"},
                    Criteria=new List<EvaluationCriterionConfig>
                    {
                        B74TestSupport.Criterion(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Optional,
                            B74TestSupport.Threshold((null,categoryScore)))
                    }
                }
            };
            if(speciesScore.HasValue)
            {
                list.Add(new EvaluationRuleConfig
                {
                    RuleId=BaseOfficialContent.OwnerId+".rule.cat_species",UseId=useId,
                    Layer=EvaluationRuleLayer.SpeciesOrMachine,
                    SubjectKinds=new List<EvaluationSubjectKind>{EvaluationSubjectKind.RawMaterial},
                    SpeciesIds=new List<string>{B74TestSupport.ParsnipSpecies},
                    Criteria=new List<EvaluationCriterionConfig>
                    {
                        B74TestSupport.Criterion(B74TestSupport.Stability,1m,EvaluationMissingPolicy.Optional,
                            B74TestSupport.Threshold((null,speciesScore.Value)))
                    }
                });
            }
            pack.Rules=list;
        });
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

    private static UseEvaluationItem SyntheticItem(string useId,UseEvaluationDisplayState state,
        EvaluationGrade? grade=null,int? visibleScore=null,bool showScore=true,string? name=null)
    {
        string gradeLabel=grade.HasValue?grade.Value.ToString():string.Empty;
        string scoreText=showScore&&visibleScore.HasValue
            ?(visibleScore.Value/100m).ToString("0.##",CultureInfo.InvariantCulture):string.Empty;
        return new UseEvaluationItem(useId,name??useId,state,grade,gradeLabel,showScore?visibleScore:null,
            scoreText,showScore,state==UseEvaluationDisplayState.HiddenOrRestricted,true,
            Array.Empty<UseEvaluationContributionView>(),Array.Empty<UseEvaluationLimitingView>(),
            Array.Empty<UseEvaluationAdvice>(),Array.Empty<UseEvaluationAdvice>(),Array.Empty<string>(),
            state.ToString());
    }

    private sealed record SortItem(string Name,UseEvaluationItem? Evaluation);

    [Fact]
    public void VisibleScoreSortingHandlesAscendingDescendingStableTiesGradeOnlyMixedAndFullyRestricted()
    {
        const string use="Demo.use.sort_precision";
        var goodA=new SortItem("Good6100_A",SyntheticItem(use,UseEvaluationDisplayState.Evaluated,
            EvaluationGrade.Good,6100,true,"Production"));
        var goodB=new SortItem("Good7900_B",SyntheticItem(use,UseEvaluationDisplayState.Evaluated,
            EvaluationGrade.Good,7900,true,"Production"));
        var goodC=new SortItem("Good6100_C",SyntheticItem(use,UseEvaluationDisplayState.Evaluated,
            EvaluationGrade.Good,6100,true,"Production"));
        var goodTie=new SortItem("Good6100_D",SyntheticItem(use,UseEvaluationDisplayState.Evaluated,
            EvaluationGrade.Good,6100,true,"Production"));
        var gradeOnly=new SortItem("GradeOnly9999",SyntheticItem(use,UseEvaluationDisplayState.Evaluated,
            EvaluationGrade.Good,9999,false,"Production"));
        // Synthetic restricted item deliberately carries an internal-looking score; sorting must ignore it.
        var hidden=new SortItem("Hidden9999",SyntheticItem(use,UseEvaluationDisplayState.HiddenOrRestricted,
            null,9999,true,"Production"));
        var missing=new SortItem("Missing",SyntheticItem(use,UseEvaluationDisplayState.MissingTrustedInput));
        var notEvaluable=new SortItem("NotEvaluable",SyntheticItem(use,
            UseEvaluationDisplayState.NotEvaluable));
        var input=new[]{goodA,goodB,goodC,goodTie,gradeOnly,hidden,missing,notEvaluable};
        UseEvaluationItem? Lookup(SortItem item)=>item.Evaluation;

        var ascending=UseEvaluationFilterEngine.Sort(input,new UseEvaluationFilterState(use,null,null,
            UseEvaluationSortDirection.Ascending),Lookup);
        Assert.Equal(new[]
        {
            "Good6100_A","Good6100_C","Good6100_D","Good7900_B","GradeOnly9999","Hidden9999","Missing",
            "NotEvaluable"
        },ascending.Select(item=>item.Name));
        var descending=UseEvaluationFilterEngine.Sort(input,new UseEvaluationFilterState(use,null,null,
            UseEvaluationSortDirection.Descending),Lookup);
        Assert.Equal(new[]
        {
            "Good7900_B","Good6100_A","Good6100_C","Good6100_D","GradeOnly9999","Hidden9999","Missing",
            "NotEvaluable"
        },descending.Select(item=>item.Name));

        // Grade-only permission: no item exposes a visible score -> same grade keeps caller stable order.
        var gradeOnlyB=new SortItem("GradeOnlyB",SyntheticItem(use,UseEvaluationDisplayState.Evaluated,
            EvaluationGrade.Good,9999,false,"Production"));
        var gradeOnlyMid=new SortItem("GradeOnlyMid",SyntheticItem(use,UseEvaluationDisplayState.Evaluated,
            EvaluationGrade.Good,1,false,"Production"));
        var gradeOnlyA=new SortItem("GradeOnlyA",SyntheticItem(use,UseEvaluationDisplayState.Evaluated,
            EvaluationGrade.Good,1,false,"Production"));
        var gradeOnlyInput=new[]{gradeOnlyB,gradeOnlyMid,gradeOnlyA};
        var gradeOnlyAsc=UseEvaluationFilterEngine.Sort(gradeOnlyInput,new UseEvaluationFilterState(use,null,null,
            UseEvaluationSortDirection.Ascending),Lookup);
        Assert.Equal(new[]{"GradeOnlyB","GradeOnlyMid","GradeOnlyA"},gradeOnlyAsc.Select(item=>item.Name));
        var gradeOnlyDesc=UseEvaluationFilterEngine.Sort(gradeOnlyInput,new UseEvaluationFilterState(use,null,null,
            UseEvaluationSortDirection.Descending),Lookup);
        Assert.Equal(new[]{"GradeOnlyB","GradeOnlyMid","GradeOnlyA"},gradeOnlyDesc.Select(item=>item.Name));

        // Fully restricted/Hardcore-like set: all lack visible grade, order must remain identical.
        var restrictedSet=new[]{hidden,missing,notEvaluable};
        foreach(var direction in new[]{UseEvaluationSortDirection.Ascending,UseEvaluationSortDirection.Descending})
        {
            var sorted=UseEvaluationFilterEngine.Sort(restrictedSet,
                new UseEvaluationFilterState(use,null,null,direction),Lookup);
            Assert.Equal(restrictedSet.Select(item=>item.Name),sorted.Select(item=>item.Name));
        }

        // Hidden score in structured fields never participates: changing stored score on a hidden/grade-only item
        // must not alter sorted order.
        var hiddenVariant=new SortItem("Hidden9999",
            SyntheticItem(use,UseEvaluationDisplayState.HiddenOrRestricted,null,1,true,"Production"));
        var sortedVariant=UseEvaluationFilterEngine.Sort(new[]{goodA,hiddenVariant,missing},
            new UseEvaluationFilterState(use,null,null,UseEvaluationSortDirection.Descending),Lookup);
        Assert.Equal(new[]{"Good6100_A","Hidden9999","Missing"},sortedVariant.Select(item=>item.Name));
    }

    [Fact]
    public void SortingKeyIsDeterministicAndTransitiveAcrossInputPermutations()
    {
        const string use="Demo.use.sort_transitive";
        var items=new[]
        {
            new SortItem("A",SyntheticItem(use,UseEvaluationDisplayState.Evaluated,EvaluationGrade.Good,7000,true,"P")),
            new SortItem("B",SyntheticItem(use,UseEvaluationDisplayState.Evaluated,EvaluationGrade.Good,9000,true,"P")),
            new SortItem("C",SyntheticItem(use,UseEvaluationDisplayState.Evaluated,EvaluationGrade.Excellent,5000,true,"P")),
            new SortItem("D",SyntheticItem(use,UseEvaluationDisplayState.Evaluated,EvaluationGrade.Good,8000,false,"P"))
        };
        UseEvaluationItem? Lookup(SortItem item)=>item.Evaluation;
        var expectedAsc=new[]{"A","B","D","C"};
        var expectedDesc=new[]{"C","B","A","D"};
        foreach(var permutation in Permutations(items))
        {
            var asc=UseEvaluationFilterEngine.Sort(permutation,new UseEvaluationFilterState(use,null,null,
                UseEvaluationSortDirection.Ascending),Lookup).Select(item=>item.Name).ToArray();
            var desc=UseEvaluationFilterEngine.Sort(permutation,new UseEvaluationFilterState(use,null,null,
                UseEvaluationSortDirection.Descending),Lookup).Select(item=>item.Name).ToArray();
            Assert.Equal(expectedAsc,asc);
            Assert.Equal(expectedDesc,desc);
        }
    }

    private static IEnumerable<T[]> Permutations<T>(T[] source)
    {
        if(source.Length<=1)
        {
            yield return source.ToArray();
            yield break;
        }
        for(int i=0;i<source.Length;i++)
        {
            var head=new[]{source[i]};
            var rest=source.Where((_,index)=>index!=i).ToArray();
            foreach(var tail in Permutations(rest))
                yield return head.Concat(tail).ToArray();
        }
    }

    [Fact]
    public void CodexViewModelSortsByVisibleScoresWithinSameGradeAndUsesSingleUseOnDemand()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        // Find two dense official genotypes with distinct numeric effect values to build same-grade different-score entries.
        GeneticRecord? first=null,second=null;
        string? effectId=null;
        decimal low=0,high=0;
        foreach(var slug in BaseOfficialContent.SpeciesSlugs)
        {
            string speciesId=BaseOfficialContent.SpeciesIdFor(slug);
            foreach(var choice in new[]{0,1,2})
            {
                GeneticRecord candidate;
                try{candidate=DenseRecord(core,catalog,speciesId,choice);}
                catch(Exception){continue;}
                IReadOnlyList<PhenotypeEffect> effects;
                try{effects=core.Query.EvaluatePhenotype(candidate);}
                catch(Exception){continue;}
                var numeric=effects.Where(effect=>!effect.Blocked&&effect.NumericValue.HasValue)
                    .OrderBy(effect=>effect.EffectId,StringComparer.Ordinal).ToArray();
                if(first==null)
                {
                    var effect=numeric.FirstOrDefault(item=>item.EffectId==B74TestSupport.Stability)??numeric.FirstOrDefault();
                    if(effect==null)continue;
                    first=candidate;
                    effectId=effect.EffectId;
                    low=(decimal)effect.NumericValue!.Value;
                    continue;
                }
                var candidateEffect=numeric.FirstOrDefault(item=>item.EffectId==effectId);
                if(candidateEffect==null)continue;
                decimal value=(decimal)candidateEffect.NumericValue!.Value;
                if(value!=low)
                {
                    second=candidate;
                    high=value;
                    break;
                }
            }
            if(second!=null)break;
        }
        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotNull(effectId);
        decimal lower=Math.Min(low,high),upper=Math.Max(low,high);
        var rules=B74TestSupport.BuildRules(mutateOfficial:pack=>
        {
            pack.Rules=new List<EvaluationRuleConfig>
            {
                B74TestSupport.Rule(BaseOfficialContent.OwnerId+".rule.score_only",ProductionUse,
                    EvaluationRuleLayer.BaseDefault,
                    B74TestSupport.Criterion(effectId!,1m,EvaluationMissingPolicy.Optional,
                        B74TestSupport.Threshold((lower,6500),(null,7900)))),
                B74TestSupport.Rule(BaseOfficialContent.OwnerId+".rule.score_processing",
                    BaseEvaluationContent.ProcessingUseId,EvaluationRuleLayer.BaseDefault,
                    B74TestSupport.Criterion(effectId!,1m,EvaluationMissingPolicy.Optional,
                        B74TestSupport.Threshold((lower,6500),(null,7900))))
            };
        });
        var state=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        var firstId="b74r1-codex-first";
        var secondId="b74r1-codex-second";
        var firstTracked=B2TestSupport.TrackMaterial(core,first!,"b74r1-codex-first",1,"b74-r1");
        var secondTracked=B2TestSupport.TrackMaterial(core,second!,"b74r1-codex-second",1,"b74-r1");
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,firstTracked,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        Assert.True(CodexDiscovery.RecordDetection(state,firstId,firstTracked,catalog,core.Query));
        CodexDiscovery.Observe(state,secondTracked,ObserveMode.Observe,ResearchDifficulty.Normal,catalog,core.Query);
        Assert.True(CodexDiscovery.RecordDetection(state,secondId,secondTracked,catalog,core.Query));
        var session=new CodexSession();
        session.LoadHost(state,true,"b74-r1-session");
        var service=new EvaluationService(()=>rules,cacheCapacity:64);
        var vm=new CodexViewModel(session,catalog,core.Query,new BaseConfig(),text,
            evaluationService:service,ruleSetProvider:()=>rules,
            evaluationAuthority:EvaluationAuthority.HostAuthoritative,
            saveScopeProvider:()=>"b74-r1-save",effectRanges:TastingEffectRanges.FromCatalog(catalog));
        // Default browsing must not evaluate any use eagerly.
        Assert.Equal(0,service.Cache.Misses);
        Assert.Equal(0,service.Cache.Hits);
        Assert.Equal(0,service.Cache.Count);
        Assert.All(vm.Entries,entry=>Assert.Empty(entry.UseEvaluations));

        var production=vm.UseFilters.Single(option=>option.UseId==ProductionUse);
        vm.SelectUse(production);
        long lookups=service.Cache.Misses+service.Cache.Hits;
        Assert.Equal(2,lookups);
        var genotypeEntries=vm.Entries.Where(entry=>entry.Data.Kind==CodexEntryKind.Genotype).ToArray();
        Assert.Equal(2,genotypeEntries.Length);
        var scores=genotypeEntries.Select(entry=>
            entry.UseEvaluations[ProductionUse].VisibleScoreFixed).OrderBy(value=>value).ToArray();
        Assert.Equal(new int?[]{6500,7900},scores);
        // All genotype entries share grade Good; sorting uses visible score within the same grade.
        Assert.All(genotypeEntries,entry=>Assert.Equal(EvaluationGrade.Good,
            entry.UseEvaluations[ProductionUse].Grade));
        var asc=vm.UseSortOptions.Single(option=>option.Direction==UseEvaluationSortDirection.Ascending);
        vm.SelectUseSort(asc);
        Assert.Equal(new int?[]{6500,7900},vm.Entries.Take(2)
            .Select(entry=>entry.UseEvaluations[ProductionUse].VisibleScoreFixed).ToArray());
        var desc=vm.UseSortOptions.Single(option=>option.Direction==UseEvaluationSortDirection.Descending);
        vm.SelectUseSort(desc);
        Assert.Equal(new int?[]{7900,6500},vm.Entries.Take(2)
            .Select(entry=>entry.UseEvaluations[ProductionUse].VisibleScoreFixed).ToArray());
        // Repeated filter/search/sort on same selected use must not re-evaluate.
        var beforeRepeat=service.Cache.Misses+service.Cache.Hits;
        vm.SearchText="Parsnip";
        vm.SearchText=string.Empty;
        vm.SelectMinGrade(vm.MinGradeFilters.Single(option=>option.Grade==EvaluationGrade.Good));
        vm.SelectUseSort(asc);
        Assert.Equal(beforeRepeat,service.Cache.Misses+service.Cache.Hits);

        // Switching use evaluates only the new use for genotype entries (still one service lookup total).
        var processing=vm.UseFilters.Single(option=>option.UseId==BaseEvaluationContent.ProcessingUseId);
        vm.SelectUse(processing);
        Assert.Equal(beforeRepeat+2,service.Cache.Misses+service.Cache.Hits);
        // Guest authority short-circuits to MissingTrustedInput without service calls.
        var guestService=new EvaluationService(()=>rules,cacheCapacity:64);
        var guestVm=new CodexViewModel(session,catalog,core.Query,new BaseConfig(),text,
            evaluationService:guestService,ruleSetProvider:()=>rules,
            evaluationAuthority:EvaluationAuthority.GuestUnverified,
            saveScopeProvider:()=>"b74-r1-save",effectRanges:TastingEffectRanges.FromCatalog(catalog));
        guestVm.SelectUse(guestVm.UseFilters.Single(option=>option.UseId==ProductionUse));
        Assert.Equal(0,guestService.Cache.Misses+guestService.Cache.Hits);
        Assert.All(guestVm.Entries,entry=>Assert.Equal(UseEvaluationDisplayState.MissingTrustedInput,
            entry.UseEvaluations[ProductionUse].State));
    }

    [Fact]
    public void EvaluationSubjectCategoryMappingFallbackAndPriorityAreDeterministicAndCacheInvalidated()
    {
        Assert.Equal("flower",EvaluationSubjectFactory.CategoryForItemCategory(-80));
        Assert.Equal("fruit",EvaluationSubjectFactory.CategoryForItemCategory(-79));
        Assert.Equal("vegetable",EvaluationSubjectFactory.CategoryForItemCategory(-75));
        Assert.Equal("greens",EvaluationSubjectFactory.CategoryForItemCategory(-81));
        Assert.Null(EvaluationSubjectFactory.CategoryForItemCategory(-74));
        Assert.Null(EvaluationSubjectFactory.CategoryForItemCategory(0));
        var flower=EvaluationSubjectFactory.RawMaterial(B74TestSupport.TulipSpecies,"(O)593",null);
        Assert.Equal("flower",flower.Category);
        var unknown=EvaluationSubjectFactory.RawMaterial("Demo.Species.berry",null,null);
        Assert.Null(unknown.Category);
        var explicitCategory=EvaluationSubjectFactory.RawMaterial(B74TestSupport.ParsnipSpecies,"(O)24","fruit");
        Assert.Equal("fruit",explicitCategory.Category);

        var rules=CategoryRules(9000,3000,speciesScore:9500);
        var service=new EvaluationService(()=>rules);
        string useId=BaseOfficialContent.OwnerId+".use.cat_use";
        var context=new EvaluationContext(useId,EvaluationAuthority.HostAuthoritative,0,"save-a");
        var phenotype=B74TestSupport.Pheno((B74TestSupport.Stability,0.5m));
        EvaluationResult Evaluate(EvaluationSubject subject)=>service.EvaluateAuthoritative(subject,phenotype,context);
        Assert.Equal(9500,Evaluate(EvaluationSubjectFactory.RawMaterial(B74TestSupport.ParsnipSpecies,"(O)24","fruit")).RawScoreFixed);
        Assert.Equal(9000,Evaluate(EvaluationSubjectFactory.RawMaterial(B74TestSupport.TulipSpecies,"(O)593","fruit")).RawScoreFixed);
        Assert.Equal(3000,Evaluate(EvaluationSubjectFactory.RawMaterial(B74TestSupport.TulipSpecies,"(O)593","vegetable")).RawScoreFixed);
        // Missing category never treated as arbitrary category: BaseDefault fallback applies, not fruit Category rule.
        Assert.Equal(3000,Evaluate(EvaluationSubjectFactory.RawMaterial(B74TestSupport.TulipSpecies,"(O)593",null)).RawScoreFixed);
        // Official flower species trusted Base fallback supplies flower only when category is missing/blank.
        var flowerSubject=EvaluationSubjectFactory.RawMaterial(B74TestSupport.TulipSpecies,"(O)999",null);
        Assert.Equal("flower",flowerSubject.Category);
        Assert.Equal(3000,Evaluate(flowerSubject).RawScoreFixed);
        // Explicit trusted fruit category still matches Category layer even for an official flower species.
        Assert.Equal(9000,Evaluate(EvaluationSubjectFactory.RawMaterial(B74TestSupport.TulipSpecies,"(O)999","fruit")).RawScoreFixed);
    }

    [Fact]
    public void CategoryRulesDistinguishSubjectsAndReloadInvalidatesCacheWithoutGuessingUnknownCategories()
    {
        var rules=CategoryRules(9000,3000,speciesScore:9500);
        var service=new EvaluationService(()=>rules);
        string useId=BaseOfficialContent.OwnerId+".use.cat_use";
        var context=new EvaluationContext(useId,EvaluationAuthority.HostAuthoritative,0,"save-a");
        var phenotype=B74TestSupport.Pheno((B74TestSupport.Stability,0.5m));
        int Score(EvaluationSubject subject)=>service.EvaluateAuthoritative(subject,phenotype,context).RawScoreFixed??-1;
        Assert.Equal(9500,Score(EvaluationSubjectFactory.RawMaterial(B74TestSupport.ParsnipSpecies,"(O)24","fruit")));
        Assert.Equal(9000,Score(EvaluationSubjectFactory.RawMaterial(B74TestSupport.TulipSpecies,"(O)593","fruit")));
        Assert.Equal(3000,Score(EvaluationSubjectFactory.RawMaterial(B74TestSupport.TulipSpecies,"(O)593","vegetable")));
        Assert.Equal(3000,Score(EvaluationSubjectFactory.RawMaterial(B74TestSupport.TulipSpecies,"(O)593",null)));
        Assert.Equal(3000,Score(EvaluationSubjectFactory.RawMaterial("Demo.Unknown.species","(O)999999",null)));

        // Rule content/category change invalidates cache and recomputes with new category score.
        var changed=CategoryRules(8200,3000,speciesScore:9500);
        var changedService=new EvaluationService(()=>changed);
        Assert.Equal(8200,changedService.EvaluateAuthoritative(
            EvaluationSubjectFactory.RawMaterial(B74TestSupport.TulipSpecies,"(O)593","fruit"),phenotype,context)
            .RawScoreFixed);
        Assert.Equal(1,changedService.Cache.Misses);
        var current=CategoryRules(9000,3000,speciesScore:9500);
        var reloadService=new EvaluationService(()=>current);
        Assert.Equal(9000,reloadService.EvaluateAuthoritative(
            EvaluationSubjectFactory.RawMaterial(B74TestSupport.TulipSpecies,"(O)593","fruit"),phenotype,context)
            .RawScoreFixed);
        current=CategoryRules(6100,3000,speciesScore:9500);
        Assert.Equal(6100,reloadService.EvaluateAuthoritative(
            EvaluationSubjectFactory.RawMaterial(B74TestSupport.TulipSpecies,"(O)593","fruit"),phenotype,context)
            .RawScoreFixed);
        Assert.Equal(2,reloadService.Cache.Misses);
        Assert.Equal(1,reloadService.Cache.Count);
        reloadService.NotifyRulesChanged();
        Assert.Equal(0,reloadService.Cache.Count);
    }

    [Fact]
    public void SameTrustedMaterialGetsConsistentCategoryEvaluationAcrossDetailAndGeneBank()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var rules=CategoryRules(9000,3000);
        var service=new EvaluationService(()=>rules);
        var record=DenseRecord(core,catalog,B74TestSupport.ParsnipSpecies);
        var tracked=B2TestSupport.TrackMaterial(core,record,"b74-r1-cat",1,"b74-r1");
        var lookup=B2TestSupport.Lookup(tracked);
        var state=new CodexSaveState();
        var ranges=TastingEffectRanges.FromCatalog(catalog);
        string useId=BaseOfficialContent.OwnerId+".use.cat_use";
        var context=new EvaluationContext(useId,EvaluationAuthority.HostAuthoritative,1,"b74-r1");
        var phenotype=EvaluationPhenotypeAdapter.FromHostLookup(lookup,core.Query,catalog);
        var expected=service.EvaluateProjected(
            EvaluationSubjectFactory.RawMaterial(B74TestSupport.ParsnipSpecies,lookup.ObjectId,"fruit"),
            phenotype,context,ResearchDifficulty.Normal);
        Assert.Equal(EvaluationStatus.Evaluated,expected.Status);
        Assert.Equal(9000,expected.VisibleScoreFixed);

        var detailOptions=new MaterialEvaluationPresentationOptions(service,rules,
            EvaluationAuthority.HostAuthoritative,"b74-r1","fruit",ranges,1);
        var detail=CodexPresentation.BuildMaterial(lookup,"Parsnip Seeds",catalog,core.Query,state,
            ResearchDifficulty.Normal,text,null,detailOptions);
        var detailSection=detail.Detail.Sections.Single(section=>section.Header==
            text.Text("material.section.evaluation"));
        var detailRow=detailSection.Rows.Single(row=>row.Label==
            UseEvaluationPresenter.UseDisplayName(useId,text));
        Assert.Contains(UseEvaluationPresenter.GradeLabel(expected.Grade,text),detailRow.Value,
            StringComparison.Ordinal);
        Assert.Contains(expected.DisplayScoreText!,detailRow.Value,StringComparison.Ordinal);

        var host=new HostGeneBankRecord("rec-cat","b74-r1-cat",1,"(O)472","Parsnip Seeds",0,null,false,lookup);
        var views=GeneBankPresentation.BuildRecords(new[]{host},catalog,core.Query,state,
            ResearchDifficulty.Normal,text,null,service,rules,EvaluationAuthority.HostAuthoritative,"b74-r1",ranges,1,
            categoryResolver:id=>id=="(O)472"?"fruit":null);
        var view=Assert.Single(views);
        var bankItem=view.UseEvaluations[useId];
        Assert.Equal(UseEvaluationDisplayState.Evaluated,bankItem.State);
        Assert.Equal(expected.Grade,bankItem.Grade);
        Assert.Equal(expected.VisibleScoreFixed,bankItem.VisibleScoreFixed);
        Assert.Equal("fruit",view.EvaluationCategory);
        Assert.Equal("(O)472",view.EvaluationItemId);
        var bankSection=view.Detail.Sections.Single(section=>section.Header==
            text.Text("material.section.evaluation"));
        Assert.Equal(detailRow.Value,singleRowValue(bankSection,detailRow.Label));

        // Missing/untrusted category resolver result falls back to BaseDefault rather than guessing fruit.
        var unknownViews=GeneBankPresentation.BuildRecords(new[]{host},catalog,core.Query,state,
            ResearchDifficulty.Normal,text,null,service,rules,EvaluationAuthority.HostAuthoritative,"b74-r1",ranges,1,
            categoryResolver:_=>null);
        var unknownView=Assert.Single(unknownViews);
        Assert.Null(unknownView.EvaluationCategory);
        Assert.Equal(3000,unknownView.UseEvaluations[useId].VisibleScoreFixed);
        var fallbackOptions=new MaterialEvaluationPresentationOptions(service,rules,
            EvaluationAuthority.HostAuthoritative,"b74-r1",null,ranges,1);
        var fallbackDetail=CodexPresentation.BuildMaterial(lookup,"Parsnip Seeds",catalog,core.Query,state,
            ResearchDifficulty.Normal,text,null,fallbackOptions);
        var fallbackRow=fallbackDetail.Detail.Sections.Single(section=>section.Header==
            text.Text("material.section.evaluation")).Rows.Single(row=>row.Label==detailRow.Label);
        Assert.Contains(UseEvaluationPresenter.GradeLabel(EvaluationGrade.Unsuitable,text),fallbackRow.Value,
            StringComparison.Ordinal);
        Assert.Contains("30",fallbackRow.Value,StringComparison.Ordinal);

        // Runtime-like BuildRecords call (no eager evaluation arguments) leaves UseEvaluations empty but supplies
        // trusted phenotype/category metadata; ViewModel evaluates lazily and renders matching detail on demand.
        var lazyViews=GeneBankPresentation.BuildRecords(new[]{host},catalog,core.Query,state,
            ResearchDifficulty.Normal,text,null,categoryResolver:id=>id=="(O)472"?"fruit":null);
        var lazyView=Assert.Single(lazyViews);
        Assert.Empty(lazyView.UseEvaluations);
        Assert.NotNull(lazyView.EvaluationPhenotype);
        Assert.Equal("fruit",lazyView.EvaluationCategory);
        Assert.DoesNotContain(lazyView.Detail.Sections,section=>section.Header==
            text.Text("material.section.evaluation"));
        var lazyService=new EvaluationService(()=>rules,cacheCapacity:16);
        var lazySource=new GeneBankViewSource(HostGeneBankReadStatus.Available,null,1,1,lazyViews,
            Array.Empty<GeneBankInventoryItem>(),true,false,null){Difficulty=ResearchDifficulty.Normal};
        var lazyVm=new GeneBankViewModel(()=>lazySource,new NoOpBankOperations(),new GeneBankFavoritesState(),"p1",
            null,text,ruleSetProvider:()=>rules,evaluationService:lazyService,
            evaluationAuthority:EvaluationAuthority.HostAuthoritative,saveScopeProvider:()=>"b74-r1",
            effectRangesProvider:()=>ranges);
        Assert.Equal(0,lazyService.Cache.Misses+lazyService.Cache.Hits);
        lazyVm.SelectUse(lazyVm.UseFilters.Single(option=>option.UseId==useId));
        Assert.Equal(1,lazyService.Cache.Misses);
        lazyVm.SelectMinGrade(lazyVm.MinGradeFilters.Single(option=>option.Grade==EvaluationGrade.Good));
        Assert.Single(lazyVm.Entries);
        var lazyDetailSection=lazyVm.SelectedSections.Single(section=>section.Header==
            text.Text("material.section.evaluation"));
        Assert.Equal(singleRowValue(bankSection,detailRow.Label),
            singleRowValue(lazyDetailSection,detailRow.Label));
        static string singleRowValue(PresentationSection section,string label)=>
            section.Rows.Single(row=>row.Label==label).Value;
    }

    [Fact]
    public void GeneBankViewModelEvaluatesLazilyPerSelectedUseAndBuildsDetailOnDemandWithCategoryConsistency()
    {
        var text=B2TestSupport.EnglishText();
        var currentRules=CategoryRules(9000,3000);
        // Category rules only define Demo.use.cat_use; custom rule set contains only this use.
        var service=new EvaluationService(()=>currentRules,cacheCapacity:64);
        var phenotypeBase=new[]
        {
            B74TestSupport.Pheno((B74TestSupport.Stability,0.5m)),
            B74TestSupport.Pheno((B74TestSupport.Stability,0.5m),(B74TestSupport.Yield,0.3m))
        };
        var views=new[]
        {
            RuntimeBankView("r1","Alpha",phenotypeBase[0],"fruit",0),
            RuntimeBankView("r2","Beta",phenotypeBase[1],"fruit",1),
            RuntimeBankView("r3","Gamma",phenotypeBase[0],null,2),
            RuntimeBankView("r4","Delta",phenotypeBase[1],null,3),
            RuntimeBankView("carrier","Carrier",null,null,4,carrier:true)
        };
        var source=new GeneBankViewSource(HostGeneBankReadStatus.Available,null,1,1,views,
            Array.Empty<GeneBankInventoryItem>(),true,false,null)
        {
            Difficulty=ResearchDifficulty.Normal
        };
        var scope="save-r1-a";
        var vm=new GeneBankViewModel(()=>source,new NoOpBankOperations(),new GeneBankFavoritesState(),"p1",null,text,
            ruleSetProvider:()=>currentRules,evaluationService:service,
            evaluationAuthority:EvaluationAuthority.HostAuthoritative,saveScopeProvider:()=>scope,
            effectRangesProvider:()=>TastingEffectRanges.FromCatalog(B2TestSupport.LoadOfficial().Catalog));
        // Ordinary browsing without use filter/sort/summary must not evaluate anything.
        Assert.Equal(0,service.Cache.Misses+service.Cache.Hits);
        vm.SelectSort(vm.SortModes.Single(option=>option.Mode==GeneBankSortMode.Quality));
        vm.SearchText="Alpha";
        vm.SearchText=string.Empty;
        vm.SelectView(vm.Views.Single(option=>option.Mode==GeneBankViewMode.All));
        Assert.Equal(0,service.Cache.Misses+service.Cache.Hits);
        Assert.Equal(5,vm.TotalEntries);

        var useId=BaseOfficialContent.OwnerId+".use.cat_use";
        var useOption=vm.UseFilters.Single(option=>option.UseId==useId);
        vm.SelectUse(useOption);
        // Only one use evaluated for 4 evaluable materials; carrier excluded; category fruit matches 2 records.
        Assert.Equal(4,service.Cache.Misses);
        Assert.Equal(0,service.Cache.Hits);
        Assert.Equal(4,vm.TotalEntries);
        vm.SelectMinGrade(vm.MinGradeFilters.Single(option=>option.Grade==EvaluationGrade.Good));
        Assert.Equal(2,vm.TotalEntries);
        vm.SelectMinGrade(vm.MinGradeFilters.Single(option=>option.Grade==null));
        // Detail is generated on demand for the selected record only (all uses = the one defined use).
        long beforeDetail=service.Cache.Misses+service.Cache.Hits;
        long missesBeforeDetail=service.Cache.Misses;
        var selectedSections=vm.SelectedSections;
        var evaluationSection=selectedSections.Single(section=>section.Header==
            text.Text("material.section.evaluation"));
        Assert.Contains("90",string.Join(" ",evaluationSection.Rows.Select(row=>row.Value)),
            StringComparison.Ordinal);
        Assert.Equal(beforeDetail+1,service.Cache.Misses+service.Cache.Hits);
        Assert.Equal(missesBeforeDetail,service.Cache.Misses);
        // Accessing again uses cached detail without further service lookups.
        _=vm.SelectedSections;
        Assert.Equal(beforeDetail+1,service.Cache.Misses+service.Cache.Hits);
        // Filter/sort/search repeat uses cached summary map and does not re-evaluate.
        vm.SelectUseSort(vm.UseSortOptions.Single(option=>option.Direction==UseEvaluationSortDirection.Descending));
        vm.SearchText="Alpha";
        vm.SearchText=string.Empty;
        Assert.Equal(beforeDetail+1,service.Cache.Misses+service.Cache.Hits);
        // Selecting another record builds only that record's detail on demand.
        var second=vm.Entries.First(item=>item.ItemName=="Beta");
        vm.SelectRecord(second);
        _=vm.SelectedSections;
        Assert.Equal(beforeDetail+2,service.Cache.Misses+service.Cache.Hits);
        Assert.Equal(missesBeforeDetail,service.Cache.Misses);

        // Rule reload clears lazy summaries and recomputes the selected use with new rules.
        currentRules=CategoryRules(6100,3000);
        long missesBeforeReload=service.Cache.Misses;
        vm.Refresh();
        Assert.Equal(missesBeforeReload+4,service.Cache.Misses);
        vm.SelectRecord(vm.Entries.First(item=>item.ItemName=="Alpha"));
        var updatedSection=vm.SelectedSections.Single(section=>section.Header==
            text.Text("material.section.evaluation"));
        Assert.Contains("61",string.Join(" ",updatedSection.Rows.Select(row=>row.Value)),StringComparison.Ordinal);

        // Difficulty switch reuses authoritative cache (512 LRU holds these few entries) and updates projection.
        long lookupsBeforeDifficulty=service.Cache.Misses+service.Cache.Hits;
        source=source with {Difficulty=ResearchDifficulty.Hardcore};
        vm.Refresh();
        vm.SelectMinGrade(vm.MinGradeFilters.Single(option=>option.Grade==EvaluationGrade.Good));
        Assert.Equal(0,vm.TotalEntries);
        vm.SelectMinGrade(vm.MinGradeFilters.Single(option=>option.Grade==null));
        Assert.Equal(4,vm.TotalEntries);
        Assert.Equal(lookupsBeforeDifficulty+4,service.Cache.Misses+service.Cache.Hits);
        source=source with {Difficulty=ResearchDifficulty.Normal};
        vm.Refresh();
        Assert.Equal(4,vm.TotalEntries);

        // Save scope switch clears cache and isolates evaluation context.
        scope="save-r1-b";
        long missesBeforeScope=service.Cache.Misses;
        vm.Refresh();
        Assert.Equal(missesBeforeScope+4,service.Cache.Misses);
        vm.SelectMinGrade(vm.MinGradeFilters.Single(option=>option.Grade==EvaluationGrade.Good));
        Assert.Equal(2,vm.TotalEntries);
    }

    [Fact]
    public void GeneBankSortingUpdatesAfterDifficultySwitchAndHardcoreOrderDoesNotLeakScores()
    {
        var text=B2TestSupport.EnglishText();
        var rules=B74TestSupport.OfficialRules();
        GeneBankRecordView Make(string id,string name,UseEvaluationDisplayState state,EvaluationGrade? grade,
            int? score,bool showScore)=>new()
        {
            RecordId=id,
            MaterialId="mat-"+id,
            ItemName=name,
            Quantity=1,
            Quality=0,
            QualityLabel="Normal",
            SpeciesId=B74TestSupport.ParsnipSpecies,
            SpeciesName="Parsnip",
            SearchText=name,
            UseEvaluations=new Dictionary<string,UseEvaluationItem>(StringComparer.Ordinal)
            {
                [ProductionUse]=SyntheticItem(ProductionUse,state,grade,score,showScore,"Production")
            },
            Detail=new MaterialDetailViewModel("Material Details",name,"Observed",string.Empty,
                Array.Empty<PresentationSection>(),"help")
        };
        var source=new GeneBankViewSource(HostGeneBankReadStatus.Available,null,1,1,new[]
        {
            Make("a","Alpha",UseEvaluationDisplayState.Evaluated,EvaluationGrade.Good,6100,true),
            Make("b","Beta",UseEvaluationDisplayState.Evaluated,EvaluationGrade.Good,7900,true),
            Make("c","Gamma",UseEvaluationDisplayState.Evaluated,EvaluationGrade.Good,6000,true)
        },Array.Empty<GeneBankInventoryItem>(),true,false,null){Difficulty=ResearchDifficulty.Normal};
        var vm=new GeneBankViewModel(()=>source,new NoOpBankOperations(),new GeneBankFavoritesState(),"p1",null,text,
            ruleSetProvider:()=>rules);
        vm.SelectUse(vm.UseFilters.Single(option=>option.UseId==ProductionUse));
        vm.SelectUseSort(vm.UseSortOptions.Single(option=>option.Direction==UseEvaluationSortDirection.Descending));
        Assert.Equal(new[]{"Beta","Alpha","Gamma"},vm.Entries.Select(item=>item.ItemName));
        // Hardcore-like restricted projections: all lack visible grade -> stable existing Name order, no score leak.
        source=source with
        {
            Difficulty=ResearchDifficulty.Hardcore,
            Records=new[]
            {
                Make("a","Alpha",UseEvaluationDisplayState.HiddenOrRestricted,null,6100,false),
                Make("b","Beta",UseEvaluationDisplayState.HiddenOrRestricted,null,7900,false),
                Make("c","Gamma",UseEvaluationDisplayState.HiddenOrRestricted,null,6000,false)
            }
        };
        vm.Refresh();
        Assert.Equal(new[]{"Alpha","Beta","Gamma"},vm.Entries.Select(item=>item.ItemName));
        vm.SelectMinGrade(vm.MinGradeFilters.Single(option=>option.Grade==EvaluationGrade.Good));
        Assert.Empty(vm.Entries);
        // Return to visible scores: order updates again using visible exact scores.
        source=source with
        {
            Difficulty=ResearchDifficulty.Normal,
            Records=new[]
            {
                Make("a","Alpha",UseEvaluationDisplayState.Evaluated,EvaluationGrade.Good,6100,true),
                Make("b","Beta",UseEvaluationDisplayState.Evaluated,EvaluationGrade.Good,7900,true),
                Make("c","Gamma",UseEvaluationDisplayState.Evaluated,EvaluationGrade.Good,6000,true)
            }
        };
        vm.SelectMinGrade(vm.MinGradeFilters.Single(option=>option.Grade==null));
        vm.Refresh();
        Assert.Equal(new[]{"Beta","Alpha","Gamma"},vm.Entries.Select(item=>item.ItemName));
    }

    private static GeneBankRecordView RuntimeBankView(string recordId,string name,EvaluationPhenotypeInput? phenotype,
        string? category,int index,bool carrier=false)
    {
        return new GeneBankRecordView
        {
            RecordId=recordId,
            MaterialId="mat-"+recordId,
            ItemName=name,
            Quantity=1,
            Quality=0,
            QualityLabel="Normal",
            Protected=false,
            SpeciesId=B74TestSupport.ParsnipSpecies,
            SpeciesName="Parsnip",
            RoleLabel="Seed",
            Knowledge=KnowledgeLevel.Observed,
            KnowledgeLabel="Observed",
            VisiblePloidy=2,
            VisiblePloidyText="2n",
            PhenotypeSignature="sig-"+recordId,
            SearchText=name,
            IsCarrier=carrier,
            CarrierSummary=carrier?"carrier":"",
            EvaluationItemId="(O)"+(1000+index).ToString(CultureInfo.InvariantCulture),
            EvaluationCategory=category,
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

    [Fact]
    public void EngineeringPreviewUsesTrustedCategoryOnlyWhenProvidedAndPredictionCandidatesDegradeSafely()
    {
        var (env,target)=EngineeringCategoryEnv("fruit");
        var rules=EngineeringCategoryRules();
        var service=new EvaluationService(()=>rules);
        var harness=new B64Harness(env);
        var vm=new EngineeringWorkbenchViewModel(()=>harness.Source,harness.Env.Core.Query,harness.Catalog,
            harness.Config,harness.SkillConfig,harness.Env.Text,harness.Operations,null,service,()=>rules,()=>"b74-r1");
        vm.SelectTab(vm.Tabs.Single(tab=>tab.Tab==EngineeringWorkbenchTab.Editing));
        vm.SelectEntry(vm.PickerEntries.Single(row=>row.EntryKey==target.Key));
        vm.SelectLocusAddress(vm.AddressRows.Single(row=>row.LocusId=="GrowthRate"&&row.CopyPosition==0));
        harness.Operations.PreviewHandler=request=>B64FakeOperations.EditPreview(request,new[]
        {
            new HostEngineeringChangePreview("GrowthRate",0,"A","a")
        },prediction:B64FakeOperations.DefaultEditPrediction());
        vm.Preview();
        Assert.Contains(vm.PreviewUseRows,row=>row.DisplayLine.Contains("Unsuitable",StringComparison.Ordinal)&&
            row.DisplayLine.Contains("Good",StringComparison.Ordinal)&&
            row.DisplayLine.Contains("66.7",StringComparison.Ordinal));

        // Missing trusted category falls back to BaseDefault constant rule: no category-specific change is shown.
        var (noCategoryEnv,noCategoryTarget)=EngineeringCategoryEnv(null);
        var noCategoryHarness=new B64Harness(noCategoryEnv);
        var noCategoryVm=new EngineeringWorkbenchViewModel(()=>noCategoryHarness.Source,
            noCategoryHarness.Env.Core.Query,noCategoryHarness.Catalog,noCategoryHarness.Config,
            noCategoryHarness.SkillConfig,noCategoryHarness.Env.Text,noCategoryHarness.Operations,null,service,
            ()=>rules,()=>"b74-r1");
        noCategoryVm.SelectTab(noCategoryVm.Tabs.Single(tab=>tab.Tab==EngineeringWorkbenchTab.Editing));
        noCategoryVm.SelectEntry(noCategoryVm.PickerEntries.Single(row=>row.EntryKey==noCategoryTarget.Key));
        noCategoryVm.SelectLocusAddress(noCategoryVm.AddressRows.Single(row=>row.LocusId=="GrowthRate"&&
            row.CopyPosition==0));
        noCategoryHarness.Operations.PreviewHandler=request=>B64FakeOperations.EditPreview(request,new[]
        {
            new HostEngineeringChangePreview("GrowthRate",0,"A","a")
        },prediction:B64FakeOperations.DefaultEditPrediction());
        noCategoryVm.Preview();
        Assert.DoesNotContain(noCategoryVm.PreviewUseRows,row=>row.DisplayLine.Contains("66.7",StringComparison.Ordinal));

        // Prediction candidates without item category safely degrade: category-only rule is NotApplicable, never guessed.
        var predictionEnv=new B4PredictionEnv();
        var record=predictionEnv.Record(("A",new[]{"A","A"}),("B",new[]{"B","B"}));
        var known=new HashSet<string>(BaseEvaluationContent.OfficialKnownEffectIds(),StringComparer.Ordinal)
        {
            B4PredictionEnv.EffectA,B4PredictionEnv.EffectB
        };
        string fruitUse=BaseOfficialContent.OwnerId+".use.fruit_only";
        var predictionRules=B74TestSupport.BuildRules(known,mutateOfficial:pack=>
        {
            pack.Rules=new List<EvaluationRuleConfig>
            {
                new EvaluationRuleConfig
                {
                    RuleId=BaseOfficialContent.OwnerId+".rule.fruit_only",
                    UseId=fruitUse,
                    Layer=EvaluationRuleLayer.Category,
                    SubjectKinds=new List<EvaluationSubjectKind>{EvaluationSubjectKind.RawMaterial},
                    Categories=new List<string>{"fruit"},
                    Criteria=new List<EvaluationCriterionConfig>
                    {
                        B74TestSupport.Criterion(B4PredictionEnv.EffectA,1m,EvaluationMissingPolicy.Required,
                            B74TestSupport.Positive(0m,1m))
                    }
                }
            };
        });
        var predictionService=new EvaluationService(()=>predictionRules);
        var candidateList=new[]
        {
            new BreedingPredictionCandidate(record,1d,"sig-1")
        };
        var predictions=BreedingUseEvaluation.Build(predictionService,predictionRules,predictionEnv.Core.Query,
            candidateList,B4PredictionEnv.SpeciesId,null,null,EvaluationAuthority.LocalAuthoritative,"save-r1",
            1,ResearchDifficulty.Normal,predictionEnv.Text,false);
        var usePrediction=predictions.Single(item=>item.UseId==fruitUse);
        Assert.False(usePrediction.HasVisibleGrades);
        Assert.Equal(1d,usePrediction.OtherMass,6);
        Assert.Equal(0d,usePrediction.EvaluatedMass,6);
        Assert.Contains(usePrediction.Distribution,mass=>
            mass.State==UseEvaluationDisplayState.NotApplicable&&Math.Abs(mass.ProbabilityMass-1d)<1e-6);
    }

    private static (B64Env Env,EngineeringMaterialEntry Target) EngineeringCategoryEnv(string? category)
    {
        var env=new B64Env();
        var target=env.AddMaterial("0","mat-target",env.Record("parsnip",
            ("GrowthRate",new[]{"A","a"}),("Yield",new[]{"B","b"})),
            "parsnip","seed","(O)472",1,subjectCategory:category);
        env.AddGeneBankCarrier("rec-growth","carrier-growth","parsnip","GrowthRate","a",1,
            displayName:"Growth Carrier");
        env.AddGeneBankCarrier("rec-yield","carrier-yield","parsnip","Yield","b",1,
            displayName:"Yield Carrier");
        return (env,target);
    }

    private static EvaluationRuleSet EngineeringCategoryRules()
    {
        return B74TestSupport.BuildRules(mutateOfficial:pack=>
        {
            pack.Rules=new List<EvaluationRuleConfig>
            {
                B74TestSupport.Rule(BaseOfficialContent.OwnerId+".rule.eng_base",ProductionUse,
                    EvaluationRuleLayer.BaseDefault,
                    B74TestSupport.Criterion(B74TestSupport.Growth,1m,EvaluationMissingPolicy.Optional,
                        B74TestSupport.Threshold((null,3000)))),
                new EvaluationRuleConfig
                {
                    RuleId=BaseOfficialContent.OwnerId+".rule.eng_fruit",UseId=ProductionUse,
                    Layer=EvaluationRuleLayer.Category,
                    SubjectKinds=new List<EvaluationSubjectKind>{EvaluationSubjectKind.RawMaterial},
                    Categories=new List<string>{"fruit"},
                    Criteria=new List<EvaluationCriterionConfig>
                    {
                        B74TestSupport.Criterion(B74TestSupport.Growth,1m,EvaluationMissingPolicy.Optional,
                            B74TestSupport.Positive(1.0m,1.3m))
                    }
                }
            };
        });
    }
}
