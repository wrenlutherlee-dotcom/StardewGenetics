using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B4WorkbenchTests
{
    private sealed class Fixture
    {
        internal B4PredictionEnv Env {get;}
        internal GeneticRecord Record {get;}
        internal TrackedMaterial Parent1 {get;}
        internal TrackedMaterial Parent2 {get;}
        internal B4ViewModelHarness Harness {get;}
        internal CodexSaveState Mastered {get;}

        internal Fixture(ResearchDifficulty difficulty=ResearchDifficulty.Normal,bool mastered=true,
            Func<HostGameplayPreviewRequest,HostGameplayQuoteResult?>? policyQuoteProvider=null)
        {
            Env=new B4PredictionEnv();
            Record=Env.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"}));
            Parent1=B2TestSupport.TrackMaterial(Env.Core,Record,"p1",1,"b4-ui");
            Parent2=B2TestSupport.TrackMaterial(Env.Core,Env.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"})),
                "p2",1,"b4-ui");
            Mastered=mastered?Env.MasterState(difficulty,("p1",Parent1.Record),("p2",Parent2.Record))
                :new CodexSaveState {Difficulty=difficulty};
            var items=new[]
            {
                B4ViewModelHarness.Item(0,"Parsnip",3,true,false,"harvest-1",
                    B2TestSupport.TrackMaterial(Env.Core,Record,"harvest-1",3,"b4-ui"),qualifiedItemId:"(O)101"),
                B4ViewModelHarness.Item(1,"Seedling A",2,false,true,"p1",Parent1,
                    qualifiedItemId:"(O)DemoB4Seedling"),
                B4ViewModelHarness.Item(2,"Seedling B",1,false,true,"p2",Parent2,
                    qualifiedItemId:"(O)DemoB4Seedling"),
                B4ViewModelHarness.Item(3,"Seedling Pair",2,false,true,"p3",
                    B2TestSupport.TrackMaterial(Env.Core,Record,"p3",2,"b4-ui"),
                    qualifiedItemId:"(O)DemoB4Seedling"),
                B4ViewModelHarness.Item(4,"Ordinary Seed",5,false,false,null,null,qualifiedItemId:"(O)100")
            };
            Harness=new B4ViewModelHarness(Env,policyQuoteProvider,items);
            Harness.Source=Harness.Source with {CodexState=Mastered,Difficulty=difficulty,
                SaveGeneration=1,CodexRevision=2};
            Harness.Vm.Refresh();
        }

        internal BreedingInventoryEntry Entry(int slot)=>Harness.Vm.Entries.Single(item=>item.Item.SlotIndex==slot);
    }

    [Fact]
    public void OfficialBreedingConfigAssetHasCandidateDefaultsAndStrictValidation()
    {
        var json=File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"assets","breeding.json"));
        var config=BaseBreedingConfig.ParseSingle(json);
        Assert.Equal(20,config.NurseryFee);
        Assert.Equal(10,config.HybridizationFee);
        Assert.Equal(10,config.MaxBatchAttempts);
        Assert.Equal(1,config.BreedingDurationDays);
        Assert.Equal(2048,config.PredictionDefaultSamples);
        Assert.Equal(8192,config.PredictionHighPrecisionSamples);
        Assert.Equal(4096,config.PredictionMaxCombinations);
        Assert.Equal(1,config.TransplantGrowthReductionDays);
        Assert.Equal(2,config.WorkbenchRecipe.Count);
        Assert.Equal(("388",25), (config.WorkbenchRecipe[0].ItemId,config.WorkbenchRecipe[0].Count));
        Assert.Equal(("771",10), (config.WorkbenchRecipe[1].ItemId,config.WorkbenchRecipe[1].Count));
        Assert.Throws<InvalidDataException>(()=>BaseBreedingConfig.ParseAsset(
            json.Replace("\"OwnerId\": \"StardewGenetics.Base\"","\"OwnerId\": \"Other\"",StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(()=>BaseBreedingConfig.ParseAsset(
            json.Replace("\"NurseryFee\": 20","\"NurseryFee\": -1",StringComparison.Ordinal)));
        Assert.Throws<InvalidDataException>(()=>BaseBreedingConfig.ParseAsset(
            json.Replace("\"HybridizationFee\": 10","\"HybridizationFee\": -1",StringComparison.Ordinal)));
        var clone=config.Clone();
        clone.WorkbenchRecipe[0].Count=999;
        Assert.Equal(25,config.WorkbenchRecipe[0].Count);
    }

    [Fact]
    public void NurserySelectionQuantityCostPreviewAndRequestBoundary()
    {
        var fixture=new Fixture();
        var vm=fixture.Harness.Vm;
        Assert.Equal(4,vm.Pages.Count);
        Assert.True(vm.ShowNurseryControls);
        vm.SelectFirst(fixture.Entry(0));
        Assert.Contains("Parsnip",vm.SelectionText);
        vm.NurseryQuantity=99;
        Assert.Equal(3,vm.NurseryQuantity);
        Assert.Contains("60",vm.NurseryCostPreview);
        Assert.Contains("×1",vm.NurseryCostPreview);
        vm.DecreaseQuantity();
        Assert.Equal(2,vm.NurseryQuantity);
        Assert.Contains("40",vm.NurseryCostPreview);
        vm.StartNursery();

        var request=Assert.Single(fixture.Harness.Operations.Requests);
        Assert.Equal(HostBreedingAction.Nursery,request.Action);
        Assert.Equal(0,request.SourceSlot);
        Assert.Equal(2,request.Quantity);
        Assert.Equal(3,request.ExpectedSourceQuantity);
        Assert.Equal("harvest-1",request.ExpectedMaterialId);
        Assert.Equal(20,request.FeePerItem);
        Assert.Equal(40,request.ExpectedGoldCost);
        Assert.Equal(2,request.ExpectedMaterialConsumption);
        Assert.Equal(2,request.ExpectedOutputQuantity);
        Assert.Equal(20,fixture.Harness.Config.NurseryFee);
        Assert.Equal(1,request.DurationDays);
        Assert.Equal(1,request.TransplantReductionDays);
        Assert.False(vm.LastActionFailed);
        Assert.NotEmpty(vm.StatusLabel);

        fixture.Harness.Operations.Handler=_=>new HostBreedingOperationResult(
            HostOperationStatus.Rejected,"host.breeding.insufficient_money");
        vm.SelectFirst(fixture.Entry(0));
        vm.StartNursery();
        Assert.True(vm.LastActionFailed);
        Assert.Equal("Not enough gold for nursery.",vm.LastErrorLabel);
    }

    [Fact]
    public void NurseryCostPreviewAndRequestUseHostAuthoritativePolicyQuoteWithoutChangingConfig()
    {
        var quote=new HostGameplayQuote(HostGameplayOperationKind.Nursery,2,20,40,30,0.75m,
            2,3,0.8m,2,2,1m,new[]
            {
                new HostGameplayPolicyLine(GameplayProfessionPolicies.BreederNurseryFeePolicyId,
                    BaseOfficialContent.OwnerId,HostGameplayPolicyKind.GoldFee,"Breeder: nursery fee",
                    "Lowers fee by 25%",1,0.75m,true,true,null),
                new HostGameplayPolicyLine(GameplayProfessionPolicies.PropagationNurseryResourcePolicyId,
                    BaseOfficialContent.OwnerId,HostGameplayPolicyKind.MaterialConsumption,
                    "Propagation Expert: nursery resource cost","Reduces consumption by 20%",1,0.8m,true,true,null)
            });
        var fixture=new Fixture(policyQuoteProvider:request=>new HostGameplayQuoteResult(
            HostGameplayQuoteStatus.Available,null,quote,0,0));
        var vm=fixture.Harness.Vm;
        vm.SelectFirst(fixture.Entry(0));
        vm.NurseryQuantity=2;
        Assert.Contains("40",vm.NurseryCostPreview);
        Assert.Contains("30",vm.NurseryCostPreview);
        Assert.Contains("Breeder",vm.NurseryCostPreview);
        Assert.Contains("Propagation Expert",vm.NurseryCostPreview);
        Assert.False(vm.HasPolicyDetails);
        vm.TogglePolicyDetails();
        Assert.True(vm.HasPolicyDetails);
        Assert.Contains("×0.75",vm.PolicyDetails);
        Assert.Contains("×0.8",vm.PolicyDetails);
        vm.StartNursery();
        var request=Assert.Single(fixture.Harness.Operations.Requests);
        Assert.Equal(HostBreedingAction.Nursery,request.Action);
        Assert.Equal(20,request.FeePerItem);
        Assert.Equal(30,request.ExpectedGoldCost);
        Assert.Equal(3,request.ExpectedMaterialConsumption);
        Assert.Equal(2,request.ExpectedOutputQuantity);
        Assert.Equal(2,request.Quantity);
        Assert.Equal(20,fixture.Harness.Config.NurseryFee);
        Assert.False(vm.LastActionFailed);
    }

    [Fact]
    public void PreviewChangedResponseRefreshesPreviewAndRequiresNewConfirmation()
    {
        int currentFee=40;
        int previewCalls=0;
        var fixture=new Fixture(policyQuoteProvider:request=>
        {
            previewCalls++;
            return new HostGameplayQuoteResult(HostGameplayQuoteStatus.Available,null,
                new HostGameplayQuote(HostGameplayOperationKind.Nursery,request.Quantity,20,40,currentFee,
                    currentFee==30?0.75m:1m,request.Quantity,request.Quantity,1m,request.Quantity,
                    request.Quantity,1m,Array.Empty<HostGameplayPolicyLine>()),0,0);
        });
        var vm=fixture.Harness.Vm;
        vm.SelectFirst(fixture.Entry(0));
        vm.NurseryQuantity=2;
        Assert.Contains("40",vm.NurseryCostPreview);
        Assert.True(previewCalls>=1);
        int callsBeforeSubmit=previewCalls;
        currentFee=30;
        fixture.Harness.Operations.Handler=_=>new HostBreedingOperationResult(
            HostOperationStatus.Rejected,"host.breeding.preview_changed");
        vm.StartNursery();
        Assert.True(vm.LastActionFailed);
        Assert.Equal("Costs or outcome changed. Review the updated preview and confirm again.",vm.LastErrorLabel);
        Assert.True(previewCalls>callsBeforeSubmit);
        Assert.Contains("30",vm.NurseryCostPreview);
        Assert.Single(fixture.Harness.Operations.Requests);
        Assert.Equal(40,fixture.Harness.Operations.Requests[0].ExpectedGoldCost);
        fixture.Harness.Operations.Handler=_=>new HostBreedingOperationResult(HostOperationStatus.Completed);
        vm.StartNursery();
        Assert.Equal(2,fixture.Harness.Operations.Requests.Count);
        Assert.Equal(30,fixture.Harness.Operations.Requests[1].ExpectedGoldCost);
        Assert.False(vm.LastActionFailed);
    }

    [Fact]
    public void BlockedPolicyQuoteDisplaysBlockingStateAndPreventsSubmission()
    {
        var fixture=new Fixture(policyQuoteProvider:request=>new HostGameplayQuoteResult(
            HostGameplayQuoteStatus.Blocked,HostGameplayPolicyErrors.BaseConflict,null,0,0));
        var vm=fixture.Harness.Vm;
        vm.SelectFirst(fixture.Entry(0));
        Assert.Contains("Multiple gameplay base rules conflict",vm.NurseryCostPreview);
        Assert.True(vm.IsPolicyBlocked);
        vm.StartNursery();
        Assert.Empty(fixture.Harness.Operations.Requests);
        Assert.True(vm.LastActionFailed);
        Assert.Contains("Multiple gameplay base rules conflict",vm.LastErrorLabel);
    }

    [Fact]
    public void SelfAndCrossSelectionRespectsIndependentIndividualsAndBatchBounds()
    {
        var fixture=new Fixture();
        var vm=fixture.Harness.Vm;
        vm.SelectPage(vm.Pages[1]);
        Assert.True(vm.ShowBatchControls);
        vm.SelectFirst(fixture.Entry(1));
        Assert.Equal("Compatible",vm.CompatibilityText);
        vm.BatchQuantity=99;
        Assert.Equal(2,vm.BatchQuantity);
        vm.StartBatch();
        var self=fixture.Harness.Operations.Requests.Last();
        Assert.Equal(HostBreedingAction.StartSelfBatch,self.Action);
        Assert.Equal(1,self.SourceSlot);
        Assert.Equal(-1,self.SecondSlot);
        Assert.Equal(2,self.Quantity);
        Assert.Equal("p1",self.ExpectedMaterialId);
        Assert.Equal(B4PredictionEnv.SelfRule,self.RuleId);
        Assert.Equal(1,self.DurationDays);

        vm.SelectPage(vm.Pages[2]);
        vm.SelectFirst(fixture.Entry(1));
        vm.SelectSecond(fixture.Entry(2));
        Assert.Equal("Compatible",vm.CompatibilityText);
        vm.BatchQuantity=1;
        vm.StartBatch();
        var cross=fixture.Harness.Operations.Requests.Last();
        Assert.Equal(HostBreedingAction.StartCrossBatch,cross.Action);
        Assert.Equal(1,cross.SourceSlot);
        Assert.Equal(2,cross.SecondSlot);
        Assert.Equal("p2",cross.ExpectedSecondMaterialId);
        Assert.Equal(B4PredictionEnv.CrossRule,cross.RuleId);

        // Same stack can be used only with at least two individuals.
        vm.SelectFirst(fixture.Entry(2));
        vm.SelectSecond(fixture.Entry(2));
        Assert.Equal("Crossing needs two independent individuals.",vm.LastErrorLabel);

        // Distinct same-slot qty2 is accepted again.
        vm.SelectFirst(fixture.Entry(3));
        vm.SelectSecond(fixture.Entry(3));
        Assert.Equal(1,vm.BatchQuantity);
        vm.StartBatch();
        var sameSlot=fixture.Harness.Operations.Requests.Last();
        Assert.Equal(HostBreedingAction.StartCrossBatch,sameSlot.Action);
        Assert.Equal(3,sameSlot.SourceSlot);
        Assert.Equal(3,sameSlot.SecondSlot);
    }

    [Fact]
    public void PredictionFiltersByDifficultyAndInvalidatesOnChangesWithoutDetectionRequirement()
    {
        var fixture=new Fixture(mastered:true);
        var vm=fixture.Harness.Vm;
        vm.SelectPage(vm.Pages[3]);
        vm.SelectFirst(fixture.Entry(1));
        vm.RunPrediction();
        Assert.True(vm.HasPrediction);
        Assert.Equal(BreedingPredictionMode.Exact,vm.CurrentPrediction!.Mode);
        Assert.Equal(3,vm.PredictionGenotypeRows.Count);
        Assert.NotEmpty(vm.PredictionViableRateLabel);
        Assert.NotEmpty(vm.PredictionOutcomeRows);
        Assert.True(vm.ShowTargetSelection);

        // Target trait selection changes joint probability and invalidates cache.
        var traitA=vm.TargetTraits.Single(option=>option.EffectId==B4PredictionEnv.EffectA);
        var traitB=vm.TargetTraits.Single(option=>option.EffectId==B4PredictionEnv.EffectB);
        vm.ToggleTargetTrait(traitA);
        vm.ToggleTargetTrait(traitB);
        vm.RunPrediction();
        Assert.Equal(0.75,vm.CurrentPrediction!.TargetCombinationProbability!.Value,6);
        Assert.Single(vm.PredictionTargetRows);

        // Difficulty change through refresh clears prior prediction and restricts display.
        fixture.Harness.Source=fixture.Harness.Source with {Difficulty=ResearchDifficulty.Hard,CodexRevision=3};
        vm.Refresh();
        Assert.False(vm.HasPrediction);
        Assert.False(vm.ShowTargetSelection);
        vm.RunPrediction();
        Assert.Equal(BreedingPredictionMode.Restricted,vm.CurrentPrediction!.Mode);
        Assert.Equal("difficulty_hard",vm.CurrentPrediction.ReasonCode);
        Assert.Empty(vm.PredictionGenotypeRows);
        Assert.Null(vm.CurrentPrediction.TargetCombinationProbability);

        // Hardcore gives no prediction distribution.
        fixture.Harness.Source=fixture.Harness.Source with {Difficulty=ResearchDifficulty.Hardcore,CodexRevision=4};
        vm.Refresh();
        vm.RunPrediction();
        Assert.Equal("difficulty_hardcore",vm.CurrentPrediction!.Mode==BreedingPredictionMode.Restricted
            ?vm.CurrentPrediction.ReasonCode:"");
        Assert.Empty(vm.PredictionGenotypeRows);

        // Normal no longer requires a missing detection entry: prediction uses permitted information only.
        var emptyState=new CodexSaveState();
        fixture.Harness.Source=fixture.Harness.Source with {Difficulty=ResearchDifficulty.Normal,CodexRevision=5,
            CodexState=emptyState};
        vm.Refresh();
        vm.RunPrediction();
        Assert.Equal(BreedingPredictionMode.Exact,vm.CurrentPrediction!.Mode);
        Assert.Equal(3,vm.PredictionGenotypeRows.Count);
        Assert.True(vm.HasPredictionGenotypes);
        Assert.Empty(emptyState.Detections);
        Assert.Empty(emptyState.Genotypes);
        Assert.Empty(emptyState.Contributions);
        Assert.Empty(emptyState.Species);
        Assert.Empty(emptyState.Traits);

        // Save generation switch invalidates selection-bound result.
        fixture.Harness.Source=fixture.Harness.Source with {SaveGeneration=2,CodexState=fixture.Mastered,
            Difficulty=ResearchDifficulty.Normal,CodexRevision=6};
        vm.Refresh();
        Assert.False(vm.HasPrediction);
    }

    [Fact]
    public void GuestReadOnlyBlocksWritesButAllowsReadOnlyBatchSummary()
    {
        var fixture=new Fixture();
        var ready=new HostBreedingBatchView("batch-ready","Self",B4PredictionEnv.SelfRule,B4PredictionEnv.SpeciesId,
            HostBreedingBatchStatus.Ready,5,6,3,2,Array.Empty<HostBreedingParentView>(),
            Array.Empty<HostBreedingAttemptView>(),Array.Empty<HostBreedingOutputView>());
        fixture.Harness.Source=fixture.Harness.Source with {Batches=new[]{ready},CanWrite=false,
            IsGuestReadOnly=true,ReadOnlyReason="host only"};
        fixture.Harness.Vm.Refresh();
        var vm=fixture.Harness.Vm;
        Assert.True(vm.IsReadOnly);
        Assert.True(vm.IsGuestReadOnly);
        Assert.Equal("host only",vm.ReadOnlyReason);
        Assert.Single(vm.Batches);
        Assert.False(vm.Batches[0].CanClaim);
        vm.SelectFirst(fixture.Entry(0));
        vm.StartNursery();
        Assert.Empty(fixture.Harness.Operations.Requests);
        Assert.True(vm.LastActionFailed);
        Assert.Equal("Guests can view host-filtered summaries only; the host must operate the workbench.",
            vm.LastErrorLabel);
    }

    [Fact]
    public void MonteCarloPredictionRunsInBoundedBatchesAndSupportsCancellation()
    {
        var env=new B4PredictionEnv(recombination:0.1,defaultSamples:2048,highSamples:8192);
        var record=env.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"}));
        var tracked=B2TestSupport.TrackMaterial(env.Core,record,"p1",1,"b4-defer");
        var mastered=env.MasterState(ResearchDifficulty.Normal,("p1",record));
        var item=B4ViewModelHarness.Item(0,"Seedling",1,false,true,"p1",tracked,
            qualifiedItemId:"(O)DemoB4Seedling");
        var source=new BreedingViewSource(HostBreedingReadStatus.Available,null,1,1,5,true,false,null,
            Array.Empty<HostBreedingBatchView>(),new[]{item},mastered,ResearchDifficulty.Normal,1,2);
        var operations=new B4FakeBreedingOperations();
        var vm=new BreedingWorkbenchViewModel(()=>source,env.Core.Query,env.Catalog,env.Config,
            B2TestSupport.EnglishText(),operations,deferMonteCarlo:true,skillLevelProvider:()=>10);
        vm.SelectPage(vm.Pages[3]);
        vm.SelectFirst(vm.Entries.Single());
        vm.RunPrediction();
        Assert.True(vm.IsPredictionRunning);
        Assert.False(vm.HasPrediction);
        Assert.False(vm.AdvancePredictionWork(100));
        Assert.True(vm.IsPredictionRunning);
        Assert.Contains("100",vm.PredictionProgressLabel);
        Assert.True(vm.AdvancePredictionWork(5000));
        Assert.False(vm.IsPredictionRunning);
        Assert.True(vm.HasPrediction);
        Assert.Equal(BreedingPredictionMode.Approximate,vm.CurrentPrediction!.Mode);
        Assert.Equal(2048,vm.CurrentPrediction.ValidSamples);

        vm.ToggleTargetTrait(vm.TargetTraits.First());
        vm.RunPrediction();
        Assert.True(vm.IsPredictionRunning);
        Assert.False(vm.HasPrediction);
        vm.CancelPrediction();
        Assert.False(vm.IsPredictionRunning);
        Assert.Equal(BreedingPredictionMode.Restricted,vm.CurrentPrediction!.Mode);
        Assert.Equal("cancelled",vm.CurrentPrediction.ReasonCode);
    }

    [Fact]
    public void ClaimBatchGeneBankAndHostWriteAndFailureFeedback()
    {
        var fixture=new Fixture();
        var ready=new HostBreedingBatchView("batch-ready","Cross",B4PredictionEnv.CrossRule,
            B4PredictionEnv.SpeciesId,HostBreedingBatchStatus.Ready,5,6,2,1,
            Array.Empty<HostBreedingParentView>(),Array.Empty<HostBreedingAttemptView>(),
            Array.Empty<HostBreedingOutputView>());
        fixture.Harness.Source=fixture.Harness.Source with {Batches=new[]{ready}};
        fixture.Harness.Vm.Refresh();
        var vm=fixture.Harness.Vm;
        var batch=Assert.Single(vm.Batches);
        Assert.True(batch.CanClaim);
        vm.ClaimBatch(batch);
        var claim=Assert.Single(fixture.Harness.Operations.Requests);
        Assert.Equal(HostBreedingAction.ClaimBatch,claim.Action);
        Assert.Equal("batch-ready",claim.BatchId);
        Assert.Equal(1,claim.Quantity);
        vm.OpenGeneBank();
        Assert.Equal(1,fixture.Harness.Operations.GeneBankOpens);

        fixture.Harness.Operations.Handler=_=>new HostBreedingOperationResult(
            HostOperationStatus.Rejected,"host.breeding.stale");
        vm.ClaimBatch(batch);
        Assert.True(vm.LastActionFailed);
        Assert.Equal("State changed; refresh and try again.",vm.LastErrorLabel);
    }
}
