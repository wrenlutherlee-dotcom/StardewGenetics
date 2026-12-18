using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Production.Tests;

public sealed class B6InheritanceR1Tests
{
    [Fact]
    public void ExtractionConservesOneUnitPerSuccessUpToSourceQuantity()
    {
        var env = new InheritanceTestEnv();
        env.TrackMaterial("batch", InheritanceTestEnv.CropRecord("A", "a", "R", "r"), quantity: 3);
        InheritanceExtractionPlan? lastPlan = null;
        for (int i = 0; i < 3; i++)
        {
            var time = new GeneticTime("game:b6", 10 + i);
            var planned = env.PlanExtraction("batch", "Growth", 1, "carrier-" + i, "trace-" + i, time: time);
            Assert.True(planned.Success, planned.Error);
            Assert.Equal(1, planned.Plan!.SourceConsumption.Quantity);
            Assert.Equal("batch", planned.Plan.SourceConsumption.MaterialId);
            var applied = env.Core.InheritanceEngineering.ApplyExtraction(env.Save, planned.Plan);
            Assert.True(applied.Success, applied.Error);
            Assert.Equal(1, applied.Carrier!.Quantity);
            var source = env.Save.Lifecycle.Find("batch")!;
            if (i < 2)
            {
                Assert.Equal(2 - i, source.Quantity);
                Assert.Equal("core.active", source.State);
            }
            else
            {
                Assert.Equal("core.consumed", source.State);
                Assert.Equal(1, source.Quantity);
            }
            Assert.NotNull(env.Save.Lifecycle.FindCarrier("carrier-" + i));
            Assert.Null(env.Save.Lifecycle.Find("carrier-" + i));
            Assert.Equal(i + 1, env.Save.EngineeringTraces.ForSource("batch").Count);
            lastPlan = planned.Plan;
        }
        Assert.Equal(3, env.Save.Lifecycle.Export().Carriers!.Count);
        Assert.Equal(3, env.Save.EngineeringTraces.Count);
        var afterThree = env.SnapshotJson();
        var fourth = env.PlanExtraction("batch", "Growth", 1, "carrier-3", "trace-3",
            time: new GeneticTime("game:b6", 20));
        Assert.False(fourth.Success);
        Assert.Equal(InheritanceErrorCodes.InactiveMaterial, fourth.Error);
        var repeated = env.Core.InheritanceEngineering.ApplyExtraction(env.Save, lastPlan);
        Assert.False(repeated.Success);
        Assert.Equal(afterThree, env.SnapshotJson());

        env.TrackMaterial("batch-fail", InheritanceTestEnv.CropRecord("A", "a", "R", "r"), quantity: 2);
        var beforeFailedPlan = env.SnapshotJson();
        var failed = env.PlanExtraction("batch-fail", "Growth", 5, "carrier-fail", "trace-fail");
        Assert.False(failed.Success);
        Assert.Equal(InheritanceErrorCodes.InvalidSelection, failed.Error);
        Assert.Equal(beforeFailedPlan, env.SnapshotJson());
        Assert.Equal(2, env.Save.Lifecycle.Find("batch-fail")!.Quantity);
        Assert.Equal("core.active", env.Save.Lifecycle.Find("batch-fail")!.State);
        Assert.Null(env.Save.Lifecycle.FindCarrier("carrier-fail"));
        Assert.Null(env.Save.EngineeringTraces.Find("trace-fail"));
    }

    [Fact]
    public void TamperedExtractionPlanAndPreflightFailureLeaveStateUnchanged()
    {
        var env = new InheritanceTestEnv();
        env.TrackMaterial("batch-tamper", InheritanceTestEnv.CropRecord("A", "a", "R", "r"), quantity: 2);
        var planned = env.PlanExtraction("batch-tamper", "Growth", 1, "carrier-good", "trace-good");
        Assert.True(planned.Success, planned.Error);
        var plan = planned.Plan!;
        var before = env.SnapshotJson();
        var tampered = new[]
        {
            plan with { SourceConsumption = new InheritanceMaterialConsumption("batch-tamper", 2) },
            plan with { Carrier = plan.Carrier with { MaterialId = "forged-carrier" } },
            plan with { Trace = plan.Trace with { Id = "forged-trace" } },
            plan with { NewCarrierMaterialId = "forged-carrier-id" },
            plan with { LocusId = "Color" }
        };
        foreach (var candidate in tampered)
        {
            var result = env.Core.InheritanceEngineering.ApplyExtraction(env.Save, candidate);
            Assert.False(result.Success);
            Assert.Equal(InheritanceErrorCodes.StalePlan, result.Error);
            Assert.Equal(before, env.SnapshotJson());
        }
        Assert.Equal(2, env.Save.Lifecycle.Find("batch-tamper")!.Quantity);
        Assert.Null(env.Save.Lifecycle.FindCarrier("carrier-good"));
        Assert.Null(env.Save.EngineeringTraces.Find("trace-good"));

        var noInheritance = CoreSaveState.Create(env.Core.Definitions, "save-no-inherit");
        noInheritance.Lifecycle.Track(InheritanceTestEnv.CropRecord("A", "a", "R", "r"), "source-solo", 2,
            InheritanceTestEnv.Time, "create-solo");
        var soloRequest = new InheritanceExtractionRequest("source-solo", MaterialRoles.Harvest, "Growth", 1,
            InheritanceTestEnv.CarrierId, "carrier-solo", "trace-solo", InheritanceTestEnv.Time);
        var soloPlan = env.Core.InheritanceEngineering.PlanExtraction(noInheritance, soloRequest);
        Assert.True(soloPlan.Success, soloPlan.Error);
        var soloBefore = CoreSaveCodec.Encode(noInheritance.Export(0));
        var soloApply = env.Core.InheritanceEngineering.ApplyExtraction(noInheritance, soloPlan.Plan!);
        Assert.False(soloApply.Success);
        Assert.Equal(InheritanceErrorCodes.StateConflict, soloApply.Error);
        Assert.Equal(soloBefore, CoreSaveCodec.Encode(noInheritance.Export(0)));
        Assert.Equal(2, noInheritance.Lifecycle.Find("source-solo")!.Quantity);
        Assert.Equal("core.active", noInheritance.Lifecycle.Find("source-solo")!.State);
        Assert.Null(noInheritance.Lifecycle.FindCarrier("carrier-solo"));
        Assert.Null(noInheritance.EngineeringTraces.Find("trace-solo"));

        Assert.True(env.Core.InheritanceEngineering.ApplyExtraction(env.Save, plan).Success);
        Assert.Equal(1, env.Save.Lifecycle.Find("batch-tamper")!.Quantity);
        Assert.NotNull(env.Save.Lifecycle.FindCarrier("carrier-good"));
        Assert.NotNull(env.Save.EngineeringTraces.Find("trace-good"));
    }

    [Fact]
    public void OldExtractionPlanAfterSourceChangeAndConcurrentCandidatesCannotDuplicateResources()
    {
        var env = new InheritanceTestEnv();
        env.TrackMaterial("source", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        var plan = env.PlanExtraction("source", "Growth", 1, "carrier-old", "trace-old").Plan!;
        var later = InheritanceTestEnv.Later;
        Assert.True(env.Save.Lifecycle.ChangeState("source", "core.destroyed", later, "destroy-source",
            "test.destroy"));
        var destroyedSnapshot = env.SnapshotJson();
        var stale = env.Core.InheritanceEngineering.ApplyExtraction(env.Save, plan);
        Assert.False(stale.Success);
        Assert.Equal(InheritanceErrorCodes.InactiveMaterial, stale.Error);
        Assert.Equal(destroyedSnapshot, env.SnapshotJson());
        Assert.Equal("core.destroyed", env.Save.Lifecycle.Find("source")!.State);
        Assert.Null(env.Save.Lifecycle.FindCarrier("carrier-old"));
        Assert.Null(env.Save.EngineeringTraces.Find("trace-old"));

        var concurrent = new InheritanceTestEnv();
        concurrent.TrackMaterial("source", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        var first = concurrent.PlanExtraction("source", "Growth", 1, "carrier-a", "trace-a");
        var second = concurrent.PlanExtraction("source", "Growth", 1, "carrier-b", "trace-b");
        Assert.True(first.Success, first.Error);
        Assert.True(second.Success, second.Error);
        CoreSaveState? Restore(CoreSaveSnapshot snapshot) =>
            concurrent.Core.TryRestoreSave(InheritanceTestEnv.SaveId, snapshot, out var state) ? state : null;
        var store = new InMemoryCoreTransactionStore(concurrent.Save.Export(0));
        var transactions = new CoreTransactions(store, Restore);
        var preparedA = transactions.Prepare("tx-a", "fp-a", 0, candidate =>
            concurrent.Core.InheritanceEngineering.ApplyExtraction(candidate, first.Plan!).Success,
            out var preparedTransactionA);
        Assert.Equal(TransactionStatus.Prepared, preparedA.Status);
        var preparedB = transactions.Prepare("tx-b", "fp-b", 0, candidate =>
            concurrent.Core.InheritanceEngineering.ApplyExtraction(candidate, second.Plan!).Success,
            out var preparedTransactionB);
        Assert.Equal(TransactionStatus.Prepared, preparedB.Status);
        Assert.Equal(TransactionStatus.Committed, transactions.Commit(preparedTransactionA!).Status);
        Assert.Equal(TransactionStatus.Conflict, transactions.Commit(preparedTransactionB!).Status);
        var committed = Restore(store.Read())!;
        Assert.Equal(1, store.Read().Revision);
        Assert.Equal("core.consumed", committed.Lifecycle.Find("source")!.State);
        Assert.NotNull(committed.Lifecycle.FindCarrier("carrier-a"));
        Assert.Null(committed.Lifecycle.FindCarrier("carrier-b"));
        Assert.Equal(1, committed.EngineeringTraces.Count);
        Assert.NotNull(committed.EngineeringTraces.Find("trace-a"));
        Assert.Null(committed.EngineeringTraces.Find("trace-b"));
        var committedSnapshot = CoreSaveCodec.Encode(committed.Export(1));
        var staleAgain = concurrent.Core.InheritanceEngineering.ApplyExtraction(committed, second.Plan!);
        Assert.False(staleAgain.Success);
        Assert.Equal(committedSnapshot, CoreSaveCodec.Encode(committed.Export(1)));

        var failedPrepare = transactions.Prepare("tx-tamper", "fp-tamper", 1, candidate =>
            concurrent.Core.InheritanceEngineering.ApplyExtraction(candidate,
                first.Plan! with { SourceConsumption = new InheritanceMaterialConsumption("source", 2) }).Success,
            out _);
        Assert.Equal(TransactionStatus.Rejected, failedPrepare.Status);
        Assert.Equal(1, store.Read().Revision);
        Assert.Equal(committedSnapshot, CoreSaveCodec.Encode(Restore(store.Read())!.Export(1)));
    }

    [Fact]
    public void TamperedEditPlanIsRejectedWithoutConsumingTargetOrCarriers()
    {
        var env = new InheritanceTestEnv();
        env.TrackFounder("seed-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"), "node-1", "family-1");
        env.TrackMaterial("donor-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        env.ExtractOk("donor-1", "Growth", 1, "carrier-a", "trace-ext");
        var planned = env.Core.InheritanceEngineering.PlanEdit(env.Save, env.EditRequest(
            "seed-1", "seed-edited", "node-edited", "trace-edit",
            new InheritanceReplacementRequest("Growth", 0, "carrier-a")));
        Assert.True(planned.Success, planned.Error);
        var plan = planned.Plan!;
        var before = env.SnapshotJson();
        var tamperedPlans = new[]
        {
            plan with { MaterialConsumptions = new[] { new InheritanceMaterialConsumption("seed-1", 2) } },
            plan with { NewMaterialId = "other-result" },
            plan with { TargetMaterialId = "donor-1" },
            plan with { Changes = Array.Empty<InheritanceEditChange>() }
        };
        foreach (var candidate in tamperedPlans)
        {
            var result = env.Core.InheritanceEngineering.ApplyEdit(env.Save, candidate);
            Assert.False(result.Success);
            Assert.Equal(InheritanceErrorCodes.StalePlan, result.Error);
            Assert.Equal(before, env.SnapshotJson());
        }
        Assert.Equal("core.active", env.Save.Lifecycle.Find("seed-1")!.State);
        Assert.Equal("core.active", env.Save.Lifecycle.FindCarrier("carrier-a")!.State);
        Assert.Null(env.Save.Lifecycle.Find("seed-edited"));
        Assert.Null(env.Save.EngineeringTraces.Find("trace-edit"));
    }

    [Fact]
    public void LegacyPublicSignaturesAndOldOverloadsRemainAvailableWithUnifiedReleaseVersion()
    {
        Assert.Equal("0.3.0-alpha", GeneticsApiVersion.Current);
        Assert.Equal(1 << 10, (int)GeneticsCapability.StabilityEvaluation);
        Assert.Equal(1 << 11, (int)GeneticsCapability.InheritanceEngineering);
        Assert.NotNull(typeof(LifecycleService).GetConstructor(new[] { typeof(DefinitionRegistry) }));
        Assert.NotNull(typeof(LifecycleService).GetConstructor(
            new[] { typeof(DefinitionRegistry), typeof(InheritanceDefinitionRegistry) }));
        Assert.NotNull(typeof(CoreSaveState).GetMethod("Create", new[]
        {
            typeof(DefinitionRegistry), typeof(string), typeof(Action<LifecycleService>),
            typeof(Func<PollinationService>), typeof(Func<JournaledOperations>),
            typeof(Func<JournaledReproduction>)
        }));
        Assert.NotNull(typeof(CoreSaveState).GetMethod("Create", new[]
        {
            typeof(DefinitionRegistry), typeof(string), typeof(Action<LifecycleService>),
            typeof(Func<PollinationService>), typeof(Func<JournaledOperations>),
            typeof(Func<JournaledReproduction>), typeof(InheritanceDefinitionRegistry)
        }));
        var restoreOverloads = typeof(CoreSaveState).GetMethods()
            .Where(method => method.Name == "TryRestore").ToArray();
        Assert.Contains(restoreOverloads, method => method.GetParameters().Length == 8);
        Assert.Contains(restoreOverloads, method => method.GetParameters().Length == 9);
        Assert.NotNull(typeof(ProtectedSaveLoader).GetMethod("Load", new[]
        {
            typeof(DefinitionRegistry), typeof(string), typeof(string), typeof(Action<LifecycleService>),
            typeof(Func<PollinationService>), typeof(Func<JournaledOperations>),
            typeof(Func<JournaledReproduction>)
        }));
        Assert.NotNull(typeof(ProtectedSaveLoader).GetMethod("Load", new[]
        {
            typeof(DefinitionRegistry), typeof(string), typeof(string), typeof(Action<LifecycleService>),
            typeof(Func<PollinationService>), typeof(Func<JournaledOperations>),
            typeof(Func<JournaledReproduction>), typeof(InheritanceDefinitionRegistry)
        }));

        var env = new InheritanceTestEnv();
        var legacyState = CoreSaveState.Create(env.Core.Definitions, "save-old-contract");
        legacyState.Lifecycle.Track(InheritanceTestEnv.CropRecord("A", "a", "R", "r"), "legacy-material", 1,
            InheritanceTestEnv.Time, "legacy-create");
        var snapshot = legacyState.Export(1);
        var decodedRaw = CoreSaveCodec.Encode(snapshot);
        Assert.True(CoreSaveCodec.TryDecode(decodedRaw, out var decoded));
        Assert.True(CoreSaveState.TryRestore(env.Core.Definitions, "save-old-contract", decoded!, out var restored));
        Assert.NotNull(restored!.Lifecycle.Find("legacy-material"));
        var legacyLifecycle = new LifecycleService(env.Core.Definitions);
        legacyLifecycle.Track(InheritanceTestEnv.CropRecord("A", "a", "R", "r"), "legacy-direct", 1,
            InheritanceTestEnv.Time, "legacy-direct-create");
        Assert.NotNull(legacyLifecycle.Find("legacy-direct"));
        var bindingRaw = MaterialBindingCodec.Encode(new MaterialBinding(1, "save-old-contract", "legacy-material"));
        var binding = MaterialBindingCodec.Resolve(bindingRaw, "save-old-contract", 1,
            id => legacyState.Lifecycle.Find(id));
        Assert.Equal(MaterialBindingStatus.Resolved, binding.Status);
        var legacyCarriers = new CarrierService(env.Core.Definitions);
        Assert.True(legacyCarriers.Register(new("Test.Inherit.LegacyCarrier", 2,
            new[] { GeneticMaterialKind.Gamete })));
        var legacyCarrier = new GeneticCarrier("legacy", "Test.Inherit.LegacyCarrier");
        Assert.True(legacyCarriers.IsValid(legacyCarrier));
    }
}
