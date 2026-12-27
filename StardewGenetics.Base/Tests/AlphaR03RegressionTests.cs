using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class AlphaR03RegressionTests
{
    private static string ReadFile(params string[] parts)=>
        File.ReadAllText(Path.Combine(new[]{B2TestSupport.RepoRoot()}.Concat(parts).ToArray()));

    private static Dictionary<string,string> LoadTranslations(string fileName)
    {
        using var document=JsonDocument.Parse(File.ReadAllText(
            Path.Combine(B2TestSupport.BaseDirectory(),"i18n",fileName)));
        return document.RootElement.EnumerateObject()
            .ToDictionary(property=>property.Name,property=>property.Value.GetString()??string.Empty,
                StringComparer.Ordinal);
    }

    private sealed class FakeGeneBankOperations : IGeneBankOperations
    {
        internal List<HostGeneBankRequest> Requests {get;}=new();
        public HostGeneBankOperationResult Submit(HostGeneBankRequest request)
        {
            Requests.Add(request);
            return new HostGeneBankOperationResult(HostOperationStatus.Completed);
        }
    }

    [Fact]
    public void RecipeTextTokenDefersLocalizationAndFallsBackSafely()
    {
        string token=LocalizedRecipeText.Token("workbench.title","Breeding Workbench");
        Assert.Contains(LocalizedRecipeText.TokenName,token,StringComparison.Ordinal);
        Assert.Contains("workbench.title",token,StringComparison.Ordinal);
        Assert.DoesNotContain("/",token,StringComparison.Ordinal);
        Assert.DoesNotContain(" ",token.Split(' ')[2],StringComparison.Ordinal);

        string[] query={LocalizedRecipeText.TokenName,"workbench.title","Breeding Workbench"};
        var en=LoadTranslations("default.json");
        var zh=LoadTranslations("zh.json");
        Assert.True(LocalizedRecipeText.TryResolve(query,key=>en.GetValueOrDefault(key),out string english));
        Assert.Equal("Breeding Workbench",english);
        Assert.True(LocalizedRecipeText.TryResolve(query,key=>zh.GetValueOrDefault(key),out string chinese));
        Assert.Equal(zh["workbench.title"],chinese);
        Assert.NotEqual(english,chinese);

        Assert.True(LocalizedRecipeText.TryResolve(query,key=>null,out string missing));
        Assert.Equal("Breeding Workbench",missing);
        Assert.True(LocalizedRecipeText.TryResolve(query,key=>key,out string rawKey));
        Assert.Equal("Breeding Workbench",rawKey);
        Assert.True(LocalizedRecipeText.TryResolve(query,key=>"(no translation:"+key+")",out string placeholder));
        Assert.Equal("Breeding Workbench",placeholder);
        Assert.False(LocalizedRecipeText.TryResolve(new[]{LocalizedRecipeText.TokenName},_=>"x",out _));

        var enPlaceholder=new GeneticsBrowserText(key=>"(no translation:"+key+")");
        Assert.Equal("missing.key",enPlaceholder.Text("missing.key"));
        Assert.Equal("fallback",enPlaceholder.SafeText("missing.key","fallback"));

        string workbench=ReadFile("StardewGenetics.Base","Gameplay","WorkbenchContent.cs");
        Assert.Contains("LocalizedRecipeText.Token(\"workbench.title\",\"Breeding Workbench\")",workbench,
            StringComparison.Ordinal);
        Assert.Contains("LocalizedRecipeText.Token(EngineeringContent.BlankCarrierRecipeTitleKey",workbench,
            StringComparison.Ordinal);
        Assert.Contains("LocalizedRecipeText.Token(EngineeringContent.GeneWorkbenchRecipeTitleKey",workbench,
            StringComparison.Ordinal);
        Assert.Contains("LocalizedRecipeText.Token(\"item.seedling.\"+slug,id)",workbench,StringComparison.Ordinal);
        Assert.DoesNotContain("text.Text(\"workbench.title\")",workbench,StringComparison.Ordinal);
        Assert.Contains("BaseOfficialContent.WorkbenchRecipeId",workbench,StringComparison.Ordinal);
        string entry=ReadFile("StardewGenetics.Base","ModEntry.cs");
        Assert.Contains("LocalizedGameText.RegisterOnce(helper,Monitor);",entry,StringComparison.Ordinal);
        string gameText=ReadFile("StardewGenetics.Base","Gameplay","LocalizedGameText.cs");
        Assert.Contains("TokenParser.RegisterParser(LocalizedRecipeText.TokenName",gameText,StringComparison.Ordinal);
        Assert.Contains("helper.Translation.ContainsKey(key)",gameText,StringComparison.Ordinal);

        foreach(string key in new[]{"workbench.title","workbench.description","recipe.blank_carrier.title",
                    "gene_workbench.title","gene_workbench.description","item.blank_carrier.name",
                    "item.loaded_carrier.name"})
        {
            Assert.True(en.TryGetValue(key,out var enValue),key);
            Assert.True(zh.TryGetValue(key,out var zhValue),key);
            Assert.False(string.IsNullOrWhiteSpace(enValue),key);
            Assert.False(string.IsNullOrWhiteSpace(zhValue),key);
            Assert.NotEqual(enValue,zhValue);
        }
    }

    [Fact]
    public void MaterialEligibilityRulesFilterUnrelatedItemsAndExplainIneligibleMaterials()
    {
        string parsnip=B2TestSupport.SpeciesId("parsnip");
        string? coffeeSpecies=R03EligibilityEnv.SpeciesFor("(O)433","harvest");
        Assert.False(string.IsNullOrWhiteSpace(coffeeSpecies));
        string seedlingItem=BaseOfficialContent.SeedlingQualifiedItemId("parsnip");
        var env=new R03EligibilityEnv((core,save)=>{
            R03EligibilityEnv.Track(save,core,parsnip,"harvest-1",2);
            R03EligibilityEnv.Track(save,core,parsnip,"seed-1",1);
            R03EligibilityEnv.Track(save,core,parsnip,"seedling-1",1);
            R03EligibilityEnv.Track(save,core,parsnip,"plant-1",1);
            R03EligibilityEnv.Track(save,core,parsnip,"inactive-1",1);
            Assert.True(save.Lifecycle.ChangeState("inactive-1","core.consumed",R03EligibilityEnv.Later,
                "consume-inactive","test.consume"));
            R03EligibilityEnv.Track(save,core,coffeeSpecies!,"coffee-1",1);
        });
        BreedingItemEligibility Breeding(string itemId,string materialId,int quantity)=>
            MaterialEligibilityRules.EvaluateBreedingItem(
                env.QueryItem(itemId,materialId,quantity,HostMaterialUse.BreedingNursery),
                env.QueryItem(itemId,materialId,quantity,HostMaterialUse.BreedingParent));
        GeneBankItemEligibility Bank(HostMaterialEligibility result)=>
            MaterialEligibilityRules.EvaluateGeneBankItem(result);

        var nursery=Breeding("(O)24","harvest-1",2);
        Assert.True(nursery.Relevant);
        Assert.True(nursery.CanNursery);
        Assert.False(nursery.CanParent);
        Assert.Equal("workbench.error.seedling_required",nursery.ParentReasonKey);

        var ordinary=MaterialEligibilityRules.EvaluateBreedingItem(
            env.QueryUnbound("(O)390",5,HostMaterialUse.BreedingNursery),
            env.QueryUnbound("(O)390",5,HostMaterialUse.BreedingParent));
        Assert.False(ordinary.Relevant);
        Assert.False(ordinary.CanNursery);
        Assert.False(ordinary.CanParent);

        var seedBreeding=Breeding("(O)472","seed-1",1);
        Assert.True(seedBreeding.Relevant);
        Assert.False(seedBreeding.CanNursery);
        Assert.Equal("workbench.error.harvest_required",seedBreeding.NurseryReasonKey);
        Assert.False(seedBreeding.CanParent);
        Assert.Equal("workbench.error.seedling_required",seedBreeding.ParentReasonKey);

        var seedlingBreeding=Breeding(seedlingItem,"seedling-1",1);
        Assert.True(seedlingBreeding.Relevant);
        Assert.True(seedlingBreeding.CanParent);
        Assert.False(seedlingBreeding.CanNursery);
        Assert.Equal("workbench.error.harvest_required",seedlingBreeding.NurseryReasonKey);

        var coffeeLookup=env.LookupItem("(O)433","coffee-1",1);
        var coffeeEligibility=Breeding("(O)433","coffee-1",1);
        Assert.True(coffeeEligibility.Relevant);
        Assert.False(coffeeEligibility.CanNursery);
        Assert.Equal("workbench.error.harvest_role_unproven",coffeeEligibility.NurseryReasonKey);
        var coffeeMaterial=Assert.IsType<HostMaterialEligibility>(
            env.QueryItem("(O)433","coffee-1",1,HostMaterialUse.BreedingNursery));
        Assert.Contains("seed",coffeeMaterial.ProvenRoles);
        Assert.DoesNotContain("harvest",coffeeMaterial.ProvenRoles);
        Assert.Equal(HostMaterialLookupStatus.Available,coffeeLookup.Status);
        Assert.Equal("seed",coffeeLookup.Role);

        var depositHarvest=Bank(env.QueryItem("(O)24","harvest-1",2,HostMaterialUse.GeneBankDeposit));
        Assert.True(depositHarvest.Relevant);
        Assert.True(depositHarvest.CanDeposit);
        var depositSeed=Bank(env.QueryItem("(O)472","seed-1",1,HostMaterialUse.GeneBankDeposit));
        Assert.True(depositSeed.CanDeposit);
        var depositSeedling=Bank(env.QueryItem(seedlingItem,"seedling-1",1,HostMaterialUse.GeneBankDeposit));
        Assert.True(depositSeedling.Relevant);
        Assert.True(depositSeedling.CanDeposit);
        Assert.Null(depositSeedling.ReasonKey);
        var depositPlant=Bank(env.Evaluate(env.LookupPlant("472","plant-1"),null,
            HostMaterialUse.GeneBankDeposit));
        Assert.True(depositPlant.Relevant);
        Assert.False(depositPlant.CanDeposit);
        Assert.Equal("bank.inventory.reason.plant-not-allowed",depositPlant.ReasonKey);
        var depositInactive=Bank(env.QueryItem("(O)24","inactive-1",1,HostMaterialUse.GeneBankDeposit));
        Assert.True(depositInactive.Relevant);
        Assert.False(depositInactive.CanDeposit);
        Assert.Equal("bank.inventory.reason.invalid-material",depositInactive.ReasonKey);
        var depositBlank=Bank(env.QueryUnbound(BaseOfficialContent.BlankCarrierQualifiedItemId,1,
            HostMaterialUse.GeneBankDeposit));
        Assert.True(depositBlank.Relevant);
        Assert.False(depositBlank.CanDeposit);
        Assert.Equal("bank.inventory.reason.blank-carrier",depositBlank.ReasonKey);
        var depositLoaded=Bank(env.QueryUnbound(BaseOfficialContent.LoadedCarrierQualifiedItemId,1,
            HostMaterialUse.GeneBankDeposit));
        Assert.True(depositLoaded.Relevant);
        Assert.False(depositLoaded.CanDeposit);
        Assert.Equal("bank.inventory.reason.carrier-unavailable",depositLoaded.ReasonKey);
        var stoneBank=Bank(env.QueryUnbound("(O)390",5,HostMaterialUse.GeneBankDeposit));
        Assert.False(stoneBank.Relevant);
    }

    [Fact]
    public void BreedingWorkbenchInventoryFiltersByPageSlotEligibilityAndInvalidatesStaleSelections()
    {
        var env=new B4PredictionEnv();
        GeneticRecord record=env.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"}));
        var harvest=B2TestSupport.TrackMaterial(env.Core,record,"harvest-1",3,"r03-breeding");
        var parentA=B2TestSupport.TrackMaterial(env.Core,record,"parent-a",2,"r03-breeding");
        var parentOther=B2TestSupport.TrackMaterial(env.Core,record,"parent-other",2,"r03-breeding");
        var items=new[]
        {
            new BreedingInventoryItem(0,"Parsnip",3,"detail",true,false,"harvest-1",
                B4PredictionEnv.SpeciesId,harvest,"(O)101",true,null,
                "workbench.error.seedling_required"),
            new BreedingInventoryItem(1,"Seedling A",2,"detail",false,true,"parent-a",
                B4PredictionEnv.SpeciesId,parentA,"(O)DemoB4Seedling",true,
                "workbench.error.harvest_required",null),
            new BreedingInventoryItem(2,"Ordinary Stone",5,"detail",false,false,null,null,null,"(O)390",false),
            new BreedingInventoryItem(3,"Seedling B",2,"detail",false,true,"parent-other","Other.Species",
                parentOther,"(O)DemoB4Seedling",true,"workbench.error.harvest_required",null),
            new BreedingInventoryItem(4,"Nonviable Harvest",1,"detail",false,false,"bad-harvest",
                B4PredictionEnv.SpeciesId,null,"(O)101",true,"workbench.error.harvest_not_viable",
                "workbench.error.seedling_required")
        };
        var harness=new B4ViewModelHarness(env,items);
        var vm=harness.Vm;
        Assert.DoesNotContain(vm.Entries,entry=>entry.Item.SlotIndex==2);
        Assert.Equal(4,vm.Entries.Count);
        var blocked=vm.Entries.Single(entry=>entry.Item.SlotIndex==4);
        Assert.False(blocked.CanSelectFirst);
        Assert.True(blocked.HasStatusLabel);
        Assert.Contains("not viable",blocked.StatusLabel,StringComparison.OrdinalIgnoreCase);
        vm.SelectFirst(blocked);
        Assert.True(vm.LastActionFailed);
        Assert.Contains("not viable",vm.LastErrorLabel,StringComparison.OrdinalIgnoreCase);

        vm.SelectPage(vm.Pages.Single(page=>page.Page==BreedingWorkbenchPage.Cross));
        var entryA=vm.Entries.Single(entry=>entry.Item.SlotIndex==1);
        var entryOther=vm.Entries.Single(entry=>entry.Item.SlotIndex==3);
        Assert.False(entryA.CanSelectSecond);
        Assert.False(entryOther.CanSelectSecond);
        vm.SelectSecond(entryOther);
        Assert.True(vm.LastActionFailed);
        Assert.Empty(harness.Operations.Requests);
        vm.SelectFirst(entryA);
        entryA=vm.Entries.Single(entry=>entry.Item.SlotIndex==1);
        entryOther=vm.Entries.Single(entry=>entry.Item.SlotIndex==3);
        Assert.True(entryA.CanSelectSecond);
        Assert.False(entryOther.CanSelectSecond);
        Assert.True(entryOther.HasStatusLabel);
        vm.SelectSecond(entryOther);
        Assert.True(vm.LastActionFailed);
        Assert.Empty(harness.Operations.Requests);
        vm.SelectSecond(entryA);
        Assert.False(vm.LastActionFailed);
        vm.StartBatch();
        var request=Assert.Single(harness.Operations.Requests);
        Assert.Equal(HostBreedingAction.StartCrossBatch,request.Action);
        Assert.Equal(1,request.SourceSlot);
        Assert.Equal(1,request.SecondSlot);
        Assert.Equal("parent-a",request.ExpectedMaterialId);
        Assert.Equal("parent-a",request.ExpectedSecondMaterialId);

        vm.SelectPage(vm.Pages.Single(page=>page.Page==BreedingWorkbenchPage.Prediction));
        vm.SelectFirst(vm.Entries.Single(entry=>entry.Item.SlotIndex==1));
        vm.SelectSecond(vm.Entries.Single(entry=>entry.Item.SlotIndex==1));
        Assert.False(vm.ShowBatchControls);
        vm.SelectPredictionMode(vm.PredictionModes.Single(option=>option.Self));
        Assert.False(vm.Entries.Single(entry=>entry.Item.SlotIndex==1).CanSelectSecond);
        vm.SelectPredictionMode(vm.PredictionModes.Single(option=>!option.Self));
        Assert.True(vm.Entries.Single(entry=>entry.Item.SlotIndex==1).CanSelectSecond);

        // Slot replacement or material identity change clears the old selection before any further submission.
        var replacedRecord=env.Record(("A",new[]{"a","a"}),("B",new[]{"b","b"}));
        var replacedParent=B2TestSupport.TrackMaterial(env.Core,replacedRecord,"parent-new",2,"r03-breeding");
        var replacement=items.Select(item=>item.SlotIndex==1
            ? item with {MaterialId="parent-new",Material=replacedParent,Quantity=2}
            : item).ToArray();
        harness.Source=harness.Source with {Inventory=replacement};
        harness.Vm.Refresh();
        int before=harness.Operations.Requests.Count;
        harness.Vm.StartBatch();
        Assert.True(harness.Vm.LastActionFailed);
        Assert.Equal(before,harness.Operations.Requests.Count);

        harness.Source=harness.Source with {Inventory=Array.Empty<BreedingInventoryItem>()};
        harness.Vm.Refresh();
        Assert.Empty(harness.Vm.Entries);
        Assert.True(harness.Vm.IsInventoryEmpty);
        Assert.False(harness.Vm.HasEntries);
    }

    [Fact]
    public void GeneBankInventoryShowsOnlyRelatedMaterialsWithReasonsAndBlocksNonExecutableDeposits()
    {
        var ops=new FakeGeneBankOperations();
        var favorites=new GeneBankFavoritesState();
        var text=B2TestSupport.EnglishText();
        var source=new GeneBankViewSource(HostGeneBankReadStatus.Available,null,1,1,
            Array.Empty<GeneBankRecordView>(),
            new[]
            {
                new GeneBankInventoryItem(0,"Parsnip Seeds",2,0,"Normal",true,"mat-good","Seed"),
                new GeneBankInventoryItem(1,"Parsnip Seedling",1,0,"Normal",false,null,"Seed",
                    "Experimental plants cannot be stored in the germplasm bank."),
                new GeneBankInventoryItem(2,"Blank Genetic Carrier",1,0,"Normal",false,null,"",
                    "Blank carriers have no genetic binding and cannot be stored.")
            },true,false,null);
        var vm=new GeneBankViewModel(()=>source,ops,favorites,"player-1",null,text,()=>Guid.NewGuid().ToString("N"));
        Assert.Equal(3,vm.InventoryItems.Count);
        Assert.True(vm.InventoryItems[0].CanDeposit);
        Assert.False(vm.InventoryItems[1].CanDeposit);
        Assert.Contains("Experimental plants",vm.InventoryItems[1].StatusLabel,StringComparison.OrdinalIgnoreCase);
        Assert.False(vm.InventoryItems[2].CanDeposit);
        Assert.Contains("Blank carriers",vm.InventoryItems[2].StatusLabel,StringComparison.OrdinalIgnoreCase);
        vm.DepositStack(vm.InventoryItems[1]);
        vm.DepositOne(vm.InventoryItems[2]);
        Assert.Empty(ops.Requests);
        vm.DepositStack(vm.InventoryItems[0]);
        var request=Assert.Single(ops.Requests);
        Assert.Equal(HostGeneBankAction.DepositInventory,request.Action);
        Assert.Equal("mat-good",request.ExpectedMaterialId);
    }

    [Fact]
    public void EngineeringPickerHidesUnrelatedItemsAndPreservesUnavailableReasonsWithoutSelection()
    {
        var env=new B64Env();
        var donor=env.AddMaterial("0","mat-harvest",env.Record("parsnip",
            ("GrowthRate",new[]{"A","a"})),"parsnip","harvest","(O)24",2);
        var blank=env.AddBlank("1",2);
        var ordinary=env.AddOrdinary("2","(O)390","Stone",5);
        var harness=new B64Harness(env);
        var vm=harness.Vm;
        Assert.Contains(vm.PickerEntries,row=>row.EntryKey==donor.Key&&row.Available);
        Assert.DoesNotContain(vm.PickerEntries,row=>row.EntryKey==blank.Key);
        vm.ToggleShowUnavailable();
        Assert.DoesNotContain(vm.PickerEntries,row=>row.EntryKey==ordinary.Key);
        var blankRow=Assert.Single(vm.PickerEntries,row=>row.EntryKey==blank.Key);
        Assert.False(blankRow.Available);
        Assert.False(blankRow.CanSelect);
        Assert.True(blankRow.HasStatusLabel);
        Assert.Contains("Blank carriers cannot be used",blankRow.StatusLabel,StringComparison.OrdinalIgnoreCase);
        vm.SelectEntry(blankRow);
        Assert.False(vm.DonorSelected);
        Assert.Contains("Blank carriers cannot be used",vm.LastErrorLabel,StringComparison.OrdinalIgnoreCase);
        Assert.Empty(harness.Operations.PreviewRequests);
        Assert.Empty(harness.Operations.ExecuteRequests);

        vm.SelectEntry(vm.PickerEntries.Single(row=>row.EntryKey==donor.Key));
        Assert.True(vm.DonorSelected);
        env.Entries.Remove(donor);
        env.AddMaterial("0","mat-replacement",env.Record("parsnip",("GrowthRate",new[]{"a","a"})),
            "parsnip","harvest","(O)24",1);
        harness.SetSource(coreRevision:6);
        Assert.False(vm.DonorSelected);
    }

    [Fact]
    public void GmcmDifficultyBindingAndConfigPersistenceKeepSaveStateOutOfConfigJson()
    {
        Assert.Equal(new[]{"Casual","Normal","Hard","Hardcore"},GmcmConfigBindings.DifficultyValues);
        foreach(var difficulty in GeneticsVisibility.All)
        {
            string formatted=GmcmConfigBindings.FormatDifficulty(difficulty);
            Assert.True(GmcmConfigBindings.TryParseDifficulty(formatted,out var parsed));
            Assert.Equal(difficulty,parsed);
            Assert.True(GmcmConfigBindings.TryParseDifficulty(formatted.ToLowerInvariant(),out parsed));
            Assert.Equal(difficulty,parsed);
            string key=GmcmConfigBindings.DifficultyTranslationKey(difficulty);
            Assert.Equal("difficulty."+formatted.ToLowerInvariant(),key);
        }
        foreach(string invalid in new[]{""," ","0","1","2","3","999","Unknown","Casualty"})
            Assert.False(GmcmConfigBindings.TryParseDifficulty(invalid,out _));

        var config=new BaseConfig
        {
            OpenCodexKey="F1",InspectKey="F2",OpenGeneBankKey="F3",UprootKey="MouseLeft",
            UprootModifier="None",ShowGeneticTooltips=false,ShowInspectHints=false,
            ShowTastingFeedback=false,EnableDeveloperDiagnostics=true,MaxTastingRecordsPerPlayer=321
        };
        string json=JsonSerializer.Serialize(config);
        Assert.DoesNotContain("Difficulty",json,StringComparison.OrdinalIgnoreCase);
        var roundTrip=JsonSerializer.Deserialize<BaseConfig>(json);
        Assert.NotNull(roundTrip);
        Assert.Equal("F1",roundTrip!.OpenCodexKey);
        Assert.False(roundTrip.ShowGeneticTooltips);
        Assert.True(roundTrip.EnableDeveloperDiagnostics);
        Assert.Equal(321,roundTrip.MaxTastingRecordsPerPlayer);
        roundTrip.ResetExposedPreferences();
        Assert.Equal(BaseConfig.DefaultOpenCodexKey,roundTrip.OpenCodexKey);
        Assert.True(roundTrip.ShowGeneticTooltips);
        Assert.True(roundTrip.ShowInspectHints);
        Assert.True(roundTrip.ShowTastingFeedback);
        Assert.True(roundTrip.EnableDeveloperDiagnostics);
        Assert.Equal(321,roundTrip.MaxTastingRecordsPerPlayer);
        Assert.DoesNotContain("Difficulty",JsonSerializer.Serialize(roundTrip),StringComparison.OrdinalIgnoreCase);

        var defaults=JsonSerializer.Deserialize<BaseConfig>("{}");
        Assert.NotNull(defaults);
        Assert.Equal(BaseConfig.DefaultOpenCodexKey,defaults!.OpenCodexKey);
        Assert.True(defaults.ShowGeneticTooltips);
        Assert.False(defaults.EnableDeveloperDiagnostics);
        Assert.Equal(TastingContract.DefaultMaxRecordsPerPlayer,defaults.MaxTastingRecordsPerPlayer);

        Assert.Null(typeof(BaseConfig).GetProperty("ResearchDifficulty"));
        Assert.DoesNotContain(typeof(BaseConfig).GetProperties(),
            property=>property.Name.Contains("Difficulty",StringComparison.OrdinalIgnoreCase));
        string adapter=ReadFile("StardewGenetics.Base","GmcmConfigIntegration.cs");
        Assert.Contains("api.OnFieldChanged(",adapter,StringComparison.Ordinal);
        Assert.Contains("api.AddTextOption(",adapter,StringComparison.Ordinal);
        Assert.Contains("GmcmConfigBindings.FieldResearchDifficulty",adapter,StringComparison.Ordinal);
        Assert.Contains("runtime.TryChangeDifficulty(difficulty)",adapter,StringComparison.Ordinal);
        Assert.Contains("()=>config.ResetExposedPreferences()",adapter,StringComparison.Ordinal);
        Assert.Contains("()=>SaveConfig(helper,config,monitor)",adapter,StringComparison.Ordinal);
        string runtime=ReadFile("StardewGenetics.Base","CodexRuntime.cs");
        Assert.Contains("internal CodexMutationResult TryChangeDifficulty(ResearchDifficulty difficulty)",runtime,
            StringComparison.Ordinal);
        Assert.Contains("if(!saveLoaded)return CodexMutationResult.DeniedUnavailable;",runtime,StringComparison.Ordinal);
        Assert.Contains("if(result==CodexMutationResult.Applied)MarkSharedDirty();",runtime,StringComparison.Ordinal);
        Assert.Contains("showDifficultyControls:!GmcmConfigIntegration.IsRegistered",runtime,StringComparison.Ordinal);
    }

    [Fact]
    public void CodexDifficultyControlsHideWhenGmcmIsActiveAndRemainOnlyAsFallback()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var state=new CodexSaveState();
        var session=new CodexSession();
        session.LoadHost(state,true,"r03-session");
        var config=new BaseConfig();
        int sharedChanges=0;
        var gmcmActive=new CodexViewModel(session,catalog,core.Query,config,text,()=>sharedChanges++,
            showDifficultyControls:false);
        Assert.False(gmcmActive.ShowDifficultyControls);
        Assert.False(gmcmActive.CanChangeDifficulty);
        Assert.Contains("Mod Options",gmcmActive.DifficultyNote,StringComparison.OrdinalIgnoreCase);
        gmcmActive.SelectDifficulty(gmcmActive.DifficultyOptions.Single(option=>
            option.Difficulty==ResearchDifficulty.Hardcore));
        Assert.Equal(ResearchDifficulty.Normal,session.State!.Difficulty);
        Assert.Equal(0,sharedChanges);

        var fallback=new CodexViewModel(session,catalog,core.Query,config,text,()=>sharedChanges++,
            showDifficultyControls:true);
        Assert.True(fallback.ShowDifficultyControls);
        Assert.True(fallback.CanChangeDifficulty);
        Assert.Contains("save-level",fallback.DifficultyNote,StringComparison.OrdinalIgnoreCase);
        fallback.SelectDifficulty(fallback.DifficultyOptions.Single(option=>
            option.Difficulty==ResearchDifficulty.Hardcore));
        Assert.Equal(ResearchDifficulty.Hardcore,session.State!.Difficulty);
        Assert.Equal(1,sharedChanges);

        var guest=new CodexSession();
        guest.LoadGuest();
        var guestVm=new CodexViewModel(guest,catalog,core.Query,config,text,showDifficultyControls:true);
        Assert.False(guestVm.CanChangeDifficulty);
        Assert.Contains("Only the host",guestVm.DifficultyNote,StringComparison.Ordinal);
        guestVm.SelectDifficulty(guestVm.DifficultyOptions[0]);
        Assert.Null(guest.State);

        string codexView=ReadFile("StardewGenetics.Base","assets","views","Codex.sml");
        Assert.DoesNotContain("*if={ShowDifficultyControls}",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("*repeat={DifficultyOptions}",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("SelectDifficulty",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("CurrentDifficultyDescription",codexView,StringComparison.Ordinal);
        Assert.Contains("text={CurrentDifficultyName}",codexView,StringComparison.Ordinal);
        Assert.Contains("text={DifficultyNote}",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("ToggleTooltips",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("ToggleInspectHints",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("SettingsTitle",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("<scrollable layout=\"stretch stretch\" peeking=\"64\" margin=",codexView,
            StringComparison.Ordinal);
        string en=ReadFile("StardewGenetics.Base","i18n","default.json");
        string zh=ReadFile("StardewGenetics.Base","i18n","zh.json");
        Assert.Contains("codex.difficulty.gmcm-note",en,StringComparison.Ordinal);
        Assert.Contains("codex.difficulty.gmcm-note",zh,StringComparison.Ordinal);
        var enMap=LoadTranslations("default.json");
        var zhMap=LoadTranslations("zh.json");
        Assert.Equal(enMap.Keys.OrderBy(key=>key,StringComparer.Ordinal),
            zhMap.Keys.OrderBy(key=>key,StringComparer.Ordinal));
        foreach(string key in enMap.Keys.Where(key=>key.StartsWith("gmcm.",StringComparison.Ordinal)||
                    key.StartsWith("bank.inventory.reason.",StringComparison.Ordinal)||
                    key.StartsWith("workbench.inventory.reason.",StringComparison.Ordinal)||
                    key=="workbench.action.unavailable"||key=="codex.difficulty.gmcm-note"))
        {
            Assert.False(string.IsNullOrWhiteSpace(enMap[key]),key);
            Assert.False(string.IsNullOrWhiteSpace(zhMap[key]),key);
            Assert.NotEqual(enMap[key],zhMap[key]);
        }
    }

    [Fact]
    public void GeneBankIsGlobalWithNoMachineOrUnlockGateAndAllEntriesCloseThePreviousMenu()
    {
        string official=ReadFile("StardewGenetics.Base","BaseOfficialContent.cs");
        Assert.DoesNotContain("GeneBankId",official,StringComparison.Ordinal);
        Assert.DoesNotContain("GeneBankRecipeId",official,StringComparison.Ordinal);
        string workbench=ReadFile("StardewGenetics.Base","Gameplay","WorkbenchContent.cs");
        Assert.DoesNotContain("GeneBank",workbench,StringComparison.Ordinal);
        string entry=ReadFile("StardewGenetics.Base","ModEntry.cs");
        int command=entry.IndexOf("helper.ConsoleCommands.Add(\"sg-bank\"",StringComparison.Ordinal);
        int key=entry.IndexOf("MatchKey(config.OpenGeneBankKey,BaseConfig.DefaultOpenGeneBankKey,e.Button)",
            StringComparison.Ordinal);
        int codexCallback=entry.IndexOf("codexRuntime.OpenGeneBankRequested=",StringComparison.Ordinal);
        int breedCallback=entry.IndexOf("breedingRuntime.OpenGeneBankRequested=",StringComparison.Ordinal);
        int switchMethod=entry.IndexOf("private void CompleteGeneBankMenuSwitch()",StringComparison.Ordinal);
        int closeDeferred=entry.IndexOf("browserUi?.CloseActiveMenu();",switchMethod,StringComparison.Ordinal);
        int openFromDeferred=entry.IndexOf("TryOpenGeneBank(out var bankMessage)",closeDeferred,
            StringComparison.Ordinal);
        int tickHook=entry.IndexOf("if(pendingGeneBankMenuSwitch)CompleteGeneBankMenuSwitch();",
            StringComparison.Ordinal);
        Assert.True(command>=0&&key>=0&&codexCallback>=0&&breedCallback>=0&&switchMethod>=0&&
            entry.IndexOf("RequestGeneBankMenuSwitch;",codexCallback,StringComparison.Ordinal)>codexCallback&&
            entry.IndexOf("RequestGeneBankMenuSwitch;",breedCallback,StringComparison.Ordinal)>breedCallback&&
            closeDeferred>switchMethod&&openFromDeferred>closeDeferred&&tickHook>0);
        int requestMethod=entry.IndexOf("private void RequestGeneBankMenuSwitch()",StringComparison.Ordinal);
        int requestEnd=entry.IndexOf("private void CompleteGeneBankMenuSwitch()",requestMethod,
            StringComparison.Ordinal);
        Assert.True(requestMethod>0&&requestEnd>requestMethod);
        Assert.DoesNotContain("CloseActiveMenu",entry[requestMethod..requestEnd],StringComparison.Ordinal);
        int tryOpen=entry.IndexOf("private bool TryOpenGeneBank(",StringComparison.Ordinal);
        int endEntry=entry.IndexOf("}\n}",tryOpen,StringComparison.Ordinal);
        string tryOpenBody=endEntry>tryOpen?entry[tryOpen..endEntry]:entry[tryOpen..];
        Assert.DoesNotContain("RequiredRecipeUnlockLevel",tryOpenBody,StringComparison.Ordinal);
        Assert.DoesNotContain("craftingRecipes",tryOpenBody,StringComparison.Ordinal);
        Assert.DoesNotContain("GeneBankRecipe",tryOpenBody,StringComparison.Ordinal);
        string codexView=ReadFile("StardewGenetics.Base","assets","views","Codex.sml");
        string breedingView=ReadFile("StardewGenetics.Base","assets","views","BreedingWorkbench.sml");
        Assert.Contains("click=|^OpenGeneBank()|",codexView,StringComparison.Ordinal);
        Assert.Contains("click=|^OpenGeneBank()|",breedingView,StringComparison.Ordinal);
        Assert.Equal("F9",new BaseConfig().OpenGeneBankKey);
        string codexModel=ReadFile("StardewGenetics.Base","Gameplay","CodexViewModels.cs");
        Assert.Contains("openGeneBank?.Invoke();",codexModel,StringComparison.Ordinal);
        string browserUi=ReadFile("StardewGenetics.Base","Ui","GeneticsBrowserUi.cs");
        Assert.Contains("if(ReferenceEquals(Game1.activeClickableMenu,menu))Game1.activeClickableMenu=null;",
            browserUi,StringComparison.Ordinal);
        string breedingModel=ReadFile("StardewGenetics.Base","Gameplay","BreedingViewModels.cs");
        Assert.Contains("public void OpenGeneBank()=>operations.OpenGeneBank();",breedingModel,
            StringComparison.Ordinal);
        var docs=ReadFile("Docs","BASE_DESIGN.md");
        Assert.Contains("不新增种质资源库实体终端",docs,StringComparison.Ordinal);
        Assert.Contains("不设置设施建设、配方、金币或科研等级门槛",docs,StringComparison.Ordinal);
        Assert.Contains("种质库 F9 公共设施不限使用",docs,StringComparison.Ordinal);
    }

    [Fact]
    public void StaticViewLayoutsAvoidUnsupportedAttributesAndKeepGeneBankActionsInsideScrollablePanel()
    {
        string viewDir=Path.Combine(B2TestSupport.BaseDirectory(),"assets","views");
        foreach(string path in Directory.GetFiles(viewDir,"*.sml"))
        {
            string text=File.ReadAllText(path);
            var bad=Regex.Matches(text,@"<scrollable\b[^>]*\s(margin|padding|opacity|background)\s*=",
                RegexOptions.IgnoreCase);
            Assert.True(bad.Count==0,$"{Path.GetFileName(path)} uses unsupported scrollable attributes.");
            Assert.Equal(CountTags(text,"<lane"),CountTags(text,"</lane>"));
            Assert.Equal(CountTags(text,"<frame"),CountTags(text,"</frame>"));
            Assert.Equal(CountTags(text,"<scrollable"),CountTags(text,"</scrollable>"));
        }

        string geneBank=ReadFile("StardewGenetics.Base","assets","views","GeneBank.sml");
        Assert.Contains("layout=\"96%[720..1440] 88%[360..900]\"",geneBank,StringComparison.Ordinal);
        int rightStart=geneBank.IndexOf("text={DetailHeader}",StringComparison.Ordinal);
        Assert.True(rightStart>=0);
        int rightScroll=geneBank.IndexOf("<scrollable",rightStart,StringComparison.Ordinal);
        Assert.True(rightScroll>rightStart);
        foreach(string marker in new[]{"CompareClearLabel","MergeAllLabel","WithdrawBatchLabel","HelpText"})
            Assert.True(geneBank.IndexOf(marker,rightScroll,StringComparison.Ordinal)>rightScroll,marker);
        foreach(string marker in new[]{"SelectedTitle","WithdrawStackLabel","FavoriteToggleLabel","ProtectLabel",
                    "CompareToggleLabel","BatchToggleLabel"})
            Assert.True(geneBank.IndexOf(marker,rightScroll,StringComparison.Ordinal)>rightScroll,marker);
        Assert.Contains("*if={HasSelection}",geneBank,StringComparison.Ordinal);
        Assert.Contains("*if={HasComparison}",geneBank,StringComparison.Ordinal);
        Assert.Contains("*if={HasBatchSelection}",geneBank,StringComparison.Ordinal);
        Assert.Contains("*if={CanDeposit}",geneBank,StringComparison.Ordinal);
        Assert.Contains("*repeat={InventoryItems}",geneBank,StringComparison.Ordinal);
        Assert.True(geneBank.IndexOf("DepositStackLabel",rightStart,StringComparison.Ordinal)<0,
            "Backpack deposit controls should stay in the backpack column, not the right detail panel.");
        Assert.Contains("scrollbar-margin=\"-48, 0, 0, 0\"",geneBank,StringComparison.Ordinal);
        Assert.Contains("scrollbar-margin=\"4, 0, 0, 0\"",geneBank,StringComparison.Ordinal);

        string breeding=ReadFile("StardewGenetics.Base","assets","views","BreedingWorkbench.sml");
        Assert.Contains("*if={CanSelectFirst}",breeding,StringComparison.Ordinal);
        Assert.Contains("*if={CanSelectSecond}",breeding,StringComparison.Ordinal);
        Assert.Contains("text={StatusLabel}",breeding,StringComparison.Ordinal);
        Assert.Contains("layout=\"96%[560..1400] 88%[300..900]\"",breeding,StringComparison.Ordinal);
        string engineering=ReadFile("StardewGenetics.Base","assets","views","EngineeringWorkbench.sml");
        Assert.Contains("*if={Available}",engineering,StringComparison.Ordinal);
        Assert.Contains("layout=\"96%[560..1520] 88%[300..900]\"",engineering,StringComparison.Ordinal);
        string codex=ReadFile("StardewGenetics.Base","assets","views","Codex.sml");
        Assert.DoesNotContain("*if={ShowDifficultyControls}",codex,StringComparison.Ordinal);
        Assert.DoesNotContain("DifficultyOptions",codex,StringComparison.Ordinal);
        Assert.DoesNotContain("CurrentDifficultyDescription",codex,StringComparison.Ordinal);
        Assert.Contains("text={CurrentDifficultyName}",codex,StringComparison.Ordinal);
        Assert.Contains("text={DifficultyNote}",codex,StringComparison.Ordinal);
        Assert.Contains("scrollbar-margin=\"-48, 0, 0, 0\"",codex,StringComparison.Ordinal);
    }

    private static int CountTags(string text,string tag)
    {
        if(tag.StartsWith("</",StringComparison.Ordinal))
            return Regex.Matches(text,Regex.Escape(tag)).Count;
        return Regex.Matches(text,Regex.Escape(tag)+@"(?=[\s>])").Count;
    }
}
