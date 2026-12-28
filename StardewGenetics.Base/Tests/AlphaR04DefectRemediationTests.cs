using System.Globalization;
using System.Text.RegularExpressions;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

/// <summary>
/// Alpha R04-A~E 实机缺陷专项回归：取苗谓词分离、Shift 悬浮摘要状态、共享实体身份/列表过滤、
/// 种质资源库四区容器布局与延迟菜单切换、配置/本地化一致性。
/// </summary>
public sealed class AlphaR04DefectRemediationTests
{
    private static string ReadFile(params string[] parts)=>
        File.ReadAllText(Path.Combine(new[]{B2TestSupport.RepoRoot()}.Concat(parts).ToArray()));

    private static (R03EligibilityEnv Env,string Parsnip,string SeedItem) CreateSeedEnv()
    {
        string parsnip=B2TestSupport.SpeciesId("parsnip");
        var env=new R03EligibilityEnv((core,save)=>R03EligibilityEnv.Track(save,core,parsnip,"seed-1",1));
        string seedItem=env.Catalog.Bindings.First(binding=>binding.AdapterId=="stardew"&&
            binding.Role==MaterialRoles.Seed&&binding.SpeciesId==parsnip&&
            binding.CarrierDefinitionId==null&&binding.ObjectId.StartsWith("(O)",StringComparison.Ordinal)).ObjectId;
        return (env,parsnip,seedItem);
    }

    [Fact]
    public void SharedGeneticEntityIdentityUsesOnlyHostResolutionAndExplicitCatalogMappings()
    {
        var (env,_,seedItem)=CreateSeedEnv();
        var resolved=env.LookupItem(seedItem,"seed-1",1);
        Assert.True(resolved.Resolved);
        var material=GeneticEntityIdentity.Classify(resolved,env.Catalog,seedItem);
        Assert.True(material.IsRecognized);
        Assert.True(material.IsResolved);
        Assert.True(material.IsViewable);
        Assert.False(material.IsOrdinaryUnrelated);
        Assert.Equal(GeneticEntityClassification.Material,material.Classification);
        Assert.True(MaterialInspectEntry.Evaluate(resolved).Allowed);

        var unbound=env.LookupItem(seedItem,null,1);
        var unboundIdentity=GeneticEntityIdentity.Classify(unbound,env.Catalog,seedItem);
        Assert.True(unboundIdentity.IsRecognized);
        Assert.False(unboundIdentity.IsResolved);
        Assert.False(unboundIdentity.IsViewable);
        Assert.Equal(GeneticEntityClassification.Material,unboundIdentity.Classification);

        foreach(var status in new[]
                {
                    HostMaterialLookupStatus.InvalidBinding,HostMaterialLookupStatus.ForeignSave,
                    HostMaterialLookupStatus.MissingMaterial,HostMaterialLookupStatus.InactiveMaterial,
                    HostMaterialLookupStatus.QuantityMismatch,HostMaterialLookupStatus.MappingMismatch
                })
        {
            var brokenSeed=new HostMaterialEntityLookup(status,MaterialId:"fake",SpeciesId:env.Catalog.Species[0].Id,
                ObjectId:seedItem,Role:MaterialRoles.Seed,EntityKind:HostMaterialEntityKind.Item);
            var seedIdentity=GeneticEntityIdentity.Classify(brokenSeed,env.Catalog,seedItem);
            Assert.True(seedIdentity.IsRecognized,status.ToString());
            Assert.False(seedIdentity.IsViewable,status.ToString());
            Assert.False(MaterialInspectEntry.Evaluate(brokenSeed).Allowed,status.ToString());

            // 同一损坏状态出现在显式未映射的普通工具上时不得被推断为遗传实体，即使伪造了材料/物种字段。
            var tool=new HostMaterialEntityLookup(status,MaterialId:"fake",SpeciesId:env.Catalog.Species[0].Id,
                ObjectId:"(T)Axe",Role:MaterialRoles.Seed,EntityKind:HostMaterialEntityKind.Item);
            var toolIdentity=GeneticEntityIdentity.Classify(tool,env.Catalog,"(T)Axe");
            Assert.False(toolIdentity.IsRecognized,status.ToString());
            Assert.True(toolIdentity.IsOrdinaryUnrelated,status.ToString());
            Assert.False(toolIdentity.IsViewable,status.ToString());
            Assert.False(MaterialInspectEntry.Evaluate(tool).Allowed,status.ToString());
        }

        var plant=env.LookupPlant("472","seed-1");
        Assert.True(plant.Resolved);
        var plantIdentity=GeneticEntityIdentity.Classify(plant,env.Catalog);
        Assert.True(plantIdentity.IsRecognized);
        Assert.True(plantIdentity.IsResolved);
        Assert.True(plantIdentity.IsViewable);
        Assert.True(plantIdentity.IsPlant);
        Assert.Equal(GeneticEntityClassification.Plant,plantIdentity.Classification);

        var blankCarrier=new HostMaterialEntityLookup(HostMaterialLookupStatus.Unbound,ObjectId:
            BaseOfficialContent.BlankCarrierQualifiedItemId,EntityKind:HostMaterialEntityKind.Item);
        var blankIdentity=GeneticEntityIdentity.Classify(blankCarrier,env.Catalog,
            BaseOfficialContent.BlankCarrierQualifiedItemId);
        Assert.True(blankIdentity.IsRecognized);
        Assert.True(blankIdentity.IsBlankCarrier);
        Assert.True(blankIdentity.IsCarrier);
        Assert.False(blankIdentity.IsViewable);

        var loadedCarrier=new HostMaterialEntityLookup(HostMaterialLookupStatus.Unbound,ObjectId:
            BaseOfficialContent.LoadedCarrierQualifiedItemId,EntityKind:HostMaterialEntityKind.Item);
        var loadedIdentity=GeneticEntityIdentity.Classify(loadedCarrier,env.Catalog,
            BaseOfficialContent.LoadedCarrierQualifiedItemId);
        Assert.True(loadedIdentity.IsRecognized);
        Assert.True(loadedIdentity.IsLoadedCarrier);
        Assert.True(loadedIdentity.IsCarrier);
        Assert.False(loadedIdentity.IsViewable);
    }

    [Fact]
    public void HostEligibilityRejectsOrdinaryToolsWithCorruptBindingsButKeepsMappedMaterialsExplainable()
    {
        var (env,_,seedItem)=CreateSeedEnv();
        var state=env.Current();
        var environment=env.Environment(state);
        foreach(var use in Enum.GetValues<HostMaterialUse>())
        {
            foreach(var status in new[]
                    {
                        HostMaterialLookupStatus.Unbound,HostMaterialLookupStatus.InvalidBinding,
                        HostMaterialLookupStatus.ForeignSave,HostMaterialLookupStatus.MissingMaterial,
                        HostMaterialLookupStatus.InactiveMaterial,HostMaterialLookupStatus.QuantityMismatch,
                        HostMaterialLookupStatus.MappingMismatch,HostMaterialLookupStatus.UnsupportedEntity,
                        HostMaterialLookupStatus.Unavailable
                    })
            {
                var toolLookup=new HostMaterialEntityLookup(status,MaterialId:"fake-material",
                    SpeciesId:env.Catalog.Species[0].Id,ObjectId:"(T)Axe",Role:MaterialRoles.Seed,
                    EntityKind:HostMaterialEntityKind.Item);
                var tool=HostMaterialEligibilityLogic.Evaluate(use,"(T)Axe",toolLookup,environment);
                Assert.False(tool.Relevant,$"{use}/{status}");
                Assert.False(tool.Eligible,$"{use}/{status}");
                Assert.Equal(HostMaterialEligibilityLogic.ReasonUnrelated,tool.ReasonCode);
            }

            var brokenSeedLookup=new HostMaterialEntityLookup(HostMaterialLookupStatus.InvalidBinding,
                ObjectId:seedItem,EntityKind:HostMaterialEntityKind.Item);
            var brokenSeed=HostMaterialEligibilityLogic.Evaluate(use,seedItem,brokenSeedLookup,environment);
            Assert.True(brokenSeed.Relevant,$"{use} must keep explicitly mapped broken material visible");
            Assert.False(brokenSeed.Eligible);
            Assert.Equal(HostMaterialEligibilityLogic.ReasonInvalidBinding,brokenSeed.ReasonCode);
        }
    }

    [Fact]
    public void BaseListRuntimesGuardItemsWithSharedIdentityInsteadOfBroadStatusOrTypeInference()
    {
        string baseDir=Path.Combine(B2TestSupport.RepoRoot(),"StardewGenetics.Base");
        foreach(string file in new[]{"BreedingRuntime.cs","GeneBankRuntime.cs","EngineeringRuntime.cs"})
        {
            string source=File.ReadAllText(Path.Combine(baseDir,file));
            Assert.Contains("GeneticEntityIdentity.Classify",source,StringComparison.Ordinal);
        }
        string hostLogic=ReadFile("StardewGenetics.Host","HostMaterialEligibilityLogic.cs");
        Assert.DoesNotContain("invalidStatus",hostLogic,StringComparison.Ordinal);
        Assert.DoesNotContain("lookup.Status!=HostMaterialLookupStatus.Unbound",hostLogic,
            StringComparison.Ordinal);
        Assert.Contains("explicitMaterialMapping",hostLogic,StringComparison.Ordinal);
        Assert.Contains("resolvedMaterial",hostLogic,StringComparison.Ordinal);
    }

    [Fact]
    public void TooltipRulesDistinguishNoInfoRestrictedQueryFailureRenderFailureAndInputStates()
    {
        var (env,_,seedItem)=CreateSeedEnv();
        var text=B2TestSupport.EnglishText();
        Assert.True(GeneticTooltipRules.ShouldRequest(showTooltips:true,targetRecognized:true));
        Assert.False(GeneticTooltipRules.ShouldRequest(showTooltips:true,targetRecognized:false));
        Assert.False(GeneticTooltipRules.ShouldRequest(showTooltips:false,targetRecognized:true));
        Assert.False(GeneticTooltipRules.ShouldRequest(showTooltips:false,targetRecognized:false));
        var unrecognized=GeneticTooltipRules.InputUnrecognized();
        Assert.Equal(GeneticTooltipState.InputUnrecognized,unrecognized.State);
        Assert.Null(unrecognized.Suffix);
        Assert.Equal(GeneticTooltipState.Hidden,GeneticTooltipRules.Hidden().State);

        var toolLookup=new HostMaterialEntityLookup(HostMaterialLookupStatus.InvalidBinding,ObjectId:"(T)Axe",
            EntityKind:HostMaterialEntityKind.Item);
        var toolIdentity=GeneticEntityIdentity.Classify(toolLookup,env.Catalog,"(T)Axe");
        var hidden=GeneticTooltipRules.ForUnresolved(toolLookup.Status,toolIdentity,text);
        Assert.Equal(GeneticTooltipState.Hidden,hidden.State);
        Assert.Null(hidden.Suffix);

        var mappedLookup=new HostMaterialEntityLookup(HostMaterialLookupStatus.InvalidBinding,ObjectId:seedItem,
            EntityKind:HostMaterialEntityKind.Item);
        var mappedIdentity=GeneticEntityIdentity.Classify(mappedLookup,env.Catalog,seedItem);
        var invalid=GeneticTooltipRules.ForUnresolved(mappedLookup.Status,mappedIdentity,text);
        Assert.Equal(GeneticTooltipState.InvalidBinding,invalid.State);
        Assert.Equal(text.Text(GeneticTooltipRules.InvalidBindingKey),invalid.Suffix);

        var unauthorized=GeneticTooltipRules.ForUnresolved(HostMaterialLookupStatus.Unauthorized,mappedIdentity,text);
        Assert.Equal(GeneticTooltipState.GameplayRestricted,unauthorized.State);
        Assert.Equal(text.Text(GeneticTooltipRules.HostOnlyKey),unauthorized.Suffix);

        var unavailable=GeneticTooltipRules.ForUnresolved(HostMaterialLookupStatus.Unavailable,mappedIdentity,text);
        Assert.Equal(GeneticTooltipState.QueryFailed,unavailable.State);
        Assert.Equal(text.Text(GeneticTooltipRules.UnavailableKey),unavailable.Suffix);

        var unsupported=GeneticTooltipRules.ForUnresolved(HostMaterialLookupStatus.UnsupportedEntity,mappedIdentity,text);
        Assert.Equal(GeneticTooltipState.UnsupportedEntity,unsupported.State);
        Assert.Equal(text.Text(GeneticTooltipRules.UnsupportedKey),unsupported.Suffix);

        var carrierIdentity=GeneticEntityIdentity.Classify(new HostMaterialEntityLookup(
            HostMaterialLookupStatus.Unbound,ObjectId:BaseOfficialContent.LoadedCarrierQualifiedItemId),
            env.Catalog,BaseOfficialContent.LoadedCarrierQualifiedItemId);
        var carrier=GeneticTooltipRules.ForUnresolved(HostMaterialLookupStatus.Unbound,carrierIdentity,text);
        Assert.Equal(GeneticTooltipState.GameplayRestricted,carrier.State);
        Assert.Equal(text.Text(GeneticTooltipRules.CarrierKey),carrier.Suffix);

        var renderFailed=GeneticTooltipRules.ForResolved(false,null,false,text);
        Assert.Equal(GeneticTooltipState.RenderFailed,renderFailed.State);
        Assert.Equal(text.Text(GeneticTooltipRules.RenderFailedKey),renderFailed.Suffix);
        var restrictedOutcome=GeneticTooltipRules.ForResolved(true,"Species: Parsnip",true,text);
        Assert.Equal(GeneticTooltipState.Restricted,restrictedOutcome.State);
        Assert.Equal("Species: Parsnip",restrictedOutcome.Suffix);

        // 受限摘要沿用既有可见性过滤：硬核仅显示受限说明，不能泄露实际基因型。
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var material=B2TestSupport.TrackMaterial(core,core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip")),
            "tooltip-hardcore",1);
        var lookup=B2TestSupport.Lookup(material);
        var presentation=CodexPresentation.BuildMaterial(lookup,"Parsnip Seeds",catalog,core.Query,
            new CodexSaveState{Difficulty=ResearchDifficulty.Hardcore},ResearchDifficulty.Hardcore,text,"F8");
        Assert.True(presentation.Available);
        string restrictedNote=text.Text("material.note.restricted");
        Assert.Equal(restrictedNote,presentation.Detail.Note);
        var hardcore=GeneticTooltipRules.ForResolved(presentation.Available,presentation.TooltipSuffix,true,text);
        Assert.Equal(GeneticTooltipState.Restricted,hardcore.State);
        Assert.Contains(restrictedNote,hardcore.Suffix!,StringComparison.Ordinal);
        Assert.DoesNotContain("Genotype: Known",hardcore.Suffix!,StringComparison.Ordinal);
        Assert.DoesNotContain(presentation.Detail.ItemName+"",hardcore.Suffix!,StringComparison.Ordinal);
    }

    [Fact]
    public void PassiveTooltipHookWiringKeepsInspectKeyAndUsesFinalRenderer()
    {
        string hook=ReadFile("StardewGenetics.Base","Ui","SmapiTooltipHook.cs");
        Assert.DoesNotContain("DescriptionPostfix",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("__args",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("__state",hook,StringComparison.Ordinal);
        Assert.Contains("HoverPrefix(ref StringBuilder text,Item? hoveredItem)",hook,StringComparison.Ordinal);
        Assert.Contains("text=new StringBuilder(combined);",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("summaryModifier",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("ModifierDown",hook,StringComparison.Ordinal);
        Assert.Contains("suffixProvider?.Invoke(hoveredItem)",hook,StringComparison.Ordinal);
        Assert.Contains("GeneticTooltipRules.AppendSummary",hook,StringComparison.Ordinal);
        Assert.Contains("new StringBuilder(combined)",hook,StringComparison.Ordinal);
        string entry=ReadFile("StardewGenetics.Base","ModEntry.cs");
        Assert.DoesNotContain("IsGeneticTooltipSummaryHeld",entry,StringComparison.Ordinal);
        Assert.Contains("codexRuntime.BuildTooltipSuffix,codexRuntime.ResolveTooltipHoveredItem",entry,StringComparison.Ordinal);
        Assert.Contains("inventoryHoverProvider?.Invoke()",hook,StringComparison.Ordinal);
        Assert.Contains("GeneticTooltipRules.MatchesDescription(body,candidate.getDescription())",hook,StringComparison.Ordinal);
        Assert.Contains("parameter.Name==\"hoveredItem\"",hook,StringComparison.Ordinal);
        Assert.Contains("parameter.Name==\"text\"",hook,StringComparison.Ordinal);
        Assert.Contains("summary length=",hook,StringComparison.Ordinal);
        Assert.Contains("priority=Priority.Last",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("RecentAt(",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("modData[",hook,StringComparison.Ordinal);
        Assert.Contains("MatchKey(config.InspectKey,BaseConfig.DefaultInspectKey,e.Button)",entry,StringComparison.Ordinal);
        Assert.Contains("TryOpenMaterialDetail",entry,StringComparison.Ordinal);
        Assert.Contains("SmapiTooltipHook.Install(BaseOfficialContent.OwnerId,codexRuntime.Hover,",entry,
            StringComparison.Ordinal);
        Assert.Contains("helper.Events.Display.RenderedHud+=OnRenderedHud;",entry,StringComparison.Ordinal);
        Assert.Contains("worldCropTooltip?.OnUpdateTicked();",entry,StringComparison.Ordinal);
        Assert.Contains("worldCropTooltip?.Draw(e);",entry,StringComparison.Ordinal);
        Assert.Contains("worldCropTooltip?.AttachHost(api,entityInspection);",entry,StringComparison.Ordinal);
        string world=ReadFile("StardewGenetics.Base","Ui","WorldCropTooltipRuntime.cs");
        Assert.DoesNotContain("SButton.LeftShift",world,StringComparison.Ordinal);
        Assert.DoesNotContain("SButton.RightShift",world,StringComparison.Ordinal);
        Assert.Contains("helper.Input.GetCursorPosition()",world,StringComparison.Ordinal);
        Assert.Contains("cursor.Tile",world,StringComparison.Ordinal);
        Assert.DoesNotContain("cursor.GrabTile",world,StringComparison.Ordinal);
        Assert.Contains("TooltipAvoidance.Draw(e.SpriteBatch,activeSuffix,Game1.smallFont)",world,
            StringComparison.Ordinal);
        Assert.Contains("Game1.activeClickableMenu!=null",world,StringComparison.Ordinal);
        Assert.Contains("config.ShowGeneticTooltips",world,StringComparison.Ordinal);
        Assert.DoesNotContain("ObserveMaterial",world,StringComparison.Ordinal);
        Assert.DoesNotContain("MarkSharedDirty",world,StringComparison.Ordinal);
        string runtime=ReadFile("StardewGenetics.Base","CodexRuntime.cs");
        Assert.Contains("Game1.onScreenMenus.OfType<Toolbar>()",runtime,StringComparison.Ordinal);
        Assert.Contains("button.bounds.Contains(x,y)",runtime,StringComparison.Ordinal);
        Assert.Contains("Game1.player.Items[index]",runtime,StringComparison.Ordinal);
        Assert.Contains("GeneticTooltipRules.ForUnresolved",runtime,StringComparison.Ordinal);
        Assert.Contains("GeneticTooltipRules.ForResolved",runtime,StringComparison.Ordinal);
        Assert.Contains("GeneticTooltipRules.QueryFailed",runtime,StringComparison.Ordinal);
        Assert.Contains("GeneticTooltipRules.RenderFailed",runtime,StringComparison.Ordinal);
        Assert.Contains("GeneticEntityIdentity.Classify(lookup,catalog,item.QualifiedItemId)",runtime,
            StringComparison.Ordinal);
    }

    [Fact]
    public void PassiveSummaryPreservesOriginalTextAndDoesNotAppendTwice()
    {
        Assert.Equal("Vanilla description",GeneticTooltipRules.AppendSummary("Vanilla description",null));
        Assert.Equal("Unrelated text",GeneticTooltipRules.AppendSummary("Unrelated text"," "));
        const string suffix="Species: Parsnip\nPress LeftShift for details";
        string combined=GeneticTooltipRules.AppendSummary("Vanilla description",suffix);
        Assert.Equal("Vanilla description\n"+suffix,combined);
        Assert.Equal(combined,GeneticTooltipRules.AppendSummary(combined,suffix));
        Assert.Equal(suffix,GeneticTooltipRules.AppendSummary(null,suffix));
    }

    [Theory]
    [InlineData("Vanilla description","Vanilla description",true)]
    [InlineData(" Vanilla\n description ","Vanilla description",true)]
    [InlineData("Unrelated text","Vanilla description",false)]
    [InlineData("Vanilla description plus price","Vanilla description",false)]
    [InlineData("", "Vanilla description",false)]
    [InlineData(null,"Vanilla description",false)]
    public void TextOnlyTooltipRequiresMatchingLiveItemDescription(string? body,string? description,bool expected)
    {
        Assert.Equal(expected,GeneticTooltipRules.MatchesDescription(body,description));
    }

    [Theory]
    [InlineData("seed")]
    [InlineData("harvest")]
    [InlineData("seedling")]
    [InlineData("vegetative")]
    [InlineData("spore")]
    [InlineData("item")]
    public void AllResolvedMaterialRolesUseSameDifficultyFilteredSummary(string role)
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var tracked=B2TestSupport.TrackMaterial(core,
            core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip")),"tooltip-"+role,1);
        var lookup=B2TestSupport.Lookup(tracked,role:role);
        Assert.True(GeneticEntityIdentity.Classify(lookup,catalog).IsResolved);
        foreach(var difficulty in new[]{ResearchDifficulty.Normal,ResearchDifficulty.Hardcore})
        {
            var presentation=CodexPresentation.BuildMaterial(lookup,"Material",catalog,core.Query,
                new CodexSaveState{Difficulty=difficulty},difficulty,text,"LeftShift");
            Assert.True(presentation.Available);
            Assert.Contains("Species: Parsnip",presentation.TooltipSuffix!,StringComparison.Ordinal);
            if(difficulty==ResearchDifficulty.Hardcore)
            {
                Assert.DoesNotContain("Ploidy:",presentation.TooltipSuffix!,StringComparison.Ordinal);
                Assert.DoesNotContain("Genotype: Known",presentation.TooltipSuffix!,StringComparison.Ordinal);
            }
            else Assert.Contains("Ploidy: 2n",presentation.TooltipSuffix!,StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TooltipStatusAndHostErrorLocalizationKeysExistInEnglishAndChinese()
    {
        var en=B2TestSupport.FileTranslator("default.json");
        var zh=B2TestSupport.FileTranslator("zh.json");
        foreach(string key in new[]
                {
                    GeneticTooltipRules.InvalidBindingKey,GeneticTooltipRules.UnavailableKey,
                    GeneticTooltipRules.UnsupportedKey,GeneticTooltipRules.HostOnlyKey,
                    GeneticTooltipRules.RenderFailedKey,GeneticTooltipRules.CarrierKey,
                    "workbench.error.host.write.unavailable","workbench.error.host.main_player_required",
                    "workbench.error.host.save.unavailable","workbench.error.host.world.unavailable"
                })
        {
            string? enValue=en(key),zhValue=zh(key);
            Assert.False(string.IsNullOrWhiteSpace(enValue),key);
            Assert.False(string.IsNullOrWhiteSpace(zhValue),key);
            Assert.NotEqual(enValue,zhValue);
        }
    }

    [Fact]
    public void GeneBankUsesFourConstrainedContainerColumnsWithIndependentScrollingAndNoAbsolutePositions()
    {
        string view=ReadFile("StardewGenetics.Base","assets","views","GeneBank.sml");
        Assert.Contains("<frame layout=\"96%[720..1440] 88%[360..900]\"",view,StringComparison.Ordinal);
        Assert.DoesNotMatch(@"\s(?:left|top|right|bottom|x|y|position)=""",view);

        string[] columnLayouts=
        {
            "layout=\"14%[112..180] stretch\"",
            "layout=\"21%[160..240] stretch\"",
            "layout=\"40%[260..560] stretch\"",
            "layout=\"stretch stretch\""
        };
        int previous=-1;
        foreach(string layout in columnLayouts)
        {
            int index=view.IndexOf(layout,previous+1,StringComparison.Ordinal);
            Assert.True(index>previous,$"Missing or out-of-order column layout {layout}");
            previous=index;
        }
        int col1=view.IndexOf(columnLayouts[0],StringComparison.Ordinal);
        int col2=view.IndexOf(columnLayouts[1],col1,StringComparison.Ordinal);
        int col3=view.IndexOf(columnLayouts[2],col2,StringComparison.Ordinal);
        int detailHeader=view.IndexOf("text={DetailHeader}",col3,StringComparison.Ordinal);
        int col4=view.LastIndexOf("<lane orientation=\"vertical\" layout=\"stretch stretch\">",
            detailHeader,StringComparison.Ordinal);
        Assert.True(detailHeader>0&&col4>col3,"Detail column must be the fourth consecutive container column.");
        string filterColumn=view[col1..col2];
        string backpackColumn=view[col2..col3];
        string bankColumn=view[col3..col4];
        string detailColumn=view[col4..];
        foreach(string marker in new[]{"*repeat={Views}","ClearFiltersLabel","FiltersHeader","*repeat={GroupModes}",
                    "*repeat={SortModes}","*repeat={SpeciesFilters}","*repeat={UseFilters}","*repeat={UseSortOptions}"})
            Assert.Contains(marker,filterColumn,StringComparison.Ordinal);
        foreach(string marker in new[]{"InventoryHeader","DepositAllLabel","*repeat={InventoryItems}",
                    "DepositStackLabel","DepositOneLabel","IsInventoryEmpty","InventoryEmptyMessage","<scrollable"})
            Assert.Contains(marker,backpackColumn,StringComparison.Ordinal);
        foreach(string marker in new[]{"SearchText","BankHeader","*repeat={Entries}","SelectRecord",
                    "PreviousPageLabel","NextPageLabel","IsEmpty","EmptyMessage","<scrollable"})
            Assert.Contains(marker,bankColumn,StringComparison.Ordinal);
        foreach(string marker in new[]{"DetailHeader","SelectedSections","WithdrawStackSelected",
                    "WithdrawQuantitySelected","ToggleFavoriteSelected","ToggleProtectionSelected",
                    "ToggleCompareSelected","ToggleBatchSelected","CompareHeader","ComparisonRows",
                    "MergeOneClick","WithdrawBatchSelected","HasPendingConfirmation","ConfirmPending",
                    "CancelPending","ReadOnlyReason","SourceStatusText","StatusMessage","HelpText","<scrollable"})
            Assert.Contains(marker,detailColumn,StringComparison.Ordinal);
        Assert.DoesNotContain("WithdrawStackSelected",backpackColumn,StringComparison.Ordinal);
        Assert.DoesNotContain("DepositStackLabel",detailColumn,StringComparison.Ordinal);

        foreach(Match scroll in Regex.Matches(view,@"<scrollable\b[^>]*>"))
        {
            Assert.Contains("scrollbar-margin=",scroll.Value,StringComparison.Ordinal);
            Assert.DoesNotMatch(@"\s(margin|padding|opacity|background)\s*=",scroll.Value);
        }
        Assert.True(Regex.Matches(view,@"<scrollable\b").Count>=4);

        // 模拟 StardewUI 横向 Lane 对延迟测量列按剩余宽度顺序解析百分比的尺寸策略。
        foreach((int width,int height,int expectedDetailMin) in new[]
                {
                    (1280,720,280),(1920,1080,360),(2560,1440,360)
                })
        {
            double rootWidth=Math.Clamp(width*0.96,720,1440)-24;
            double remaining=rootWidth;
            double[] widths=new double[4];
            (double Percent,double Min,double Max)[] columns=
            {
                (14,112,180),(21,160,240),(40,260,560)
            };
            for(int i=0;i<columns.Length;i++)
            {
                var col=columns[i];
                double resolved=Math.Clamp(remaining*col.Percent/100.0,col.Min,col.Max);
                widths[i]=resolved;
                remaining-=resolved+8;
                Assert.True(resolved>=col.Min&&resolved<=col.Max,$"{width}x{height} col{i} width={resolved}");
                Assert.True(remaining>0,$"{width}x{height} column budget overflow after col{i}");
            }
            widths[3]=remaining;
            Assert.True(widths[3]>=expectedDetailMin,
                $"{width}x{height} detail width {widths[3]} below {expectedDetailMin}");
            Assert.InRange(widths.Sum()+24,rootWidth-0.001,rootWidth+0.001);
        }
        Assert.DoesNotContain("layout=\"stretch stretch\" margin=\"0, 0, 0, 4\">",view,StringComparison.Ordinal);
        Assert.Contains("padding=\"0, 0, 48, 0\"",view,StringComparison.Ordinal);
        Assert.Contains("padding=\"6, 6, 56, 12\"",view,StringComparison.Ordinal);
    }

    [Fact]
    public void GeneBankNavigationIsDeferredOutOfTheOldMenuClickHandler()
    {
        string entry=ReadFile("StardewGenetics.Base","ModEntry.cs");
        int codex=entry.IndexOf("codexRuntime.OpenGeneBankRequested=",StringComparison.Ordinal);
        int breeding=entry.IndexOf("breedingRuntime.OpenGeneBankRequested=",StringComparison.Ordinal);
        Assert.True(codex>0&&breeding>codex);
        Assert.Contains("codexRuntime.OpenGeneBankRequested=RequestGeneBankMenuSwitch;",entry,StringComparison.Ordinal);
        Assert.Contains("breedingRuntime.OpenGeneBankRequested=RequestGeneBankMenuSwitch;",entry,StringComparison.Ordinal);
        int request=entry.IndexOf("private void RequestGeneBankMenuSwitch()",StringComparison.Ordinal);
        int complete=entry.IndexOf("private void CompleteGeneBankMenuSwitch()",request,StringComparison.Ordinal);
        Assert.True(request>0&&complete>request);
        string requestBody=entry[request..complete];
        Assert.DoesNotContain("CloseActiveMenu",requestBody,StringComparison.Ordinal);
        Assert.DoesNotContain("TryOpenGeneBank",requestBody,StringComparison.Ordinal);
        string completeBody=entry[complete..entry.IndexOf("private bool TryOpenGeneBank",complete,StringComparison.Ordinal)];
        int close=completeBody.IndexOf("browserUi?.CloseActiveMenu();",StringComparison.Ordinal);
        int open=completeBody.IndexOf("TryOpenGeneBank(out var bankMessage)",StringComparison.Ordinal);
        Assert.True(close>=0&&open>close);
        int update=entry.IndexOf("if(pendingGeneBankMenuSwitch)CompleteGeneBankMenuSwitch();",StringComparison.Ordinal);
        Assert.True(update>0);
        Assert.Contains("pendingGeneBankMenuSwitch=false;",completeBody,StringComparison.Ordinal);
    }
}
