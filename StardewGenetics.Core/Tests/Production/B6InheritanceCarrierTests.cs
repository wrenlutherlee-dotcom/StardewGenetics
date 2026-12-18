using System.Text.Json;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Production.Tests;

public sealed class B6InheritanceCarrierTests
{
    private static InheritanceCarrier SampleCarrier(string materialId = "carrier-1", string traceId = "trace-1",
        string allele = "a")
    {
        var time = InheritanceTestEnv.Time;
        return new InheritanceCarrier(1, new InheritanceCarrierPayload(
            InheritanceTestEnv.CarrierId, InheritanceTestEnv.LoadedResource, InheritanceTestEnv.SpeciesCrop,
            InheritanceTestEnv.CropSchemaRef, "Growth", 1, allele, "source-1", time, traceId))
        { MaterialId = materialId };
    }

    [Fact]
    public void CarrierCodecValidationAndFingerprintAreStableAndVersioned()
    {
        var env = new InheritanceTestEnv();
        var carrier = SampleCarrier();
        Assert.Empty(InheritanceCarrierValidation.Validate(carrier, env.Core.InheritanceDefinitions));

        var encoded = InheritanceCarrierCodec.Encode(carrier);
        Assert.True(InheritanceCarrierCodec.TryDecode(encoded, out var decoded));
        Assert.Equal(carrier, decoded);
        Assert.Equal(encoded, InheritanceCarrierCodec.Encode(decoded!));

        var fingerprint = InheritanceCarrierFingerprint.Compute(carrier);
        Assert.StartsWith("sg-inheritance-carrier-v1:", fingerprint);
        Assert.Equal(fingerprint, InheritanceCarrierFingerprint.Compute(decoded!));
        Assert.Equal(fingerprint, InheritanceCarrierFingerprint.Compute(carrier with { MaterialId = "carrier-2" }));
        Assert.Equal(fingerprint, InheritanceCarrierFingerprint.Compute(carrier.Payload!));

        Assert.True(InheritanceCarrierRules.Equivalent(carrier, carrier with { MaterialId = "carrier-2" }));
        Assert.False(InheritanceCarrierRules.Equivalent(carrier, carrier with { DataVersion = 2 }));
        Assert.False(InheritanceCarrierRules.Equivalent(carrier,
            carrier with { Payload = carrier.Payload! with { DefinitionId = "other.definition" } }));
        Assert.False(InheritanceCarrierRules.Equivalent(carrier,
            carrier with { Payload = carrier.Payload! with { ResourceId = "(O)other" } }));
        Assert.False(InheritanceCarrierRules.Equivalent(carrier,
            carrier with { Payload = carrier.Payload! with { SourceSpeciesId = InheritanceTestEnv.SpeciesAlt } }));
        Assert.False(InheritanceCarrierRules.Equivalent(carrier,
            carrier with { Payload = carrier.Payload! with { SourceSchema = InheritanceTestEnv.AltSchemaRef } }));
        Assert.False(InheritanceCarrierRules.Equivalent(carrier,
            carrier with { Payload = carrier.Payload! with { LocusId = "Color" } }));
        Assert.False(InheritanceCarrierRules.Equivalent(carrier,
            carrier with { Payload = carrier.Payload! with { SourceCopyPosition = 0 } }));
        Assert.False(InheritanceCarrierRules.Equivalent(carrier,
            carrier with { Payload = carrier.Payload! with { AlleleId = "A" } }));
        Assert.False(InheritanceCarrierRules.Equivalent(carrier,
            carrier with { Payload = carrier.Payload! with { SourceMaterialId = "source-2" } }));
        Assert.False(InheritanceCarrierRules.Equivalent(carrier,
            carrier with { Payload = carrier.Payload! with { ExtractedAt = InheritanceTestEnv.Later } }));
        Assert.False(InheritanceCarrierRules.Equivalent(carrier,
            carrier with { Payload = carrier.Payload! with { TraceId = "trace-2" } }));
        Assert.NotEqual(fingerprint, InheritanceCarrierFingerprint.Compute(
            carrier with { Payload = carrier.Payload! with { AlleleId = "A" } }));

        var wrongVersion = carrier with { DataVersion = 2 };
        Assert.Contains(InheritanceCarrierError.InvalidVersion,
            InheritanceCarrierValidation.Validate(wrongVersion));
        Assert.Throws<ArgumentException>(() => InheritanceCarrierCodec.Encode(wrongVersion));
        var wrongVersionJson = JsonSerializer.Serialize(wrongVersion);
        Assert.False(InheritanceCarrierCodec.TryDecode(wrongVersionJson, out _));
        Assert.False(InheritanceCarrierCodec.TryDecode(JsonSerializer.Serialize(carrier with { MaterialId = null }), out _));
        Assert.False(InheritanceCarrierCodec.TryDecode("{\"DataVersion\":1,\"Payload\":null,\"MaterialId\":\"x\"}", out _));
        Assert.False(InheritanceCarrierCodec.TryDecode("{not-json", out _));
        Assert.False(InheritanceCarrierCodec.TryDecode(" ", out _));
        Assert.Throws<ArgumentException>(() => InheritanceCarrierFingerprint.Compute((InheritanceCarrier?)null));
        Assert.False(InheritanceCarrierRules.Equivalent(carrier, null));
        Assert.False(InheritanceCarrierRules.Equivalent(carrier, carrier with { Payload = null }));

        Assert.Contains(InheritanceCarrierError.InvalidSourceMaterial, InheritanceCarrierValidation.Validate(
            carrier with { Payload = carrier.Payload! with { SourceMaterialId = " " } }, requireMaterialId: false));
        Assert.Contains(InheritanceCarrierError.InvalidTime, InheritanceCarrierValidation.Validate(
            carrier with { Payload = carrier.Payload! with { ExtractedAt = null! } }, requireMaterialId: false));
        Assert.Contains(InheritanceCarrierError.InvalidCopyPosition, InheritanceCarrierValidation.Validate(
            carrier with { Payload = carrier.Payload! with { SourceCopyPosition = -1 } }, requireMaterialId: false));
    }

    [Fact]
    public void CarrierDefinitionValidationRejectsMissingOrForgedReferences()
    {
        var env = new InheritanceTestEnv();
        var registry = env.Core.InheritanceDefinitions;
        var valid = SampleCarrier();
        Assert.Empty(InheritanceCarrierValidation.Validate(valid, registry));

        InheritanceCarrier With(InheritanceCarrierPayload payload) => valid with { Payload = payload };
        var payload = valid.Payload!;
        Assert.Contains(InheritanceCarrierError.UnknownDefinition,
            InheritanceCarrierValidation.Validate(With(payload with { DefinitionId = "missing.def" }), registry));
        Assert.Contains(InheritanceCarrierError.ResourceMismatch,
            InheritanceCarrierValidation.Validate(With(payload with { ResourceId = "(O)forged" }), registry));
        Assert.Contains(InheritanceCarrierError.UnknownSpecies,
            InheritanceCarrierValidation.Validate(With(payload with { SourceSpeciesId = "missing.species" }), registry));
        Assert.Contains(InheritanceCarrierError.UnknownSchema,
            InheritanceCarrierValidation.Validate(With(payload with { SourceSchema = new SchemaReference("missing.schema", 1) }), registry));
        Assert.Contains(InheritanceCarrierError.SpeciesSchemaMismatch,
            InheritanceCarrierValidation.Validate(With(payload with { SourceSchema = InheritanceTestEnv.AltSchemaRef }), registry));
        Assert.Contains(InheritanceCarrierError.UnknownLocus,
            InheritanceCarrierValidation.Validate(With(payload with { LocusId = "MissingLocus" }), registry));
        Assert.Contains(InheritanceCarrierError.UnknownAllele,
            InheritanceCarrierValidation.Validate(With(payload with { AlleleId = "Z" }), registry));
        Assert.False(registry.RegisterCarrier(new("Test.Inherit.late", "x", "y")));
        Assert.False(registry.RegisterCarrier(new("", "x", "y")));
        Assert.Null(env.Save.Lifecycle.TrackCarrier(With(payload with { DefinitionId = "missing.def" }),
            "bad-carrier", 1, InheritanceTestEnv.Time, "bad-carrier-event"));
        var direct = new LifecycleService(env.Core.Definitions);
        Assert.Null(direct.TrackCarrier(valid, "bad-direct", 1, InheritanceTestEnv.Time, "bad-direct-event"));
    }

    [Fact]
    public void CarrierLifecycleSplitMergeConserveProvenanceAndRejectInequivalentStacks()
    {
        var env = new InheritanceTestEnv();
        var source = env.TrackMaterial("source-stack", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        var stack = env.TrackCarrier("stack-1", "source-stack", InheritanceTestEnv.SpeciesCrop,
            InheritanceTestEnv.CropSchemaRef, "Growth", 0, "A", quantity: 2, traceId: "trace:stack-1");
        Assert.Equal(2, stack.Quantity);
        Assert.Equal("core.active", stack.State);
        var payloadFingerprint = InheritanceCarrierFingerprint.Compute(stack.Carrier.Payload);

        var child = env.Save.Lifecycle.SplitCarrier("stack-1", "stack-2", 1, InheritanceTestEnv.Time,
            "split-source", "split-child");
        Assert.NotNull(child);
        Assert.Equal("stack-2", child!.MaterialId);
        Assert.Equal(1, env.Save.Lifecycle.FindCarrier("stack-1")!.Quantity);
        Assert.Equal(1, env.Save.Lifecycle.FindCarrier("stack-2")!.Quantity);
        Assert.Equal(payloadFingerprint, InheritanceCarrierFingerprint.Compute(child.Payload));
        Assert.Equal("split", env.Save.Lifecycle.FindBatchOrigin("stack-2")!.Kind.ToString().ToLowerInvariant());
        var splitOrigin = env.Save.Lifecycle.FindBatchOrigin("stack-2")!;
        Assert.Equal(new[] { "stack-1" }, splitOrigin.Sources.Select(s => s.MaterialId).ToArray());
        Assert.Equal(1, splitOrigin.Sources.Single().Quantity);
        Assert.Empty(env.Save.Lifecycle.History("stack-2").Where(e => e.OperationId == "not-real"));
        Assert.NotEmpty(env.Save.Lifecycle.History("stack-2"));

        Assert.Null(env.Save.Lifecycle.SplitCarrier("stack-1", "stack-2", 1, InheritanceTestEnv.Time,
            "split-source-2", "split-child-2"));
        Assert.Null(env.Save.Lifecycle.SplitCarrier("stack-1", "stack-3", 1, InheritanceTestEnv.Time,
            "split-source-3", "split-child-3"));
        Assert.Null(env.Save.Lifecycle.SplitCarrier("stack-1", "stack-4", 0, InheritanceTestEnv.Time,
            "split-source-4", "split-child-4"));
        Assert.Null(env.Save.Lifecycle.SplitCarrier("stack-1", "source-stack", 1, InheritanceTestEnv.Time,
            "split-source-5", "split-child-5"));

        var merged = env.Save.Lifecycle.MergeCarriers("stack-1", "stack-2", "stack-3", InheritanceTestEnv.Time,
            "merge-a", "merge-b", "merge-c");
        Assert.NotNull(merged);
        Assert.Equal("stack-3", merged!.MaterialId);
        Assert.Equal(2, env.Save.Lifecycle.FindCarrier("stack-3")!.Quantity);
        Assert.Equal("core.consumed", env.Save.Lifecycle.FindCarrier("stack-1")!.State);
        Assert.Equal("core.consumed", env.Save.Lifecycle.FindCarrier("stack-2")!.State);
        Assert.Equal(payloadFingerprint, InheritanceCarrierFingerprint.Compute(merged.Payload));
        var mergeOrigin = env.Save.Lifecycle.FindBatchOrigin("stack-3")!;
        Assert.Equal(new[] { "stack-1", "stack-2" }, mergeOrigin.Sources.Select(s => s.MaterialId).ToArray());
        Assert.Equal(new[] { 1, 1 }, mergeOrigin.Sources.Select(s => s.Quantity).ToArray());

        var different = env.TrackCarrier("other-stack", "source-stack", InheritanceTestEnv.SpeciesCrop,
            InheritanceTestEnv.CropSchemaRef, "Growth", 0, "a", quantity: 1, traceId: "trace:other-stack");
        Assert.Null(env.Save.Lifecycle.MergeCarriers("stack-3", "other-stack", "stack-4", InheritanceTestEnv.Time,
            "merge-d", "merge-e", "merge-f"));
        Assert.Equal(2, env.Save.Lifecycle.FindCarrier("stack-3")!.Quantity);
        Assert.Equal("core.active", env.Save.Lifecycle.FindCarrier("other-stack")!.State);

        Assert.True(env.Save.Lifecycle.ConsumeCarriers("stack-3", 1, InheritanceTestEnv.Time, "consume-1"));
        Assert.Equal(1, env.Save.Lifecycle.FindCarrier("stack-3")!.Quantity);
        Assert.Equal("core.active", env.Save.Lifecycle.FindCarrier("stack-3")!.State);
        Assert.True(env.Save.Lifecycle.ConsumeCarriers("stack-3", 1, InheritanceTestEnv.Time, "consume-2"));
        Assert.Equal("core.consumed", env.Save.Lifecycle.FindCarrier("stack-3")!.State);
        Assert.Throws<ArgumentException>(() => env.Save.Lifecycle.Track(
            InheritanceTestEnv.CropRecord("A", "a", "R", "r"), "stack-3", 1, InheritanceTestEnv.Time, "collision"));
        Assert.Null(env.Save.Lifecycle.TrackCarrier(SampleCarrier("source-stack"), "source-stack", 1,
            InheritanceTestEnv.Time, "collision-carrier"));
        Assert.False(env.Save.Lifecycle.ConsumeCarriers("stack-3", 1, InheritanceTestEnv.Time, "consume-3"));
        Assert.False(env.Save.Lifecycle.ChangeCarrierState("stack-3", "core.active", InheritanceTestEnv.Time,
            "revive", "test"));
        Assert.Null(env.Save.Lifecycle.SplitCarrier("stack-3", "stack-5", 1, InheritanceTestEnv.Time,
            "split-consumed", "split-consumed-child"));
        Assert.Null(env.Save.Lifecycle.MergeCarriers("stack-3", "other-stack", "stack-6", InheritanceTestEnv.Time,
            "merge-consumed-a", "merge-consumed-b", "merge-consumed-c"));
        Assert.Equal("core.active", env.Save.Lifecycle.FindCarrier("other-stack")!.State);
        Assert.NotNull(source);
    }

    [Fact]
    public void CarrierBindingCodecResolvesExactQuantityResourceAndPayload()
    {
        var env = new InheritanceTestEnv();
        env.TrackMaterial("source-bind", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        var carrier = env.TrackCarrier("bind-1", "source-bind", InheritanceTestEnv.SpeciesCrop,
            InheritanceTestEnv.CropSchemaRef, "Growth", 1, "a", quantity: 2, traceId: "trace:bind-1");
        var binding = new InheritanceCarrierBinding(1, InheritanceTestEnv.SaveId, "bind-1");
        var raw = InheritanceCarrierBindingCodec.Encode(binding);
        Assert.True(InheritanceCarrierBindingCodec.TryDecode(raw, out var decoded));
        Assert.Equal(binding, decoded);
        Assert.False(InheritanceCarrierBindingCodec.TryDecode(
            JsonSerializer.Serialize(binding with { Version = 2 }), out _));
        Assert.False(InheritanceCarrierBindingCodec.TryDecode(JsonSerializer.Serialize(binding with { SaveId = " " }), out _));
        Assert.False(InheritanceCarrierBindingCodec.TryDecode(null, out _));

        string fingerprint = InheritanceCarrierFingerprint.Compute(carrier.Carrier.Payload);
        InheritanceCarrierBindingResult Resolve(string? bindingRaw, string saveId = InheritanceTestEnv.SaveId,
            int quantity = 2, string? resource = InheritanceTestEnv.LoadedResource, string? expectedFingerprint = null)
            => InheritanceCarrierBindingCodec.Resolve(bindingRaw, saveId, quantity,
                id => env.Save.Lifecycle.FindCarrier(id), resource, expectedFingerprint ?? fingerprint);

        Assert.Equal(InheritanceCarrierBindingStatus.Resolved, Resolve(raw).Status);
        Assert.Equal(InheritanceCarrierBindingStatus.Unbound, Resolve(null).Status);
        Assert.Equal(InheritanceCarrierBindingStatus.Invalid, Resolve("not-json").Status);
        Assert.Equal(InheritanceCarrierBindingStatus.ForeignSave, Resolve(raw, saveId: "other").Status);
        Assert.Equal(InheritanceCarrierBindingStatus.QuantityMismatch, Resolve(raw, quantity: 1).Status);
        Assert.Equal(InheritanceCarrierBindingStatus.ResourceMismatch, Resolve(raw, resource: "(O)other").Status);
        Assert.Equal(InheritanceCarrierBindingStatus.PayloadMismatch,
            Resolve(raw, expectedFingerprint: "sg-inheritance-carrier-v1:other").Status);
        var missing = InheritanceCarrierBindingCodec.Encode(new(1, InheritanceTestEnv.SaveId, "missing"));
        Assert.Equal(InheritanceCarrierBindingStatus.Missing, Resolve(missing).Status);

        Assert.True(env.Save.Lifecycle.ConsumeCarriers("bind-1", 2, InheritanceTestEnv.Later, "consume-bind"));
        Assert.Equal(InheritanceCarrierBindingStatus.Inactive, Resolve(raw).Status);
    }

    [Fact]
    public void CarrierStateAndPersistenceRoundTripPreserveIdentityAndProvenance()
    {
        var env = new InheritanceTestEnv();
        env.TrackMaterial("source-round", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        env.TrackCarrier("carrier-round", "source-round", InheritanceTestEnv.SpeciesCrop,
            InheritanceTestEnv.CropSchemaRef, "Growth", 1, "a", quantity: 2, traceId: "trace:round");
        var split = env.Save.Lifecycle.SplitCarrier("carrier-round", "carrier-round-child", 1,
            InheritanceTestEnv.Time, "round-split", "round-child");
        Assert.NotNull(split);
        Assert.Equal(split, env.Save.Lifecycle.FindCarrier("carrier-round-child")!.Carrier);
        Assert.True(env.Save.Lifecycle.ChangeCarrierState("carrier-round-child", "core.stored",
            InheritanceTestEnv.Time, "round-store", "test.store"));
        var snapshot = env.Save.Export(5);
        Assert.NotNull(snapshot.Lifecycle.Carriers);
        Assert.Null(snapshot.Engineering);
        var raw = CoreSaveCodec.Encode(snapshot);
        Assert.True(CoreSaveCodec.TryDecode(raw, out var decoded));

        var fresh = new InheritanceTestEnv();
        Assert.True(fresh.Core.TryRestoreSave(InheritanceTestEnv.SaveId, decoded!, out var restored));
        Assert.NotNull(restored!.Lifecycle.FindCarrier("carrier-round"));
        Assert.Equal(1, restored.Lifecycle.FindCarrier("carrier-round")!.Quantity);
        Assert.Equal("core.stored", restored.Lifecycle.FindCarrier("carrier-round-child")!.State);
        Assert.Equal("trace:round", restored.Lifecycle.FindCarrier("carrier-round-child")!.Carrier.Payload!.TraceId);
        Assert.Equal("split", restored.Lifecycle.FindBatchOrigin("carrier-round-child")!.Kind.ToString().ToLowerInvariant());
        Assert.NotEmpty(restored.Lifecycle.History("carrier-round-child"));
        Assert.Null(restored.Lifecycle.Find("carrier-round"));

        var brokenDefinition = SampleCarrier("carrier-round", "trace:round") with
        {
            Payload = SampleCarrier().Payload! with { DefinitionId = "missing.definition", SourceMaterialId = "source-round" }
        };
        var tampered = snapshot with
        {
            Lifecycle = snapshot.Lifecycle with
            {
                Carriers = new[] { new TrackedCarrier(brokenDefinition, "core.active", 1, HistoryLevel.Detailed,
                    InheritanceTestEnv.Time, InheritanceTestEnv.Time) }
            }
        };
        var tamperedRaw = CoreSaveCodec.Encode(tampered);
        Assert.True(CoreSaveCodec.TryDecode(tamperedRaw, out var tamperedDecoded));
        Assert.False(fresh.Core.TryRestoreSave(InheritanceTestEnv.SaveId, tamperedDecoded!, out _));

        var missingSource = new TrackedCarrier(SampleCarrier("carrier-round", "trace:round") with
        {
            Payload = SampleCarrier().Payload! with { SourceMaterialId = "missing-source" }
        }, "core.active", 1, HistoryLevel.Detailed, InheritanceTestEnv.Time, InheritanceTestEnv.Time);
        var missingSourceSnapshot = snapshot with
        {
            Lifecycle = snapshot.Lifecycle with { Carriers = new[] { missingSource } }
        };
        Assert.True(CoreSaveCodec.TryDecode(CoreSaveCodec.Encode(missingSourceSnapshot), out var missingSourceDecoded));
        Assert.False(fresh.Core.TryRestoreSave(InheritanceTestEnv.SaveId, missingSourceDecoded!, out _));

        var bare = new GeneticsCore();
        Assert.Empty(bare.Definitions.RegisterSchema(InheritanceTestEnv.CropSchema()));
        Assert.Empty(bare.Definitions.RegisterSchema(InheritanceTestEnv.AltSchema()));
        Assert.Empty(bare.Definitions.RegisterSpecies(InheritanceTestEnv.CropSpecies()));
        Assert.Empty(bare.Definitions.RegisterSpecies(InheritanceTestEnv.TetraSpecies()));
        Assert.Empty(bare.Definitions.RegisterSpecies(InheritanceTestEnv.AltSpecies()));
        Assert.Empty(bare.Definitions.RegisterSpecies(InheritanceTestEnv.NoCapSpecies()));
        bare.FreezeRules();
        var missing = bare.LoadSave(InheritanceTestEnv.SaveId, raw);
        Assert.Equal(ProtectedLoadStatus.MissingDefinitions, missing.Status);
        Assert.Equal(raw, missing.Original);
        Assert.Null(missing.State);
        Assert.NotEmpty(missing.Problems!);
        Assert.Contains(missing.Problems!, p => p.InheritanceErrors!.Any(
            e => e == InheritanceCarrierError.UnknownDefinition));
    }

    [Fact]
    public void FreshSaveSnapshotKeepsOldJsonShapeWhenNoInheritanceDataExists()
    {
        var env = new InheritanceTestEnv();
        env.TrackMaterial("old-shape", InheritanceTestEnv.CropRecord("A", "a", "R", "r"));
        var snapshot = env.Save.Export(2);
        Assert.Null(snapshot.Lifecycle.Carriers);
        Assert.Null(snapshot.Engineering);
        var raw = CoreSaveCodec.Encode(snapshot);
        Assert.DoesNotContain("\"Carriers\"", raw);
        Assert.DoesNotContain("\"Engineering\"", raw);
        var fresh = new InheritanceTestEnv();
        Assert.True(CoreSaveCodec.TryDecode(raw, out var decoded));
        Assert.True(fresh.Core.TryRestoreSave(InheritanceTestEnv.SaveId, decoded!, out var restored));
        Assert.Equal("old-shape", restored!.Lifecycle.Find("old-shape")!.Record.MaterialId);
    }

    [Fact]
    public void LegacyCarrierServiceWholeRecordSemanticsRemainSeparate()
    {
        var env = new InheritanceTestEnv(freeze: false);
        var legacy = env.Core.Carriers;
        Assert.True(legacy.Register(new("Test.Inherit.LegacyCarrier", 2, new[] { GeneticMaterialKind.Gamete })));
        var record = InheritanceTestEnv.CropRecord("A", "a", "R", "r") with
        {
            Material = InheritanceTestEnv.CropRecord("A", "a", "R", "r").Material with
            {
                Kind = GeneticMaterialKind.Gamete, Ploidy = 2
            }
        };
        var empty = new GeneticCarrier("legacy-empty", "Test.Inherit.LegacyCarrier");
        Assert.True(legacy.IsValid(empty));
        Assert.True(legacy.TryLoad(empty, record, out var loaded));
        Assert.NotNull(loaded.Content);
        Assert.Null(empty.Content);
        object sample = SampleCarrier();
        Assert.False(sample is GeneticRecord);
        Assert.Equal("Test.Inherit.LegacyCarrier", loaded.DefinitionId);
    }
}
