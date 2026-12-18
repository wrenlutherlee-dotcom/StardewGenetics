using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Lineage;
using StardewGenetics.Core.Persistence;

namespace StardewGenetics.Core.Inheritance;

/// <summary>Core 工程操作与生命周期历史操作稳定标识。</summary>
public static class InheritanceOperations
{
    public const string Extract = "core.inheritance.extract";
    public const string Edit = "core.inheritance.edit";
    public const string CarrierCreated = "core.inheritance.carrier_created";
    public const string CarrierConsumed = "core.inheritance.carrier_consume";
    public const string CarrierSplit = "core.inheritance.carrier_split";
    public const string CarrierSplitCreated = "core.inheritance.carrier_split_created";
    public const string CarrierMerged = "core.inheritance.carrier_merged";
    public const string CarrierMergeCreated = "core.inheritance.carrier_merge_created";
}

/// <summary>单等位基因提取与精准编辑的结构化拒绝码。</summary>
public static class InheritanceErrorCodes
{
    public const string InvalidRequest = "core.inheritance.invalid_request";
    public const string RulesNotFrozen = "core.inheritance.rules_not_frozen";
    public const string InvalidPlan = "core.inheritance.invalid_plan";
    public const string StalePlan = "core.inheritance.stale_plan";
    public const string MissingMaterial = "core.inheritance.missing_material";
    public const string ForgedMaterial = "core.inheritance.forged_material";
    public const string InvalidMaterial = "core.inheritance.invalid_material";
    public const string InactiveMaterial = "core.inheritance.inactive_material";
    public const string UnsupportedSource = "core.inheritance.unsupported_source";
    public const string UnsupportedTarget = "core.inheritance.unsupported_target";
    public const string SourceRoleNotAllowed = "core.inheritance.source_role_not_allowed";
    public const string TargetRoleNotAllowed = "core.inheritance.target_role_not_allowed";
    public const string PlantNotAllowed = "core.inheritance.plant_not_allowed";
    public const string UnknownDefinition = "core.inheritance.unknown_definition";
    public const string MissingDependency = "core.inheritance.missing_dependency";
    public const string UnknownLocus = "core.inheritance.unknown_locus";
    public const string InvalidSelection = "core.inheritance.invalid_selection";
    public const string PhaseUnknown = "core.inheritance.phase_unknown";
    public const string StructureChangeForbidden = "core.inheritance.structure_change_forbidden";
    public const string UnknownAllele = "core.inheritance.unknown_allele";
    public const string CrossSpeciesForbidden = "core.inheritance.cross_species_forbidden";
    public const string CrossSpeciesAlleleForbidden = "core.inheritance.cross_species_allele_forbidden";
    public const string CarrierNotMaterial = "core.inheritance.carrier_not_material";
    public const string MaterialNotCarrier = "core.inheritance.material_not_carrier";
    public const string MissingCarrier = "core.inheritance.missing_carrier";
    public const string InvalidCarrier = "core.inheritance.invalid_carrier";
    public const string InactiveCarrier = "core.inheritance.inactive_carrier";
    public const string CarrierMismatch = "core.inheritance.carrier_mismatch";
    public const string CarrierInsufficient = "core.inheritance.carrier_insufficient";
    public const string DuplicateTarget = "core.inheritance.duplicate_target";
    public const string NoChange = "core.inheritance.no_change";
    public const string DuplicateIdentity = "core.inheritance.duplicate_identity";
    public const string DuplicateTrace = "core.inheritance.duplicate_trace";
    public const string DuplicateEvent = "core.inheritance.duplicate_event";
    public const string InvalidTime = "core.inheritance.invalid_time";
    public const string LineageInvalid = "core.inheritance.lineage_invalid";
    public const string InvalidResult = "core.inheritance.invalid_result";
    public const string StateConflict = "core.inheritance.state_conflict";
    public const string InsufficientMaterial = "core.inheritance.insufficient_material";
}

public sealed record InheritanceMaterialConsumption(string MaterialId, int Quantity);

public sealed record InheritanceExtractionRequest(
    string SourceMaterialId,
    string SourceRole,
    string LocusId,
    int CopyPosition,
    string CarrierDefinitionId,
    string NewCarrierMaterialId,
    string TraceId,
    GeneticTime Time);

public sealed record InheritanceReplacementRequest(string LocusId, int CopyPosition, string CarrierMaterialId);

public sealed record InheritanceEditRequest(
    string TargetMaterialId,
    string TargetRole,
    IReadOnlyList<InheritanceReplacementRequest> Replacements,
    string NewMaterialId,
    string NewLineageNodeId,
    string? NewFamilyId,
    string TraceId,
    GeneticTime Time);

public sealed record InheritanceExtractionPlan(
    InheritanceExtractionRequest Request,
    string RuleRevision,
    string CarrierDefinitionId,
    string CarrierResourceId,
    string BlankResourceId,
    string SourceSpeciesId,
    SchemaReference SourceSchema,
    string LocusId,
    int ChromosomeNumber,
    int SourceCopyPosition,
    string AlleleId,
    string NewCarrierMaterialId,
    InheritanceCarrier Carrier,
    InheritanceMaterialConsumption SourceConsumption,
    ResourceRequirement BlankResourceConsumption,
    EngineeringTrace Trace,
    string Fingerprint);

public sealed record InheritanceEditPlan(
    InheritanceEditRequest Request,
    string RuleRevision,
    string TargetMaterialId,
    string TargetSpeciesId,
    SchemaReference TargetSchema,
    string TargetRole,
    string NewMaterialId,
    string NewLineageNodeId,
    string? NewFamilyId,
    GeneticRecord ResultRecord,
    IReadOnlyList<InheritanceEditChange> Changes,
    IReadOnlyList<InheritanceMaterialConsumption> MaterialConsumptions,
    IReadOnlyList<InheritanceCarrierConsumption> CarrierConsumptions,
    EngineeringTrace Trace,
    string Fingerprint);

public sealed record InheritanceExtractionPlanResult(bool Success, InheritanceExtractionPlan? Plan = null, string? Error = null);
public sealed record InheritanceEditPlanResult(bool Success, InheritanceEditPlan? Plan = null, string? Error = null);

public sealed record InheritanceApplyResult(
    bool Success,
    string? Error = null,
    TrackedCarrier? Carrier = null,
    TrackedMaterial? Material = null);

/// <summary>纯提取/编辑规划与权威状态应用；不扣除库存或金币，不接触游戏时钟、职业或 UI。</summary>
public sealed class InheritanceEngineeringService
{
    private readonly DefinitionRegistry definitions;
    private readonly InheritanceDefinitionRegistry inheritance;
    private readonly MaterialValidation validation;
    private readonly Func<string?> ruleRevision;

    public InheritanceEngineeringService(DefinitionRegistry definitions, InheritanceDefinitionRegistry inheritance,
        MaterialValidation validation, Func<string?> ruleRevision)
    {
        this.definitions = definitions;
        this.inheritance = inheritance;
        this.validation = validation;
        this.ruleRevision = ruleRevision;
    }

    /// <summary>纯提取规划：校验来源身份/物种/位点/真实副本与等位基因，输出独立载荷与耗材规划。</summary>
    public InheritanceExtractionPlanResult PlanExtraction(CoreSaveState? state, InheritanceExtractionRequest? request)
    {
        if (state == null) return new(false, Error: InheritanceErrorCodes.InvalidRequest);
        var revision = ruleRevision();
        if (string.IsNullOrWhiteSpace(revision)) return new(false, Error: InheritanceErrorCodes.RulesNotFrozen);
        if (request == null || string.IsNullOrWhiteSpace(request.SourceMaterialId) ||
            string.IsNullOrWhiteSpace(request.SourceRole) || string.IsNullOrWhiteSpace(request.LocusId) ||
            string.IsNullOrWhiteSpace(request.CarrierDefinitionId) ||
            string.IsNullOrWhiteSpace(request.NewCarrierMaterialId) || string.IsNullOrWhiteSpace(request.TraceId))
            return new(false, Error: InheritanceErrorCodes.InvalidRequest);
        if (request.CopyPosition < 0) return new(false, Error: InheritanceErrorCodes.InvalidSelection);
        if (!ValidTime(request.Time)) return new(false, Error: InheritanceErrorCodes.InvalidTime);
        if (request.NewCarrierMaterialId == request.SourceMaterialId ||
            state.Lifecycle.FindCarrier(request.NewCarrierMaterialId) != null ||
            state.Lifecycle.Find(request.NewCarrierMaterialId) != null)
            return new(false, Error: InheritanceErrorCodes.DuplicateIdentity);
        if (state.EngineeringTraces.Find(request.TraceId) != null)
            return new(false, Error: InheritanceErrorCodes.DuplicateTrace);
        if (!inheritance.TryGetCarrier(request.CarrierDefinitionId, out var definition) || definition == null)
            return new(false, Error: InheritanceErrorCodes.UnknownDefinition);

        var source = state.Lifecycle.Find(request.SourceMaterialId);
        if (source == null)
            return new(false, Error: state.Lifecycle.FindCarrier(request.SourceMaterialId) != null
                ? InheritanceErrorCodes.CarrierNotMaterial : InheritanceErrorCodes.MissingMaterial);
        if (source.Record.MaterialId != request.SourceMaterialId)
            return new(false, Error: InheritanceErrorCodes.ForgedMaterial);
        if (source.BiologicalStatus != BiologicalStatus.Unknown || !AvailableState(source.State))
            return new(false, Error: InheritanceErrorCodes.InactiveMaterial);
        if (!MatchesTimeWindow(request.Time, source.UpdatedAt))
            return new(false, Error: InheritanceErrorCodes.InvalidTime);
        if (validation.Validate(source.Record).Count != 0)
            return new(false, Error: InheritanceErrorCodes.InvalidMaterial);
        if (request.SourceRole == MaterialRoles.Plant)
            return new(false, Error: InheritanceErrorCodes.PlantNotAllowed);

        var material = source.Record.Material;
        var speciesId = material.Identity.SpeciesId;
        if (!definitions.TryGetSchema(material.Identity.Schema, out var schema) || schema == null)
            return new(false, Error: InheritanceErrorCodes.MissingDependency);
        if (!inheritance.TryGetCapability(speciesId, out var capability) || capability == null)
            return new(false, Error: InheritanceErrorCodes.UnsupportedSource);
        if (!capability.ExtractionSourceRoles.Contains(request.SourceRole, StringComparer.Ordinal))
            return new(false, Error: InheritanceErrorCodes.SourceRoleNotAllowed);

        var locus = schema.Loci.FirstOrDefault(l => l.Id == request.LocusId);
        if (locus == null) return new(false, Error: InheritanceErrorCodes.UnknownLocus);
        if (!material.Genes.TryGetValue(request.LocusId, out var copies) || copies == null || copies.Count == 0)
            return new(false, Error: InheritanceErrorCodes.InvalidSelection);
        if (!CopyPositions.TryGet(material, request.LocusId, locus.Chromosome, out var positions))
            return new(false, Error: InheritanceErrorCodes.PhaseUnknown);
        if (positions.Count != copies.Count)
            return new(false, Error: InheritanceErrorCodes.PhaseUnknown);
        int index = -1;
        for (int i = 0; i < positions.Count; i++)
            if (positions[i] == request.CopyPosition) { index = i; break; }
        if (index < 0) return new(false, Error: InheritanceErrorCodes.InvalidSelection);
        var allele = copies[index];
        if (string.IsNullOrWhiteSpace(allele) || !locus.Alleles.Any(a => a.Id == allele))
            return new(false, Error: InheritanceErrorCodes.UnknownAllele);

        var carrier = new InheritanceCarrier(InheritanceCarrierValidation.CurrentVersion,
            new InheritanceCarrierPayload(definition.Id, definition.ResourceId, speciesId,
                material.Identity.Schema, locus.Id, request.CopyPosition, allele, request.SourceMaterialId,
                request.Time, request.TraceId))
        { MaterialId = request.NewCarrierMaterialId };
        if (InheritanceCarrierValidation.Validate(carrier, inheritance).Count != 0)
            return new(false, Error: InheritanceErrorCodes.InvalidCarrier);

        var trace = new EngineeringTrace(request.TraceId, EngineeringTraceKind.Extraction, request.Time,
            request.SourceMaterialId, request.NewCarrierMaterialId,
            Array.Empty<InheritanceCarrierConsumption>(), Array.Empty<InheritanceEditChange>(),
            revision, null);
        var sourceConsumption = new InheritanceMaterialConsumption(request.SourceMaterialId, 1);
        var blankConsumption = new ResourceRequirement(definition.BlankResourceId, 1, true);
        var normalized = request with { };
        var fingerprint = ComputeExtractionFingerprint(normalized, revision, carrier, trace, sourceConsumption, blankConsumption);
        return new(true, new InheritanceExtractionPlan(normalized, revision, definition.Id, definition.ResourceId,
            definition.BlankResourceId, speciesId, material.Identity.Schema, locus.Id, locus.Chromosome,
            request.CopyPosition, allele, request.NewCarrierMaterialId, carrier, sourceConsumption,
            blankConsumption, trace, fingerprint));
    }

    /// <summary>纯编辑规划：原子多位点/指定副本替换，仅接受真实供体载体及目标位点真实等位基因。</summary>
    public InheritanceEditPlanResult PlanEdit(CoreSaveState? state, InheritanceEditRequest? request)
    {
        if (state == null) return new(false, Error: InheritanceErrorCodes.InvalidRequest);
        var revision = ruleRevision();
        if (string.IsNullOrWhiteSpace(revision)) return new(false, Error: InheritanceErrorCodes.RulesNotFrozen);
        if (request == null || string.IsNullOrWhiteSpace(request.TargetMaterialId) ||
            string.IsNullOrWhiteSpace(request.TargetRole) || string.IsNullOrWhiteSpace(request.NewMaterialId) ||
            string.IsNullOrWhiteSpace(request.NewLineageNodeId) || string.IsNullOrWhiteSpace(request.TraceId) ||
            request.Replacements == null || request.Replacements.Count == 0)
            return new(false, Error: InheritanceErrorCodes.InvalidRequest);
        if (request.NewFamilyId != null && string.IsNullOrWhiteSpace(request.NewFamilyId))
            return new(false, Error: InheritanceErrorCodes.InvalidRequest);
        if (!ValidTime(request.Time)) return new(false, Error: InheritanceErrorCodes.InvalidTime);
        if (request.NewMaterialId == request.TargetMaterialId ||
            state.Lifecycle.Find(request.NewMaterialId) != null ||
            state.Lifecycle.FindCarrier(request.NewMaterialId) != null ||
            state.Lineage.TryGet(request.NewLineageNodeId, out _))
            return new(false, Error: InheritanceErrorCodes.DuplicateIdentity);
        if (state.EngineeringTraces.Find(request.TraceId) != null)
            return new(false, Error: InheritanceErrorCodes.DuplicateTrace);

        var target = state.Lifecycle.Find(request.TargetMaterialId);
        if (target == null)
            return new(false, Error: state.Lifecycle.FindCarrier(request.TargetMaterialId) != null
                ? InheritanceErrorCodes.CarrierNotMaterial
                : InheritanceErrorCodes.MissingMaterial);
        if (target.Record.MaterialId != request.TargetMaterialId)
            return new(false, Error: InheritanceErrorCodes.ForgedMaterial);
        if (target.BiologicalStatus != BiologicalStatus.Unknown || !AvailableState(target.State))
            return new(false, Error: InheritanceErrorCodes.InactiveMaterial);
        if (!MatchesTimeWindow(request.Time, target.UpdatedAt))
            return new(false, Error: InheritanceErrorCodes.InvalidTime);
        if (validation.Validate(target.Record).Count != 0)
            return new(false, Error: InheritanceErrorCodes.InvalidMaterial);
        if (request.TargetRole == MaterialRoles.Plant)
            return new(false, Error: InheritanceErrorCodes.PlantNotAllowed);
        if (request.TargetRole == MaterialRoles.Harvest)
            return new(false, Error: InheritanceErrorCodes.TargetRoleNotAllowed);
        var targetMaterial = target.Record.Material;
        if (targetMaterial.Kind != GeneticMaterialKind.Individual)
            return new(false, Error: InheritanceErrorCodes.UnsupportedTarget);
        var targetSpeciesId = targetMaterial.Identity.SpeciesId;
        if (!definitions.TryGetSchema(targetMaterial.Identity.Schema, out var targetSchema) || targetSchema == null)
            return new(false, Error: InheritanceErrorCodes.MissingDependency);
        if (!inheritance.TryGetCapability(targetSpeciesId, out var capability) || capability == null)
            return new(false, Error: InheritanceErrorCodes.UnsupportedTarget);
        if (!capability.EditableRoles.Contains(request.TargetRole, StringComparer.Ordinal))
            return new(false, Error: InheritanceErrorCodes.TargetRoleNotAllowed);

        var seenTargets = new HashSet<(string Locus, int Copy)>();
        var allocated = new Dictionary<string, int>(StringComparer.Ordinal);
        var carrierOrder = new List<string>();
        var changes = new List<InheritanceEditChange>();
        var genes = targetMaterial.Genes.ToDictionary(p => p.Key,
            p => p.Value.ToArray(), StringComparer.Ordinal);
        var copyIndices = targetMaterial.CopyIndices.ToDictionary(p => p.Key,
            p => p.Value.ToArray(), StringComparer.Ordinal);

        foreach (var replacement in request.Replacements)
        {
            if (replacement == null || string.IsNullOrWhiteSpace(replacement.LocusId) ||
                string.IsNullOrWhiteSpace(replacement.CarrierMaterialId))
                return new(false, Error: InheritanceErrorCodes.InvalidRequest);
            if (replacement.CopyPosition < 0)
                return new(false, Error: InheritanceErrorCodes.InvalidSelection);
            if (!seenTargets.Add((replacement.LocusId, replacement.CopyPosition)))
                return new(false, Error: InheritanceErrorCodes.DuplicateTarget);
            var locus = targetSchema.Loci.FirstOrDefault(l => l.Id == replacement.LocusId);
            if (locus == null) return new(false, Error: InheritanceErrorCodes.UnknownLocus);
            if (!targetMaterial.Genes.TryGetValue(replacement.LocusId, out var originalCopies) ||
                originalCopies == null || originalCopies.Count == 0)
                return new(false, Error: InheritanceErrorCodes.StructureChangeForbidden);
            if (!CopyPositions.TryGet(targetMaterial, replacement.LocusId, locus.Chromosome, out var positions))
                return new(false, Error: InheritanceErrorCodes.PhaseUnknown);
            if (positions.Count != originalCopies.Count)
                return new(false, Error: InheritanceErrorCodes.StructureChangeForbidden);
            int copyIndex = -1;
            for (int i = 0; i < positions.Count; i++)
                if (positions[i] == replacement.CopyPosition) { copyIndex = i; break; }
            if (copyIndex < 0) return new(false, Error: InheritanceErrorCodes.StructureChangeForbidden);
            var before = originalCopies[copyIndex];

            var trackedCarrier = state.Lifecycle.FindCarrier(replacement.CarrierMaterialId);
            if (trackedCarrier == null)
                return new(false, Error: state.Lifecycle.Find(replacement.CarrierMaterialId) != null
                    ? InheritanceErrorCodes.MaterialNotCarrier : InheritanceErrorCodes.MissingCarrier);
            if (trackedCarrier.Carrier == null ||
                trackedCarrier.Carrier.MaterialId != replacement.CarrierMaterialId)
                return new(false, Error: InheritanceErrorCodes.InvalidCarrier);
            if (!AvailableState(trackedCarrier.State))
                return new(false, Error: InheritanceErrorCodes.InactiveCarrier);
            if (!MatchesTimeWindow(request.Time, trackedCarrier.UpdatedAt))
                return new(false, Error: InheritanceErrorCodes.InvalidTime);
            var carrierErrors = InheritanceCarrierValidation.Validate(trackedCarrier.Carrier, inheritance);
            if (carrierErrors.Count != 0)
                return new(false, Error: carrierErrors.Any(e => e is InheritanceCarrierError.UnknownDefinition
                    or InheritanceCarrierError.UnknownSpecies or InheritanceCarrierError.UnknownSchema
                    or InheritanceCarrierError.SpeciesSchemaMismatch or InheritanceCarrierError.UnknownLocus
                    or InheritanceCarrierError.UnknownAllele)
                    ? InheritanceErrorCodes.MissingDependency : InheritanceErrorCodes.InvalidCarrier);
            var payload = trackedCarrier.Carrier.Payload!;
            if (state.Lifecycle.Find(payload.SourceMaterialId) == null)
                return new(false, Error: InheritanceErrorCodes.MissingDependency);
            int used = allocated.GetValueOrDefault(replacement.CarrierMaterialId) + 1;
            if (used > trackedCarrier.Quantity)
                return new(false, Error: InheritanceErrorCodes.CarrierInsufficient);
            allocated[replacement.CarrierMaterialId] = used;
            if (!carrierOrder.Contains(replacement.CarrierMaterialId, StringComparer.Ordinal))
                carrierOrder.Add(replacement.CarrierMaterialId);

            string after;
            if (payload.SourceSpeciesId == targetSpeciesId)
            {
                if (payload.SourceSchema != targetMaterial.Identity.Schema ||
                    payload.LocusId != replacement.LocusId)
                    return new(false, Error: InheritanceErrorCodes.CarrierMismatch);
                after = payload.AlleleId;
                if (!locus.Alleles.Any(a => a.Id == after))
                    return new(false, Error: InheritanceErrorCodes.UnknownAllele);
            }
            else
            {
                if (!inheritance.TryGetCompatibility(payload.SourceSpeciesId, payload.LocusId,
                    targetSpeciesId, replacement.LocusId, out var rule) || rule == null)
                    return new(false, Error: InheritanceErrorCodes.CrossSpeciesForbidden);
                if (rule.AlleleMapping != null && rule.AlleleMapping.Count > 0)
                {
                    if (!rule.AlleleMapping.TryGetValue(payload.AlleleId, out var mapped) ||
                        string.IsNullOrWhiteSpace(mapped))
                        return new(false, Error: InheritanceErrorCodes.CrossSpeciesAlleleForbidden);
                    after = mapped;
                }
                else after = payload.AlleleId;
                if (!locus.Alleles.Any(a => a.Id == after))
                    return new(false, Error: InheritanceErrorCodes.CrossSpeciesAlleleForbidden);
            }
            if (string.Equals(before, after, StringComparison.Ordinal))
                return new(false, Error: InheritanceErrorCodes.NoChange);
            var updated = genes[replacement.LocusId].ToArray();
            updated[copyIndex] = after;
            genes[replacement.LocusId] = updated;
            changes.Add(new InheritanceEditChange(replacement.LocusId, replacement.CopyPosition,
                before!, after, replacement.CarrierMaterialId));
        }

        var snapGenes = genes.ToDictionary(p => p.Key,
            p => (IReadOnlyList<string>)Array.AsReadOnly(p.Value.ToArray()), StringComparer.Ordinal);
        var snapCopyIndices = copyIndices.ToDictionary(p => p.Key,
            p => (IReadOnlyList<int>)Array.AsReadOnly(p.Value.ToArray()), StringComparer.Ordinal);
        var annotations = target.Record.Annotations;
        var parents = new List<string> { request.TargetMaterialId };
        foreach (var id in carrierOrder)
            if (!parents.Contains(id, StringComparer.Ordinal)) parents.Add(id);
        var newAnnotations = annotations with
        {
            Abnormalities = Array.AsReadOnly(annotations.Abnormalities.ToArray()),
            Permissions = Array.AsReadOnly(annotations.Permissions.ToArray()),
            Modifications = Array.AsReadOnly(annotations.Modifications
                .Append(new GeneticModification(InheritanceOperations.Edit, request.TargetMaterialId)).ToArray()),
            Origin = new GeneticOrigin(InheritanceOperations.Edit, Array.AsReadOnly(parents.ToArray()))
        };
        var resultBase = new GeneticRecord(target.Record.DataVersion, targetMaterial with
        {
            Genes = snapGenes,
            CopyIndices = snapCopyIndices
        }, null) { MaterialId = null, Annotations = newAnnotations };
        if (validation.Validate(resultBase).Count != 0)
            return new(false, Error: InheritanceErrorCodes.InvalidResult);
        if (!state.Lineage.TryPlanDescend(resultBase, request.NewLineageNodeId, InheritanceOperations.Edit,
            LineageOperation.Engineering, new[] { target.Record }, request.NewFamilyId,
            HybridFamilyPolicy.NewFamily, out var resultRecord) || resultRecord == null)
            return new(false, Error: InheritanceErrorCodes.LineageInvalid);

        var carrierConsumptions = carrierOrder
            .Select(id => new InheritanceCarrierConsumption(id, allocated[id])).ToArray();
        var materialConsumptions = new[] { new InheritanceMaterialConsumption(request.TargetMaterialId, 1) };
        var trace = new EngineeringTrace(request.TraceId, EngineeringTraceKind.Edit, request.Time,
            request.TargetMaterialId, request.NewMaterialId,
            Array.AsReadOnly(carrierConsumptions), Array.AsReadOnly(changes.ToArray()),
            revision, request.NewLineageNodeId);
        var normalized = request with
        {
            Replacements = Array.AsReadOnly(request.Replacements.Select(r => r with { }).ToArray())
        };
        var fingerprint = ComputeEditFingerprint(normalized, revision, resultRecord, carrierConsumptions,
            changes, trace);
        return new(true, new InheritanceEditPlan(normalized, revision, request.TargetMaterialId,
            targetSpeciesId, targetMaterial.Identity.Schema, request.TargetRole, request.NewMaterialId,
            request.NewLineageNodeId, request.NewFamilyId, resultRecord,
            Array.AsReadOnly(changes.ToArray()),
            Array.AsReadOnly(materialConsumptions),
            Array.AsReadOnly(carrierConsumptions), trace, fingerprint));
    }

    /// <summary>在权威候选状态应用提取计划；失败不登记产物或消耗来源。</summary>
    public InheritanceApplyResult ApplyExtraction(CoreSaveState? state, InheritanceExtractionPlan? plan)
    {
        if (state == null || plan == null) return new(false, InheritanceErrorCodes.InvalidPlan);
        var fresh = PlanExtraction(state, plan.Request);
        if (!fresh.Success || fresh.Plan == null) return new(false, fresh.Error ?? InheritanceErrorCodes.StateConflict);
        var authoritative = fresh.Plan;
        if (!SameExtractionPlan(plan, authoritative)) return new(false, InheritanceErrorCodes.StalePlan);
        var prefix = EventPrefix(authoritative.Request.TraceId);
        var sourceEvent = prefix + "source";
        var carrierEvent = prefix + "carrier";
        if (state.Lifecycle.HasEvent(sourceEvent) || state.Lifecycle.HasEvent(carrierEvent))
            return new(false, InheritanceErrorCodes.DuplicateEvent);
        if (!state.Lifecycle.CanAppendEvents(sourceEvent, carrierEvent) ||
            !state.Lifecycle.CanConsumeBatch(authoritative.SourceConsumption.MaterialId,
                authoritative.SourceConsumption.Quantity, authoritative.Request.Time) ||
            !state.Lifecycle.CanTrackCarrier(authoritative.Carrier, authoritative.NewCarrierMaterialId, 1,
                authoritative.Request.Time, carrierEvent, HistoryLevel.Basic, InheritanceOperations.CarrierCreated) ||
            !state.EngineeringTraces.CanRecord(authoritative.Trace))
            return new(false, InheritanceErrorCodes.StateConflict);
        if (!state.Lifecycle.ConsumeBatch(authoritative.SourceConsumption.MaterialId,
            authoritative.SourceConsumption.Quantity, authoritative.Request.Time, sourceEvent))
            return new(false, InheritanceErrorCodes.StateConflict);
        if (state.Lifecycle.TrackCarrier(authoritative.Carrier, authoritative.NewCarrierMaterialId, 1,
            authoritative.Request.Time, carrierEvent, HistoryLevel.Basic, InheritanceOperations.CarrierCreated,
            authoritative.Trace.Id) == null)
            return new(false, InheritanceErrorCodes.StateConflict);
        if (!state.EngineeringTraces.Record(authoritative.Trace))
            return new(false, InheritanceErrorCodes.StateConflict);
        return new(true, Carrier: state.Lifecycle.FindCarrier(authoritative.NewCarrierMaterialId));
    }

    /// <summary>在权威候选状态应用编辑计划；全部预校验通过后才消耗来源/载体并登记独立新身份。</summary>
    public InheritanceApplyResult ApplyEdit(CoreSaveState? state, InheritanceEditPlan? plan)
    {
        if (state == null || plan == null) return new(false, InheritanceErrorCodes.InvalidPlan);
        var fresh = PlanEdit(state, plan.Request);
        if (!fresh.Success || fresh.Plan == null) return new(false, fresh.Error ?? InheritanceErrorCodes.StateConflict);
        var authoritative = fresh.Plan;
        if (!SameEditPlan(plan, authoritative)) return new(false, InheritanceErrorCodes.StalePlan);
        var prefix = EventPrefix(authoritative.Request.TraceId);
        var targetEvent = prefix + "target";
        var resultEvent = prefix + "result";
        var carrierEvents = authoritative.CarrierConsumptions
            .Select((c, i) => (c.CarrierMaterialId, Event: prefix + "carrier:" + i.ToString(CultureInfo.InvariantCulture)))
            .ToArray();
        var allEvents = new[] { targetEvent, resultEvent }.Concat(carrierEvents.Select(e => e.Event)).ToArray();
        if (state.Lifecycle.HasEvent(targetEvent) || state.Lifecycle.HasEvent(resultEvent) ||
            carrierEvents.Any(e => state.Lifecycle.HasEvent(e.Event)))
            return new(false, InheritanceErrorCodes.DuplicateEvent);
        if (!state.Lifecycle.CanAppendEvents(allEvents) ||
            !state.Lifecycle.CanConsumeBatch(authoritative.TargetMaterialId, 1, authoritative.Request.Time))
            return new(false, InheritanceErrorCodes.StateConflict);
        foreach (var consumption in authoritative.CarrierConsumptions)
            if (!state.Lifecycle.CanConsumeCarriers(consumption.CarrierMaterialId, consumption.Quantity,
                authoritative.Request.Time))
                return new(false, InheritanceErrorCodes.StateConflict);
        var parent = state.Lifecycle.Find(authoritative.TargetMaterialId)?.Record;
        if (parent == null) return new(false, InheritanceErrorCodes.StateConflict);
        if (!state.Lineage.TryPlanDescend(authoritative.ResultRecord with { Lineage = null },
                authoritative.NewLineageNodeId, InheritanceOperations.Edit, LineageOperation.Engineering,
                new[] { parent }, authoritative.NewFamilyId, HybridFamilyPolicy.NewFamily,
                out var plannedRecord) || plannedRecord == null)
            return new(false, InheritanceErrorCodes.LineageInvalid);
        if (!state.Lifecycle.CanTrackMaterial(plannedRecord, authoritative.NewMaterialId, 1,
                authoritative.Request.Time, resultEvent, HistoryLevel.Basic) ||
            !state.EngineeringTraces.CanRecord(authoritative.Trace))
            return new(false, InheritanceErrorCodes.StateConflict);
        if (!state.Lifecycle.ConsumeBatch(authoritative.TargetMaterialId, 1, authoritative.Request.Time, targetEvent))
            return new(false, InheritanceErrorCodes.StateConflict);
        foreach (var consumption in authoritative.CarrierConsumptions)
        {
            var eventId = carrierEvents.First(e => e.CarrierMaterialId == consumption.CarrierMaterialId).Event;
            if (!state.Lifecycle.ConsumeCarriers(consumption.CarrierMaterialId, consumption.Quantity,
                authoritative.Request.Time, eventId))
                return new(false, InheritanceErrorCodes.StateConflict);
        }
        GeneticRecord attached;
        try
        {
            attached = state.Lineage.Descend(authoritative.ResultRecord with { Lineage = null },
                authoritative.NewLineageNodeId, InheritanceOperations.Edit, LineageOperation.Engineering,
                new[] { parent }, authoritative.NewFamilyId);
        }
        catch (ArgumentException) { return new(false, InheritanceErrorCodes.LineageInvalid); }
        try
        {
            state.Lifecycle.Track(attached, authoritative.NewMaterialId, 1, authoritative.Request.Time,
                resultEvent, HistoryLevel.Basic);
        }
        catch (ArgumentException) { return new(false, InheritanceErrorCodes.StateConflict); }
        if (!state.EngineeringTraces.Record(authoritative.Trace))
            return new(false, InheritanceErrorCodes.StateConflict);
        return new(true, Material: state.Lifecycle.Find(authoritative.NewMaterialId));
    }

    private static bool ValidTime(GeneticTime? time) =>
        time != null && !string.IsNullOrWhiteSpace(time.ClockId) && time.Tick >= 0;

    private static bool MatchesTimeWindow(GeneticTime now, GeneticTime updated) =>
        now.ClockId == updated.ClockId && now.Tick >= updated.Tick;

    private static bool AvailableState(string state) => state == "core.active" || state == "core.stored";

    private static string EventPrefix(string traceId) =>
        "core.inheritance.event:" + traceId.Length.ToString(CultureInfo.InvariantCulture) + ":" + traceId + ":";

    private static string ComputeExtractionFingerprint(InheritanceExtractionRequest request, string revision,
        InheritanceCarrier carrier, EngineeringTrace trace, InheritanceMaterialConsumption sourceConsumption,
        ResourceRequirement blankConsumption) =>
        ComputeFingerprint("extraction", new
        {
            request, Revision = revision, Carrier = carrier, Trace = trace,
            SourceConsumption = sourceConsumption, BlankConsumption = blankConsumption
        });

    private static string ComputeEditFingerprint(InheritanceEditRequest request, string revision,
        GeneticRecord resultRecord, IReadOnlyList<InheritanceCarrierConsumption> carrierConsumptions,
        IReadOnlyList<InheritanceEditChange> changes, EngineeringTrace trace) =>
        ComputeFingerprint("edit", new
        {
            request, Revision = revision, ResultRecord = resultRecord,
            CarrierConsumptions = carrierConsumptions, Changes = changes, Trace = trace
        });

    private static bool SameExtractionPlan(InheritanceExtractionPlan supplied, InheritanceExtractionPlan authoritative) =>
        string.Equals(supplied.Fingerprint, authoritative.Fingerprint, StringComparison.Ordinal) &&
        string.Equals(ComputeExtractionFingerprint(supplied.Request, supplied.RuleRevision, supplied.Carrier,
            supplied.Trace, supplied.SourceConsumption, supplied.BlankResourceConsumption), supplied.Fingerprint,
            StringComparison.Ordinal) &&
        supplied.Request == authoritative.Request &&
        supplied.RuleRevision == authoritative.RuleRevision &&
        supplied.CarrierDefinitionId == authoritative.CarrierDefinitionId &&
        supplied.CarrierResourceId == authoritative.CarrierResourceId &&
        supplied.BlankResourceId == authoritative.BlankResourceId &&
        supplied.SourceSpeciesId == authoritative.SourceSpeciesId &&
        supplied.SourceSchema == authoritative.SourceSchema &&
        supplied.LocusId == authoritative.LocusId &&
        supplied.ChromosomeNumber == authoritative.ChromosomeNumber &&
        supplied.SourceCopyPosition == authoritative.SourceCopyPosition &&
        supplied.AlleleId == authoritative.AlleleId &&
        supplied.NewCarrierMaterialId == authoritative.NewCarrierMaterialId &&
        supplied.Carrier == authoritative.Carrier &&
        supplied.SourceConsumption == authoritative.SourceConsumption &&
        supplied.BlankResourceConsumption == authoritative.BlankResourceConsumption;

    private static bool SameEditPlan(InheritanceEditPlan supplied, InheritanceEditPlan authoritative) =>
        string.Equals(supplied.Fingerprint, authoritative.Fingerprint, StringComparison.Ordinal) &&
        string.Equals(ComputeEditFingerprint(supplied.Request, supplied.RuleRevision, supplied.ResultRecord,
            supplied.CarrierConsumptions, supplied.Changes, supplied.Trace), supplied.Fingerprint,
            StringComparison.Ordinal) &&
        supplied.RuleRevision == authoritative.RuleRevision &&
        supplied.TargetMaterialId == authoritative.TargetMaterialId &&
        supplied.TargetSpeciesId == authoritative.TargetSpeciesId &&
        supplied.TargetSchema == authoritative.TargetSchema &&
        supplied.TargetRole == authoritative.TargetRole &&
        supplied.NewMaterialId == authoritative.NewMaterialId &&
        supplied.NewLineageNodeId == authoritative.NewLineageNodeId &&
        supplied.NewFamilyId == authoritative.NewFamilyId &&
        supplied.MaterialConsumptions != null && authoritative.MaterialConsumptions != null &&
        supplied.MaterialConsumptions.SequenceEqual(authoritative.MaterialConsumptions);

    private static string ComputeFingerprint(string kind, object payload)
    {
        var element = JsonSerializer.SerializeToElement(new
        {
            Format = "sg-inheritance-plan-v1",
            Kind = kind,
            Payload = payload
        });
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream)) CanonicalJson.Write(writer, element);
        return "sg-inheritance-plan-v1:" +
            Convert.ToHexString(SHA256.HashData(stream.ToArray())).ToLowerInvariant();
    }
}
