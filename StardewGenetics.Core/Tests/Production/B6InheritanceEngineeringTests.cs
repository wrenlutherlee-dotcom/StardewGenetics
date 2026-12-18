using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Lineage;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Production.Tests;

public sealed class B6InheritanceEngineeringTests
{
    [Fact]
    public void LegalExtractionPlanIsPureAndApplyConsumesSourceAndCreatesManagedCarrier()
    {
        var env = new InheritanceTestEnv();
        env.TrackMaterial("harvest-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        var before = env.SnapshotJson();

        var planned = env.PlanExtraction("harvest-1", "Growth", 1, "carrier-1", "trace-ext-1");
        Assert.True(planned.Success, planned.Error);
        var plan = planned.Plan!;
        Assert.Equal(before, env.SnapshotJson());
        Assert.Equal(InheritanceTestEnv.CarrierId, plan.CarrierDefinitionId);
        Assert.Equal(InheritanceTestEnv.LoadedResource, plan.CarrierResourceId);
        Assert.Equal(InheritanceTestEnv.BlankResource, plan.BlankResourceId);
        Assert.Equal(InheritanceTestEnv.SpeciesCrop, plan.SourceSpeciesId);
        Assert.Equal(InheritanceTestEnv.CropSchemaRef, plan.SourceSchema);
        Assert.Equal("Growth", plan.LocusId);
        Assert.Equal(1, plan.ChromosomeNumber);
        Assert.Equal(1, plan.SourceCopyPosition);
        Assert.Equal("a", plan.AlleleId);
        Assert.Equal("carrier-1", plan.NewCarrierMaterialId);
        Assert.Equal("harvest-1", plan.SourceConsumption.MaterialId);
        Assert.Equal(1, plan.SourceConsumption.Quantity);
        Assert.Equal(InheritanceTestEnv.BlankResource, plan.BlankResourceConsumption.ResourceId);
        Assert.Equal(1, plan.BlankResourceConsumption.Quantity);
        Assert.True(plan.BlankResourceConsumption.Consume);
        Assert.Equal(InheritanceTestEnv.CarrierId, plan.Carrier.Payload!.DefinitionId);
        Assert.Equal(InheritanceTestEnv.LoadedResource, plan.Carrier.Payload.ResourceId);
        Assert.Equal(InheritanceTestEnv.SpeciesCrop, plan.Carrier.Payload.SourceSpeciesId);
        Assert.Equal(InheritanceTestEnv.CropSchemaRef, plan.Carrier.Payload.SourceSchema);
        Assert.Equal("Growth", plan.Carrier.Payload.LocusId);
        Assert.Equal(1, plan.Carrier.Payload.SourceCopyPosition);
        Assert.Equal("a", plan.Carrier.Payload.AlleleId);
        Assert.Equal("harvest-1", plan.Carrier.Payload.SourceMaterialId);
        Assert.Equal(InheritanceTestEnv.Time, plan.Carrier.Payload.ExtractedAt);
        Assert.Equal("trace-ext-1", plan.Carrier.Payload.TraceId);
        Assert.Equal("carrier-1", plan.Carrier.MaterialId);
        Assert.Equal(EngineeringTraceKind.Extraction, plan.Trace.Kind);
        Assert.Equal(env.Core.EffectiveRuleFingerprint, plan.RuleRevision);
        Assert.Equal(env.Core.EffectiveRuleFingerprint, plan.Trace.RuleRevision);
        Assert.StartsWith("sg-inheritance-plan-v1:", plan.Fingerprint);
        var repeated = env.PlanExtraction("harvest-1", "Growth", 1, "carrier-1", "trace-ext-1");
        Assert.True(repeated.Success);
        Assert.Equal(plan.Fingerprint, repeated.Plan!.Fingerprint);

        var applied = env.Core.InheritanceEngineering.ApplyExtraction(env.Save, plan);
        Assert.True(applied.Success, applied.Error);
        var carrier = applied.Carrier!;
        Assert.Equal("carrier-1", carrier.Carrier.MaterialId);
        Assert.Equal("core.active", carrier.State);
        Assert.Equal(1, carrier.Quantity);
        Assert.Equal("a", carrier.Carrier.Payload!.AlleleId);
        Assert.Equal("trace-ext-1", carrier.Carrier.Payload.TraceId);
        Assert.Equal("core.consumed", env.Save.Lifecycle.Find("harvest-1")!.State);
        Assert.Null(env.Save.Lifecycle.Find("carrier-1"));
        Assert.NotNull(env.Save.Lifecycle.FindCarrier("carrier-1"));
        var trace = env.Save.EngineeringTraces.Find("trace-ext-1")!;
        Assert.Equal(EngineeringTraceKind.Extraction, trace.Kind);
        Assert.Equal("harvest-1", trace.SourceMaterialId);
        Assert.Equal("carrier-1", trace.ResultMaterialId);
        Assert.Equal("trace-ext-1", env.Save.EngineeringTraces.ForResult("carrier-1").Single().Id);
        Assert.Equal("trace-ext-1", env.Save.EngineeringTraces.ForSource("harvest-1").Single().Id);

        var afterApply = env.SnapshotJson();
        var repeatedApply = env.Core.InheritanceEngineering.ApplyExtraction(env.Save, plan);
        Assert.False(repeatedApply.Success);
        Assert.Equal(afterApply, env.SnapshotJson());

        var carrierAsSource = env.PlanExtraction("carrier-1", "Growth", 1, "carrier-2", "trace-x");
        Assert.False(carrierAsSource.Success);
        Assert.Equal(InheritanceErrorCodes.CarrierNotMaterial, carrierAsSource.Error);
        var carrierAsTarget = env.Core.InheritanceEngineering.PlanEdit(env.Save,
            env.EditRequest("carrier-1", "seed-x", "node-x", "trace-x",
                new InheritanceReplacementRequest("Growth", 0, "carrier-1")));
        Assert.False(carrierAsTarget.Success);
        Assert.Equal(InheritanceErrorCodes.CarrierNotMaterial, carrierAsTarget.Error);
        Assert.Equal(afterApply, env.SnapshotJson());
    }

    [Fact]
    public void ExtractionRejectsInvalidSourcesRolesSelectionsAndDuplicatesWithoutSideEffects()
    {
        var env = new InheritanceTestEnv();
        env.TrackMaterial("harvest-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        env.TrackMaterial("nocap-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r",
            species: InheritanceTestEnv.SpeciesNoCap));
        var gamete = InheritanceTestEnv.IndividualRecord(InheritanceTestEnv.SpeciesCrop,
            InheritanceTestEnv.CropSchemaRef, 2,
            new Dictionary<string, IReadOnlyList<string>> { ["Growth"] = new[] { "A" } },
            chromosomes: new Dictionary<int, int> { [1] = 2, [2] = 2 }, kind: GeneticMaterialKind.Gamete);
        env.TrackMaterial("gamete-1", gamete);
        var sparse = InheritanceTestEnv.IndividualRecord(InheritanceTestEnv.SpeciesTetra,
            InheritanceTestEnv.CropSchemaRef, 4,
            new Dictionary<string, IReadOnlyList<string>> { ["Growth"] = new[] { "A", "a" } },
            chromosomes: new Dictionary<int, int> { [1] = 4, [2] = 4 },
            copyIndices: new Dictionary<string, IReadOnlyList<int>> { ["Growth"] = new[] { 0, 2 } });
        env.TrackMaterial("sparse-1", sparse);
        var before = env.SnapshotJson();

        void Reject(InheritanceExtractionPlanResult result, string error)
        {
            Assert.False(result.Success);
            Assert.Equal(error, result.Error);
            Assert.Null(result.Plan);
        }

        Reject(env.PlanExtraction("missing", "Growth", 0, "c1", "t1"), InheritanceErrorCodes.MissingMaterial);
        Reject(env.PlanExtraction("harvest-1", "Growth", 0, "c1", "t1", MaterialRoles.Plant),
            InheritanceErrorCodes.PlantNotAllowed);
        Reject(env.PlanExtraction("harvest-1", "Growth", 0, "c1", "t1", MaterialRoles.Item),
            InheritanceErrorCodes.SourceRoleNotAllowed);
        Reject(env.PlanExtraction("nocap-1", "Growth", 0, "c1", "t1"),
            InheritanceErrorCodes.UnsupportedSource);
        Reject(env.PlanExtraction("harvest-1", "MissingLocus", 0, "c1", "t1"),
            InheritanceErrorCodes.UnknownLocus);
        Reject(env.PlanExtraction("harvest-1", "Growth", 5, "c1", "t1"),
            InheritanceErrorCodes.InvalidSelection);
        Reject(env.PlanExtraction("harvest-1", "Growth", -1, "c1", "t1"),
            InheritanceErrorCodes.InvalidSelection);
        Reject(env.PlanExtraction("harvest-1", "Growth", 0, "c1", "t1", definitionId: "missing.def"),
            InheritanceErrorCodes.UnknownDefinition);
        Reject(env.PlanExtraction("harvest-1", "Growth", 0, "harvest-1", "t1"),
            InheritanceErrorCodes.DuplicateIdentity);
        Reject(env.PlanExtraction("gamete-1", "Growth", 0, "c1", "t1", role: MaterialRoles.Gamete),
            InheritanceErrorCodes.PhaseUnknown);
        Assert.Equal(before, env.SnapshotJson());

        var sparseOk = env.PlanExtraction("sparse-1", "Growth", 2, "c-sparse", "t-sparse");
        Assert.True(sparseOk.Success, sparseOk.Error);
        Assert.Equal("a", sparseOk.Plan!.AlleleId);
        Assert.Equal(2, sparseOk.Plan.SourceCopyPosition);
        Reject(env.PlanExtraction("sparse-1", "Growth", 1, "c-sparse-2", "t-sparse-2"),
            InheritanceErrorCodes.InvalidSelection);
        Reject(env.PlanExtraction("harvest-1", "Growth", 0, "c-time", "t-time",
            time: new GeneticTime("game:b6", 5)), InheritanceErrorCodes.InvalidTime);
        Reject(env.PlanExtraction("harvest-1", "Growth", 0, "c-time", "t-time",
            time: new GeneticTime("other:clock", 10)), InheritanceErrorCodes.InvalidTime);
        Assert.Equal(before, env.SnapshotJson());

        var valid = env.PlanExtraction("harvest-1", "Growth", 1, "carrier-used", "trace-used");
        Assert.True(valid.Success, valid.Error);
        Assert.True(env.Core.InheritanceEngineering.ApplyExtraction(env.Save, valid.Plan!).Success);
        var afterValid = env.SnapshotJson();
        Reject(env.PlanExtraction("harvest-1", "Growth", 1, "carrier-other", "trace-other"),
            InheritanceErrorCodes.InactiveMaterial);
        Assert.Equal(afterValid, env.SnapshotJson());
        env.TrackMaterial("harvest-2", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        var afterSecondTrack = env.SnapshotJson();
        Reject(env.PlanExtraction("harvest-2", "Growth", 1, "carrier-used", "trace-new"),
            InheritanceErrorCodes.DuplicateIdentity);
        Reject(env.PlanExtraction("harvest-2", "Growth", 1, "carrier-new", "trace-used"),
            InheritanceErrorCodes.DuplicateTrace);
        Assert.Equal(afterSecondTrack, env.SnapshotJson());
    }

    [Fact]
    public void ExtractionRequiresFrozenRules()
    {
        var env = new InheritanceTestEnv(freeze: false);
        env.TrackMaterial("harvest-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        var result = env.PlanExtraction("harvest-1", "Growth", 0, "carrier-1", "trace-1");
        Assert.False(result.Success);
        Assert.Equal(InheritanceErrorCodes.RulesNotFrozen, result.Error);
        var edit = env.Core.InheritanceEngineering.PlanEdit(env.Save,
            env.EditRequest("harvest-1", "seed-x", "node-x", "trace-x",
                new InheritanceReplacementRequest("Growth", 0, "carrier-1")));
        Assert.False(edit.Success);
        Assert.Equal(InheritanceErrorCodes.RulesNotFrozen, edit.Error);
    }

    [Fact]
    public void EditReplacesExactCopyAndCreatesIndependentIdentityWithEngineeringLineageAndTrace()
    {
        var env = new InheritanceTestEnv();
        env.TrackFounder("seed-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"),
            "node-seed-1", "family-seed-1");
        env.TrackMaterial("donor-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        env.ExtractOk("donor-1", "Growth", 1, "carrier-a", "trace-ext-a");
        var before = env.SnapshotJson();

        var planned = env.Core.InheritanceEngineering.PlanEdit(env.Save, env.EditRequest(
            "seed-1", "seed-edited-1", "node-edited-1", "trace-edit-1",
            new InheritanceReplacementRequest("Growth", 0, "carrier-a")));
        Assert.True(planned.Success, planned.Error);
        var plan = planned.Plan!;
        Assert.Equal(before, env.SnapshotJson());
        Assert.False(env.Save.Lineage.TryGet("node-edited-1", out _));
        Assert.Equal("seed-edited-1", plan.NewMaterialId);
        Assert.Null(plan.ResultRecord.MaterialId);
        Assert.Equal("node-edited-1", plan.ResultRecord.Lineage!.NodeId);
        Assert.Equal("family-seed-1", plan.ResultRecord.Lineage.FamilyId);
        Assert.Equal(0, plan.ResultRecord.Lineage.Generation);
        Assert.Equal(new[] { "a", "a" }, plan.ResultRecord.Material.Genes["Growth"].ToArray());
        Assert.Equal(new[] { "R", "r" }, plan.ResultRecord.Material.Genes["Color"].ToArray());
        Assert.Equal(new[] { "F", "f" }, plan.ResultRecord.Material.Genes["Flavor"].ToArray());
        Assert.Equal(2, plan.ResultRecord.Material.Ploidy);
        Assert.Equal(InheritanceTestEnv.SpeciesCrop, plan.ResultRecord.Material.Identity.SpeciesId);
        Assert.Equal(InheritanceTestEnv.CropSchemaRef, plan.ResultRecord.Material.Identity.Schema);
        Assert.Contains(plan.ResultRecord.Annotations.Modifications,
            m => m.OperationId == InheritanceOperations.Edit && m.SourceRecordId == "seed-1");
        Assert.Equal(InheritanceOperations.Edit, plan.ResultRecord.Annotations.Origin!.OperationId);
        Assert.Equal(new[] { "seed-1", "carrier-a" },
            plan.ResultRecord.Annotations.Origin.ParentRecordIds.ToArray());
        var change = Assert.Single(plan.Changes);
        Assert.Equal("Growth", change.LocusId);
        Assert.Equal(0, change.CopyPosition);
        Assert.Equal("A", change.BeforeAlleleId);
        Assert.Equal("a", change.AfterAlleleId);
        Assert.Equal("carrier-a", change.CarrierMaterialId);
        Assert.Equal(new[] { "seed-1" }, plan.MaterialConsumptions.Select(m => m.MaterialId).ToArray());
        Assert.Equal(1, plan.MaterialConsumptions.Single().Quantity);
        Assert.Equal("carrier-a", plan.CarrierConsumptions.Single().CarrierMaterialId);
        Assert.Equal(1, plan.CarrierConsumptions.Single().Quantity);
        Assert.Equal(EngineeringTraceKind.Edit, plan.Trace.Kind);
        Assert.Equal("seed-1", plan.Trace.SourceMaterialId);
        Assert.Equal("seed-edited-1", plan.Trace.ResultMaterialId);
        Assert.Equal("node-edited-1", plan.Trace.LineageNodeId);
        Assert.Equal("Growth", plan.Trace.Changes.Single().LocusId);
        Assert.Equal("A", plan.Trace.Changes.Single().BeforeAlleleId);
        Assert.Equal("a", plan.Trace.Changes.Single().AfterAlleleId);
        Assert.Equal("carrier-a", plan.Trace.ConsumedCarriers.Single().CarrierMaterialId);

        var applied = env.Core.InheritanceEngineering.ApplyEdit(env.Save, plan);
        Assert.True(applied.Success, applied.Error);
        var result = applied.Material!;
        Assert.Equal("seed-edited-1", result.Record.MaterialId);
        Assert.Equal("core.active", result.State);
        Assert.Equal(1, result.Quantity);
        Assert.Equal("node-edited-1", result.Record.Lineage!.NodeId);
        Assert.Equal("family-seed-1", result.Record.Lineage.FamilyId);
        Assert.Equal(0, result.Record.Lineage.Generation);
        Assert.Equal(new[] { "a", "a" }, result.Record.Material.Genes["Growth"].ToArray());
        Assert.Equal("core.consumed", env.Save.Lifecycle.Find("seed-1")!.State);
        Assert.Equal("core.consumed", env.Save.Lifecycle.FindCarrier("carrier-a")!.State);
        Assert.Null(env.Save.Lifecycle.Find("carrier-a"));
        Assert.True(env.Save.Lineage.TryGet("node-edited-1", out var node));
        Assert.Equal(LineageOperation.Engineering, node!.Operation);
        Assert.Equal(new[] { "node-seed-1" }, node.Parents.ToArray());
        Assert.Equal(0, node.Generation);
        Assert.Equal("family-seed-1", node.FamilyId);
        Assert.Equal(InheritanceOperations.Edit, node.RuleId);
        Assert.Equal("trace-edit-1", env.Save.EngineeringTraces.ForResult("seed-edited-1").Single().Id);
        Assert.Equal("trace-edit-1", env.Save.EngineeringTraces.ForSource("seed-1").Single().Id);
        Assert.Empty(env.Save.Lifecycle.GeneticHistory("seed-edited-1"));
        Assert.NotEmpty(env.Save.Lifecycle.History("seed-edited-1"));

        var afterApply = env.SnapshotJson();
        var repeated = env.Core.InheritanceEngineering.ApplyEdit(env.Save, plan);
        Assert.False(repeated.Success);
        Assert.Equal(afterApply, env.SnapshotJson());
    }

    [Fact]
    public void EditWithoutParentLineageRequiresNewFamilyAndRecordsUnknownEngineeringNode()
    {
        var env = new InheritanceTestEnv();
        env.TrackMaterial("plain-seed", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        env.TrackCarrier("carrier-a", "plain-seed", InheritanceTestEnv.SpeciesCrop,
            InheritanceTestEnv.CropSchemaRef, "Growth", 1, "a", traceId: "trace:a");
        var missingFamily = env.Core.InheritanceEngineering.PlanEdit(env.Save, env.EditRequest(
            "plain-seed", "edited", "node-edited", "trace-edit",
            new InheritanceReplacementRequest("Growth", 0, "carrier-a")));
        Assert.False(missingFamily.Success);
        Assert.Equal(InheritanceErrorCodes.LineageInvalid, missingFamily.Error);

        var request = env.EditRequest("plain-seed", "edited", "node-edited", "trace-edit",
            new InheritanceReplacementRequest("Growth", 0, "carrier-a")) with { NewFamilyId = "new-family" };
        var planned = env.Core.InheritanceEngineering.PlanEdit(env.Save, request);
        Assert.True(planned.Success, planned.Error);
        Assert.Equal(LineageStatus.Unknown, planned.Plan!.ResultRecord.Lineage!.Status);
        Assert.Null(planned.Plan.ResultRecord.Lineage.Generation);
        Assert.Equal("new-family", planned.Plan.ResultRecord.Lineage.FamilyId);
        var applied = env.Core.InheritanceEngineering.ApplyEdit(env.Save, planned.Plan);
        Assert.True(applied.Success, applied.Error);
        Assert.True(env.Save.Lineage.TryGet("node-edited", out var node));
        Assert.Equal(LineageOperation.Engineering, node!.Operation);
        Assert.Equal(LineageStatus.Unknown, node.Status);
        Assert.Null(node.Generation);
        Assert.Empty(node.Parents);
        Assert.Equal("new-family", node.FamilyId);
        Assert.Equal(LineageStatus.Unknown, applied.Material!.Record.Lineage!.Status);
    }

    [Fact]
    public void EditRejectsInvalidSelectionsRolesAndNoChangeWithoutSideEffects()
    {
        var env = new InheritanceTestEnv();
        env.TrackFounder("seed-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"),
            "node-seed-1", "family-seed-1");
        env.TrackFounder("seed-noflavor", InheritanceTestEnv.IndividualRecord(InheritanceTestEnv.SpeciesCrop,
            InheritanceTestEnv.CropSchemaRef, 2, new Dictionary<string, IReadOnlyList<string>>
            {
                ["Growth"] = new[] { "A", "a" }, ["Color"] = new[] { "R", "r" }
            }), "node-noflavor", "family-noflavor");
        env.TrackMaterial("nocap-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r",
            species: InheritanceTestEnv.SpeciesNoCap));
        var gamete = InheritanceTestEnv.IndividualRecord(InheritanceTestEnv.SpeciesCrop,
            InheritanceTestEnv.CropSchemaRef, 2,
            new Dictionary<string, IReadOnlyList<string>> { ["Growth"] = new[] { "A", "a" } },
            chromosomes: new Dictionary<int, int> { [1] = 2, [2] = 2 }, kind: GeneticMaterialKind.Gamete);
        env.TrackMaterial("gamete-1", gamete);
        env.TrackMaterial("donor-A", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        env.TrackMaterial("donor-r", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        env.TrackMaterial("donor-R", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        env.ExtractOk("donor-A", "Growth", 0, "carrier-A", "trace-A");
        env.ExtractOk("donor-r", "Color", 1, "carrier-r", "trace-r");
        env.ExtractOk("donor-R", "Color", 0, "carrier-R", "trace-R");
        var before = env.SnapshotJson();

        void Reject(InheritanceEditRequest request, string error)
        {
            var result = env.Core.InheritanceEngineering.PlanEdit(env.Save, request);
            Assert.False(result.Success);
            Assert.Equal(error, result.Error);
            Assert.Null(result.Plan);
            Assert.Equal(before, env.SnapshotJson());
        }

        Reject(env.EditRequest("seed-1", "n1", "node-n1", "t1",
            new InheritanceReplacementRequest("Growth", 0, "carrier-A")), InheritanceErrorCodes.NoChange);
        Reject(env.EditRequest("seed-1", "n2", "node-n2", "t2",
            new InheritanceReplacementRequest("Growth", 1, "carrier-A"),
            new InheritanceReplacementRequest("Growth", 1, "carrier-A")), InheritanceErrorCodes.DuplicateTarget);
        Reject(env.EditRequest("seed-1", "n3", "node-n3", "t3",
            new InheritanceReplacementRequest("MissingLocus", 0, "carrier-A")), InheritanceErrorCodes.UnknownLocus);
        Reject(env.EditRequest("seed-1", "n4", "node-n4", "t4",
            new InheritanceReplacementRequest("Growth", 5, "carrier-A")),
            InheritanceErrorCodes.StructureChangeForbidden);
        Reject(env.EditRequest("seed-noflavor", "n5", "node-n5", "t5",
            new InheritanceReplacementRequest("Flavor", 0, "carrier-A")),
            InheritanceErrorCodes.StructureChangeForbidden);
        Reject(env.EditRequest("seed-1", "n6", "node-n6", "t6",
            new InheritanceReplacementRequest("Color", 0, "carrier-A")), InheritanceErrorCodes.CarrierMismatch);
        Reject(env.EditRequest("seed-1", "n7", "node-n7", "t7",
            new InheritanceReplacementRequest("Growth", 1, "missing-carrier")), InheritanceErrorCodes.MissingCarrier);
        Reject(env.EditRequest("seed-1", "n8", "node-n8", "t8",
            new InheritanceReplacementRequest("Growth", 1, "seed-1")), InheritanceErrorCodes.MaterialNotCarrier);
        Reject(env.EditRequest("seed-1", "n9", "node-n9", "t9",
                new InheritanceReplacementRequest("Growth", 1, "carrier-A")) with
            { TargetRole = MaterialRoles.Plant }, InheritanceErrorCodes.PlantNotAllowed);
        Reject(env.EditRequest("seed-1", "n10", "node-n10", "t10",
                new InheritanceReplacementRequest("Growth", 1, "carrier-A")) with
            { TargetRole = MaterialRoles.Harvest }, InheritanceErrorCodes.TargetRoleNotAllowed);
        Reject(env.EditRequest("nocap-1", "n11", "node-n11", "t11",
            new InheritanceReplacementRequest("Growth", 1, "carrier-A")), InheritanceErrorCodes.UnsupportedTarget);
        Reject(env.EditRequest("gamete-1", "n12", "node-n12", "t12",
            new InheritanceReplacementRequest("Growth", 1, "carrier-A")), InheritanceErrorCodes.UnsupportedTarget);
        Reject(env.EditRequest("missing", "n13", "node-n13", "t13",
            new InheritanceReplacementRequest("Growth", 1, "carrier-A")), InheritanceErrorCodes.MissingMaterial);
        Reject(env.EditRequest("seed-1", "n14", "node-n14", "t14",
            new InheritanceReplacementRequest("Growth", 1, "carrier-A"),
            new InheritanceReplacementRequest("Color", 0, "carrier-R")), InheritanceErrorCodes.NoChange);
        env.TrackMaterial("inactive-carrier-source", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        env.TrackCarrier("inactive-carrier", "inactive-carrier-source", InheritanceTestEnv.SpeciesCrop,
            InheritanceTestEnv.CropSchemaRef, "Growth", 1, "a", traceId: "trace:inactive");
        Assert.True(env.Save.Lifecycle.ConsumeCarriers("inactive-carrier", 1, InheritanceTestEnv.Time,
            "consume-inactive"));
        var inactiveBefore = env.SnapshotJson();
        var inactive = env.Core.InheritanceEngineering.PlanEdit(env.Save, env.EditRequest(
            "seed-1", "n15", "node-n15", "t15",
            new InheritanceReplacementRequest("Growth", 1, "inactive-carrier")));
        Assert.False(inactive.Success);
        Assert.Equal(InheritanceErrorCodes.InactiveCarrier, inactive.Error);
        Assert.Equal(inactiveBefore, env.SnapshotJson());
        Assert.Equal("core.consumed", env.Save.Lifecycle.FindCarrier("inactive-carrier")!.State);
    }

    [Fact]
    public void AtomicMultiLocusPolyploidEditConsumesExactMatchingCarriersAndRejectsDuplicateReuse()
    {
        var env = new InheritanceTestEnv();
        env.TrackFounder("tetra-1", InheritanceTestEnv.TetraRecord(
                new[] { "A", "A", "a", "a" }, new[] { "R", "R", "r", "r" }, new[] { "F", "F", "f", "f" }),
            "node-tetra-1", "family-tetra-1");
        env.TrackMaterial("source-multi", InheritanceTestEnv.TetraRecord(
            new[] { "A", "A", "a", "a" }, new[] { "R", "R", "r", "r" }, new[] { "F", "F", "f", "f" }));
        env.TrackCarrier("carrier-growth-a", "source-multi", InheritanceTestEnv.SpeciesTetra,
            InheritanceTestEnv.CropSchemaRef, "Growth", 1, "a", quantity: 2, traceId: "trace:growth-a");
        env.TrackCarrier("carrier-color-r", "source-multi", InheritanceTestEnv.SpeciesTetra,
            InheritanceTestEnv.CropSchemaRef, "Color", 1, "r", traceId: "trace:color-r");
        env.TrackCarrier("carrier-flavor-f", "source-multi", InheritanceTestEnv.SpeciesTetra,
            InheritanceTestEnv.CropSchemaRef, "Flavor", 1, "f", traceId: "trace:flavor-f");
        env.TrackFounder("tetra-2", InheritanceTestEnv.TetraRecord(
                new[] { "A", "A", "a", "a" }, new[] { "R", "R", "r", "r" }, new[] { "F", "F", "f", "f" }),
            "node-tetra-2", "family-tetra-2");
        env.TrackCarrier("carrier-growth-short", "source-multi", InheritanceTestEnv.SpeciesTetra,
            InheritanceTestEnv.CropSchemaRef, "Growth", 1, "a", quantity: 1, traceId: "trace:growth-short");
        var before = env.SnapshotJson();

        var request = env.EditRequest("tetra-1", "tetra-edited", "node-tetra-edited", "trace-tetra-edit",
            new InheritanceReplacementRequest("Growth", 0, "carrier-growth-a"),
            new InheritanceReplacementRequest("Growth", 1, "carrier-growth-a"),
            new InheritanceReplacementRequest("Color", 1, "carrier-color-r"),
            new InheritanceReplacementRequest("Flavor", 0, "carrier-flavor-f"));
        var planned = env.Core.InheritanceEngineering.PlanEdit(env.Save, request);
        Assert.True(planned.Success, planned.Error);
        var plan = planned.Plan!;
        Assert.Equal(before, env.SnapshotJson());
        Assert.Equal(4, plan.Changes.Count);
        Assert.Equal(new[] { 0, 1, 1, 0 }, plan.Changes.Select(c => c.CopyPosition).ToArray());
        Assert.Equal(new[] { "a", "a", "r", "f" }, plan.Changes.Select(c => c.AfterAlleleId).ToArray());
        Assert.Equal(3, plan.CarrierConsumptions.Count);
        Assert.Equal(2, plan.CarrierConsumptions.Single(c => c.CarrierMaterialId == "carrier-growth-a").Quantity);
        Assert.Equal(1, plan.CarrierConsumptions.Single(c => c.CarrierMaterialId == "carrier-color-r").Quantity);
        Assert.Equal(1, plan.CarrierConsumptions.Single(c => c.CarrierMaterialId == "carrier-flavor-f").Quantity);
        var result = plan.ResultRecord;
        Assert.Equal(new[] { "a", "a", "a", "a" }, result.Material.Genes["Growth"].ToArray());
        Assert.Equal(new[] { "R", "r", "r", "r" }, result.Material.Genes["Color"].ToArray());
        Assert.Equal(new[] { "f", "F", "f", "f" }, result.Material.Genes["Flavor"].ToArray());
        Assert.Equal(4, result.Material.Ploidy);
        Assert.Equal(4, result.Material.Genes["Growth"].Count);
        Assert.Equal(new[] { 4, 4 }, result.Material.Chromosomes.Values.ToArray());
        Assert.Equal("node-tetra-edited", result.Lineage!.NodeId);
        Assert.Equal("family-tetra-1", result.Lineage.FamilyId);

        var applied = env.Core.InheritanceEngineering.ApplyEdit(env.Save, plan);
        Assert.True(applied.Success, applied.Error);
        Assert.Equal("core.consumed", env.Save.Lifecycle.Find("tetra-1")!.State);
        Assert.Equal("core.consumed", env.Save.Lifecycle.FindCarrier("carrier-growth-a")!.State);
        Assert.Equal("core.consumed", env.Save.Lifecycle.FindCarrier("carrier-color-r")!.State);
        Assert.Equal("core.consumed", env.Save.Lifecycle.FindCarrier("carrier-flavor-f")!.State);
        Assert.Equal(new[] { "a", "a", "a", "a" },
            env.Save.Lifecycle.Find("tetra-edited")!.Record.Material.Genes["Growth"].ToArray());
        var trace = env.Save.EngineeringTraces.Find("trace-tetra-edit")!;
        Assert.Equal(4, trace.Changes.Count);
        Assert.Equal(3, trace.ConsumedCarriers.Count);
        Assert.Equal(2, trace.ConsumedCarriers.Single(c => c.CarrierMaterialId == "carrier-growth-a").Quantity);
        Assert.True(env.Save.Lineage.TryGet("node-tetra-edited", out var node));
        Assert.Equal(new[] { "node-tetra-1" }, node!.Parents.ToArray());

        env.TrackCarrier("carrier-growth-two", "source-multi", InheritanceTestEnv.SpeciesTetra,
            InheritanceTestEnv.CropSchemaRef, "Growth", 1, "a", quantity: 1, traceId: "trace:growth-two");
        var beforeFailures = env.SnapshotJson();
        var insufficient = env.Core.InheritanceEngineering.PlanEdit(env.Save, env.EditRequest(
            "tetra-2", "tetra-edited-fail", "node-tetra-fail", "trace-fail",
            new InheritanceReplacementRequest("Growth", 0, "carrier-growth-short"),
            new InheritanceReplacementRequest("Growth", 1, "carrier-growth-short")));
        Assert.False(insufficient.Success);
        Assert.Equal(InheritanceErrorCodes.CarrierInsufficient, insufficient.Error);
        var duplicate = env.Core.InheritanceEngineering.PlanEdit(env.Save, env.EditRequest(
            "tetra-2", "tetra-edited-fail", "node-tetra-fail", "trace-fail",
            new InheritanceReplacementRequest("Growth", 0, "carrier-growth-short"),
            new InheritanceReplacementRequest("Growth", 0, "carrier-growth-short")));
        Assert.False(duplicate.Success);
        Assert.Equal(InheritanceErrorCodes.DuplicateTarget, duplicate.Error);
        var noChange = env.Core.InheritanceEngineering.PlanEdit(env.Save, env.EditRequest(
            "tetra-2", "tetra-edited-fail", "node-tetra-fail", "trace-fail",
            new InheritanceReplacementRequest("Growth", 0, "carrier-growth-short"),
            new InheritanceReplacementRequest("Growth", 2, "carrier-growth-two")));
        Assert.False(noChange.Success);
        Assert.Equal(InheritanceErrorCodes.NoChange, noChange.Error);
        Assert.Equal("core.active", env.Save.Lifecycle.Find("tetra-2")!.State);
        Assert.Equal(1, env.Save.Lifecycle.FindCarrier("carrier-growth-short")!.Quantity);
        Assert.False(env.Save.Lineage.TryGet("node-tetra-fail", out _));
        Assert.Null(env.Save.Lifecycle.Find("tetra-edited-fail"));
        Assert.Equal(beforeFailures, env.SnapshotJson());
    }

    [Fact]
    public void CrossSpeciesEditRequiresExplicitCompatibilityRuleAndMapsRealTargetAlleles()
    {
        var noRule = new InheritanceTestEnv();
        noRule.TrackFounder("seed-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"), "node-1", "family-1");
        noRule.TrackMaterial("alt-donor", InheritanceTestEnv.AltRecord("P", "p"));
        noRule.ExtractOk("alt-donor", "Tone", 1, "carrier-alt-p", "trace-alt-p");
        var rejected = noRule.Core.InheritanceEngineering.PlanEdit(noRule.Save,
            noRule.EditRequest("seed-1", "seed-cross", "node-cross", "trace-cross",
                new InheritanceReplacementRequest("Growth", 0, "carrier-alt-p")));
        Assert.False(rejected.Success);
        Assert.Equal(InheritanceErrorCodes.CrossSpeciesForbidden, rejected.Error);
        Assert.Equal("core.active", noRule.Save.Lifecycle.FindCarrier("carrier-alt-p")!.State);

        var mapped = new InheritanceTestEnv(registerCompatibility: true,
            compatibilityMapping: new Dictionary<string, string> { ["P"] = "A", ["p"] = "a" });
        mapped.TrackFounder("seed-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"), "node-1", "family-1");
        mapped.TrackMaterial("alt-donor", InheritanceTestEnv.AltRecord("P", "p"));
        mapped.ExtractOk("alt-donor", "Tone", 1, "carrier-alt-p", "trace-alt-p");
        var planned = mapped.Core.InheritanceEngineering.PlanEdit(mapped.Save,
            mapped.EditRequest("seed-1", "seed-cross", "node-cross", "trace-cross",
                new InheritanceReplacementRequest("Growth", 0, "carrier-alt-p")));
        Assert.True(planned.Success, planned.Error);
        Assert.Equal("a", Assert.Single(planned.Plan!.Changes).AfterAlleleId);
        Assert.Equal(new[] { "a", "a" }, planned.Plan.ResultRecord.Material.Genes["Growth"].ToArray());
        Assert.Equal(InheritanceTestEnv.SpeciesAlt,
            mapped.Save.Lifecycle.FindCarrier("carrier-alt-p")!.Carrier.Payload!.SourceSpeciesId);
        var applied = mapped.Core.InheritanceEngineering.ApplyEdit(mapped.Save, planned.Plan);
        Assert.True(applied.Success, applied.Error);
        Assert.Equal("a", Assert.Single(mapped.Save.EngineeringTraces.Find("trace-cross")!.Changes).AfterAlleleId);
        Assert.Equal("core.consumed", mapped.Save.Lifecycle.FindCarrier("carrier-alt-p")!.State);

        var partial = new InheritanceTestEnv(registerCompatibility: true,
            compatibilityMapping: new Dictionary<string, string> { ["P"] = "A" });
        partial.TrackFounder("seed-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"), "node-1", "family-1");
        partial.TrackMaterial("alt-donor", InheritanceTestEnv.AltRecord("P", "p"));
        partial.ExtractOk("alt-donor", "Tone", 1, "carrier-alt-p", "trace-alt-p");
        var unmapped = partial.Core.InheritanceEngineering.PlanEdit(partial.Save,
            partial.EditRequest("seed-1", "seed-cross", "node-cross", "trace-cross",
                new InheritanceReplacementRequest("Growth", 0, "carrier-alt-p")));
        Assert.False(unmapped.Success);
        Assert.Equal(InheritanceErrorCodes.CrossSpeciesAlleleForbidden, unmapped.Error);
    }

    [Fact]
    public void MaterialRolesAndCapabilitiesGateExtractionAndEditing()
    {
        var env = new InheritanceTestEnv(registerCapabilities: false, configure: registry =>
        {
            Assert.Equal(RegistrationStatus.Registered, registry.RegisterInheritanceCapability(
                new(InheritanceTestEnv.SpeciesCrop, new[]
                {
                    MaterialRoles.Seed, MaterialRoles.Harvest, MaterialRoles.Vegetative, MaterialRoles.Plant
                }, new[] { MaterialRoles.Seed, MaterialRoles.Vegetative, MaterialRoles.Harvest, MaterialRoles.Plant })));
            Assert.Equal(RegistrationStatus.Registered, registry.RegisterInheritanceCapability(
                new(InheritanceTestEnv.SpeciesTetra, new[] { MaterialRoles.Harvest },
                    Array.Empty<string>())));
            Assert.Equal(RegistrationStatus.Registered, registry.RegisterInheritanceCapability(
                new(InheritanceTestEnv.SpeciesAlt, new[] { MaterialRoles.Harvest }, new[] { MaterialRoles.Seed })));
        });
        env.TrackMaterial("seed-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        env.TrackMaterial("nocap-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r",
            species: InheritanceTestEnv.SpeciesNoCap));
        env.TrackFounder("edit-seed", InheritanceTestEnv.CropRecord("A", "a", "R", "r"),
            "node-edit", "family-edit");
        env.TrackCarrier("carrier-a", "seed-1", InheritanceTestEnv.SpeciesCrop,
            InheritanceTestEnv.CropSchemaRef, "Growth", 1, "a", traceId: "trace:a");

        Assert.True(env.PlanExtraction("seed-1", "Growth", 1, "c-seed", "t-seed", MaterialRoles.Seed).Success);
        Assert.True(env.PlanExtraction("seed-1", "Growth", 1, "c-harvest", "t-harvest", MaterialRoles.Harvest).Success);
        Assert.Equal(InheritanceErrorCodes.PlantNotAllowed,
            env.PlanExtraction("seed-1", "Growth", 1, "c-plant", "t-plant", MaterialRoles.Plant).Error);
        Assert.Equal(InheritanceErrorCodes.SourceRoleNotAllowed,
            env.PlanExtraction("seed-1", "Growth", 1, "c-custom", "t-custom", "custom.role").Error);
        Assert.Equal(InheritanceErrorCodes.UnsupportedSource,
            env.PlanExtraction("nocap-1", "Growth", 1, "c-nocap", "t-nocap").Error);

        var seedEdit = env.Core.InheritanceEngineering.PlanEdit(env.Save, env.EditRequest(
            "edit-seed", "edit-result-1", "node-result-1", "trace-result-1",
            new InheritanceReplacementRequest("Growth", 0, "carrier-a")));
        Assert.True(seedEdit.Success, seedEdit.Error);
        var vegetativeEdit = env.Core.InheritanceEngineering.PlanEdit(env.Save, env.EditRequest(
            "edit-seed", "edit-result-2", "node-result-2", "trace-result-2",
            new InheritanceReplacementRequest("Growth", 0, "carrier-a")) with { TargetRole = MaterialRoles.Vegetative });
        Assert.True(vegetativeEdit.Success, vegetativeEdit.Error);
        var harvestEdit = env.Core.InheritanceEngineering.PlanEdit(env.Save, env.EditRequest(
            "edit-seed", "edit-result-3", "node-result-3", "trace-result-3",
            new InheritanceReplacementRequest("Growth", 0, "carrier-a")) with { TargetRole = MaterialRoles.Harvest });
        Assert.Equal(InheritanceErrorCodes.TargetRoleNotAllowed, harvestEdit.Error);
        var plantEdit = env.Core.InheritanceEngineering.PlanEdit(env.Save, env.EditRequest(
            "edit-seed", "edit-result-4", "node-result-4", "trace-result-4",
            new InheritanceReplacementRequest("Growth", 0, "carrier-a")) with { TargetRole = MaterialRoles.Plant });
        Assert.Equal(InheritanceErrorCodes.PlantNotAllowed, plantEdit.Error);
        var noCapEdit = env.Core.InheritanceEngineering.PlanEdit(env.Save, env.EditRequest(
            "nocap-1", "edit-result-5", "node-result-5", "trace-result-5",
            new InheritanceReplacementRequest("Growth", 0, "carrier-a")));
        Assert.Equal(InheritanceErrorCodes.UnsupportedTarget, noCapEdit.Error);
    }

    [Fact]
    public void ApplyRejectsTamperedAndStalePlansWithoutPartialSideEffects()
    {
        var env = new InheritanceTestEnv();
        env.TrackFounder("seed-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"), "node-1", "family-1");
        env.TrackMaterial("donor-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        env.ExtractOk("donor-1", "Growth", 1, "carrier-a", "trace-ext");
        var planned = env.Core.InheritanceEngineering.PlanEdit(env.Save, env.EditRequest(
            "seed-1", "seed-edited", "node-edited", "trace-edit",
            new InheritanceReplacementRequest("Growth", 0, "carrier-a")));
        Assert.True(planned.Success, planned.Error);
        var before = env.SnapshotJson();

        var tampered = planned.Plan! with { Fingerprint = "sg-inheritance-plan-v1:tampered" };
        var applyTampered = env.Core.InheritanceEngineering.ApplyEdit(env.Save, tampered);
        Assert.False(applyTampered.Success);
        Assert.Equal(InheritanceErrorCodes.StalePlan, applyTampered.Error);
        Assert.Equal(before, env.SnapshotJson());

        var changedRequest = planned.Plan with
        {
            Request = planned.Plan.Request with { TraceId = "trace-changed" }
        };
        var applyChanged = env.Core.InheritanceEngineering.ApplyEdit(env.Save, changedRequest);
        Assert.False(applyChanged.Success);
        Assert.Equal(InheritanceErrorCodes.StalePlan, applyChanged.Error);
        Assert.Equal(before, env.SnapshotJson());

        Assert.True(env.Save.Lifecycle.ConsumeCarriers("carrier-a", 1, InheritanceTestEnv.Later,
            "manual-consume"));
        var staleBefore = env.SnapshotJson();
        var applyStale = env.Core.InheritanceEngineering.ApplyEdit(env.Save, planned.Plan);
        Assert.False(applyStale.Success);
        Assert.Equal(InheritanceErrorCodes.InactiveCarrier, applyStale.Error);
        Assert.Equal(staleBefore, env.SnapshotJson());
        Assert.Equal("core.active", env.Save.Lifecycle.Find("seed-1")!.State);
        Assert.False(env.Save.Lineage.TryGet("node-edited", out _));
        Assert.Null(env.Save.Lifecycle.Find("seed-edited"));
        Assert.Null(env.Save.EngineeringTraces.Find("trace-edit"));
    }

    [Fact]
    public void EngineeringTraceStoreAndSnapshotRoundTripValidateReferences()
    {
        var env = new InheritanceTestEnv();
        env.TrackFounder("seed-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"), "node-1", "family-1");
        env.TrackMaterial("donor-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        env.ExtractOk("donor-1", "Growth", 1, "carrier-a", "trace-ext");
        var planned = env.Core.InheritanceEngineering.PlanEdit(env.Save, env.EditRequest(
            "seed-1", "seed-edited", "node-edited", "trace-edit",
            new InheritanceReplacementRequest("Growth", 0, "carrier-a")));
        Assert.True(planned.Success, planned.Error);
        Assert.True(env.Core.InheritanceEngineering.ApplyEdit(env.Save, planned.Plan).Success);

        var snapshot = env.Save.Export(3);
        Assert.NotNull(snapshot.Engineering);
        Assert.Equal(2, snapshot.Engineering!.Traces.Count);
        var raw = CoreSaveCodec.Encode(snapshot);
        Assert.True(CoreSaveCodec.TryDecode(raw, out var decoded));

        var fresh = new InheritanceTestEnv();
        Assert.True(fresh.Core.TryRestoreSave(InheritanceTestEnv.SaveId, decoded!, out var restored));
        Assert.Equal(2, restored!.EngineeringTraces.Count);
        Assert.Equal("trace-edit", restored.EngineeringTraces.ForResult("seed-edited").Single().Id);
        Assert.Equal("trace-ext", restored.EngineeringTraces.ForSource("donor-1").Single().Id);
        Assert.Equal("node-edited", restored.Lifecycle.Find("seed-edited")!.Record.Lineage!.NodeId);
        Assert.True(restored.Lineage.TryGet("node-edited", out var node));
        Assert.Equal(LineageOperation.Engineering, node!.Operation);
        Assert.Equal(1, restored.EngineeringTraces.Find("trace-edit")!.ConsumedCarriers.Count);
        Assert.Equal(1, restored.EngineeringTraces.Find("trace-edit")!.Changes.Count);

        var tamperedRef = snapshot with
        {
            Engineering = snapshot.Engineering with
            {
                Traces = snapshot.Engineering.Traces.Select(t => t.Id == "trace-edit"
                    ? t with { ResultMaterialId = "missing-result" } : t).ToArray()
            }
        };
        Assert.True(CoreSaveCodec.TryDecode(CoreSaveCodec.Encode(tamperedRef), out var tamperedDecoded));
        Assert.False(fresh.Core.TryRestoreSave(InheritanceTestEnv.SaveId, tamperedDecoded!, out _));

        var duplicateTrace = snapshot with
        {
            Engineering = snapshot.Engineering with
            {
                Traces = new[] { snapshot.Engineering.Traces[0], snapshot.Engineering.Traces[0] }
            }
        };
        Assert.True(CoreSaveCodec.TryDecode(CoreSaveCodec.Encode(duplicateTrace), out var duplicateDecoded));
        Assert.False(fresh.Core.TryRestoreSave(InheritanceTestEnv.SaveId, duplicateDecoded!, out _));

        Assert.False(restored.EngineeringTraces.Record(restored.EngineeringTraces.Find("trace-edit")));
    }

    [Fact]
    public void RegistrationContentPackCatalogAndRuleFingerprintIncludeInheritanceDefinitions()
    {
        var env = new InheritanceTestEnv();
        var catalog = env.Core.Query.GetCatalog();
        Assert.Single(catalog.InheritanceCarriers);
        Assert.Equal(3, catalog.InheritanceCapabilities.Count);
        Assert.Empty(catalog.InheritanceCompatibility);
        Assert.True(env.Core.Query.Capabilities.Features.HasFlag(GeneticsCapability.InheritanceEngineering));
        Assert.True(env.Core.Carriers.IsValid(new GeneticCarrier("legacy", "missing")) == false);

        var withRule = new InheritanceTestEnv(registerCompatibility: true,
            compatibilityMapping: new Dictionary<string, string> { ["P"] = "A", ["p"] = "a" });
        Assert.NotEqual(env.Core.EffectiveRuleFingerprint, withRule.Core.EffectiveRuleFingerprint);
        Assert.Single(withRule.Core.Query.GetCatalog().InheritanceCompatibility);
        Assert.Equal(2, withRule.Core.Query.GetCatalog().InheritanceCompatibility.Single().AlleleMapping!.Count);

        var core = new GeneticsCore();
        var session = new RegistrationSession(core);
        var owner = session.ForOwner(InheritanceTestEnv.Owner);
        Assert.Equal(RegistrationStatus.ForeignNamespace,
            owner.RegisterInheritanceCarrier(new("other.carrier", "r", "b")));
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate,
            owner.RegisterInheritanceCarrier(new(" ", "r", "b")));
        Assert.Equal(RegistrationStatus.Registered, owner.RegisterInheritanceCarrier(
            new(InheritanceTestEnv.Owner + ".carrier.x", "r", "b")));
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate, owner.RegisterInheritanceCarrier(
            new(InheritanceTestEnv.Owner + ".carrier.x", "r", "b")));
        Assert.Equal(RegistrationStatus.ForeignNamespace, owner.RegisterInheritanceCapability(
            new("other.species", new[] { "a" }, new[] { "a" })));
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate, owner.RegisterInheritanceCapability(
            new(InheritanceTestEnv.Owner + ".species.missing", new[] { "a" }, new[] { "a" })));
        Assert.Equal(RegistrationStatus.ForeignNamespace, owner.RegisterInheritanceCompatibility(
            new("other.compat", "a", "l", "b", "l")));
        Assert.Equal(RegistrationStatus.Registered, owner.RegisterSchema(InheritanceTestEnv.CropSchema()));
        Assert.Equal(RegistrationStatus.Registered, owner.RegisterSchema(InheritanceTestEnv.AltSchema()));
        Assert.Equal(RegistrationStatus.Registered, owner.RegisterSpecies(InheritanceTestEnv.CropSpecies()));
        Assert.Equal(RegistrationStatus.Registered, owner.RegisterSpecies(InheritanceTestEnv.AltSpecies()));
        Assert.Equal(RegistrationStatus.Registered, owner.RegisterInheritanceCapability(
            new(InheritanceTestEnv.SpeciesCrop, new[] { MaterialRoles.Harvest }, new[] { MaterialRoles.Seed })));
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate, owner.RegisterInheritanceCapability(
            new(InheritanceTestEnv.SpeciesCrop, new[] { MaterialRoles.Harvest }, new[] { MaterialRoles.Seed })));
        Assert.Equal(RegistrationStatus.Registered, owner.RegisterInheritanceCompatibility(
            new(InheritanceTestEnv.CompatibilityRuleId, InheritanceTestEnv.SpeciesAlt, "Tone",
                InheritanceTestEnv.SpeciesCrop, "Growth",
                new Dictionary<string, string> { ["P"] = "A", ["p"] = "a" })));
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate, owner.RegisterInheritanceCompatibility(
            new(InheritanceTestEnv.Owner + ".compat.dup", InheritanceTestEnv.SpeciesAlt, "Tone",
                InheritanceTestEnv.SpeciesCrop, "Growth")));
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate, owner.RegisterInheritanceCompatibility(
            new(InheritanceTestEnv.Owner + ".compat.bad", InheritanceTestEnv.SpeciesAlt, "Tone",
                InheritanceTestEnv.SpeciesCrop, "Growth",
                new Dictionary<string, string> { ["P"] = "A", ["p"] = "a" })));
        session.Close();
        Assert.Equal(RegistrationStatus.Closed, owner.RegisterInheritanceCarrier(
            new(InheritanceTestEnv.Owner + ".carrier.y", "r", "b")));
        core.FreezeRules();
        Assert.False(core.InheritanceDefinitions.RegisterCarrier(
            new(InheritanceTestEnv.Owner + ".carrier.z", "r", "b")));

        var pack = new GeneticContentPack
        {
            FormatVersion = 1,
            OwnerId = "Test.Pack",
            Version = "1.0.0",
            Schemas = new[] { new GenomeSchema(new("Test.Pack.schema", 1),
                new[] { new ChromosomeSpec(1, 100) },
                new[] { new LocusSpec("L", 1, 10, new[] { new AlleleSpec("A", 1), new AlleleSpec("a", 0) }) }) },
            Species = new[] { new SpeciesDefinition("Test.Pack.species", new("Test.Pack.schema", 1), 2,
                new Dictionary<string, IReadOnlyList<string>> { ["L"] = new[] { "A", "a" } }) },
            InheritanceCarriers = new[] { new InheritanceCarrierDefinition("Test.Pack.carrier", "(O)1", "(O)2") },
            InheritanceCapabilities = new[] { new SpeciesInheritanceCapability("Test.Pack.species",
                new[] { MaterialRoles.Harvest }, new[] { MaterialRoles.Seed }) }
        };
        var options = new JsonSerializerOptions { Converters = { new JsonStringEnumConverter(null, false) } };
        var loaded = ContentPackLoader.Load(new[]
        {
            new ContentPackSource("Test.Pack", JsonSerializer.Serialize(pack, options))
        });
        Assert.Empty(loaded.Errors);
        Assert.NotNull(loaded.Core);
        loaded.Core!.FreezeRules();
        Assert.Single(loaded.Core.InheritanceDefinitions.ExportCarriers());
        Assert.Single(loaded.Core.InheritanceDefinitions.ExportCapabilities());
        Assert.Contains(loaded.Core.Query.GetCatalog().InheritanceCarriers,
            c => c.Id == "Test.Pack.carrier");

        var missingCarrierEnv = new InheritanceTestEnv(registerCarrier: false);
        missingCarrierEnv.TrackMaterial("harvest-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        var missingDefinition = missingCarrierEnv.PlanExtraction("harvest-1", "Growth", 0, "carrier-1", "trace-1");
        Assert.Equal(InheritanceErrorCodes.UnknownDefinition, missingDefinition.Error);
    }

    [Fact]
    public void CoreTransactionCandidateApplyPersistsCarrierAndTrace()
    {
        var env = new InheritanceTestEnv();
        env.TrackMaterial("harvest-1", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        var planned = env.PlanExtraction("harvest-1", "Growth", 1, "carrier-tx", "trace-tx");
        Assert.True(planned.Success, planned.Error);
        CoreSaveState? Restore(CoreSaveSnapshot snapshot) =>
            env.Core.TryRestoreSave(InheritanceTestEnv.SaveId, snapshot, out var state) ? state : null;
        var store = new InMemoryCoreTransactionStore(env.Save.Export(0));
        var transactions = new CoreTransactions(store, Restore);
        var prepare = transactions.Prepare("tx-b6-extract", "fp-extract", 0, candidate =>
        {
            var applied = env.Core.InheritanceEngineering.ApplyExtraction(candidate, planned.Plan!);
            return applied.Success;
        }, out var prepared);
        Assert.Equal(TransactionStatus.Prepared, prepare.Status);
        Assert.NotNull(prepared);
        var commit = transactions.Commit(prepared!);
        Assert.Equal(TransactionStatus.Committed, commit.Status);
        var committed = Restore(store.Read())!;
        Assert.Equal("core.consumed", committed.Lifecycle.Find("harvest-1")!.State);
        Assert.NotNull(committed.Lifecycle.FindCarrier("carrier-tx"));
        Assert.NotNull(committed.EngineeringTraces.Find("trace-tx"));
        var reused = transactions.Prepare("tx-b6-extract", "fp-extract", 1, candidate => true, out _);
        Assert.Equal(TransactionStatus.Reused, reused.Status);
        var conflict = transactions.Prepare("tx-b6-extract", "fp-other", 1, candidate => true, out _);
        Assert.Equal(TransactionStatus.Conflict, conflict.Status);
        Assert.NotNull(env.Save.Lifecycle.Find("harvest-1"));
    }
}
