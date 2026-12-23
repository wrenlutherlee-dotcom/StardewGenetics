using System.Text.RegularExpressions;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class AlphaR03R2UiAndInspectTests
{
    private static string ReadFile(params string[] parts)=>
        File.ReadAllText(Path.Combine(new[]{B2TestSupport.RepoRoot()}.Concat(parts).ToArray()));

    private static int CountTags(string text,string tag) =>
        tag.StartsWith("</",StringComparison.Ordinal)
            ? Regex.Matches(text,Regex.Escape(tag)).Count
            : Regex.Matches(text,Regex.Escape(tag)+@"(?=[\s>])").Count;

    [Fact]
    public void MaterialInspectGateRejectsUnboundInvalidAndUnresolvedTargets()
    {
        Assert.False(MaterialInspectEntry.Evaluate(null).Allowed);
        Assert.Equal(MaterialInspectDecision.NoTargetMessageKey,MaterialInspectEntry.Evaluate(null).MessageKey);
        var rejected=new[]
        {
            HostMaterialLookupStatus.Unbound,HostMaterialLookupStatus.UnsupportedEntity,
            HostMaterialLookupStatus.InvalidBinding,HostMaterialLookupStatus.ForeignSave,
            HostMaterialLookupStatus.MissingMaterial,HostMaterialLookupStatus.InactiveMaterial,
            HostMaterialLookupStatus.QuantityMismatch,HostMaterialLookupStatus.MappingMismatch,
            HostMaterialLookupStatus.Unauthorized,HostMaterialLookupStatus.Unavailable
        };
        foreach(var status in rejected)
        {
            var decision=MaterialInspectEntry.Evaluate(new HostMaterialEntityLookup(status));
            Assert.False(decision.Allowed,$"{status} must not open genetic details.");
            Assert.False(string.IsNullOrWhiteSpace(decision.MessageKey),status.ToString());
            Assert.Contains(decision.MessageKey,new[]
            {
                MaterialInspectDecision.UnboundMessageKey,MaterialInspectDecision.InvalidMessageKey,
                MaterialInspectDecision.UnsupportedMessageKey,MaterialInspectDecision.UnauthorizedMessageKey,
                MaterialInspectDecision.UnavailableMessageKey
            });
        }
        // Available without a resolved committed material must still be rejected (no blank detail menu).
        Assert.False(MaterialInspectEntry.Evaluate(new HostMaterialEntityLookup(
            HostMaterialLookupStatus.Available)).Allowed);
        // An ordinary tool/weapon/mineral/wood/stone lookup resolves to Unbound in Host.
        var unbound=MaterialInspectEntry.Evaluate(new HostMaterialEntityLookup(
            HostMaterialLookupStatus.Unbound,ObjectId:"(T)Axe",EntityKind:HostMaterialEntityKind.Item));
        Assert.False(unbound.Allowed);
        Assert.Equal(MaterialInspectDecision.UnboundMessageKey,unbound.MessageKey);
    }

    [Fact]
    public void MaterialInspectGateAllowsBoundMaterialEvenWhenVisibilityIsRestricted()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var material=B2TestSupport.TrackMaterial(core,
            core.InitialMaterials.Create(B2TestSupport.SpeciesId("tulip")),"tulip-1",1);
        var lookup=B2TestSupport.Lookup(material);
        var decision=MaterialInspectEntry.Evaluate(lookup);
        Assert.True(decision.Allowed);
        Assert.Equal(HostMaterialLookupStatus.Available,decision.Status);
        Assert.True(MaterialInspectEntry.IsInspectable(lookup));

        // Research difficulty only restricts displayed fields; it must never reject legal inspection.
        var state=new CodexSaveState{Difficulty=ResearchDifficulty.Hardcore};
        var restricted=CodexPresentation.BuildMaterial(lookup,"Tulip Seeds",catalog,core.Query,state,
            ResearchDifficulty.Hardcore,text,"F8");
        Assert.True(restricted.Available);
        string restrictedText=string.Join("\n",restricted.Detail.Sections.SelectMany(section=>section.Rows)
            .SelectMany(row=>new[]{row.Label,row.Value}));
        Assert.Contains("Restricted by research difficulty",restrictedText,StringComparison.Ordinal);
    }

    [Fact]
    public void RealHostLookupAllowsBoundSeedHarvestAndPlantAndRejectsOrdinaryOrStaleTargets()
    {
        var (core,_)=B2TestSupport.LoadOfficial();
        const string saveId="r03r2-save";
        const string materialId="r03r2-material";
        var save=core.CreateSave(saveId);
        save.Lifecycle.Track(core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip")) with {MaterialId=null},
            materialId,1,new GeneticTime("game:r03r2",1),"create-r03r2");
        var binding=MaterialBindingCodec.Encode(new MaterialBinding(1,saveId,materialId));
        TrackedMaterial? Find(string id)=>save.Lifecycle.Find(id);

        foreach(string ordinary in new[]{"(T)Axe","(W)1","(O)390","(O)72"})
        {
            var lookup=HostMaterialEntityLookupLogic.ResolveItem(null,ordinary,1,saveId,core.Bindings,Find);
            Assert.Equal(HostMaterialLookupStatus.Unbound,lookup.Status);
            Assert.False(MaterialInspectEntry.Evaluate(lookup).Allowed);
        }
        var seed=HostMaterialEntityLookupLogic.ResolveItem(binding,"(O)472",1,saveId,core.Bindings,Find);
        Assert.True(seed.Resolved);
        Assert.True(MaterialInspectEntry.Evaluate(seed).Allowed);
        var harvest=HostMaterialEntityLookupLogic.ResolveItem(binding,"(O)24",1,saveId,core.Bindings,Find);
        Assert.True(harvest.Resolved);
        Assert.True(MaterialInspectEntry.Evaluate(harvest).Allowed);
        var plant=HostMaterialEntityLookupLogic.ResolvePlant(binding,"472",saveId,core.Bindings,Find);
        Assert.True(plant.Resolved);
        Assert.True(MaterialInspectEntry.Evaluate(plant).Allowed);

        var invalid=HostMaterialEntityLookupLogic.ResolveItem("not-a-binding","(O)472",1,saveId,core.Bindings,Find);
        Assert.Equal(HostMaterialLookupStatus.InvalidBinding,invalid.Status);
        Assert.False(MaterialInspectEntry.Evaluate(invalid).Allowed);
        var foreign=HostMaterialEntityLookupLogic.ResolveItem(
            MaterialBindingCodec.Encode(new MaterialBinding(1,"other-save",materialId)),"(O)472",1,saveId,
            core.Bindings,Find);
        Assert.Equal(HostMaterialLookupStatus.ForeignSave,foreign.Status);
        Assert.False(MaterialInspectEntry.Evaluate(foreign).Allowed);
        var missing=HostMaterialEntityLookupLogic.ResolveItem(
            MaterialBindingCodec.Encode(new MaterialBinding(1,saveId,"missing")),"(O)472",1,saveId,
            core.Bindings,Find);
        Assert.Equal(HostMaterialLookupStatus.MissingMaterial,missing.Status);
        Assert.False(MaterialInspectEntry.Evaluate(missing).Allowed);
        var quantity=HostMaterialEntityLookupLogic.ResolveItem(binding,"(O)472",2,saveId,core.Bindings,Find);
        Assert.Equal(HostMaterialLookupStatus.QuantityMismatch,quantity.Status);
        Assert.False(MaterialInspectEntry.Evaluate(quantity).Allowed);

        Assert.True(save.Lifecycle.ChangeState(materialId,"core.consumed",
            new GeneticTime("game:r03r2",2),"consume-r03r2","test.consume"));
        var inactive=HostMaterialEntityLookupLogic.ResolveItem(binding,"(O)472",1,saveId,core.Bindings,Find);
        Assert.Equal(HostMaterialLookupStatus.InactiveMaterial,inactive.Status);
        Assert.False(MaterialInspectEntry.Evaluate(inactive).Allowed);
    }

    [Fact]
    public void InspectEntryWiringPreservesTargetResolutionAndDoesNotCreateBindings()
    {
        string gateSource=ReadFile("StardewGenetics.Base","Gameplay","MaterialInspectEntry.cs");
        foreach(var forbidden in new[]{"HostMaterialUse","HostMaterialEligibility","EligibilityLogic",
                    "HostBreeding","HostEngineering","HostGeneBank","BreedingRuntime","EngineeringRuntime"})
            Assert.DoesNotContain(forbidden,gateSource,StringComparison.Ordinal);
        string runtime=ReadFile("StardewGenetics.Base","CodexRuntime.cs");
        int gate=runtime.IndexOf("MaterialInspectEntry.Evaluate(lookup)",StringComparison.Ordinal);
        Assert.True(gate>0);
        int buildStart=runtime.IndexOf("internal MaterialDetailViewModel? BuildMaterialDetail",StringComparison.Ordinal);
        int buildEnd=runtime.IndexOf("private TastingKnowledgeView? ResolveTastingKnowledge",buildStart,
            StringComparison.Ordinal);
        Assert.True(buildStart>0&&buildEnd>buildStart);
        string buildBody=runtime[buildStart..buildEnd];
        Assert.Contains("if(entity==null)",buildBody,StringComparison.Ordinal);
        Assert.Contains("var decision=MaterialInspectEntry.Evaluate(lookup);",buildBody,StringComparison.Ordinal);
        Assert.Contains("if(!decision.Allowed)",buildBody,StringComparison.Ordinal);
        Assert.Contains("message=Text.Text(decision.MessageKey);",buildBody,StringComparison.Ordinal);
        Assert.True(buildBody.IndexOf("MaterialInspectEntry.Evaluate",StringComparison.Ordinal) <
            buildBody.IndexOf("ObserveMaterial",StringComparison.Ordinal),
            "Inspection gate must run before any codex observation side effect.");
        foreach(var forbidden in new[]{"RequestBinding","CreateBinding","TryBindMaterial","SetMaterialBinding"})
            Assert.DoesNotContain(forbidden,buildBody,StringComparison.Ordinal);

        int resolveStart=runtime.IndexOf("internal object? ResolveInspectTarget()",StringComparison.Ordinal);
        int resolveEnd=runtime.IndexOf("private static bool IsLiveInspectedItem",resolveStart,StringComparison.Ordinal);
        Assert.True(resolveStart>0&&resolveEnd>resolveStart);
        string resolveBody=runtime[resolveStart..resolveEnd];
        foreach(var marker in new[]{"Hover.RecentAt(Game1.getMouseX(),Game1.getMouseY())","IsLiveInspectedItem(recentItem)","HoeDirt",
                    "IndoorPot","Game1.player.CurrentItem","IsVanillaInspectMenuOpen()",
                    "ResolveOpenInventoryHoveredItem()"})
            Assert.Contains(marker,resolveBody,StringComparison.Ordinal);
        Assert.Contains("InventoryInspectTarget.Select",runtime,StringComparison.Ordinal);

        string entry=ReadFile("StardewGenetics.Base","ModEntry.cs");
        int tryOpen=entry.IndexOf("private bool TryOpenMaterialDetail",StringComparison.Ordinal);
        int tryOpenEnd=entry.IndexOf("private bool TryOpenGeneBank",tryOpen,StringComparison.Ordinal);
        string tryOpenBody=entry[tryOpen..tryOpenEnd];
        Assert.Contains("codexRuntime.ResolveInspectTarget()",tryOpenBody,StringComparison.Ordinal);
        Assert.Contains("codexRuntime.BuildMaterialDetail(target,out message)",tryOpenBody,StringComparison.Ordinal);
        Assert.Contains("if(detail==null)return false;",tryOpenBody,StringComparison.Ordinal);
        Assert.True(tryOpenBody.IndexOf("if(detail==null)return false;",StringComparison.Ordinal) <
            tryOpenBody.IndexOf("browserUi.OpenMaterialDetail",StringComparison.Ordinal));
        Assert.Contains("Game1.addHUDMessage(new HUDMessage(inspectMessage));",entry,StringComparison.Ordinal);
        Assert.Contains("returnMenu:inventoryOpen?Game1.activeClickableMenu:null",tryOpenBody,StringComparison.Ordinal);
        int openCalls=Regex.Matches(entry,@"browserUi\.OpenMaterialDetail\(").Count;
        Assert.Equal(1,openCalls);

        string tooltip=ReadFile("StardewGenetics.Base","CodexRuntime.cs");
        Assert.Contains("if(lookup.Resolved&&lookup.Material!=null)",tooltip,StringComparison.Ordinal);
        Assert.Contains("codex.inspect.no-target",ReadFile("StardewGenetics.Base","i18n","default.json"),
            StringComparison.Ordinal);
        Assert.Contains("codex.inspect.no-target",ReadFile("StardewGenetics.Base","i18n","zh.json"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void StaleOrExpiredInspectSelectionDoesNotResolveToAnotherTarget()
    {
        long now=100;
        var hover=new HoverTracker(()=>now);
        var item=new object();
        hover.Set(item);
        Assert.Same(item,hover.Recent(60));
        now=200;
        Assert.Null(hover.Recent(60));
        hover.Set(item,10,20);
        Assert.Same(item,hover.RecentAt(10,20));
        Assert.Null(hover.RecentAt(11,20));
        now+=2;
        Assert.Null(hover.RecentAt(10,20));

        var live=new object();
        var removed=new object();
        Assert.True(LiveInspectTarget.IsLiveItem(live,new[]{live},null,null,null));
        Assert.False(LiveInspectTarget.IsLiveItem(removed,new[]{live},null,null,null));
        Assert.False(LiveInspectTarget.IsLiveItem<object>(null,new[]{live},null,null,null));
        var lookup=new HostMaterialEntityLookup(HostMaterialLookupStatus.Unavailable);
        Assert.False(MaterialInspectEntry.Evaluate(lookup).Allowed);
    }

    [Fact]
    public void CodexEntriesWithSameDisplayTitleRemainDistinctByKindAndSubtitle()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        string speciesId=B2TestSupport.SpeciesId("parsnip");
        var species=catalog.Species.First(item=>item.Id==speciesId);
        var schemaRef=species.Schema;
        var schema=catalog.Schemas.First(item=>item.Identity.Id==schemaRef.Id&&
            item.Identity.Version==schemaRef.Version);
        var locus=schema.Loci.First();
        var firstAllele=locus.Alleles.First().Id;
        string secondAllele=locus.Alleles.Skip(1).FirstOrDefault()?.Id??firstAllele;
        var state=new CodexSaveState();
        state.Species.Add(new SpeciesKnowledgeEntry
        {
            SpeciesId=speciesId,SchemaId=schemaRef.Id,SchemaVersion=schemaRef.Version,
            Level=KnowledgeLevel.Observed,ObservedPloidies={2}
        });
        state.Genotypes.Add(new GenotypeKnowledgeEntry
        {
            SpeciesId=speciesId,SchemaId=schemaRef.Id,SchemaVersion=schemaRef.Version,Ploidy=2,
            GenotypeKey="key-a",Level=KnowledgeLevel.Mastered,
            Genes=new List<GenotypeGeneEntry>
            {
                new(){LocusId=locus.Id,Alleles=new List<string>{firstAllele,firstAllele}}
            }
        });
        state.Genotypes.Add(new GenotypeKnowledgeEntry
        {
            SpeciesId=speciesId,SchemaId=schemaRef.Id,SchemaVersion=schemaRef.Version,Ploidy=2,
            GenotypeKey="key-b",Level=KnowledgeLevel.Mastered,
            Genes=new List<GenotypeGeneEntry>
            {
                new(){LocusId=locus.Id,Alleles=new List<string>{firstAllele,secondAllele}}
            }
        });
        var entries=CodexPresentation.BuildCodexEntries(catalog,core.Query,state,
            ResearchDifficulty.Normal,text);
        var speciesEntry=Assert.Single(entries,entry=>entry.Kind==CodexEntryKind.Species);
        var ploidyEntry=Assert.Single(entries,entry=>entry.Kind==CodexEntryKind.Ploidy);
        Assert.Equal(speciesEntry.Title,ploidyEntry.Title);
        Assert.NotEqual(speciesEntry.KindLabel,ploidyEntry.KindLabel);
        Assert.NotEqual(speciesEntry.Key,ploidyEntry.Key);
        var speciesItem=new CodexEntryItem(speciesEntry);
        var ploidyItem=new CodexEntryItem(ploidyEntry);
        Assert.Contains(speciesEntry.KindLabel,speciesItem.DisplayLine,StringComparison.Ordinal);
        Assert.Contains(ploidyEntry.KindLabel,ploidyItem.DisplayLine,StringComparison.Ordinal);
        Assert.NotEqual(speciesItem.DisplayLine,ploidyItem.DisplayLine);

        var genotypes=entries.Where(entry=>entry.Kind==CodexEntryKind.Genotype).ToArray();
        Assert.True(genotypes.Length==2,"Expected two distinct genotype records.");
        Assert.Equal(genotypes[0].Title,genotypes[1].Title);
        Assert.NotEqual(genotypes[0].Key,genotypes[1].Key);
        Assert.NotEqual(genotypes[0].Subtitle,genotypes[1].Subtitle);
        Assert.NotEqual(new CodexEntryItem(genotypes[0]).DisplayLine,
            new CodexEntryItem(genotypes[1]).DisplayLine);
    }

    private sealed record TagToken(string Tag,IReadOnlyDictionary<string,string> Attributes,bool SelfClosing);

    private static List<TagToken> ParseTags(string text)
    {
        string normalized=text.Replace("{<>","{[]}",StringComparison.Ordinal).Replace("<>","[]",StringComparison.Ordinal);
        var tokens=new List<TagToken>();
        foreach(Match match in Regex.Matches(normalized,@"<[^>]+>"))
        {
            string raw=match.Value;
            if(raw.StartsWith("</",StringComparison.Ordinal))
            {
                tokens.Add(new TagToken("/"+raw[2..].Trim().TrimEnd('>').Trim(),new Dictionary<string,string>(),false));
                continue;
            }
            var head=Regex.Match(raw,@"^<([A-Za-z0-9-]+)");
            if(!head.Success)continue;
            var attrs=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach(Match attr in Regex.Matches(raw,@"([A-Za-z0-9_*:-]+)=""([^""]*)"""))
                attrs[attr.Groups[1].Value]=attr.Groups[2].Value;
            tokens.Add(new TagToken(head.Groups[1].Value,attrs,raw.EndsWith("/>",StringComparison.Ordinal)));
        }
        return tokens;
    }

    [Fact]
    public void AllViewsUseResponsiveRootsScrollbarGuttersAndSingleStretchPerHorizontalRow()
    {
        string viewDir=Path.Combine(B2TestSupport.BaseDirectory(),"assets","views");
        foreach(string path in Directory.GetFiles(viewDir,"*.sml"))
        {
            string fileName=Path.GetFileName(path);
            string text=File.ReadAllText(path);
            Assert.Equal(CountTags(text,"<lane"),CountTags(text,"</lane>"));
            Assert.Equal(CountTags(text,"<frame"),CountTags(text,"</frame>"));
            Assert.Equal(CountTags(text,"<scrollable"),CountTags(text,"</scrollable>"));
            foreach(Match scroll in Regex.Matches(text,@"<scrollable\b[^>]*>"))
            {
                Assert.DoesNotMatch(@"\s(margin|padding|opacity|background)\s*=",scroll.Value);
                Assert.Contains("scrollbar-margin=",scroll.Value,StringComparison.Ordinal);
                Assert.DoesNotContain("scrollbar-visibility=",scroll.Value,StringComparison.Ordinal);
            }
            var tokens=ParseTags(text);
            Assert.NotEmpty(tokens);
            Assert.Equal("frame",tokens[0].Tag);
            Assert.True(tokens[0].Attributes.TryGetValue("layout",out var rootLayout),
                $"{fileName} root frame is missing layout constraints.");
            Assert.Matches(@"%\[[0-9]+\.\.[0-9]+\]",rootLayout!);

            var stack=new Stack<TagToken>();
            var children=new Dictionary<TagToken,List<TagToken>>();
            foreach(var token in tokens)
            {
                if(token.Tag.StartsWith("/",StringComparison.Ordinal))
                {
                    if(stack.Count>0)stack.Pop();
                    continue;
                }
                if(stack.Count>0)
                {
                    var parent=stack.Peek();
                    if(!children.TryGetValue(parent,out var list))
                    {
                        list=new List<TagToken>();
                        children[parent]=list;
                    }
                    list.Add(token);
                }
                if(!token.SelfClosing)stack.Push(token);
            }
            foreach(var pair in children)
            {
                var parent=pair.Key;
                if(!string.Equals(parent.Tag,"lane",StringComparison.OrdinalIgnoreCase))continue;
                string orientation=parent.Attributes.TryGetValue("orientation",out var orientationValue)
                    ?orientationValue.ToLowerInvariant()
                    :"horizontal";
                if(orientation!="horizontal")continue;
                int widthStretch=pair.Value.Count(child=>
                    child.Attributes.TryGetValue("layout",out var layout)&&
                    Regex.IsMatch(layout,@"^stretch(\s|\[|$)"));
                Assert.True(widthStretch<=1,$"{fileName} has {widthStretch} width-stretch children in one horizontal lane.");
            }
        }
    }

    [Fact]
    public void GeneBankLayoutKeepsDetailsActionsAndHelpInsidePanelAndGuardsSelectionActions()
    {
        string view=ReadFile("StardewGenetics.Base","assets","views","GeneBank.sml");
        Assert.Contains("layout=\"96%[720..1440] 88%[360..900]\"",view,StringComparison.Ordinal);
        Assert.Contains("padding=\"6, 6, 56, 12\"",view,StringComparison.Ordinal);
        Assert.Contains("scrollbar-margin=\"4, 0, 0, 0\"",view,StringComparison.Ordinal);
        Assert.Contains("scrollbar-margin=\"-48, 0, 0, 0\"",view,StringComparison.Ordinal);
        int selectionGuard=view.IndexOf("<lane *if={HasSelection}",StringComparison.Ordinal);
        Assert.True(selectionGuard>0);
        foreach(string marker in new[]{"WithdrawStackLabel","WithdrawOneLabel","WithdrawQuantityText",
                    "FavoriteToggleLabel","ProtectLabel","CompareToggleLabel","BatchToggleLabel"})
            Assert.True(view.IndexOf(marker,selectionGuard,StringComparison.Ordinal)>selectionGuard,marker);
        int compareGuard=view.IndexOf("*if={HasComparison}",StringComparison.Ordinal);
        Assert.True(compareGuard>0);
        Assert.True(view.IndexOf("CompareClearLabel",compareGuard,StringComparison.Ordinal)>compareGuard);
        int batchGuard=view.IndexOf("*if={HasBatchSelection}",StringComparison.Ordinal);
        Assert.True(batchGuard>0);
        Assert.True(view.IndexOf("WithdrawBatchLabel",batchGuard,StringComparison.Ordinal)>batchGuard);
        int rightStart=view.IndexOf("text={DetailHeader}",StringComparison.Ordinal);
        int rightScroll=view.IndexOf("<scrollable",rightStart,StringComparison.Ordinal);
        Assert.True(rightStart>0&&rightScroll>rightStart);
        foreach(string marker in new[]{"SelectedSections","CompareHeader","MergeAllLabel","PendingConfirmationText",
                    "ReadOnlyReason","SourceStatusText","StatusMessage","HelpText"})
            Assert.True(view.IndexOf(marker,rightScroll,StringComparison.Ordinal)>rightScroll,marker);
        Assert.Contains("padding=\"0, 0, 48, 0\"",view,StringComparison.Ordinal);
        Assert.DoesNotContain("layout=\"stretch stretch\" margin=\"0, 0, 0, 4\">",view,StringComparison.Ordinal);
    }

    [Fact]
    public void CodexRemovesDifficultyEditorKeepsCompactStatusAndScrollableFilters()
    {
        string view=ReadFile("StardewGenetics.Base","assets","views","Codex.sml");
        Assert.Contains("layout=\"96%[560..1280] 88%[300..900]\"",view,StringComparison.Ordinal);
        Assert.DoesNotContain("*if={ShowDifficultyControls}",view,StringComparison.Ordinal);
        Assert.DoesNotContain("DifficultyOptions",view,StringComparison.Ordinal);
        Assert.DoesNotContain("SelectDifficulty",view,StringComparison.Ordinal);
        Assert.DoesNotContain("CurrentDifficultyDescription",view,StringComparison.Ordinal);
        Assert.Contains("text={DifficultyHeader}",view,StringComparison.Ordinal);
        Assert.Contains("text={CurrentDifficultyName}",view,StringComparison.Ordinal);
        Assert.Contains("text={DifficultyNote}",view,StringComparison.Ordinal);
        Assert.Contains("text={SyncStatusText}",view,StringComparison.Ordinal);
        Assert.DoesNotContain("stretch 150px",view,StringComparison.Ordinal);
        int leftScroll=view.IndexOf("<scrollable layout=\"stretch stretch\" peeking=\"64\"",StringComparison.Ordinal);
        Assert.True(leftScroll>0);
        int footer=view.IndexOf("layout=\"100% content\" margin=\"0, 8, 0, 0\"",leftScroll,StringComparison.Ordinal);
        Assert.True(footer>leftScroll);
        Assert.True(view.IndexOf("click=|^OpenGeneBank()|",footer,StringComparison.Ordinal)>footer);
        Assert.True(view.IndexOf("click=|^OpenVarietiesPage()|",footer,StringComparison.Ordinal)>footer);
        int filterEnd=view.IndexOf("</scrollable>",leftScroll,StringComparison.Ordinal);
        Assert.True(filterEnd>leftScroll&&filterEnd<footer);
        foreach(string marker in new[]{"*repeat={Categories}","*repeat={LevelFilters}","*repeat={UseFilters}",
                    "*repeat={MinGradeFilters}","*repeat={EvaluationStatusFilters}","*repeat={UseSortOptions}"})
            Assert.True(view.IndexOf(marker,leftScroll,StringComparison.Ordinal) is > 0 &&
                view.IndexOf(marker,leftScroll,StringComparison.Ordinal)<filterEnd,marker);
        Assert.Contains("text={SelectedEntryKindLabel}",view,StringComparison.Ordinal);
        Assert.Contains("padding=\"8, 8, 56, 12\"",view,StringComparison.Ordinal);
        Assert.Contains("scrollbar-margin=\"-48, 0, 0, 0\"",view,StringComparison.Ordinal);
        Assert.Contains("scrollbar-margin=\"4, 0, 0, 0\"",view,StringComparison.Ordinal);
    }

    [Fact]
    public void MenusAnchorCloseButtonInsideRootAndMaterialDetailKeepsHelpInPanel()
    {
        string ui=ReadFile("StardewGenetics.Base","Ui","GeneticsBrowserUi.cs");
        Assert.Contains("MenuCloseButtonOffset=new(-56f,8f)",ui,StringComparison.Ordinal);
        Assert.Contains("ConfigureMenuChrome(controller)",ui,StringComparison.Ordinal);
        Assert.Contains("controller.CloseButtonOffset=MenuCloseButtonOffset;",ui,StringComparison.Ordinal);
        Assert.True(Regex.Matches(ui,@"controller\.EnableCloseButton\(\)").Count==1);
        Assert.True(Regex.Matches(ui,@"ConfigureMenuChrome\(controller\)").Count>=6);

        string detail=ReadFile("StardewGenetics.Base","assets","views","MaterialDetail.sml");
        Assert.Contains("layout=\"80%[560..920] 86%[360..720]\"",detail,StringComparison.Ordinal);
        int frameStart=detail.IndexOf("<frame *if={HasSections}",StringComparison.Ordinal);
        int help=detail.IndexOf("text={HelpText}",StringComparison.Ordinal);
        Assert.True(frameStart>0&&help>frameStart);
        Assert.Contains("padding=\"8, 8, 56, 12\"",detail,StringComparison.Ordinal);
        Assert.Contains("scrollbar-margin=\"4, 0, 0, 0\"",detail,StringComparison.Ordinal);
        Assert.Contains("layout=\"100% content\"",detail[Math.Max(0,help-200)..Math.Min(detail.Length,help+20)],
            StringComparison.Ordinal);
    }
}
