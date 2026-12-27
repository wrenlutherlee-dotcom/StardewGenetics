using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B64EngineeringWorkbenchTests
{
    private static HostGameplayPolicyLine GeneEngineerLine(decimal multiplier = 0.75m) =>
        new(GameplayProfessionPolicies.GeneEngineerExtractionFeePolicyId, BaseOfficialContent.OwnerId,
            HostGameplayPolicyKind.GoldFee, "Gene Engineer: extraction fee",
            "Lowers total extraction gold fee", 1, multiplier, true, true, null);

    private static (B64Env Env, EngineeringMaterialEntry Donor, EngineeringMaterialEntry Blank) ExtractionEnv(
        string genesGrowthA = "A", string genesGrowthB = "a")
    {
        var env = new B64Env();
        var donor = env.AddMaterial("0", "mat-harvest", env.Record("parsnip",
            ("GrowthRate", new[] { genesGrowthA, genesGrowthB }), ("Yield", new[] { "B", "b" })),
            "parsnip", "harvest", "(O)24", 2);
        var blank = env.AddBlank("1", 2);
        return (env, donor, blank);
    }

    private static (B64Env Env, EngineeringMaterialEntry Target, EngineeringMaterialEntry GrowthCarrier,
        EngineeringMaterialEntry YieldCarrier) EditingEnv()
    {
        var env = new B64Env();
        var target = env.AddMaterial("0", "mat-target", env.Record("parsnip",
            ("GrowthRate", new[] { "A", "a" }), ("Yield", new[] { "B", "b" })),
            "parsnip", "seed", "(O)472", 1);
        var growthCarrier = env.AddGeneBankCarrier("rec-growth", "carrier-growth", "parsnip", "GrowthRate", "a", 1,
            displayName: "Growth Carrier");
        var yieldCarrier = env.AddGeneBankCarrier("rec-yield", "carrier-yield", "parsnip", "Yield", "b", 1,
            displayName: "Yield Carrier");
        return (env, target, growthCarrier, yieldCarrier);
    }

    [Fact]
    public void TabsShowUnlockConditionsConfiguredFeesAndHostQuoteDiscount()
    {
        var (env, donor, _) = ExtractionEnv();
        var low = new B64Harness(env, skillLevel: 4);
        var vm = low.Vm;
        Assert.Equal(2, vm.Tabs.Count);
        Assert.All(vm.Tabs, tab => Assert.True(tab.Locked));
        Assert.Contains("Lv.5", vm.Tabs[0].LockCondition, StringComparison.Ordinal);
        Assert.Contains("Lv.8", vm.Tabs[1].LockCondition, StringComparison.Ordinal);
        Assert.Contains("Lv.5", vm.Tabs[0].DisplayName, StringComparison.Ordinal);
        Assert.Contains("Lv.8", vm.Tabs[1].DisplayName, StringComparison.Ordinal);
        Assert.Contains("30g", vm.FeeParametersLabel, StringComparison.Ordinal);
        Assert.Contains("50g", vm.FeeParametersLabel, StringComparison.Ordinal);
        Assert.DoesNotContain("500g", vm.FeeParametersLabel, StringComparison.Ordinal);
        Assert.DoesNotContain("2000g", vm.FeeParametersLabel, StringComparison.Ordinal);
        Assert.Contains("Lv.4", vm.SkillLabel, StringComparison.Ordinal);
        Assert.Contains("not active", vm.ProfessionLabel, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("locked", vm.ExtractionUnlockLabel, StringComparison.OrdinalIgnoreCase);
        Assert.True(vm.ShowLockedNotice);
        vm.Preview();
        Assert.Empty(low.Operations.PreviewRequests);
        Assert.Equal(EngineeringOutcome.Locked, vm.Outcome);
        Assert.Contains("Lv.5", vm.LastErrorLabel, StringComparison.Ordinal);

        var unknown = new B64Harness(env, skillLevel: null, skillAvailable: false);
        Assert.All(unknown.Vm.Tabs, tab => Assert.True(tab.Locked));
        Assert.Contains("unknown", unknown.Vm.Tabs[0].LockCondition, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("unknown", unknown.Vm.ActiveTabLockCondition, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("locked", unknown.Vm.ExtractionUnlockLabel, StringComparison.OrdinalIgnoreCase);
        unknown.Vm.Preview();
        Assert.Empty(unknown.Operations.PreviewRequests);

        // Configurable thresholds, fees and profession multiplier are not hardcoded in UI.
        var custom = BaseBreedingConfig.Default();
        custom.ExtractionFee = 123;
        custom.GeneEditingFee = 777;
        custom.GeneEditingModificationSurcharge = 55;
        custom.Progression.Technology.GeneEngineeringBasic = 6;
        custom.Progression.Technology.GeneEngineeringAdvanced = 9;
        var skill = GeneticsSkillConfig.Default();
        skill.Effects.GeneEngineeringCostMultiplier = 0.6;
        var customHarness = new B64Harness(env, skillLevel: 6, geneEngineer: true, config: custom, skillConfig: skill);
        var customVm = customHarness.Vm;
        Assert.False(customVm.Tabs[0].Locked);
        Assert.True(customVm.Tabs[1].Locked);
        Assert.Contains("Lv.9", customVm.Tabs[1].LockCondition, StringComparison.Ordinal);
        Assert.Contains("123g", customVm.FeeParametersLabel, StringComparison.Ordinal);
        Assert.Contains("777g", customVm.FeeParametersLabel, StringComparison.Ordinal);
        Assert.Contains("55g", customVm.FeeParametersLabel, StringComparison.Ordinal);
        Assert.DoesNotContain("500g", customVm.FeeParametersLabel, StringComparison.Ordinal);
        Assert.Contains("×0.6", customVm.ProfessionLabel, StringComparison.Ordinal);
        Assert.Contains("Gene Engineer", customVm.ProfessionLabel, StringComparison.Ordinal);

        var full = new B64Harness(env, skillLevel: 10, geneEngineer: true, config: custom, skillConfig: skill);
        Assert.All(full.Vm.Tabs, tab => Assert.False(tab.Locked));
        full.Vm.SelectEntry(full.Vm.PickerEntries.Single(row => row.EntryKey == donor.Key));
        var target = full.Vm.AddressRows.First(row => row.LocusId == "GrowthRate" && row.CopyPosition == 0);
        full.Vm.SelectLocusAddress(target);
        full.Operations.PreviewHandler = request => B64FakeOperations.DefaultPreview(request,
            goldBase: 123, surcharge: 0, multiplier: 0.6m, goldCost: 4321,
            policies: new[] { GeneEngineerLine(0.6m) }, planToken: "host-quote-token");
        full.Vm.Preview();
        var previewRequest = Assert.Single(full.Operations.PreviewRequests);
        Assert.Equal(EngineeringContent.HostVisibilityFor(ResearchDifficulty.Normal), previewRequest.Visibility);
        Assert.Contains("4321g", full.Vm.PreviewGoldFinalText, StringComparison.Ordinal);
        Assert.Contains("123g", full.Vm.PreviewGoldBaseText, StringComparison.Ordinal);
        Assert.Contains("×0.6", full.Vm.PreviewMultiplierText, StringComparison.Ordinal);
        var policy = Assert.Single(full.Vm.PreviewPolicies);
        Assert.True(policy.Active);
        Assert.True(policy.Effective);
        Assert.Contains("Gene Engineer", policy.DisplayLine, StringComparison.Ordinal);
        Assert.Contains("×0.6", policy.DisplayLine, StringComparison.Ordinal);
        Assert.DoesNotContain("74g", full.Vm.PreviewGoldFinalText, StringComparison.Ordinal);
    }

    [Fact]
    public void ExtractionFlowUsesAutoBlankSingleTargetRequestPreviewConfirmationAndRefresh()
    {
        var (env, donor, blank) = ExtractionEnv();
        var harness = new B64Harness(env, skillLevel: 10, coreRevision: 7, money: 12345);
        var vm = harness.Vm;
        Assert.True(vm.ShowExtractionPlan);
        Assert.False(vm.ShowEditingPlan);
        var donorRow = vm.PickerEntries.Single(row => row.EntryKey == donor.Key);
        vm.SelectEntry(donorRow);
        Assert.True(vm.DonorSelected);
        Assert.Contains("Parsnip harvest", vm.DonorSummary, StringComparison.OrdinalIgnoreCase);
        Assert.True(vm.BlankAutoSelected);
        Assert.Empty(harness.Operations.PreviewRequests);

        // Structure exposes real addresses; selecting a second target replaces the single temporary target.
        var copy0 = vm.AddressRows.Single(row => row.LocusId == "GrowthRate" && row.CopyPosition == 0);
        var copy1 = vm.AddressRows.Single(row => row.LocusId == "GrowthRate" && row.CopyPosition == 1);
        Assert.Equal("A", copy0.AlleleLabel);
        Assert.Equal("a", copy1.AlleleLabel);
        vm.SelectLocusAddress(copy0);
        var single = Assert.Single(vm.ExtractionList);
        Assert.Equal(0, single.CopyPosition);
        vm.SelectLocusAddress(copy1);
        var replaced = Assert.Single(vm.ExtractionList);
        Assert.Equal(1, replaced.CopyPosition);
        Assert.Contains("one target", vm.StatusLabel, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("single-target", vm.ExtractionLimitNotice, StringComparison.OrdinalIgnoreCase);
        Assert.False(harness.Source.BatchExtractionSupported);

        // Blank carrier picker: manual selection then back to automatic Host matching.
        vm.SelectPickerRole(vm.PickerRoles.Single(option => option.Role == EngineeringPickerRole.BlankCarrier));
        var blankRow = vm.PickerEntries.Single(row => row.EntryKey == blank.Key);
        vm.SelectEntry(blankRow);
        Assert.False(vm.BlankAutoSelected);
        Assert.Contains("Blank Genetic Carrier", vm.BlankSummary, StringComparison.Ordinal);
        vm.SelectBlankAuto();
        Assert.True(vm.BlankAutoSelected);
        vm.SelectPickerRole(vm.PickerRoles.Single(option => option.Role == EngineeringPickerRole.ExtractionDonor));

        // Output options: default backpack; Host supports gene bank output.
        Assert.Equal(EngineeringOutputMode.Backpack,
            vm.ExtractionOutputOptions.Single(option => option.Selected).Mode);
        Assert.Contains(vm.ExtractionOutputOptions, option => option.Mode == EngineeringOutputMode.GeneBank && option.Available);

        harness.Operations.PreviewHandler = request => B64FakeOperations.DefaultPreview(request,
            goldBase: 500, surcharge: 0, multiplier: 0.75m, goldCost: 375,
            policies: new[] { GeneEngineerLine() },
            expected: new HostEngineeringResultPreview("InheritanceCarrier", BaseOfficialContent.ParsnipSpeciesId,
                null, BaseOfficialContent.InheritanceCarrierId, BaseOfficialContent.LoadedCarrierQualifiedItemId,
                null, "GrowthRate", "A"),
            target: new HostEngineeringSlotRef("player", "4"), planToken: "extract-token-1");
        vm.Preview();
        var previewRequest = Assert.Single(harness.Operations.PreviewRequests);
        Assert.Equal(HostEngineeringOperation.Extraction, previewRequest.Operation);
        Assert.Equal(7, previewRequest.ExpectedCoreRevision);
        Assert.Equal(donor.Slot, previewRequest.Source);
        Assert.Equal("harvest", previewRequest.Role);
        Assert.Equal("GrowthRate", previewRequest.LocusId);
        Assert.Equal(1, previewRequest.CopyPosition);
        Assert.Equal(BaseOfficialContent.InheritanceCarrierId, previewRequest.CarrierDefinitionId);
        Assert.Null(previewRequest.BlankCarrier);
        Assert.Equal(new HostEngineeringSlotRef("player", ""), previewRequest.Output);
        Assert.Equal(HostEngineeringInfoVisibility.NoChromosomeStructure, previewRequest.Visibility);
        Assert.Null(previewRequest.Replacements);
        Assert.True(vm.IsPreviewAvailable);
        Assert.Contains("375g", vm.PreviewGoldFinalText, StringComparison.Ordinal);
        Assert.Contains("500g", vm.PreviewGoldBaseText, StringComparison.Ordinal);
        Assert.Contains("×0.75", vm.PreviewMultiplierText, StringComparison.Ordinal);
        Assert.Contains("Parsnip", vm.PreviewResultText, StringComparison.Ordinal);
        Assert.Contains("Growth Speed", vm.PreviewResultText, StringComparison.Ordinal);
        Assert.Contains("A", vm.PreviewResultText, StringComparison.Ordinal);
        Assert.Contains("Backpack", vm.PreviewTargetText, StringComparison.Ordinal);
        Assert.Contains("source materials consumed: 1", vm.PreviewSourceCostText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("blank carriers consumed: 1", vm.PreviewBlankCostText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("loaded carriers consumed: 0", vm.PreviewCarrierCostText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("depends on the recipient material", vm.PreviewTraitsNotice, StringComparison.OrdinalIgnoreCase);
        Assert.Single(vm.PreviewPolicies);

        // Changing output invalidates preview and requires fresh preview before execution.
        var geneBankOption = vm.ExtractionOutputOptions.Single(option => option.Mode == EngineeringOutputMode.GeneBank);
        vm.SelectOutput(geneBankOption);
        Assert.False(vm.HasPreview);
        Assert.True(vm.ShowPreviewStaleNotice);
        vm.BeginExecute();
        Assert.Empty(harness.Operations.ExecuteRequests);
        Assert.Contains("preview", vm.LastErrorLabel, StringComparison.OrdinalIgnoreCase);

        harness.Operations.PreviewHandler = request => B64FakeOperations.DefaultPreview(request,
            goldBase: 500, surcharge: 0, multiplier: 0.75m, goldCost: 375,
            policies: new[] { GeneEngineerLine() },
            expected: new HostEngineeringResultPreview("InheritanceCarrier", BaseOfficialContent.ParsnipSpeciesId,
                null, BaseOfficialContent.InheritanceCarrierId, BaseOfficialContent.LoadedCarrierQualifiedItemId,
                null, "GrowthRate", "A"),
            target: new HostEngineeringSlotRef("gene-bank", ""), planToken: "extract-token-2");
        vm.Preview();
        var secondPreview = harness.Operations.PreviewRequests[^1];
        Assert.Equal(new HostEngineeringSlotRef("gene-bank", ""), secondPreview.Output);
        Assert.True(vm.IsPreviewAvailable);
        Assert.False(vm.ShowExecuteConfirmation);
        vm.BeginExecute();
        Assert.True(vm.ShowExecuteConfirmation);
        Assert.Empty(harness.Operations.ExecuteRequests);
        Assert.Contains("irreversible", vm.ExecuteConfirmationText, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("375g", vm.ExecuteConfirmationText, StringComparison.Ordinal);
        Assert.Contains("Gene bank", vm.ExecuteConfirmationText, StringComparison.Ordinal);
        vm.CancelExecute();
        Assert.False(vm.ShowExecuteConfirmation);
        Assert.Empty(harness.Operations.ExecuteRequests);
        Assert.Contains("cancelled", vm.StatusLabel, StringComparison.OrdinalIgnoreCase);

        vm.BeginExecute();
        vm.ConfirmExecute();
        var executeRequest = Assert.Single(harness.Operations.ExecuteRequests);
        Assert.Equal(secondPreview.RequestId, executeRequest.RequestId);
        Assert.Equal(secondPreview with { ExpectedGoldCost = 375, ExpectedPlanToken = "extract-token-2" },
            executeRequest);
        Assert.Equal(EngineeringOutcome.Success, vm.Outcome);
        Assert.Contains("refreshed from Host", vm.StatusLabel, StringComparison.OrdinalIgnoreCase);
        Assert.False(vm.HasPreview);
        Assert.False(vm.ShowExecuteConfirmation);
        Assert.False(vm.DonorSelected);
        Assert.False(vm.HasExtractionList);
        Assert.True(vm.BlankAutoSelected);
        Assert.Contains("purchase", harness.Sounds);
        Assert.True(vm.ShowSuccessBadge);
        Assert.True(vm.SuccessBadgeOpacity > 0f);
        for (int i = 0; i < 30; i++) vm.AdvanceAnimation();
        Assert.False(vm.ShowSuccessBadge);
        Assert.Equal(0f, vm.SuccessBadgeOpacity);

        // Success refresh reflects fresh source snapshot (materials/balance/genetic info are Host-refreshed).
        env.Entries.Remove(donor);
        env.Entries.Remove(blank);
        var fresh = env.AddMaterial("0", "mat-fresh", env.Record("parsnip", ("GrowthRate", new[] { "A", "a" })),
            "parsnip", "harvest", "(O)24", 1);
        harness.SetSource(skillLevel: 10, coreRevision: 8, money: 11970);
        Assert.True(harness.Source.CoreRevision == 8 && harness.Source.PlayerMoney == 11970);
        Assert.Contains(vm.PickerEntries, row => row.EntryKey == fresh.Key);
        Assert.DoesNotContain(vm.PickerEntries, row => row.EntryKey == donor.Key);
    }

    [Fact]
    public void PreviewBlockedStatesReportClearReasonsKeepOutputAndNeverExecute()
    {
        var (env, donor, _) = ExtractionEnv();
        var harness = new B64Harness(env);
        var vm = harness.Vm;
        vm.SelectEntry(vm.PickerEntries.Single(row => row.EntryKey == donor.Key));
        vm.SelectLocusAddress(vm.AddressRows.First(row => row.LocusId == "GrowthRate" && row.CopyPosition == 0));

        var cases = new (HostEngineeringPreviewResult Result, string Expected, EngineeringOutcome Outcome)[]
        {
            (new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Blocked,
                "host.engineering.gold_insufficient", HostEngineeringOperation.Extraction, GoldBaseCost: 500,
                GoldCost: 500, Unlocked: true, Policies: new[] { GeneEngineerLine() }), "Not enough gold", EngineeringOutcome.InsufficientGold),
            (new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Blocked,
                "host.engineering.blank_carrier_insufficient", HostEngineeringOperation.Extraction),
                "No usable blank carrier", EngineeringOutcome.InsufficientMaterials),
            (new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Blocked,
                "host.engineering.no_output_space", HostEngineeringOperation.Extraction),
                "No legal output space", EngineeringOutcome.Failure),
            (new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Blocked,
                "host.engineering.locked", HostEngineeringOperation.Extraction, Unlocked: false,
                FailedUnlocks: new[] { GameplayProfessionPolicies.EngineeringExtractionUnlockId }),
                "locked", EngineeringOutcome.Locked),
            (new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unauthorized,
                "host.main_player_required", HostEngineeringOperation.Extraction),
                "host player", EngineeringOutcome.Multiplayer),
            (new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.InvalidRequest,
                "host.engineering.invalid_request", HostEngineeringOperation.Extraction),
                "invalid", EngineeringOutcome.Failure),
            (new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable,
                "host.engineering.policy_unavailable", HostEngineeringOperation.Extraction),
                "policy", EngineeringOutcome.Unavailable)
        };
        foreach (var (result, expected, outcome) in cases)
        {
            harness.Operations.PreviewHandler = _ => result;
            vm.Preview();
            Assert.False(vm.IsPreviewAvailable);
            Assert.True(vm.HasPreviewFailure);
            Assert.Equal(outcome, vm.Outcome);
            Assert.Contains(expected, vm.LastErrorLabel, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Final gold fee:", vm.PreviewGoldFinalText, StringComparison.OrdinalIgnoreCase);
            vm.BeginExecute();
            vm.ConfirmExecute();
            Assert.Empty(harness.Operations.ExecuteRequests);
            Assert.Equal(EngineeringOutputMode.Backpack,
                vm.ExtractionOutputOptions.Single(option => option.Selected).Mode);
        }
        var lastRequest = harness.Operations.PreviewRequests[^1];
        Assert.Equal(new HostEngineeringSlotRef("player", ""), lastRequest.Output);
        Assert.Null(lastRequest.BlankCarrier);
    }

    [Fact]
    public void EditingFlowSupportsMultiLocusDraftsPredictedTraitsAndHiddenHostChanges()
    {
        var (env, target, growthCarrier, yieldCarrier) = EditingEnv();
        var harness = new B64Harness(env);
        var vm = harness.Vm;
        vm.SelectTab(vm.Tabs.Single(tab => tab.Tab == EngineeringWorkbenchTab.Editing));
        Assert.True(vm.ShowEditingPlan);
        vm.SelectEntry(vm.PickerEntries.Single(row => row.EntryKey == target.Key));
        Assert.True(vm.TargetSelected);
        Assert.True(vm.IsModificationsEmpty);

        var growthAddress = vm.AddressRows.Single(row => row.LocusId == "GrowthRate" && row.CopyPosition == 0);
        vm.SelectLocusAddress(growthAddress);
        var first = Assert.Single(vm.Modifications);
        Assert.True(first.IsValid);
        Assert.True(first.HasCarrier);
        Assert.Equal("A", first.BeforeLabel);
        Assert.Equal("a", first.AfterLabel);
        Assert.Contains("Growth Carrier", first.CarrierLabel, StringComparison.Ordinal);
        Assert.DoesNotContain("gene-bank", first.CarrierLabel, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Gene bank", first.CarrierLabel, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Effective planned modifications: 1", vm.PlannedModificationCountText);
        Assert.Empty(harness.Operations.PreviewRequests);

        var yieldAddress = vm.AddressRows.Single(row => row.LocusId == "Yield" && row.CopyPosition == 0);
        vm.SelectLocusAddress(yieldAddress);
        Assert.Equal(2, vm.Modifications.Count);
        var second = vm.Modifications.Single(item => item.LocusId == "Yield");
        Assert.True(second.IsValid);
        Assert.Contains("Yield Carrier", second.CarrierLabel, StringComparison.Ordinal);
        Assert.Equal("Effective planned modifications: 2", vm.PlannedModificationCountText);

        harness.Operations.PreviewHandler = request => B64FakeOperations.EditPreview(request, new[]
        {
            new HostEngineeringChangePreview("GrowthRate", 0, "A", "a"),
            new HostEngineeringChangePreview("Yield", 0, "B", "b")
        }, goldBase: 2000, surcharge: 1000, multiplier: 0.75m, goldCost: 2250,
            policies: new[] { new HostGameplayPolicyLine(GameplayProfessionPolicies.GeneEngineerEditFeePolicyId,
                BaseOfficialContent.OwnerId, HostGameplayPolicyKind.GoldFee, "Gene Engineer: gene editing fee",
                "Lowers total editing fee", 1, 0.75m, true, true, null) },
            planToken: "edit-token-1");
        vm.Preview();
        var request = Assert.Single(harness.Operations.PreviewRequests);
        Assert.Equal(HostEngineeringOperation.GeneEditing, request.Operation);
        Assert.Equal(target.Slot, request.Source);
        Assert.Equal("seed", request.Role);
        Assert.Null(request.Output);
        Assert.Null(request.LocusId);
        Assert.Null(request.CarrierDefinitionId);
        Assert.Equal(2, request.Replacements!.Count);
        Assert.Equal(new HostEngineeringReplacement("GrowthRate", 0, growthCarrier.Slot), request.Replacements[0]);
        Assert.Equal(new HostEngineeringReplacement("Yield", 0, yieldCarrier.Slot), request.Replacements[1]);
        Assert.Equal(HostEngineeringInfoVisibility.NoChromosomeStructure, request.Visibility);
        Assert.True(vm.IsPreviewAvailable);
        Assert.Equal(2, vm.PreviewChanges.Count);
        Assert.Equal("A", vm.PreviewChanges[0].BeforeLabel);
        Assert.Equal("a", vm.PreviewChanges[0].AfterLabel);
        Assert.Contains("Growth Speed", vm.PreviewChanges[0].AddressLabel, StringComparison.Ordinal);
        Assert.Contains("Yield", vm.PreviewChanges[1].AddressLabel, StringComparison.Ordinal);
        Assert.Contains("2250g", vm.PreviewGoldFinalText, StringComparison.Ordinal);
        Assert.Contains("2000g", vm.PreviewGoldBaseText, StringComparison.Ordinal);
        Assert.Contains("1000g", vm.PreviewSurchargeText, StringComparison.Ordinal);
        Assert.Contains("×0.75", vm.PreviewMultiplierText, StringComparison.Ordinal);
        Assert.Contains("Backpack", vm.PreviewTargetText, StringComparison.Ordinal);
        Assert.NotEmpty(vm.PreviewTraits);
        Assert.Contains(vm.PreviewTraits, row => row.HasChangedLabel && row.TitleText.Contains("Growth Speed",
            StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(vm.PreviewTraits, row => row.TypeLabel == "Numeric" && row.ValueLabel.Contains('%'));
        // Output selection: Auto by default; explicit backpack/gene bank changes request and invalidates preview.
        Assert.Equal(EngineeringOutputMode.Auto, vm.EditingOutputOptions.Single(option => option.Selected).Mode);
        vm.SelectOutput(vm.EditingOutputOptions.Single(option => option.Mode == EngineeringOutputMode.Backpack));
        Assert.False(vm.HasPreview);
        Assert.True(vm.ShowPreviewStaleNotice);
        vm.Preview();
        Assert.Equal(new HostEngineeringSlotRef("player", ""), harness.Operations.PreviewRequests[^1].Output);
        vm.SelectOutput(vm.EditingOutputOptions.Single(option => option.Mode == EngineeringOutputMode.GeneBank));
        vm.Preview();
        Assert.Equal(new HostEngineeringSlotRef("gene-bank", ""), harness.Operations.PreviewRequests[^1].Output);

        // Hidden Host changes (filtered) must be marked unknown/restricted and must not compute local predicted traits.
        harness.Operations.PreviewHandler = req => B64FakeOperations.DefaultPreview(req, 2000, 1000, 0.75m, 2250,
            new[] { GeneEngineerLine(0.75m) },
            new HostEngineeringResultPreview("GeneticMaterial", BaseOfficialContent.ParsnipSpeciesId, 2),
            new HostEngineeringSlotRef("player", "0"), "hidden-token");
        vm.Preview();
        Assert.True(vm.IsPreviewAvailable);
        Assert.False(vm.HasPreviewChanges);
        Assert.True(vm.ShowPreviewChangesNotice);
        Assert.Contains("restricted", vm.PreviewChangesNotice, StringComparison.OrdinalIgnoreCase);
        Assert.False(vm.HasPreviewTraits);
        Assert.True(vm.ShowPreviewTraitsNotice);
        Assert.Contains("unknown", vm.PreviewTraitsNotice, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GrowthRate", vm.PreviewResultText, StringComparison.Ordinal);
        Assert.DoesNotContain("Yield", vm.PreviewResultText, StringComparison.Ordinal);
        Assert.DoesNotContain("GrowthRate", string.Join("\n", vm.PreviewChanges.Select(row => row.AddressLabel)));
        Assert.Empty(vm.PreviewTraits);

        // Removing a draft invalidates preview and updates effective count; clear removes all.
        var beforeRemove = vm.Modifications.Count;
        vm.RemoveModification(vm.Modifications[0]);
        Assert.Equal(beforeRemove - 1, vm.Modifications.Count);
        Assert.False(vm.HasPreview);
        Assert.Equal("Effective planned modifications: 1", vm.PlannedModificationCountText);
        vm.ClearModifications();
        Assert.True(vm.IsModificationsEmpty);
        Assert.Equal("Effective planned modifications: 0", vm.PlannedModificationCountText);
        vm.SelectLocusAddress(growthAddress);
        Assert.Single(vm.Modifications);
    }

    [Fact]
    public void RefreshInvalidatesPreviewReconcilesSelectionsAndDuplicateSubmitIsPrevented()
    {
        var (env, donor, blank) = ExtractionEnv();
        var harness = new B64Harness(env, coreRevision: 5, money: 10000);
        var vm = harness.Vm;
        vm.SelectEntry(vm.PickerEntries.Single(row => row.EntryKey == donor.Key));
        vm.SelectLocusAddress(vm.AddressRows.First(row => row.LocusId == "GrowthRate" && row.CopyPosition == 0));
        vm.SelectPickerRole(vm.PickerRoles.Single(option => option.Role == EngineeringPickerRole.BlankCarrier));
        vm.SelectEntry(vm.PickerEntries.Single(row => row.EntryKey == blank.Key));
        vm.Preview();
        Assert.True(vm.IsPreviewAvailable);
        vm.BeginExecute();
        Assert.True(vm.ShowExecuteConfirmation);

        // Source change invalidates preview/confirmation and prevents stale execute; legal intent is preserved.
        harness.SetSource(skillLevel: 10, coreRevision: 6, money: 9000);
        Assert.False(vm.HasPreview);
        Assert.True(vm.ShowPreviewStaleNotice);
        Assert.False(vm.ShowExecuteConfirmation);
        Assert.True(vm.DonorSelected);
        Assert.True(vm.HasExtractionList);
        Assert.False(vm.BlankAutoSelected);
        vm.ConfirmExecute();
        Assert.Empty(harness.Operations.ExecuteRequests);
        Assert.Contains("preview", vm.LastErrorLabel, StringComparison.OrdinalIgnoreCase);

        // Removing the manually selected blank carrier drops only that intent (back to auto) and keeps legal donor/target.
        env.Entries.Remove(blank);
        harness.SetSource(skillLevel: 10, coreRevision: 7, money: 9000);
        Assert.True(vm.DonorSelected);
        Assert.True(vm.HasExtractionList);
        Assert.True(vm.BlankAutoSelected);
        Assert.Contains("cleared", vm.StatusLabel, StringComparison.OrdinalIgnoreCase);

        // Consumption of donor clears donor and target selections.
        env.Entries.Remove(donor);
        harness.SetSource(skillLevel: 10, coreRevision: 8, money: 9000);
        Assert.False(vm.DonorSelected);
        Assert.False(vm.HasExtractionList);
        Assert.False(vm.HasPreview);

        // Re-prepare for duplicate submit / reentrant execution tests.
        var fresh = env.AddMaterial("0", "mat-harvest-2", env.Record("parsnip", ("GrowthRate", new[] { "A", "a" })),
            "parsnip", "harvest", "(O)24", 2);
        var freshBlank = env.AddBlank("1", 2);
        harness.SetSource(skillLevel: 10, coreRevision: 9, money: 10000);
        vm.SelectEntry(vm.PickerEntries.Single(row => row.EntryKey == fresh.Key));
        vm.SelectLocusAddress(vm.AddressRows.First(row => row.LocusId == "GrowthRate" && row.CopyPosition == 0));
        _ = freshBlank;
        harness.Operations.PreviewHandler = request => B64FakeOperations.DefaultPreview(request,
            planToken: "dup-token");
        vm.Preview();
        vm.BeginExecute();
        int executeCalls = 0;
        harness.Operations.ExecuteHandler = request =>
        {
            executeCalls++;
            vm.ConfirmExecute();
            return new HostEngineeringOperationResult(HostOperationStatus.Completed, TransactionId: "tx-dup",
                ResultId: "r-dup", TargetSlot: new HostEngineeringSlotRef("player", "0"), GoldSpent: 500,
                PlanToken: request.ExpectedPlanToken);
        };
        vm.ConfirmExecute();
        Assert.Equal(1, executeCalls);
        Assert.Single(harness.Operations.ExecuteRequests);
        Assert.Equal(EngineeringOutcome.Success, vm.Outcome);

        // Refreshing during confirmation clears confirmation without calling Host.
        vm.SelectEntry(vm.PickerEntries.Single(row => row.EntryKey == fresh.Key));
        vm.SelectLocusAddress(vm.AddressRows.First(row => row.LocusId == "GrowthRate" && row.CopyPosition == 0));
        vm.Preview();
        vm.BeginExecute();
        harness.SetSource(skillLevel: 10, coreRevision: 10, money: 9999);
        Assert.False(vm.ShowExecuteConfirmation);
        Assert.False(vm.HasPreview);
        int executeBefore = harness.Operations.ExecuteRequests.Count;
        vm.ConfirmExecute();
        Assert.Equal(executeBefore, harness.Operations.ExecuteRequests.Count);

        // Reused receipt is reported as success without double charging; recovery failure does not claim rollback.
        vm.SelectEntry(vm.PickerEntries.Single(row => row.EntryKey == fresh.Key));
        vm.SelectLocusAddress(vm.AddressRows.First(row => row.LocusId == "GrowthRate" && row.CopyPosition == 0));
        vm.Preview();
        vm.BeginExecute();
        harness.Operations.ExecuteHandler = request => new HostEngineeringOperationResult(HostOperationStatus.Reused,
            TransactionId: "tx-reused", ResultId: "r-reused", GoldSpent: 500, PlanToken: request.ExpectedPlanToken);
        vm.ConfirmExecute();
        Assert.Equal(EngineeringOutcome.Success, vm.Outcome);
        Assert.Contains("already completed", vm.StatusLabel, StringComparison.OrdinalIgnoreCase);

        vm.SelectEntry(vm.PickerEntries.Single(row => row.EntryKey == fresh.Key));
        vm.SelectLocusAddress(vm.AddressRows.First(row => row.LocusId == "GrowthRate" && row.CopyPosition == 0));
        vm.Preview();
        vm.BeginExecute();
        harness.Operations.ExecuteHandler = request => new HostEngineeringOperationResult(
            HostOperationStatus.RecoveryRequired, "host.engineering.recovery_required", TransactionId: "tx-recovery",
            PlanToken: request.ExpectedPlanToken);
        vm.ConfirmExecute();
        Assert.Equal(EngineeringOutcome.Failure, vm.Outcome);
        Assert.Contains("recovery", vm.LastErrorLabel, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("rollback", vm.LastErrorLabel, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("rolled back", vm.StatusLabel, StringComparison.OrdinalIgnoreCase);

        // Menu close clears unsubmitted plan/preview and blocks further Host calls even if methods are invoked directly.
        vm.OnClosed();
        Assert.False(vm.HasPreview);
        Assert.False(vm.DonorSelected);
        Assert.False(vm.HasExtractionList);
        Assert.False(vm.ShowExecuteConfirmation);
        int previewCount = harness.Operations.PreviewRequests.Count;
        int executeCount = harness.Operations.ExecuteRequests.Count;
        vm.Preview();
        vm.BeginExecute();
        vm.ConfirmExecute();
        vm.Refresh();
        Assert.Equal(previewCount, harness.Operations.PreviewRequests.Count);
        Assert.Equal(executeCount, harness.Operations.ExecuteRequests.Count);
    }

    [Fact]
    public void MultiplayerReadOnlyAndUnavailableGatesBlockAllHostWrites()
    {
        var (env, donor, _) = ExtractionEnv();
        var guest = new B64Harness(env, access: EngineeringWorkbenchAccess.GuestReadOnly, canWrite: false);
        Assert.True(guest.Vm.IsGuestReadOnly);
        Assert.False(guest.Vm.CanWrite);
        Assert.True(guest.Vm.ShowReadOnlyNotice);
        Assert.Contains("Guests", guest.Vm.ReadOnlyReason, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(guest.Vm.PickerEntries);
        guest.Vm.Preview();
        guest.Vm.BeginExecute();
        guest.Vm.ConfirmExecute();
        Assert.Equal(EngineeringOutcome.Multiplayer, guest.Vm.Outcome);
        Assert.Empty(guest.Operations.PreviewRequests);
        Assert.Empty(guest.Operations.ExecuteRequests);

        var unavailable = new B64Harness(env, access: EngineeringWorkbenchAccess.Unavailable, canWrite: false,
            skillLevel: 10, errorCode: "host.save.unavailable");
        unavailable.Vm.Preview();
        unavailable.Vm.BeginExecute();
        unavailable.Vm.ConfirmExecute();
        Assert.False(unavailable.Vm.CanWrite);
        Assert.Equal(EngineeringOutcome.Unavailable, unavailable.Vm.Outcome);
        Assert.Empty(unavailable.Operations.PreviewRequests);
        Assert.Empty(unavailable.Operations.ExecuteRequests);

        var readOnly = new B64Harness(env, access: EngineeringWorkbenchAccess.ReadOnly, canWrite: false, skillLevel: 10);
        Assert.True(readOnly.Vm.IsReadOnly);
        Assert.True(readOnly.Vm.ShowReadOnlyNotice);
        Assert.Contains("write gate", readOnly.Vm.ReadOnlyReason, StringComparison.OrdinalIgnoreCase);
        readOnly.Vm.SelectEntry(readOnly.Vm.PickerEntries.Single(row => row.EntryKey == donor.Key));
        readOnly.Vm.SelectLocusAddress(readOnly.Vm.AddressRows.First(row => row.LocusId == "GrowthRate" && row.CopyPosition == 0));
        readOnly.Vm.Preview();
        Assert.Single(readOnly.Operations.PreviewRequests);
        Assert.True(readOnly.Vm.IsPreviewAvailable);
        Assert.False(readOnly.Vm.CanRequestExecute);
        readOnly.Vm.BeginExecute();
        readOnly.Vm.ConfirmExecute();
        Assert.Empty(readOnly.Operations.ExecuteRequests);
        Assert.Contains("write gate", readOnly.Vm.LastErrorLabel, StringComparison.OrdinalIgnoreCase);

        // Direct ConfirmExecute without explicit preview/confirmation is rejected for a writable host too.
        var writable = new B64Harness(env);
        writable.Vm.ConfirmExecute();
        Assert.Empty(writable.Operations.ExecuteRequests);
        Assert.Contains("confirmation", writable.Vm.LastErrorLabel, StringComparison.OrdinalIgnoreCase);

        // Gene bank output unsupported by Host source is hidden/unavailable and never fabricated.
        var noBank = new B64Harness(env, geneBankSupported: false);
        noBank.Vm.SelectEntry(noBank.Vm.PickerEntries.Single(row => row.EntryKey == donor.Key));
        noBank.Vm.SelectLocusAddress(noBank.Vm.AddressRows.First(row => row.LocusId == "GrowthRate" && row.CopyPosition == 0));
        var geneBank = noBank.Vm.ExtractionOutputOptions.Single(option => option.Mode == EngineeringOutputMode.GeneBank);
        Assert.False(geneBank.Available);
        noBank.Vm.SelectOutput(geneBank);
        Assert.Contains("Unsupported", noBank.Vm.LastErrorLabel, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(noBank.Operations.PreviewRequests);
    }

    private static string ReadFile(params string[] parts) =>
        File.ReadAllText(Path.Combine(new[] { B2TestSupport.RepoRoot() }.Concat(parts).ToArray()));

    [Fact]
    public void WorkbenchViewLocalizationBindingsAndPackagingAreSynchronized()
    {
        var english = LoadTranslations("default.json");
        var chinese = LoadTranslations("zh.json");
        Assert.Equal(english.Keys.OrderBy(key => key, StringComparer.Ordinal),
            chinese.Keys.OrderBy(key => key, StringComparer.Ordinal));
        var baseDir = B2TestSupport.BaseDirectory();
        var pattern = new Regex("\"(engineering\\.[A-Za-z0-9._-]+)\"");
        var used = new HashSet<string>(StringComparer.Ordinal);
        foreach (var file in new[]
                {
                    "Gameplay/EngineeringStructure.cs", "Gameplay/EngineeringMaterialSelection.cs",
                    "Gameplay/EngineeringWorkbenchViewModel.cs", "EngineeringRuntime.cs", "ModEntry.cs",
                    "Ui/GeneticsBrowserUi.cs"
                })
        {
            var full = Path.Combine(baseDir, file.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(full)) continue;
            foreach (Match match in pattern.Matches(File.ReadAllText(full)))
                used.Add(match.Groups[1].Value);
        }
        // Runtime reason keys referenced only by constant strings in the new files are still checked explicitly.
        foreach (var key in new[]
                {
                    "engineering.action.select-item", "engineering.action.highlight", "engineering.structure.addresses",
                    "engineering.preview.lost"
                }) used.Add(key);
        foreach (var key in used)
        {
            Assert.True(english.ContainsKey(key), "Missing English key '" + key + "'.");
            Assert.True(chinese.ContainsKey(key), "Missing Chinese key '" + key + "'.");
            Assert.False(string.IsNullOrWhiteSpace(english[key]), key);
            Assert.False(string.IsNullOrWhiteSpace(chinese[key]), key);
            Assert.NotEqual(english[key], chinese[key]);
        }
        foreach (var key in new[]
                {
                    "engineering.title", "engineering.tab.extraction", "engineering.tab.editing",
                    "engineering.unlock.condition", "engineering.structure.loci.restricted",
                    "engineering.structure.chromosomes.restricted", "engineering.picker.show-unavailable",
                    "engineering.picker.carrier-unverified", "engineering.plan.extraction-limit",
                    "engineering.error.gold_insufficient", "engineering.error.no_output_space",
                    "engineering.error.multiplayer", "engineering.preview.stale", "engineering.success.badge"
                })
        {
            Assert.True(english.ContainsKey(key), key);
            Assert.True(chinese.ContainsKey(key), key);
            Assert.NotEqual(english[key], chinese[key]);
        }

        string view = ReadFile("StardewGenetics.Base", "assets", "views", "EngineeringWorkbench.sml");
        foreach (var expected in new[]
                {
                    "*repeat={Tabs}", "click=|^SelectTab(this)|", "click=|^SelectPickerRole(this)|",
                    "click=|^SelectSourceFilter(this)|", "click=|^ToggleShowUnavailable()|",
                    "text={<>PickerSearchText}", "*repeat={PickerEntries}", "click=|^SelectEntry(this)|",
                    "text={<>StructureSearchText}", "*repeat={StructureViews}", "click=|^SelectStructureView(this)|",
                    "*repeat={LocusFilters}", "click=|^SelectLocusFilter(this)|", "*repeat={Chromosomes}",
                    "click=|^SelectChromosome(this)|", "*repeat={LocusRows}", "click=|^LocateLocusChromosome(this)|",
                    "click=|^LocateLocusTraits(this)|", "click=|^SelectLocusRow(this)|", "*repeat={AddressRows}",
                    "click=|^SelectLocusAddress(this)|", "*repeat={TraitRows}", "click=|^LocateTraitLoci(this)|",
                    "*repeat={ExtractionList}", "click=|^RemoveExtractionTarget(this)|", "click=|^SelectBlankAuto()|",
                    "*repeat={ExtractionOutputOptions}", "click=|^SelectOutput(this)|",
                    "*repeat={Modifications}", "click=|^SelectModification(this)|", "click=|^RemoveModification(this)|",
                    "click=|^ClearModifications()|", "*repeat={EditingOutputOptions}", "click=|^Preview()|",
                    "click=|^BeginExecute()|", "click=|^ConfirmExecute()|", "click=|^CancelExecute()|",
                    "*repeat={PreviewChanges}", "*repeat={PreviewTraits}", "*repeat={PreviewPolicies}",
                    "*if={ShowLockedNotice}", "*if={ShowReadOnlyNotice}", "*if={HasPreview}",
                    "*if={ShowExecuteConfirmation}", "text={StatusLabel}", "opacity={SuccessBadgeOpacity}",
                    "text={SuccessBadgeLabel}",
                    "text={LockedNoticeText}", "text={ReadOnlyReason}", "text={FeeParametersLabel}",
                    "@Mods/StardewGenetics.Base/Sprites/carriers:1", "@Mods/StardewGenetics.Base/Sprites/carriers:0",
                    "@Mods/StardewGenetics.Base/Sprites/codex:sprout", "@Mods/StardewGenetics.Base/Sprites/codex:chromosome",
                    "@Mods/StardewGenetics.Base/Sprites/breeding:flask", "<scrollable"
                })
            Assert.Contains(expected, view, StringComparison.Ordinal);
        Assert.DoesNotContain("GeneticsBrowser", view, StringComparison.Ordinal);
        // Every click handler in the view resolves to a real public ViewModel method.
        var vmMethods = typeof(EngineeringWorkbenchViewModel).GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Select(method => method.Name).ToHashSet(StringComparer.Ordinal);
        foreach (Match match in Regex.Matches(view, @"\^([A-Za-z0-9_]+)\("))
            Assert.Contains(match.Groups[1].Value, vmMethods);
        // Every data binding resolves to a real public property on the view model or a row option/item.
        var bindingTypes = new[]
        {
            typeof(EngineeringWorkbenchViewModel), typeof(EngineeringTabOption), typeof(EngineeringPickerRoleOption),
            typeof(EngineeringSourceFilterOption), typeof(EngineeringStructureViewOption), typeof(EngineeringLocusFilterOption),
            typeof(EngineeringOutputOption), typeof(EngineeringExtractionTargetRow), typeof(EngineeringModificationDraft),
            typeof(EngineeringPreviewChangeRow), typeof(EngineeringPolicyRow), typeof(EngineeringPickerRow),
            typeof(EngineeringChromosomeRow), typeof(EngineeringLocusRow), typeof(EngineeringAddressRow),
            typeof(EngineeringTraitRow)
        };
        var boundProperties = bindingTypes.SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            .Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
        foreach (Match match in Regex.Matches(view, @"\{(?:<>)?([A-Za-z_][A-Za-z0-9_]*)\}"))
            Assert.True(boundProperties.Contains(match.Groups[1].Value), "Unbound view property '" + match.Groups[1].Value + "'.");
        foreach (var property in new[]
                {
                    "Title", "Subtitle", "Tabs", "PickerHeader", "PickerRoles", "SourceFilters", "PickerEntries",
                    "StructureHeader", "StructureViews", "LocusFilters", "Chromosomes", "LocusRows", "AddressRows",
                    "TraitRows", "DonorSummary", "BlankSummary", "ExtractionList", "ExtractionOutputOptions",
                    "TargetSummary", "Modifications", "EditingOutputOptions", "PlannedModificationCountText",
                    "HasPreview", "PreviewChanges", "PreviewTraits", "PreviewPolicies", "PreviewGoldFinalText",
                    "ExecuteConfirmationText", "ShowExecuteConfirmation", "CanRequestExecute", "SkillLabel",
                    "ProfessionLabel", "FeeParametersLabel", "ExtractionUnlockLabel", "EditingUnlockLabel",
                    "StatusLabel", "LastErrorLabel", "ShowSuccessBadge", "SuccessBadgeOpacity", "ReadOnlyReason",
                    "ShowReadOnlyNotice", "ShowLockedNotice", "LockedNoticeText"
                })
            Assert.NotNull(typeof(EngineeringWorkbenchViewModel).GetProperty(property, BindingFlags.Public | BindingFlags.Instance));
        foreach (var method in new[]
                {
                    "Refresh", "SelectTab", "SelectStructureView", "SelectPickerRole", "SelectSourceFilter",
                    "ToggleShowUnavailable", "SelectEntry", "SelectBlankAuto", "SelectOutput", "SelectLocusAddress",
                    "SelectLocusRow", "SelectChromosome", "LocateLocusChromosome", "LocateLocusTraits",
                    "LocateTraitLoci", "SelectModification", "RemoveModification", "ClearModifications",
                    "RemoveExtractionTarget", "Preview", "BeginExecute", "CancelExecute", "ConfirmExecute"
                })
            Assert.Contains(method, vmMethods);

        var project = ReadFile("StardewGenetics.Base", "StardewGenetics.Base.csproj");
        var script = ReadFile("scripts", "package-dev.ps1");
        Assert.Contains("assets/views/EngineeringWorkbench.sml", project, StringComparison.Ordinal);
        Assert.Contains("assets/views/EngineeringWorkbench.sml", script, StringComparison.Ordinal);
        var entry = ReadFile("StardewGenetics.Base", "ModEntry.cs");
        Assert.Contains("IGeneticsHostEngineering", entry, StringComparison.Ordinal);
        Assert.Contains("EngineeringRuntime", entry, StringComparison.Ordinal);
        Assert.Contains("TryOpenGeneWorkbench", entry, StringComparison.Ordinal);
        Assert.Contains("CreateGameteViewModel", entry, StringComparison.Ordinal);
        Assert.Contains("OpenGameteEngineeringWorkbench", entry, StringComparison.Ordinal);
        Assert.Contains("EngineeringContent.GeneWorkbenchPendingNoticeKey", entry, StringComparison.Ordinal);
        Assert.Contains("AdvanceEngineeringWorkbenchWork", entry, StringComparison.Ordinal);
        Assert.DoesNotContain("AddCustomSkillExperience", entry, StringComparison.Ordinal);
        Assert.DoesNotContain("RealRemoteWritesEnabled=true", entry, StringComparison.Ordinal);
        var ui = ReadFile("StardewGenetics.Base", "Ui", "GeneticsBrowserUi.cs");
        foreach (var expected in new[]
                {
                    "EngineeringWorkbenchViewAssetName", "OpenEngineeringWorkbench", "RefreshActiveEngineeringWorkbench",
                    "AdvanceEngineeringWorkbenchWork", "ReleaseEngineeringWorkbench", "OnClosed",
                    "GameteEngineeringWorkbenchViewAssetName", "OpenGameteEngineeringWorkbench"
                })
            Assert.Contains(expected, ui, StringComparison.Ordinal);
        var runtime = ReadFile("StardewGenetics.Base", "EngineeringRuntime.cs");
        foreach (var expected in new[]
                {
                    "QueryGeneBankCarriers", "PreviewEngineering", "ExecuteEngineering",
                    "QueryMaterialEligibility", "QueryGeneBankMaterialEligibility",
                    "HostApiCapabilities.Engineering", "engineering.readonly.guest", "IsMainPlayer"
                })
            Assert.Contains(expected, runtime, StringComparison.Ordinal);
        Assert.Contains("host.main_player_required", runtime, StringComparison.Ordinal);
        Assert.DoesNotContain("AddCustomSkillExperience", runtime, StringComparison.Ordinal);
        Assert.DoesNotContain("ReadExtensionData", runtime, StringComparison.Ordinal);
        Assert.DoesNotContain("SMAPI.Types.SaveData", runtime, StringComparison.Ordinal);
        var contract = ReadFile("StardewGenetics.Base", "BaseHostApiContract.cs");
        Assert.Contains("HostApiCapabilities.Engineering", contract, StringComparison.Ordinal);
        // No new persistence keys or machines introduced by B6.4 (only view model/runtime reads and Host calls).
        foreach (var file in new[]
                {
                    "StardewGenetics.Base/Gameplay/EngineeringStructure.cs",
                    "StardewGenetics.Base/Gameplay/EngineeringMaterialSelection.cs",
                    "StardewGenetics.Base/Gameplay/EngineeringWorkbenchViewModel.cs"
                })
        {
            var content = ReadFile(file.Split('/'));
            foreach (var forbidden in new[] { "GeneticsService", "GeneEditingService", "ContentPatcher", "Automate", "GenericModConfigMenu", "SpaceCore" })
                Assert.DoesNotContain(forbidden, content, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static Dictionary<string, string> LoadTranslations(string file)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(
            Path.Combine(B2TestSupport.BaseDirectory(), "i18n", file)));
        return document.RootElement.EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value.GetString() ?? string.Empty,
                StringComparer.Ordinal);
    }
}
