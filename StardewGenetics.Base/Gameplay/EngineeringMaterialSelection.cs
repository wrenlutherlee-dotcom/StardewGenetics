using System.Globalization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>统一材料选择的来源标识；仅用于临时引用与显示，不代表新容器或持久化系统。</summary>
internal enum EngineeringMaterialSource
{
    Backpack = 0,
    GeneBank = 1
}

/// <summary>统一选择条目类别。</summary>
internal enum EngineeringMaterialKind
{
    Material = 0,
    BlankCarrier = 1,
    LoadedCarrier = 2,
    Ordinary = 3
}

/// <summary>统一选择组件按用途筛选角色。</summary>
internal enum EngineeringPickerRole
{
    ExtractionDonor = 0,
    BlankCarrier = 1,
    EditTarget = 2,
    LegalCarrier = 3
}

/// <summary>统一选择组件来源筛选。</summary>
internal enum EngineeringSourceFilter
{
    All = 0,
    Backpack = 1,
    GeneBank = 2
}

/// <summary>
/// 已装载载体可见载荷投影：背包与种质库载体字段均严格按 Host 权威只读投影填充，
/// Base 不读取内部绑定或猜测载荷；未知或受限字段保持 null 并明确标注。
/// </summary>
internal sealed record EngineeringCarrierInfo(
    string CarrierMaterialId,
    bool PayloadKnown,
    string? SourceSpeciesId = null,
    string? DefinitionId = null,
    string? ResourceId = null,
    string? LocusId = null,
    int? SourceCopyPosition = null,
    string? AlleleId = null,
    string? SourceMaterialId = null,
    string? TraceId = null,
    string? ExtractedAtClockId = null,
    long? ExtractedAtTick = null,
    bool Protected = false,
    bool RestrictedByVisibility = false);

/// <summary>
/// 统一材料选择条目：保留来源、槽位引用、受管材料/载体身份与数量；相同物品类型绝不合并不同遗传身份。
/// 仅保存临时引用，不提前移动、拆分、消耗或锁定游戏实体。
/// </summary>
internal sealed class EngineeringMaterialEntry
{
    internal string Key { get; init; } = string.Empty;
    internal EngineeringMaterialSource Source { get; init; }
    internal HostEngineeringSlotRef Slot { get; init; } = new(string.Empty);
    internal EngineeringMaterialKind Kind { get; init; }
    /// <summary>物品限定标识（如 (O)472）或载体资源标识。</summary>
    internal string ItemId { get; init; } = string.Empty;
    internal string DisplayName { get; init; } = string.Empty;
    internal int Quantity { get; init; }
    internal string? MaterialId { get; init; }
    internal string? CarrierMaterialId { get; init; }
    internal EngineeringCarrierInfo? Carrier { get; init; }
    internal TrackedMaterial? Tracked { get; init; }
    internal string? SpeciesId { get; init; }
    internal string? Role { get; init; }
    /// <summary>来自真实物品实例或原版对象定义的可信评价类别键；无法确认时为 null。</summary>
    internal string? SubjectCategory { get; init; }
    /// <summary>运行时只读解析失败的本地化原因；为 null 表示基础解析有效。</summary>
    internal string? UnavailableReason { get; init; }
    /// <summary>是否与基因工程材料/载体相关；完全无关的普通物品即使打开“显示不可用项”也不进入列表。</summary>
    internal bool Relevant { get; init; } = true;
    /// <summary>Host 权威只读提取来源资格结果；为空时仅兼容手工构造条目走既有纯规则回退。</summary>
    internal HostMaterialEligibility? ExtractionEligibility { get; init; }
    /// <summary>Host 权威只读编辑目标资格结果；为空时仅兼容手工构造条目走既有纯规则回退。</summary>
    internal HostMaterialEligibility? EditEligibility { get; init; }
    internal GeneticRecord? Record => Tracked?.Record;
    internal string? RoleFor(EngineeringPickerRole role)=>role switch
    {
        EngineeringPickerRole.ExtractionDonor when ExtractionEligibility?.Eligible==true=>
            ExtractionEligibility.OperationRole,
        EngineeringPickerRole.EditTarget when EditEligibility?.Eligible==true=>
            EditEligibility.OperationRole,
        _=>Role
    };
    internal bool FromGeneBank => Source == EngineeringMaterialSource.GeneBank;
    internal string IdentityKey => Kind switch
    {
        EngineeringMaterialKind.Material => "material|" + (MaterialId ?? Key),
        EngineeringMaterialKind.LoadedCarrier => "carrier|" + (CarrierMaterialId ?? Carrier?.CarrierMaterialId ?? Key),
        EngineeringMaterialKind.BlankCarrier => "blank|" + ItemId,
        _ => "other|" + ItemId
    };
    internal string StructureAddress => Kind switch
    {
        EngineeringMaterialKind.Material => MaterialId ?? string.Empty,
        EngineeringMaterialKind.LoadedCarrier => CarrierMaterialId ?? Carrier?.CarrierMaterialId ?? string.Empty,
        _ => string.Empty
    };

    internal static string BuildKey(EngineeringMaterialSource source, HostEngineeringSlotRef slot,
        EngineeringMaterialKind kind, string? identity)
    {
        string sourceTag = source == EngineeringMaterialSource.Backpack ? "bp" : "gb";
        return string.Join("|", sourceTag, slot.Container, slot.Slot, ((int)kind).ToString(CultureInfo.InvariantCulture),
            identity ?? string.Empty);
    }
}

/// <summary>编辑承载物匹配上下文：目标物种/Schema、结构地址与目标当前等位基因（未知时为 null）。</summary>
internal sealed record EngineeringCarrierMatchContext(
    string TargetSpeciesId,
    SchemaReference TargetSchema,
    string LocusId,
    int CopyPosition,
    string? BeforeAllele,
    int TargetPloidy);

/// <summary>条目在指定用途下的可用性判定结果。</summary>
internal sealed record EngineeringEligibility(bool Available, bool Unverified, string? Reason, string? MappedAfterAllele = null)
{
    internal static EngineeringEligibility Ok(string? mappedAfter = null) => new(true, false, null, mappedAfter);
    internal static EngineeringEligibility Pending(string reason) => new(true, true, reason, null);
    internal static EngineeringEligibility Denied(string reason) => new(false, false, reason, null);
}

/// <summary>统一材料选择组件行模型（只读展示，不含游戏实体引用）。</summary>
internal sealed class EngineeringPickerRow
{
    internal EngineeringPickerRow(EngineeringMaterialEntry entry, EngineeringEligibility eligibility,
        string displayLine, string summaryLabel, string sourceBadge, string statusLabel, bool selected,
        string selectLabel)
    {
        Entry = entry;
        Eligibility = eligibility;
        EntryKey = entry.Key;
        DisplayLine = displayLine;
        SummaryLabel = summaryLabel;
        SourceBadge = sourceBadge;
        StatusLabel = statusLabel;
        IsSelected = selected;
        SelectLabel = selectLabel;
    }

    internal EngineeringMaterialEntry Entry { get; }
    internal EngineeringEligibility Eligibility { get; }
    internal string EntryKey { get; }
    public string DisplayLine { get; }
    public string SummaryLabel { get; }
    public string SourceBadge { get; }
    public string StatusLabel { get; }
    public string SelectLabel { get; }
    public bool HasStatusLabel => !string.IsNullOrWhiteSpace(StatusLabel);
    public string DisplayPrefix => IsSelected ? "▶ " : "  ";
    public bool IsSelected { get; }
    public float Opacity => Eligibility.Available ? (IsSelected ? 1f : 0.9f) : 0.65f;
    public bool IsMaterial => Entry.Kind == EngineeringMaterialKind.Material;
    public bool IsBlankCarrier => Entry.Kind == EngineeringMaterialKind.BlankCarrier;
    public bool IsLoadedCarrier => Entry.Kind == EngineeringMaterialKind.LoadedCarrier;
    public bool Available => Eligibility.Available;
    public bool CanSelect => Eligibility.Available;
    public bool Unverified => Eligibility.Unverified;
}

/// <summary>
/// 统一材料选择规则：按用途筛选合法项并给出明确本地化原因；不调用 Host 事务、不移动/消耗材料。
/// </summary>
internal static class EngineeringMaterialRules
{
    private const string AdapterId = "stardew";

    internal static string SourceBadge(EngineeringMaterialEntry entry, GeneticsBrowserText text) =>
        text.Text(entry.Source == EngineeringMaterialSource.Backpack
            ? "engineering.picker.source.backpack"
            : "engineering.picker.source.gene-bank");

    internal static bool HasMatchingBinding(GeneticsCatalog? catalog, EngineeringMaterialEntry entry)
    {
        if (catalog == null || string.IsNullOrWhiteSpace(entry.ItemId) || string.IsNullOrWhiteSpace(entry.Role) ||
            string.IsNullOrWhiteSpace(entry.SpeciesId)) return false;
        return catalog.Bindings.Any(binding => binding != null &&
            string.Equals(binding.AdapterId, AdapterId, StringComparison.Ordinal) &&
            string.Equals(binding.ObjectId, entry.ItemId, StringComparison.Ordinal) &&
            string.Equals(binding.Role, entry.Role, StringComparison.Ordinal) &&
            binding.CarrierDefinitionId == null &&
            string.Equals(binding.SpeciesId, entry.SpeciesId, StringComparison.Ordinal));
    }

    /// <summary>按用途评估条目可用性；已知不可用项附带原因，未知载荷的背包载体标记为待 Host 预览验证。</summary>
    internal static EngineeringEligibility Evaluate(EngineeringMaterialEntry entry, EngineeringPickerRole role,
        GeneticsCatalog? catalog, GeneticsBrowserText text, EngineeringCarrierMatchContext? carrierContext = null)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(text);
        if (!string.IsNullOrWhiteSpace(entry.UnavailableReason))
            return EngineeringEligibility.Denied(entry.UnavailableReason!);
        if (catalog == null)
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.catalog-unavailable"));
        if (entry.Quantity < 1)
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.quantity-insufficient"));
        switch (role)
        {
            case EngineeringPickerRole.ExtractionDonor when entry.ExtractionEligibility != null:
                return FromHostEligibility(entry, entry.ExtractionEligibility, text);
            case EngineeringPickerRole.EditTarget when entry.EditEligibility != null:
                return FromHostEligibility(entry, entry.EditEligibility, text);
            case EngineeringPickerRole.ExtractionDonor:
                return EvaluateDonor(entry, catalog, text);
            case EngineeringPickerRole.BlankCarrier:
                return EvaluateBlank(entry, catalog, text);
            case EngineeringPickerRole.EditTarget:
                return EvaluateTarget(entry, catalog, text);
            default:
                return EvaluateCarrier(entry, catalog, text, carrierContext);
        }
    }

    private static EngineeringEligibility FromHostEligibility(EngineeringMaterialEntry entry,
        HostMaterialEligibility eligibility, GeneticsBrowserText text)
    {
        if (eligibility.Eligible)
            return EngineeringEligibility.Ok(eligibility.OperationRole ?? entry.Role);
        return EngineeringEligibility.Denied(text.Text(
            MaterialEligibilityRules.EngineeringReasonKey(eligibility.ReasonCode)));
    }

    private static EngineeringEligibility EvaluateDonor(EngineeringMaterialEntry entry, GeneticsCatalog catalog,
        GeneticsBrowserText text)
    {
        if (entry.Kind != EngineeringMaterialKind.Material)
            return EngineeringEligibility.Denied(text.Text(entry.Kind switch
            {
                EngineeringMaterialKind.BlankCarrier => "engineering.picker.reason.blank-not-material",
                EngineeringMaterialKind.LoadedCarrier => "engineering.picker.reason.carrier-not-material",
                _ => "engineering.picker.reason.not-genetic"
            }));
        if (entry.Tracked?.Record?.Material == null || entry.Record == null ||
            entry.Tracked.State is not ("core.active" or "core.stored"))
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.invalid-material"));
        if (string.Equals(entry.Role, MaterialRoles.Plant, StringComparison.Ordinal))
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.plant-not-allowed"));
        var capability = catalog.InheritanceCapabilities?.FirstOrDefault(item => item != null &&
            string.Equals(item.SpeciesId, entry.SpeciesId, StringComparison.Ordinal));
        if (capability == null)
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.no-extraction-capability"));
        if (string.IsNullOrWhiteSpace(entry.Role) ||
            !capability.ExtractionSourceRoles.Contains(entry.Role, StringComparer.Ordinal))
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.role-not-extractable"));
        if (!HasMatchingBinding(catalog, entry))
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.mapping-mismatch"));
        return EngineeringEligibility.Ok();
    }

    private static EngineeringEligibility EvaluateBlank(EngineeringMaterialEntry entry, GeneticsCatalog catalog,
        GeneticsBrowserText text)
    {
        if (entry.Kind != EngineeringMaterialKind.BlankCarrier)
            return EngineeringEligibility.Denied(text.Text(entry.Kind switch
            {
                EngineeringMaterialKind.Material => "engineering.picker.reason.material-not-blank",
                EngineeringMaterialKind.LoadedCarrier => "engineering.picker.reason.carrier-not-blank",
                _ => "engineering.picker.reason.not-blank"
            }));
        if (entry.FromGeneBank)
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.blank-gene-bank-unsupported"));
        bool registered = catalog.InheritanceCarriers?.Any(definition => definition != null &&
            string.Equals(definition.BlankResourceId, entry.ItemId, StringComparison.Ordinal)) == true;
        return registered
            ? EngineeringEligibility.Ok()
            : EngineeringEligibility.Denied(text.Text("engineering.picker.reason.blank-unknown-resource"));
    }

    private static EngineeringEligibility EvaluateTarget(EngineeringMaterialEntry entry, GeneticsCatalog catalog,
        GeneticsBrowserText text)
    {
        if (entry.Kind != EngineeringMaterialKind.Material)
            return EngineeringEligibility.Denied(text.Text(entry.Kind switch
            {
                EngineeringMaterialKind.BlankCarrier => "engineering.picker.reason.blank-not-material",
                EngineeringMaterialKind.LoadedCarrier => "engineering.picker.reason.carrier-not-material",
                _ => "engineering.picker.reason.not-genetic"
            }));
        if (entry.Record?.Material == null || entry.Tracked == null ||
            entry.Tracked.State is not ("core.active" or "core.stored"))
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.invalid-material"));
        if (entry.Record.Material.Kind != GeneticMaterialKind.Individual)
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.not-individual"));
        if (string.Equals(entry.Role, MaterialRoles.Plant, StringComparison.Ordinal))
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.plant-not-allowed"));
        if (string.Equals(entry.Role, MaterialRoles.Harvest, StringComparison.Ordinal))
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.harvest-not-editable"));
        var capability = catalog.InheritanceCapabilities?.FirstOrDefault(item => item != null &&
            string.Equals(item.SpeciesId, entry.SpeciesId, StringComparison.Ordinal));
        if (capability == null)
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.no-edit-capability"));
        if (string.IsNullOrWhiteSpace(entry.Role) ||
            !capability.EditableRoles.Contains(entry.Role, StringComparer.Ordinal))
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.role-not-editable"));
        if (!HasMatchingBinding(catalog, entry))
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.mapping-mismatch"));
        return EngineeringEligibility.Ok();
    }

    /// <summary>
    /// B6.5 将 Host 背包载体只读投影映射为 Base 可见载体信息；按声明可见性再次防御性遮蔽隐藏字段，
    /// 未知可见性按最严格档位处理；不读取绑定内部存储或猜测载荷。
    /// </summary>
    internal static EngineeringCarrierInfo CarrierInfoFromHost(HostEngineeringCarrierEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var visibility = Enum.IsDefined(typeof(HostEngineeringInfoVisibility), entry.Visibility)
            ? entry.Visibility
            : HostEngineeringInfoVisibility.SpeciesOnly;
        bool full = visibility == HostEngineeringInfoVisibility.Full;
        bool structure = full || visibility == HostEngineeringInfoVisibility.NoChromosomeStructure;
        bool allele = structure || visibility == HostEngineeringInfoVisibility.NoAlleleDetails;
        bool definition = allele;
        string? locusId = structure ? entry.LocusId : null;
        string? alleleId = structure ? entry.AlleleId : null;
        bool payloadKnown = !string.IsNullOrWhiteSpace(locusId) && !string.IsNullOrWhiteSpace(alleleId);
        bool restricted = visibility is HostEngineeringInfoVisibility.NoAlleleDetails or
            HostEngineeringInfoVisibility.SpeciesOnly;
        return new EngineeringCarrierInfo(
            entry.CarrierMaterialId ?? string.Empty,
            payloadKnown,
            entry.SpeciesId,
            definition ? entry.DefinitionId : null,
            allele ? entry.ResourceId : null,
            locusId,
            full ? entry.SourceCopyPosition : null,
            alleleId,
            allele ? entry.SourceMaterialId : null,
            allele ? entry.TraceId : null,
            allele ? entry.ExtractedAtClockId : null,
            allele ? entry.ExtractedAtTick : null,
            false,
            restricted);
    }

    private static EngineeringEligibility EvaluateCarrier(EngineeringMaterialEntry entry, GeneticsCatalog catalog,
        GeneticsBrowserText text, EngineeringCarrierMatchContext? context)
    {
        if (entry.Kind != EngineeringMaterialKind.LoadedCarrier)
            return EngineeringEligibility.Denied(text.Text(entry.Kind switch
            {
                EngineeringMaterialKind.Material => "engineering.picker.reason.material-not-carrier",
                EngineeringMaterialKind.BlankCarrier => "engineering.picker.reason.blank-not-carrier",
                _ => "engineering.picker.reason.not-carrier"
            }));
        if (context == null)
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.select-address-first"));
        if (!entry.FromGeneBank && entry.Carrier == null)
        {
            // 投影不可用或旧 Host 未提供合法载荷时保留未知候选，仅手动选择并由 Host 权威预览校验。
            return EngineeringEligibility.Pending(text.Text("engineering.picker.carrier-unverified"));
        }
        if (string.IsNullOrWhiteSpace(entry.CarrierMaterialId) && entry.Carrier == null)
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.carrier-payload-unknown"));
        var info = entry.Carrier;
        if (info == null)
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.carrier-payload-unknown"));
        if (!info.PayloadKnown)
            return EngineeringEligibility.Denied(text.Text(info.RestrictedByVisibility
                ? "engineering.picker.reason.carrier-details-restricted"
                : "engineering.picker.reason.carrier-payload-unknown"));
        if (string.IsNullOrWhiteSpace(info.SourceSpeciesId) || string.IsNullOrWhiteSpace(info.LocusId) ||
            string.IsNullOrWhiteSpace(info.AlleleId))
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.carrier-payload-unknown"));
        var sourceSpecies = catalog.Species?.FirstOrDefault(item => item != null &&
            string.Equals(item.Id, info.SourceSpeciesId, StringComparison.Ordinal));
        var targetSpecies = catalog.Species?.FirstOrDefault(item => item != null &&
            string.Equals(item.Id, context.TargetSpeciesId, StringComparison.Ordinal));
        var targetSchema = catalog.Schemas?.FirstOrDefault(item => item != null &&
            item.Identity == context.TargetSchema);
        if (sourceSpecies == null || targetSpecies == null || targetSchema == null)
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.carrier-mismatch"));
        var targetLocus = targetSchema.Loci?.FirstOrDefault(item => item != null &&
            string.Equals(item.Id, context.LocusId, StringComparison.Ordinal));
        if (targetLocus == null)
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.carrier-different-locus"));
        string after;
        if (string.Equals(info.SourceSpeciesId, context.TargetSpeciesId, StringComparison.Ordinal))
        {
            if (sourceSpecies.Schema != context.TargetSchema ||
                !string.Equals(info.LocusId, context.LocusId, StringComparison.Ordinal))
                return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.carrier-different-locus"));
            after = info.AlleleId;
            if (!targetLocus.Alleles.Any(allele => string.Equals(allele.Id, after, StringComparison.Ordinal)))
                return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.carrier-allele-unknown"));
        }
        else
        {
            var rule = catalog.InheritanceCompatibility?.FirstOrDefault(item => item != null &&
                string.Equals(item.DonorSpeciesId, info.SourceSpeciesId, StringComparison.Ordinal) &&
                string.Equals(item.DonorLocusId, info.LocusId, StringComparison.Ordinal) &&
                string.Equals(item.RecipientSpeciesId, context.TargetSpeciesId, StringComparison.Ordinal) &&
                string.Equals(item.RecipientLocusId, context.LocusId, StringComparison.Ordinal));
            if (rule == null)
                return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.carrier-cross-species-forbidden"));
            if (rule.AlleleMapping != null && rule.AlleleMapping.Count > 0)
            {
                if (!rule.AlleleMapping.TryGetValue(info.AlleleId, out var mapped) || string.IsNullOrWhiteSpace(mapped))
                    return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.carrier-cross-allele-forbidden"));
                after = mapped;
            }
            else after = info.AlleleId;
            if (!targetLocus.Alleles.Any(allele => string.Equals(allele.Id, after, StringComparison.Ordinal)))
                return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.carrier-cross-allele-forbidden"));
        }
        if (context.BeforeAllele != null && string.Equals(context.BeforeAllele, after, StringComparison.Ordinal))
            return EngineeringEligibility.Denied(text.Text("engineering.picker.reason.carrier-no-change"));
        return EngineeringEligibility.Ok(after);
    }

    /// <summary>计算可见载体对指定地址生效后的等位基因（用于草稿展示；未知/受限返回 null）。</summary>
    internal static string? MappedAfterAllele(EngineeringMaterialEntry? carrier, GeneticsCatalog? catalog,
        EngineeringCarrierMatchContext? context)
    {
        if (carrier == null || catalog == null || context == null) return null;
        var eligibility = EvaluateCarrier(carrier, catalog, new GeneticsBrowserText(), context);
        if (!eligibility.Available || eligibility.Unverified) return null;
        return eligibility.MappedAfterAllele;
    }

    internal static string BuildSummary(EngineeringMaterialEntry entry, GeneticsCatalog? catalog,
        GeneticsBrowserText text)
    {
        switch (entry.Kind)
        {
            case EngineeringMaterialKind.Material:
            {
                string species = string.IsNullOrWhiteSpace(entry.SpeciesId)
                    ? text.Text("species.unknown")
                    : text.DisplaySpeciesName(entry.SpeciesId);
                string role = text.RoleName(entry.Role);
                return string.IsNullOrWhiteSpace(role) ? species : string.Concat(species, " · ", role);
            }
            case EngineeringMaterialKind.BlankCarrier:
                return text.Text("engineering.picker.summary.blank");
            case EngineeringMaterialKind.LoadedCarrier:
            {
                if (entry.Carrier == null)
                    return string.Concat(text.Text("engineering.picker.summary.loaded-carrier"), " · ",
                        text.Text("engineering.picker.carrier-payload-unknown"));
                string species = string.IsNullOrWhiteSpace(entry.Carrier.SourceSpeciesId)
                    ? text.Text("species.unknown")
                    : text.DisplaySpeciesName(entry.Carrier.SourceSpeciesId);
                if (!entry.Carrier.PayloadKnown)
                    return string.Concat(species, " · ", text.Text(entry.Carrier.RestrictedByVisibility
                        ? "codex.state.restricted"
                        : "engineering.picker.carrier-payload-unknown"));
                string locus = text.LocusName(entry.Carrier.LocusId ?? string.Empty);
                string summary = text.Format("engineering.picker.summary.loaded-carrier-known", species, locus,
                    entry.Carrier.AlleleId ?? text.Text("codex.state.unknown"));
                if (entry.Carrier.SourceCopyPosition is int copy)
                    summary = string.Concat(summary, " · ", text.Format("engineering.structure.copy-label",
                        copy.ToString(CultureInfo.InvariantCulture)));
                return summary;
            }
            default:
                return text.Text("engineering.picker.summary.ordinary");
        }
    }

    internal static string BuildSearchText(EngineeringMaterialEntry entry, GeneticsCatalog? catalog,
        GeneticsBrowserText text)
    {
        var parts = new List<string>
        {
            entry.DisplayName,
            BuildSummary(entry, catalog, text),
            SourceBadge(entry, text),
            entry.Quantity.ToString(CultureInfo.InvariantCulture)
        };
        if (!string.IsNullOrWhiteSpace(entry.UnavailableReason)) parts.Add(entry.UnavailableReason!);
        if (entry.Kind == EngineeringMaterialKind.LoadedCarrier && entry.Carrier != null &&
            entry.Carrier.PayloadKnown)
        {
            if (!string.IsNullOrWhiteSpace(entry.Carrier.LocusId)) parts.Add(text.LocusName(entry.Carrier.LocusId!));
            if (!string.IsNullOrWhiteSpace(entry.Carrier.AlleleId)) parts.Add(entry.Carrier.AlleleId!);
        }
        return string.Join("\n", parts.Where(part => !string.IsNullOrWhiteSpace(part)));
    }
}

/// <summary>统一材料选择构建输入。</summary>
internal sealed record EngineeringMaterialPickerInput(
    IReadOnlyList<EngineeringMaterialEntry> Entries,
    EngineeringPickerRole Role,
    EngineeringSourceFilter SourceFilter,
    string? SearchText,
    bool ShowUnavailable,
    GeneticsCatalog? Catalog,
    GeneticsBrowserText Text,
    ResearchDifficulty Difficulty,
    EngineeringCarrierMatchContext? CarrierContext,
    string? SelectedKey);

/// <summary>统一材料选择纯逻辑：来源/搜索/角色筛选、默认隐藏不可用项、可切换查看原因、保留身份与来源。</summary>
internal static class EngineeringMaterialPickerLogic
{
    internal static IReadOnlyList<EngineeringPickerRow> BuildRows(EngineeringMaterialPickerInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var rows = new List<EngineeringPickerRow>();
        string search = input.SearchText?.Trim() ?? string.Empty;
        foreach (var entry in input.Entries ?? Array.Empty<EngineeringMaterialEntry>())
        {
            if (entry == null || !entry.Relevant) continue;
            if (input.SourceFilter == EngineeringSourceFilter.Backpack &&
                entry.Source != EngineeringMaterialSource.Backpack) continue;
            if (input.SourceFilter == EngineeringSourceFilter.GeneBank &&
                entry.Source != EngineeringMaterialSource.GeneBank) continue;
            var eligibility = EngineeringMaterialRules.Evaluate(entry, input.Role, input.Catalog, input.Text,
                input.CarrierContext);
            if (!eligibility.Available && !input.ShowUnavailable) continue;
            string summary = EngineeringMaterialRules.BuildSummary(entry, input.Catalog, input.Text);
            string badge = EngineeringMaterialRules.SourceBadge(entry, input.Text);
            string status = eligibility.Available
                ? eligibility.Unverified ? eligibility.Reason ?? string.Empty : string.Empty
                : eligibility.Reason ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(search))
            {
                string haystack = string.Concat(EngineeringMaterialRules.BuildSearchText(entry, input.Catalog, input.Text),
                    "\n", status);
                if (!haystack.Contains(search, StringComparison.OrdinalIgnoreCase)) continue;
            }
            bool selected = !string.IsNullOrWhiteSpace(input.SelectedKey) &&
                string.Equals(input.SelectedKey, entry.Key, StringComparison.Ordinal);
            string display = string.Concat(entry.DisplayName,
                " x", entry.Quantity.ToString(CultureInfo.InvariantCulture));
            rows.Add(new EngineeringPickerRow(entry, eligibility, display, summary, badge, status, selected,
                input.Text.Text("engineering.action.select-item")));
        }
        return rows.AsReadOnly();
    }
}
