using System.Collections.ObjectModel;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

internal sealed class B64Env
{
    internal GeneticsCore Core { get; }
    internal GeneticsCatalog Catalog { get; }
    internal GeneticsBrowserText Text { get; } = B2TestSupport.EnglishText();
    internal List<EngineeringMaterialEntry> Entries { get; } = new();
    private readonly CoreSaveState save;

    internal B64Env()
    {
        (Core, Catalog) = B2TestSupport.LoadOfficial();
        save = Core.CreateSave("b64-save");
    }

    internal GeneticRecord Record(string slug, params (string Locus, string[] Alleles)[] genes)
    {
        var record = Core.InitialMaterials.Create(BaseOfficialContent.SpeciesIdFor(slug));
        return genes.Length == 0 ? record : B2TestSupport.WithGenes(record, genes);
    }

    internal GeneticRecord RecordForSpecies(string speciesId, int ploidy, IReadOnlyDictionary<string, string[]> genes)
    {
        var record = Core.InitialMaterials.Create(speciesId);
        var material = record.Material;
        var map = genes.ToDictionary(pair => pair.Key,
            pair => (IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()), StringComparer.Ordinal);
        var copyIndices = new ReadOnlyDictionary<string, IReadOnlyList<int>>(
            genes.ToDictionary(pair => pair.Key,
                pair => (IReadOnlyList<int>)Array.AsReadOnly(Enumerable.Range(0, pair.Value.Length).ToArray()),
                StringComparer.Ordinal));
        var chromosomes = new ReadOnlyDictionary<int, int>(
            material.Chromosomes.ToDictionary(pair => pair.Key, _ => ploidy));
        return record with
        {
            Material = material with
            {
                Ploidy = ploidy,
                Genes = new ReadOnlyDictionary<string, IReadOnlyList<string>>(map),
                CopyIndices = copyIndices,
                Chromosomes = chromosomes
            }
        };
    }

    internal TrackedMaterial Track(string materialId, GeneticRecord record, int quantity = 1)
    {
        var time = new GeneticTime("game:b64", 1);
        save.Lifecycle.Track(record with { MaterialId = null }, materialId, quantity, time, "created-" + materialId);
        return save.Lifecycle.Find(materialId)
            ?? throw new InvalidOperationException("Tracked material was not found.");
    }

    internal EngineeringMaterialEntry AddMaterial(string slot, string materialId, GeneticRecord record,
        string slug, string role, string itemId, int quantity = 1,
        EngineeringMaterialSource source = EngineeringMaterialSource.Backpack, string? displayName = null,
        string? subjectCategory = null)
    {
        var tracked = Track(materialId, record, quantity);
        var slotRef = source == EngineeringMaterialSource.Backpack
            ? new HostEngineeringSlotRef("player", slot)
            : new HostEngineeringSlotRef("gene-bank", slot);
        var entry = new EngineeringMaterialEntry
        {
            Key = EngineeringMaterialEntry.BuildKey(source, slotRef, EngineeringMaterialKind.Material, materialId),
            Source = source,
            Slot = slotRef,
            Kind = EngineeringMaterialKind.Material,
            ItemId = itemId,
            DisplayName = displayName ?? string.Concat(slug, " ", role),
            Quantity = quantity,
            MaterialId = materialId,
            Tracked = tracked,
            SpeciesId = BaseOfficialContent.SpeciesIdFor(slug),
            Role = role,
            SubjectCategory = subjectCategory
        };
        Entries.Add(entry);
        return entry;
    }

    internal EngineeringMaterialEntry AddBlank(string slot, int quantity = 1)
    {
        var slotRef = new HostEngineeringSlotRef("player", slot);
        var entry = new EngineeringMaterialEntry
        {
            Key = EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.Backpack, slotRef,
                EngineeringMaterialKind.BlankCarrier, BaseOfficialContent.BlankCarrierQualifiedItemId),
            Source = EngineeringMaterialSource.Backpack,
            Slot = slotRef,
            Kind = EngineeringMaterialKind.BlankCarrier,
            ItemId = BaseOfficialContent.BlankCarrierQualifiedItemId,
            DisplayName = "Blank Genetic Carrier",
            Quantity = quantity
        };
        Entries.Add(entry);
        return entry;
    }

    internal EngineeringMaterialEntry AddGeneBankCarrier(string recordId, string carrierId, string slug,
        string locusId, string alleleId, int quantity = 1, int? copy = 0, string? displayName = null,
        bool payloadKnown = true, bool restricted = false, bool includeDefinition = true,
        bool includeResource = true, bool includeSpecies = true)
    {
        var slotRef = new HostEngineeringSlotRef("gene-bank", recordId);
        var info = new EngineeringCarrierInfo(
            carrierId,
            payloadKnown,
            includeSpecies ? BaseOfficialContent.SpeciesIdFor(slug) : null,
            includeDefinition ? BaseOfficialContent.InheritanceCarrierId : null,
            includeResource ? BaseOfficialContent.LoadedCarrierQualifiedItemId : null,
            payloadKnown ? locusId : null,
            payloadKnown ? copy : null,
            payloadKnown ? alleleId : null,
            includeDefinition ? "source-" + carrierId : null,
            includeDefinition ? "trace-" + carrierId : null,
            includeDefinition ? "game:b64" : null,
            includeDefinition ? 1L : null,
            false,
            restricted);
        var entry = new EngineeringMaterialEntry
        {
            Key = EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.GeneBank, slotRef,
                EngineeringMaterialKind.LoadedCarrier, carrierId),
            Source = EngineeringMaterialSource.GeneBank,
            Slot = slotRef,
            Kind = EngineeringMaterialKind.LoadedCarrier,
            ItemId = BaseOfficialContent.LoadedCarrierQualifiedItemId,
            DisplayName = displayName ?? "Loaded Genetic Carrier",
            Quantity = quantity,
            CarrierMaterialId = carrierId,
            Carrier = info,
            SpeciesId = includeSpecies ? BaseOfficialContent.SpeciesIdFor(slug) : null
        };
        Entries.Add(entry);
        return entry;
    }

    internal EngineeringMaterialEntry AddBackpackCarrier(string slot, string carrierId, int quantity = 1,
        string? displayName = null)
    {
        var slotRef = new HostEngineeringSlotRef("player", slot);
        var entry = new EngineeringMaterialEntry
        {
            Key = EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.Backpack, slotRef,
                EngineeringMaterialKind.LoadedCarrier, carrierId),
            Source = EngineeringMaterialSource.Backpack,
            Slot = slotRef,
            Kind = EngineeringMaterialKind.LoadedCarrier,
            ItemId = BaseOfficialContent.LoadedCarrierQualifiedItemId,
            DisplayName = displayName ?? "Loaded Genetic Carrier",
            Quantity = quantity,
            CarrierMaterialId = carrierId,
            Carrier = null
        };
        Entries.Add(entry);
        return entry;
    }

    internal EngineeringMaterialEntry AddOrdinary(string slot, string itemId, string displayName, int quantity = 1)
    {
        var slotRef = new HostEngineeringSlotRef("player", slot);
        var entry = new EngineeringMaterialEntry
        {
            Key = EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.Backpack, slotRef,
                EngineeringMaterialKind.Ordinary, itemId),
            Source = EngineeringMaterialSource.Backpack,
            Slot = slotRef,
            Kind = EngineeringMaterialKind.Ordinary,
            ItemId = itemId,
            DisplayName = displayName,
            Quantity = quantity,
            UnavailableReason = Text.Text("engineering.picker.reason.not-genetic"),
            Relevant = false
        };
        Entries.Add(entry);
        return entry;
    }
}

internal sealed class B64FakeOperations : IEngineeringOperations
{
    internal List<HostEngineeringRequest> PreviewRequests { get; } = new();
    internal List<HostEngineeringRequest> ExecuteRequests { get; } = new();
    internal Func<HostEngineeringRequest, HostEngineeringPreviewResult> PreviewHandler { get; set; } =
        request => DefaultPreview(request);
    internal Func<HostEngineeringRequest, HostEngineeringOperationResult> ExecuteHandler { get; set; } =
        _ => new HostEngineeringOperationResult(HostOperationStatus.Completed, TransactionId: "tx-1",
            ResultId: "result-1", ResultItemId: BaseOfficialContent.LoadedCarrierQualifiedItemId,
            GoldSpent: 375, TargetSlot: new HostEngineeringSlotRef("player", "4"), PlanToken: "tok-1");

    public HostEngineeringPreviewResult Preview(HostEngineeringRequest request)
    {
        PreviewRequests.Add(request);
        return PreviewHandler(request);
    }

    public HostEngineeringOperationResult Execute(HostEngineeringRequest request)
    {
        ExecuteRequests.Add(request);
        return ExecuteHandler(request);
    }

    internal static HostEngineeringPreviewResult DefaultPreview(HostEngineeringRequest request,
        int goldBase = 500, int surcharge = 0, decimal multiplier = 1m, int goldCost = 500,
        IReadOnlyList<HostGameplayPolicyLine>? policies = null, HostEngineeringResultPreview? expected = null,
        HostEngineeringSlotRef? target = null, string planToken = "plan-token-1",
        HostEngineeringPhenotypePrediction? prediction = null)
    {
        return new HostEngineeringPreviewResult(
            HostEngineeringPreviewStatus.Available,
            null,
            request.Operation,
            request.ExpectedCoreRevision,
            request.Operation == HostEngineeringOperation.Extraction ? 1 : 1,
            request.Operation == HostEngineeringOperation.Extraction ? 1 : 0,
            request.Operation == HostEngineeringOperation.GeneEditing ? request.Replacements?.Count ?? 0 : 0,
            goldBase,
            surcharge,
            goldCost,
            multiplier,
            policies,
            target ?? new HostEngineeringSlotRef("player", "0"),
            true,
            null,
            expected ?? (request.Operation == HostEngineeringOperation.Extraction
                ? new HostEngineeringResultPreview("InheritanceCarrier",
                    BaseOfficialContent.ParsnipSpeciesId, null, BaseOfficialContent.InheritanceCarrierId,
                    BaseOfficialContent.LoadedCarrierQualifiedItemId, null, request.LocusId, null)
                : new HostEngineeringResultPreview("GeneticMaterial",
                    BaseOfficialContent.ParsnipSpeciesId, 2, null, null, Array.Empty<HostEngineeringChangePreview>())),
            planToken)
        {
            PredictedPhenotype = prediction
        };
    }

    internal static HostEngineeringPhenotypePrediction DefaultEditPrediction()
    {
        var before = new HostEngineeringPhenotypeValue(1.0, null, false);
        var after = new HostEngineeringPhenotypeValue(1.2, null, false);
        return new HostEngineeringPhenotypePrediction(HostEngineeringPhenotypePredictionStatus.Known, null,
            new[]
            {
                new HostEngineeringPhenotypeEffect("StardewGenetics.Host.effect.growth_speed", before, after, true)
            });
    }

    internal static HostEngineeringPreviewResult EditPreview(HostEngineeringRequest request,
        IReadOnlyList<HostEngineeringChangePreview> changes, int goldBase = 2000, int surcharge = 1000,
        decimal multiplier = 1m, int goldCost = 3000, IReadOnlyList<HostGameplayPolicyLine>? policies = null,
        string planToken = "edit-token-1", int targetSlot = 0,
        HostEngineeringPhenotypePrediction? prediction = null)
    {
        var expected = new HostEngineeringResultPreview("GeneticMaterial", BaseOfficialContent.ParsnipSpeciesId, 2,
            null, null, changes);
        return DefaultPreview(request, goldBase, surcharge, multiplier, goldCost, policies, expected,
            new HostEngineeringSlotRef("player", targetSlot.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            planToken, prediction ?? DefaultEditPrediction());
    }
}

internal sealed class B64Harness
{
    internal B64Env Env { get; }
    internal B64FakeOperations Operations { get; } = new();
    internal BreedingContentPack Config { get; set; } = BaseBreedingConfig.Default();
    internal GeneticsSkillConfig SkillConfig { get; set; } = GeneticsSkillConfig.Default();
    internal List<string> Sounds { get; } = new();
    internal EngineeringViewSource Source { get; set; }
    internal EngineeringWorkbenchViewModel Vm { get; }
    internal GeneticsCatalog Catalog { get; }

    internal B64Harness(B64Env env, int? skillLevel = 10, bool skillAvailable = true, bool geneEngineer = false,
        ResearchDifficulty difficulty = ResearchDifficulty.Normal,
        EngineeringWorkbenchAccess access = EngineeringWorkbenchAccess.Available, bool canWrite = true,
        long coreRevision = 5, int money = 10000, bool geneBankSupported = true, long saveGeneration = 1,
        BreedingContentPack? config = null, GeneticsSkillConfig? skillConfig = null, GeneticsCatalog? catalog = null,
        string? errorCode = null)
    {
        Env = env;
        Config = config ?? BaseBreedingConfig.Default();
        SkillConfig = skillConfig ?? GeneticsSkillConfig.Default();
        Catalog = catalog ?? env.Catalog;
        Source = MakeSource(env, skillLevel, skillAvailable, geneEngineer, difficulty, access, canWrite,
            coreRevision, money, geneBankSupported, saveGeneration, errorCode);
        Vm = new EngineeringWorkbenchViewModel(() => Source, env.Core.Query, Catalog, Config, SkillConfig, env.Text,
            Operations, cue => Sounds.Add(cue));
    }

    internal static EngineeringViewSource MakeSource(B64Env env, int? skillLevel = 10, bool skillAvailable = true,
        bool geneEngineer = false, ResearchDifficulty difficulty = ResearchDifficulty.Normal,
        EngineeringWorkbenchAccess access = EngineeringWorkbenchAccess.Available, bool canWrite = true,
        long coreRevision = 5, int money = 10000, bool geneBankSupported = true, long saveGeneration = 1,
        string? errorCode = null)
    {
        string? reason = access == EngineeringWorkbenchAccess.GuestReadOnly ? env.Text.Text("engineering.readonly.guest")
            : access == EngineeringWorkbenchAccess.ReadOnly || (access == EngineeringWorkbenchAccess.Available && !canWrite)
                ? env.Text.Text("engineering.readonly.default")
                : access == EngineeringWorkbenchAccess.Unavailable ? env.Text.Text("engineering.readonly.unavailable")
                : null;
        var entries = access is EngineeringWorkbenchAccess.Available or EngineeringWorkbenchAccess.ReadOnly
            ? env.Entries.ToArray()
            : Array.Empty<EngineeringMaterialEntry>();
        return new EngineeringViewSource(access, errorCode, reason, canWrite, access != EngineeringWorkbenchAccess.Unavailable,
            geneBankSupported, false, coreRevision, 1, money, saveGeneration, 1, difficulty, skillLevel, skillAvailable,
            geneEngineer, entries);
    }

    internal void SetSource(int? skillLevel = 10, bool skillAvailable = true, bool geneEngineer = false,
        ResearchDifficulty difficulty = ResearchDifficulty.Normal,
        EngineeringWorkbenchAccess access = EngineeringWorkbenchAccess.Available, bool canWrite = true,
        long coreRevision = 5, int money = 10000, bool geneBankSupported = true, long saveGeneration = 1)
    {
        Source = MakeSource(Env, skillLevel, skillAvailable, geneEngineer, difficulty, access, canWrite,
            coreRevision, money, geneBankSupported, saveGeneration);
        Vm.Refresh();
    }
}
