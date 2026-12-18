using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Production.Tests;

internal sealed class InheritanceTestEnv
{
    internal const string Owner = "Test.Inherit";
    internal const string CropSchemaId = Owner + ".schema.crop";
    internal const string AltSchemaId = Owner + ".schema.alt";
    internal const string SpeciesCrop = Owner + ".species.crop";
    internal const string SpeciesTetra = Owner + ".species.strawberry";
    internal const string SpeciesAlt = Owner + ".species.alt";
    internal const string SpeciesNoCap = Owner + ".species.nocap";
    internal const string CarrierId = Owner + ".carrier.standard";
    internal const string LoadedResource = "(O)Test.Inherit.LoadedCarrier";
    internal const string BlankResource = "(O)Test.Inherit.BlankCarrier";
    internal const string SaveId = "save-b6-1";
    internal const string CompatibilityRuleId = Owner + ".compat.alt.crop";
    internal static readonly SchemaReference CropSchemaRef = new(CropSchemaId, 1);
    internal static readonly SchemaReference AltSchemaRef = new(AltSchemaId, 1);
    internal static readonly GeneticTime Time = new("game:b6", 10);
    internal static readonly GeneticTime Later = new("game:b6", 20);

    internal GeneticsCore Core { get; }
    internal CoreSaveState Save { get; }

    internal InheritanceTestEnv(bool freeze = true, Action<IGeneticsRegistry>? configure = null,
        bool registerCarrier = true, bool registerCapabilities = true,
        bool registerCompatibility = false, IReadOnlyDictionary<string, string>? compatibilityMapping = null)
    {
        Core = new GeneticsCore();
        var session = new RegistrationSession(Core);
        var registry = session.ForOwner(Owner);
        Assert.Equal(RegistrationStatus.Registered, registry.RegisterSchema(CropSchema()));
        Assert.Equal(RegistrationStatus.Registered, registry.RegisterSchema(AltSchema()));
        Assert.Equal(RegistrationStatus.Registered, registry.RegisterSpecies(CropSpecies()));
        Assert.Equal(RegistrationStatus.Registered, registry.RegisterSpecies(TetraSpecies()));
        Assert.Equal(RegistrationStatus.Registered, registry.RegisterSpecies(AltSpecies()));
        Assert.Equal(RegistrationStatus.Registered, registry.RegisterSpecies(NoCapSpecies()));
        if (registerCarrier)
            Assert.Equal(RegistrationStatus.Registered,
                registry.RegisterInheritanceCarrier(new(CarrierId, LoadedResource, BlankResource)));
        if (registerCapabilities)
        {
            Assert.Equal(RegistrationStatus.Registered, registry.RegisterInheritanceCapability(
                new(SpeciesCrop, new[]
                {
                    MaterialRoles.Seed, MaterialRoles.Harvest, MaterialRoles.Vegetative, MaterialRoles.Gamete
                }, new[] { MaterialRoles.Seed, MaterialRoles.Vegetative })));
            Assert.Equal(RegistrationStatus.Registered, registry.RegisterInheritanceCapability(
                new(SpeciesTetra, new[]
                {
                    MaterialRoles.Seed, MaterialRoles.Harvest, MaterialRoles.Vegetative, MaterialRoles.Gamete
                }, new[] { MaterialRoles.Seed, MaterialRoles.Vegetative })));
            Assert.Equal(RegistrationStatus.Registered, registry.RegisterInheritanceCapability(
                new(SpeciesAlt, new[] { MaterialRoles.Harvest, MaterialRoles.Seed },
                    new[] { MaterialRoles.Seed })));
        }
        if (registerCompatibility)
            Assert.Equal(RegistrationStatus.Registered, registry.RegisterInheritanceCompatibility(
                new(CompatibilityRuleId, SpeciesAlt, "Tone", SpeciesCrop, "Growth", compatibilityMapping)));
        configure?.Invoke(registry);
        session.Close();
        if (freeze) Core.FreezeRules();
        Save = Core.CreateSave(SaveId);
    }

    internal static GenomeSchema CropSchema() => new(CropSchemaRef,
        new[] { new ChromosomeSpec(1, 100), new ChromosomeSpec(2, 100) },
        new[]
        {
            new LocusSpec("Growth", 1, 10, new[] { new AlleleSpec("A", 1), new AlleleSpec("a", 0) }),
            new LocusSpec("Color", 1, 40, new[] { new AlleleSpec("R", 1), new AlleleSpec("r", 0) }),
            new LocusSpec("Flavor", 2, 20, new[] { new AlleleSpec("F", 1), new AlleleSpec("f", 0) })
        });

    internal static GenomeSchema AltSchema() => new(AltSchemaRef,
        new[] { new ChromosomeSpec(1, 100) },
        new[] { new LocusSpec("Tone", 1, 10, new[] { new AlleleSpec("P", 1), new AlleleSpec("p", 0) }) });

    internal static SpeciesDefinition CropSpecies() => new(SpeciesCrop, CropSchemaRef, 2,
        new Dictionary<string, IReadOnlyList<string>>
        {
            ["Growth"] = new[] { "A", "a" }, ["Color"] = new[] { "R", "r" }, ["Flavor"] = new[] { "F", "f" }
        });

    internal static SpeciesDefinition TetraSpecies() => new(SpeciesTetra, CropSchemaRef, 4,
        new Dictionary<string, IReadOnlyList<string>>
        {
            ["Growth"] = new[] { "A", "A", "a", "a" }, ["Color"] = new[] { "R", "R", "r", "r" },
            ["Flavor"] = new[] { "F", "F", "f", "f" }
        });

    internal static SpeciesDefinition AltSpecies() => new(SpeciesAlt, AltSchemaRef, 2,
        new Dictionary<string, IReadOnlyList<string>> { ["Tone"] = new[] { "P", "p" } });

    internal static SpeciesDefinition NoCapSpecies() => new(SpeciesNoCap, CropSchemaRef, 2,
        new Dictionary<string, IReadOnlyList<string>>
        {
            ["Growth"] = new[] { "A", "a" }, ["Color"] = new[] { "R", "r" }, ["Flavor"] = new[] { "F", "f" }
        });

    internal static GeneticRecord IndividualRecord(string species, SchemaReference schema, int ploidy,
        IReadOnlyDictionary<string, IReadOnlyList<string>> genes,
        IReadOnlyDictionary<string, IReadOnlyList<int>>? copyIndices = null,
        IReadOnlyDictionary<int, int>? chromosomes = null, GeneticMaterialKind kind = GeneticMaterialKind.Individual)
    {
        var chromosomeCounts = chromosomes ?? (schema == AltSchemaRef
            ? new Dictionary<int, int> { [1] = ploidy }
            : new Dictionary<int, int> { [1] = ploidy, [2] = ploidy });
        var material = new GeneticMaterial(new GeneticIdentity(species, schema), kind,
            ploidy, new Dictionary<int, int>(chromosomeCounts),
            genes.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)p.Value.ToArray()))
        {
            CopyIndices = copyIndices == null ? new Dictionary<string, IReadOnlyList<int>>()
                : copyIndices.ToDictionary(p => p.Key, p => (IReadOnlyList<int>)p.Value.ToArray())
        };
        return new GeneticRecord(1, material);
    }

    internal static GeneticRecord CropRecord(string growth0, string growth1, string color0, string color1,
        string flavor0 = "F", string flavor1 = "f", string species = SpeciesCrop, int ploidy = 2)
        => IndividualRecord(species, CropSchemaRef, ploidy, new Dictionary<string, IReadOnlyList<string>>
        {
            ["Growth"] = new[] { growth0, growth1 },
            ["Color"] = new[] { color0, color1 },
            ["Flavor"] = new[] { flavor0, flavor1 }
        });

    internal static GeneticRecord TetraRecord(string[] growth, string[] color, string[] flavor) =>
        IndividualRecord(SpeciesTetra, CropSchemaRef, 4, new Dictionary<string, IReadOnlyList<string>>
        {
            ["Growth"] = growth, ["Color"] = color, ["Flavor"] = flavor
        });

    internal static GeneticRecord AltRecord(string tone0, string tone1) =>
        IndividualRecord(SpeciesAlt, AltSchemaRef, 2,
            new Dictionary<string, IReadOnlyList<string>> { ["Tone"] = new[] { tone0, tone1 } });

    internal TrackedMaterial? TrackMaterial(string id, GeneticRecord record, int quantity = 1,
        GeneticTime? time = null, HistoryLevel level = HistoryLevel.Detailed)
    {
        Save.Lifecycle.Track(record, id, quantity, time ?? Time, "create:" + id, level);
        return Save.Lifecycle.Find(id);
    }

    internal TrackedMaterial? TrackFounder(string id, GeneticRecord record, string nodeId, string familyId,
        int quantity = 1, GeneticTime? time = null)
    {
        var found = Save.Lineage.Found(record, nodeId, familyId);
        Save.Lifecycle.Track(found, id, quantity, time ?? Time, "create:" + id, HistoryLevel.Detailed);
        return Save.Lifecycle.Find(id);
    }

    internal TrackedCarrier TrackCarrier(string materialId, string sourceMaterialId, string sourceSpeciesId,
        SchemaReference sourceSchema, string locusId, int copyPosition, string alleleId, int quantity = 1,
        GeneticTime? time = null, string? definitionId = null, string? resourceId = null, string? traceId = null)
    {
        var at = time ?? Time;
        if (Save.Lifecycle.Find(sourceMaterialId) == null &&
            Save.Lifecycle.FindCarrier(sourceMaterialId) == null)
        {
            var sourceRecord = sourceSchema == AltSchemaRef
                ? AltRecord("P", "p")
                : CropRecord("A", "a", "R", "r");
            Save.Lifecycle.Track(sourceRecord, sourceMaterialId, 1, at, "create:" + sourceMaterialId);
        }
        var payload = new InheritanceCarrierPayload(definitionId ?? CarrierId, resourceId ?? LoadedResource,
            sourceSpeciesId, sourceSchema, locusId, copyPosition, alleleId, sourceMaterialId, at,
            traceId ?? "trace:" + materialId);
        var carrier = new InheritanceCarrier(1, payload) { MaterialId = materialId };
        var tracked = Save.Lifecycle.TrackCarrier(carrier, materialId, quantity, at,
            "carrier-create:" + materialId, HistoryLevel.Detailed, InheritanceOperations.CarrierCreated,
            traceId ?? materialId);
        Assert.NotNull(tracked);
        return Save.Lifecycle.FindCarrier(materialId)!;
    }

    internal InheritanceExtractionPlanResult PlanExtraction(string sourceId, string locus, int copyPosition,
        string newCarrierId, string traceId, string role = MaterialRoles.Harvest, string? definitionId = null,
        GeneticTime? time = null)
        => Core.InheritanceEngineering.PlanExtraction(Save,
            new InheritanceExtractionRequest(sourceId, role, locus, copyPosition, definitionId ?? CarrierId,
                newCarrierId, traceId, time ?? Time));

    internal TrackedCarrier ExtractOk(string sourceId, string locus, int copyPosition, string newCarrierId,
        string traceId, string role = MaterialRoles.Harvest, string? definitionId = null, GeneticTime? time = null)
    {
        var planned = PlanExtraction(sourceId, locus, copyPosition, newCarrierId, traceId, role,
            definitionId, time);
        Assert.True(planned.Success, planned.Error);
        var applied = Core.InheritanceEngineering.ApplyExtraction(Save, planned.Plan!);
        Assert.True(applied.Success, applied.Error);
        return applied.Carrier!;
    }

    internal InheritanceEditRequest EditRequest(string targetId, string newId, string newNodeId, string traceId,
        params InheritanceReplacementRequest[] replacements)
        => new(targetId, MaterialRoles.Seed, replacements, newId, newNodeId, null, traceId, Later);

    internal string SnapshotJson(long revision = 99) => CoreSaveCodec.Encode(Save.Export(revision));
}

internal static class InheritanceTestExtensions
{
    internal static InheritanceReplacementRequest Replace(string locus, int copyPosition, string carrierId) =>
        new(locus, copyPosition, carrierId);
}
