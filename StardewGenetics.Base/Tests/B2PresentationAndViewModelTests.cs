using System.ComponentModel;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.History;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B2PresentationAndViewModelTests
{
    private static IEnumerable<string> SectionText(IEnumerable<PresentationSection> sections)
    {
        foreach(var section in sections)
        {
            yield return section.Header;
            foreach(var row in section.Rows)
            {
                yield return row.Label;
                yield return row.Value;
            }
        }
    }

    [Fact]
    public void MaterialDetailShowsVisibleInformationAndExplicitUnknownStates()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var record=core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip"));
        var tracked=B2TestSupport.TrackMaterial(core,record,"parsnip-1",2);
        var state=new CodexSaveState();
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,tracked,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        Assert.Empty(state.Detections);
        // R05：普通/休闲难度的合法观察同步掌握完整基因型与等位基因，使材料详情与品种登记资格一致。
        Assert.NotEmpty(state.Genotypes);
        Assert.NotEmpty(state.Alleles);
        Assert.All(state.Genotypes,entry=>Assert.Equal(KnowledgeLevel.Mastered,entry.Level));
        Assert.All(state.Alleles,entry=>Assert.Equal(KnowledgeLevel.Mastered,entry.Level));
        var lookup=B2TestSupport.Lookup(tracked);

        var presentation=CodexPresentation.BuildMaterial(lookup,"Parsnip Seeds",catalog,core.Query,state,
            ResearchDifficulty.Normal,text,"F8");
        Assert.True(CodexPresentation.TryGetActualGenes(record,out var actualGenes));
        string genotypeText=CodexPresentation.FormatGenotype(actualGenes,text);
        string alleleText=CodexPresentation.FormatAlleleSymbols(actualGenes);

        Assert.True(presentation.Available);
        Assert.Equal("Genetic Details",presentation.Detail.Title);
        Assert.Equal("Parsnip Seeds",presentation.Detail.ItemName);
        Assert.Equal("Observed",presentation.Detail.StatusLabel);
        Assert.True(presentation.Detail.HasSections);
        var allText=SectionText(presentation.Detail.Sections).ToArray();
        Assert.Contains("Species",allText);
        Assert.Contains("Parsnip",allText);
        Assert.Contains("Genetic Stability",allText);
        Assert.Contains("50%",allText);
        Assert.Contains("2n",allText);
        Assert.True(CodexPresentation.TryGetActualGenes(record,out var locusGenes));
        var genotypeSection=Assert.Single(presentation.Detail.Sections,
            section=>section.Header==text.Text("material.section.genotype"));
        Assert.Equal(locusGenes.Count,genotypeSection.Rows.Count);
        foreach(var gene in locusGenes)
        {
            var row=Assert.Single(genotypeSection.Rows,r=>r.Label==text.LocusName(gene.LocusId));
            Assert.Equal(string.Join("/",gene.Alleles),row.Value);
        }
        Assert.DoesNotContain(genotypeSection.Rows,row=>row.Label==text.Text("material.field.alleles"));
        Assert.DoesNotContain("Not yet mastered",allText);
        Assert.Contains("Unknown",allText);
        Assert.DoesNotContain(allText,value=>value.Contains("StardewGenetics.",StringComparison.Ordinal));
        Assert.NotNull(presentation.TooltipSuffix);
        Assert.Contains("Species: Parsnip",presentation.TooltipSuffix,StringComparison.Ordinal);
        Assert.Contains("Ploidy: 2n",presentation.TooltipSuffix,StringComparison.Ordinal);
        Assert.Contains("Genotype: Known",presentation.TooltipSuffix,StringComparison.Ordinal);
        Assert.DoesNotContain("Not yet mastered",presentation.TooltipSuffix,StringComparison.Ordinal);
        Assert.Contains("Press F8 for details",presentation.TooltipSuffix,StringComparison.Ordinal);
    }

    [Fact]
    public void HardcoreDetailAndTooltipHideGenotypeChromosomePloidyLineageAndExactPhenotype()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var tulip=core.InitialMaterials.Create(B2TestSupport.SpeciesId("tulip"));
        var tracked=B2TestSupport.TrackMaterial(core,tulip,"tulip-1",1);
        var state=new CodexSaveState {Difficulty=ResearchDifficulty.Hardcore};
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,tracked,ObserveMode.Observe,
            ResearchDifficulty.Hardcore,catalog,core.Query));
        Assert.True(CodexDiscovery.RecordDetection(state,"tulip-1",tracked,catalog,core.Query));
        var lookup=B2TestSupport.Lookup(tracked);

        var presentation=CodexPresentation.BuildMaterial(lookup,"Tulip Seeds",catalog,core.Query,state,
            ResearchDifficulty.Hardcore,text,"F8");

        Assert.True(presentation.Available);
        var allText=string.Join("\n",SectionText(presentation.Detail.Sections));
        Assert.Contains("Species",allText);
        Assert.Contains("Tulip",allText);
        Assert.Contains("Restricted by research difficulty",allText);
        Assert.DoesNotContain("2n",allText,StringComparison.Ordinal);
        Assert.DoesNotContain("%",allText,StringComparison.Ordinal);
        Assert.DoesNotContain("×",allText,StringComparison.Ordinal);
        Assert.DoesNotContain("F / F",allText,StringComparison.Ordinal);
        Assert.DoesNotContain("Flower Color: F",allText,StringComparison.Ordinal);
        Assert.DoesNotContain("GrowthRate",allText,StringComparison.Ordinal);
        Assert.DoesNotContain("#FF5000",allText,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Orange Red",allText);
        Assert.NotNull(presentation.Detail.Note);
        Assert.Contains("limited by the current research difficulty",presentation.Detail.Note,StringComparison.Ordinal);
        Assert.NotNull(presentation.TooltipSuffix);
        Assert.DoesNotContain("2n",presentation.TooltipSuffix,StringComparison.Ordinal);
        Assert.DoesNotContain("%",presentation.TooltipSuffix,StringComparison.Ordinal);
        Assert.DoesNotContain("F / F",presentation.TooltipSuffix,StringComparison.Ordinal);
        Assert.Contains("Genotype: Restricted by research difficulty",presentation.TooltipSuffix,StringComparison.Ordinal);
    }

    [Fact]
    public void ActualGenotypeVisibilityFollowsDifficultyWithoutMasteredDependencyAndPreservesKnowledge()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var tulip=core.InitialMaterials.Create(B2TestSupport.SpeciesId("tulip"));
        var tracked=B2TestSupport.TrackMaterial(core,tulip,"tulip-1",1);
        var state=new CodexSaveState();
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,tracked,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        Assert.Empty(state.Detections);
        var session=new CodexSession();
        session.LoadHost(state,true,"session-1");
        var lookup=B2TestSupport.Lookup(tracked);

        var normal=CodexPresentation.BuildMaterial(lookup,"Tulip Seeds",catalog,core.Query,session.State,
            session.State!.Difficulty,text,"F8");
        var normalText=string.Join("\n",SectionText(normal.Detail.Sections));
        Assert.Contains("F/F",normalText,StringComparison.Ordinal);
        Assert.DoesNotContain("Flower Color: F / F",normalText,StringComparison.Ordinal);
        Assert.Contains("Genotype: Known",normal.TooltipSuffix,StringComparison.Ordinal);
        Assert.DoesNotContain("Not yet mastered",normalText,StringComparison.Ordinal);

        // 历史 Mastered 记录存在时仍不能绕过困难/硬核权限。
        Assert.True(CodexDiscovery.RecordDetection(state,"tulip-1",tracked,catalog,core.Query));
        Assert.Equal(CodexMutationResult.Applied,session.SetDifficulty(ResearchDifficulty.Hard));
        var hard=CodexPresentation.BuildMaterial(lookup,"Tulip Seeds",catalog,core.Query,session.State,
            session.State.Difficulty,text,"F8");
        var hardText=string.Join("\n",SectionText(hard.Detail.Sections));
        Assert.DoesNotContain("Flower Color: F / F",hardText,StringComparison.Ordinal);
        Assert.DoesNotContain("F/F",hardText,StringComparison.Ordinal);
        Assert.Contains("Restricted by research difficulty",hardText,StringComparison.Ordinal);
        Assert.DoesNotContain("F / F",hard.TooltipSuffix,StringComparison.Ordinal);

        Assert.Equal(CodexMutationResult.Applied,session.SetDifficulty(ResearchDifficulty.Hardcore));
        Assert.NotEmpty(session.State!.Genotypes);
        Assert.NotEmpty(session.State.Alleles);
        var hardcore=CodexPresentation.BuildMaterial(lookup,"Tulip Seeds",catalog,core.Query,session.State,
            session.State.Difficulty,text,"F8");
        var hardcoreText=string.Join("\n",SectionText(hardcore.Detail.Sections));
        Assert.DoesNotContain("Flower Color: F / F",hardcoreText,StringComparison.Ordinal);
        Assert.DoesNotContain("F/F",hardcoreText,StringComparison.Ordinal);
        Assert.Contains("Restricted by research difficulty",hardcoreText,StringComparison.Ordinal);
        Assert.DoesNotContain("F / F",hardcore.TooltipSuffix,StringComparison.Ordinal);

        Assert.Equal(CodexMutationResult.Applied,session.SetDifficulty(ResearchDifficulty.Casual));
        Assert.NotEmpty(session.State.Genotypes);
        var casual=CodexPresentation.BuildMaterial(lookup,"Tulip Seeds",catalog,core.Query,session.State,
            session.State.Difficulty,text,"F8");
        var casualText=string.Join("\n",SectionText(casual.Detail.Sections));
        Assert.Contains("F/F",casualText,StringComparison.Ordinal);
        Assert.DoesNotContain("Flower Color: F / F",casualText,StringComparison.Ordinal);
    }

    [Fact]
    public void NonGeneticAndUnavailableLookupsKeepVanillaTooltipAndDistinctStates()
    {
        var text=B2TestSupport.EnglishText();
        var statuses=new[]
        {
            HostMaterialLookupStatus.Unbound,HostMaterialLookupStatus.InvalidBinding,
            HostMaterialLookupStatus.ForeignSave,HostMaterialLookupStatus.MissingMaterial,
            HostMaterialLookupStatus.InactiveMaterial,HostMaterialLookupStatus.QuantityMismatch,
            HostMaterialLookupStatus.MappingMismatch,HostMaterialLookupStatus.Unauthorized,
            HostMaterialLookupStatus.Unavailable,HostMaterialLookupStatus.UnsupportedEntity
        };
        var labels=new HashSet<string>(StringComparer.Ordinal);
        foreach(var status in statuses)
        {
            var lookup=new HostMaterialEntityLookup(status);
            var presentation=CodexPresentation.BuildMaterial(lookup,"Stone",null,null,null,
                ResearchDifficulty.Normal,text,"F8");
            Assert.False(presentation.Available);
            Assert.Null(presentation.TooltipSuffix);
            Assert.False(presentation.Detail.HasSections);
            Assert.False(string.IsNullOrWhiteSpace(presentation.Detail.StatusLabel));
            Assert.False(string.IsNullOrWhiteSpace(presentation.Detail.Note));
            Assert.DoesNotContain("StardewGenetics.",presentation.Detail.Note,StringComparison.Ordinal);
            labels.Add(presentation.Detail.StatusLabel);
        }
        Assert.True(labels.Count>=4);
        var unbound=CodexPresentation.BuildMaterial(new HostMaterialEntityLookup(HostMaterialLookupStatus.Unbound),
            "Stone",null,null,null,ResearchDifficulty.Normal,text,null);
        Assert.Equal("No genetic binding",unbound.Detail.StatusLabel);
        Assert.Contains("vanilla",unbound.Detail.Note,StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CodexViewModelSupportsCategorySearchLevelFilterAndDetailSelection()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var state=new CodexSaveState();
        var parsnip=B2TestSupport.TrackMaterial(core,core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip")),
            "parsnip-1",1);
        var tulip=B2TestSupport.TrackMaterial(core,core.InitialMaterials.Create(B2TestSupport.SpeciesId("tulip")),
            "tulip-1",1);
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,parsnip,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,tulip,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        var session=new CodexSession();
        session.LoadHost(state,true,"session-1");
        var config=new BaseConfig();
        var sharedChanges=0;
        var configChanges=0;
        var viewModel=new CodexViewModel(session,catalog,core.Query,config,text,
            ()=>sharedChanges++,()=>configChanges++);
        var changes=new List<string?>();
        viewModel.PropertyChanged+=(_,args)=>changes.Add(args.PropertyName);

        Assert.Equal("Genetics Codex",viewModel.Title);
        Assert.True(viewModel.HasEntries);
        Assert.False(viewModel.IsEmpty);
        Assert.Contains(viewModel.Entries,entry=>entry.Title=="Parsnip");
        Assert.Contains(viewModel.Entries,entry=>entry.Title=="Tulip");
        Assert.Contains(viewModel.Entries,entry=>entry.Data.Kind==CodexEntryKind.Trait);
        Assert.Contains(viewModel.Entries,entry=>entry.Data.Kind==CodexEntryKind.Ploidy);
        Assert.Equal(string.Empty,viewModel.EmptyMessage);
        Assert.True(viewModel.HasSelection);

        viewModel.SelectCategory(viewModel.Categories.Single(option=>option.Category==CodexCategory.Traits));
        Assert.NotEmpty(viewModel.Entries);
        Assert.All(viewModel.Entries,entry=>Assert.Equal(CodexEntryKind.Trait,entry.Data.Kind));
        Assert.Contains(nameof(CodexViewModel.Entries),changes);

        viewModel.SelectCategory(viewModel.Categories.Single(option=>option.Category==CodexCategory.Ploidy));
        Assert.NotEmpty(viewModel.Entries);
        Assert.All(viewModel.Entries,entry=>Assert.Equal(CodexEntryKind.Ploidy,entry.Data.Kind));

        viewModel.SelectCategory(viewModel.Categories.Single(option=>option.Category==CodexCategory.Genotypes));
        // R05：普通/休闲合法观察已同步掌握完整基因型，图鉴基因型分类不再为空。
        Assert.NotEmpty(viewModel.Entries);
        Assert.All(viewModel.Entries,entry=>Assert.Equal(CodexEntryKind.Genotype,entry.Data.Kind));

        viewModel.SelectCategory(viewModel.Categories.Single(option=>option.Category==CodexCategory.All));
        viewModel.SearchText="tulip";
        Assert.True(viewModel.HasEntries);
        Assert.All(viewModel.Entries,entry=>Assert.Contains("Tulip",entry.Data.SearchText,
            StringComparison.OrdinalIgnoreCase));
        viewModel.SearchText="no-such-record-xyz";
        Assert.True(viewModel.IsEmpty);
        Assert.Equal("No records match the current search or filters.",viewModel.EmptyMessage);
        viewModel.SearchText="";
        Assert.NotEmpty(viewModel.Entries);

        viewModel.SelectLevel(viewModel.LevelFilters.Single(option=>option.Level==KnowledgeLevel.Mastered));
        Assert.NotEmpty(viewModel.Entries);
        Assert.All(viewModel.Entries,entry=>Assert.Equal(KnowledgeLevel.Mastered,entry.Data.Level));
        viewModel.SelectLevel(viewModel.LevelFilters.Single(option=>option.Level==KnowledgeLevel.Observed));
        Assert.NotEmpty(viewModel.Entries);
        Assert.All(viewModel.Entries,entry=>Assert.Equal(KnowledgeLevel.Observed,entry.Data.Level));
        viewModel.SelectLevel(viewModel.LevelFilters.Single(option=>option.Level==null));

        var first=viewModel.Entries[0];
        viewModel.SelectEntry(first);
        Assert.Equal(first.Title,viewModel.SelectedEntryTitle);
        Assert.True(viewModel.HasSelection);
        viewModel.SelectEntry(null);
        Assert.Equal(first.Title,viewModel.SelectedEntryTitle);
        Assert.DoesNotContain(viewModel.HelpLines,line=>string.IsNullOrWhiteSpace(line));
        Assert.Equal(4,viewModel.HelpLines.Count);
        Assert.Contains("F7",viewModel.KeyHelpText,StringComparison.Ordinal);
        Assert.Contains("LeftShift",viewModel.KeyHelpText,StringComparison.Ordinal);

        // Local preferences are migrated to GMCM/config.json; the codex view model no longer toggles them.
        Assert.Equal(0,configChanges);
        Assert.True(config.ShowGeneticTooltips);
        Assert.True(config.ShowInspectHints);
        Assert.Equal("Normal",session.State!.Difficulty.ToString());
        Assert.Equal(0,sharedChanges);

        foreach(var value in viewModel.Entries.SelectMany(entry=>new[]{entry.Title,entry.Subtitle,entry.StatusLabel,
                     entry.DisplayLine,entry.Data.SearchText}.Concat(SectionText(entry.Data.Sections))))
        {
            Assert.DoesNotContain("StardewGenetics.",value,StringComparison.Ordinal);
            Assert.DoesNotContain("{",value,StringComparison.Ordinal);
        }
    }

    [Fact]
    public void DifficultySwitchThroughViewModelRebuildsVisibilityAndPreservesKnowledge()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var state=new CodexSaveState();
        var tulipRecord=core.InitialMaterials.Create(B2TestSupport.SpeciesId("tulip"));
        var tulip=B2TestSupport.TrackMaterial(core,tulipRecord,"tulip-1",1);
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,tulip,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        Assert.True(CodexDiscovery.RecordDetection(state,"tulip-1",tulip,catalog,core.Query));
        var session=new CodexSession();
        session.LoadHost(state,true,"session-1");
        var config=new BaseConfig();
        var sharedChanges=0;
        var viewModel=new CodexViewModel(session,catalog,core.Query,config,text,()=>sharedChanges++);

        var allNormal=string.Join("\n",viewModel.Entries.SelectMany(entry=>
            new[]{entry.Title,entry.Subtitle,entry.Data.SearchText}.Concat(SectionText(entry.Data.Sections))));
        Assert.Contains("2n",allNormal,StringComparison.Ordinal);
        Assert.Contains("Flower Color: F / F",allNormal,StringComparison.Ordinal);
        Assert.Contains(viewModel.Entries,entry=>entry.Data.Kind==CodexEntryKind.Genotype);

        viewModel.SelectDifficulty(viewModel.DifficultyOptions
            .Single(option=>option.Difficulty==ResearchDifficulty.Hardcore));
        Assert.Equal(1,sharedChanges);
        Assert.Equal(ResearchDifficulty.Hardcore,session.State!.Difficulty);
        Assert.Single(session.State.Genotypes);
        Assert.Single(session.State.Detections);
        var allHardcore=string.Join("\n",viewModel.Entries.SelectMany(entry=>
            new[]{entry.Title,entry.Subtitle,entry.Data.SearchText}.Concat(SectionText(entry.Data.Sections))));
        Assert.DoesNotContain("2n",allHardcore,StringComparison.Ordinal);
        Assert.DoesNotContain("F / F",allHardcore,StringComparison.Ordinal);
        Assert.DoesNotContain(viewModel.Entries,entry=>entry.Data.Kind==CodexEntryKind.Genotype);
        Assert.DoesNotContain(viewModel.Entries,entry=>entry.Data.Kind==CodexEntryKind.Ploidy);
        viewModel.SearchText="F / F";
        Assert.True(viewModel.IsEmpty);
        viewModel.SearchText="";
        Assert.True(viewModel.CanChangeDifficulty);

        viewModel.SelectDifficulty(viewModel.DifficultyOptions
            .Single(option=>option.Difficulty==ResearchDifficulty.Casual));
        Assert.Equal(ResearchDifficulty.Casual,session.State.Difficulty);
        Assert.Contains(viewModel.Entries,entry=>entry.Data.Kind==CodexEntryKind.Genotype);
        Assert.Contains("2n",string.Join("\n",viewModel.Entries.SelectMany(entry=>
            SectionText(entry.Data.Sections))),StringComparison.Ordinal);
    }

    [Fact]
    public void GuestViewModelIsReadOnlyAndLocalPreferencesNeverOverrideHostDifficulty()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var state=new CodexSaveState();
        var parsnip=B2TestSupport.TrackMaterial(core,core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip")),
            "parsnip-1",1);
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,parsnip,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        var host=new CodexSession();
        host.LoadHost(state,true,"session-host");
        Assert.Equal(CodexMutationResult.Applied,host.SetDifficulty(ResearchDifficulty.Hard));
        var snapshot=host.CreateHostSnapshot()!;

        var guest=new CodexSession();
        guest.LoadGuest();
        var config=new BaseConfig();
        var guestWaiting=new CodexViewModel(guest,catalog,core.Query,config,text);
        Assert.True(guestWaiting.IsEmpty);
        Assert.Equal("Waiting for shared knowledge from the host...",guestWaiting.EmptyMessage);
        Assert.False(guestWaiting.CanChangeDifficulty);
        Assert.True(guestWaiting.IsGuestReadOnly);
        Assert.All(guestWaiting.DifficultyOptions,option=>Assert.False(option.Selected));
        Assert.Equal("Unknown",guestWaiting.CurrentDifficultyName);
        guestWaiting.SelectDifficulty(guestWaiting.DifficultyOptions[0]);
        Assert.Null(guest.State);
        Assert.DoesNotContain(guestWaiting.Entries,entry=>entry.Title=="Parsnip");

        Assert.Equal(CodexMutationResult.Applied,guest.ApplyGuestSnapshot(snapshot));
        var viewModel=new CodexViewModel(guest,catalog,core.Query,config,text);
        Assert.False(viewModel.CanChangeDifficulty);
        Assert.True(viewModel.IsGuestReadOnly);
        Assert.Equal("Hard",viewModel.CurrentDifficultyName);
        Assert.Contains("synchronized from the host",viewModel.SyncStatusText,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Only the host can change",viewModel.DifficultyNote,StringComparison.Ordinal);
        Assert.True(viewModel.DifficultyOptions.Single(option=>option.Difficulty==ResearchDifficulty.Hard).Selected);
        Assert.NotEmpty(viewModel.Entries);
        var before=CodexSaveStateCodec.Encode(guest.State!);
        viewModel.SelectDifficulty(viewModel.DifficultyOptions
            .Single(option=>option.Difficulty==ResearchDifficulty.Casual));
        Assert.Equal(before,CodexSaveStateCodec.Encode(guest.State!));
        Assert.Equal(ResearchDifficulty.Hard,guest.State!.Difficulty);
        Assert.True(viewModel.DifficultyOptions.Single(option=>option.Difficulty==ResearchDifficulty.Hard).Selected);

        Assert.True(config.ShowGeneticTooltips);
        Assert.Equal(before,CodexSaveStateCodec.Encode(guest.State!));
        Assert.Equal(ResearchDifficulty.Hard,guest.State.Difficulty);
    }

    [Fact]
    public void HoverSummaryPrioritizesThreeFilteredTraitsWithoutRemovingDetailRows()
    {
        var details=new[]
        {
            new CodexPresentation.VisiblePhenotypeRow("core.aroma","Aroma","A"),
            new CodexPresentation.VisiblePhenotypeRow("core.market_value_multiplier","Value","V"),
            new CodexPresentation.VisiblePhenotypeRow("core.growth_speed","Growth","G"),
            new CodexPresentation.VisiblePhenotypeRow("core.yield_bonus","Yield","Y"),
            new CodexPresentation.VisiblePhenotypeRow("core.regrowth_speed","Regrowth","R")
        };
        var phenotype=new CodexPresentation.PhenotypePresentation(
            details.Select(detail=>new PresentationRow(detail.Label,detail.Value)).ToArray(),
            details.Select(detail=>detail.Label+" "+detail.Value).ToArray(),details);
        Assert.Equal(new[]{"Growth G","Yield Y","Value V"},CodexPresentation.SelectHoverTraitParts(phenotype));
        Assert.Equal(5,phenotype.Rows.Count);
        Assert.Equal(5,phenotype.Details.Count);
    }

}
