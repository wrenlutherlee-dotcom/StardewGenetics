using System.Globalization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>B6.4 遗传结构公共组件的子视图。</summary>
internal enum EngineeringStructureViewMode
{
    Chromosomes = 0,
    Loci = 1,
    Traits = 2
}

/// <summary>B6.4 位点视图筛选；纯合/杂合仅在多副本且等位基因可见时适用。</summary>
internal enum EngineeringLocusFilterMode
{
    All = 0,
    Homozygous = 1,
    Heterozygous = 2
}

/// <summary>结构地址：位点标识 + 副本位置。</summary>
internal readonly record struct EngineeringAddressKey(string LocusId, int CopyPosition);

/// <summary>染色体视图行：某染色体的一条同源副本及其可见位点/等位基因摘要。</summary>
internal sealed class EngineeringChromosomeRow
{
    internal EngineeringChromosomeRow(int chromosomeNumber, int homologIndex, int homologCount,
        string chromosomeLabel, string homologLabel, string lociSummary, string specialLabel, string note,
        bool highlighted, string selectLabel)
    {
        ChromosomeNumber = chromosomeNumber;
        HomologIndex = homologIndex;
        HomologCount = homologCount;
        ChromosomeLabel = chromosomeLabel;
        HomologLabel = homologLabel;
        LociSummary = lociSummary;
        SpecialLabel = specialLabel;
        Note = note;
        Highlighted = highlighted;
        SelectLabel = selectLabel;
    }

    internal int ChromosomeNumber { get; }
    internal int HomologIndex { get; }
    internal int HomologCount { get; }
    public string ChromosomeLabel { get; }
    public string HomologLabel { get; }
    public string LociSummary { get; }
    public string SpecialLabel { get; }
    public string Note { get; }
    public bool HasSpecialLabel => !string.IsNullOrWhiteSpace(SpecialLabel);
    public bool HasNote => !string.IsNullOrWhiteSpace(Note);
    public bool Highlighted { get; }
    public string SelectLabel { get; }
    public string DisplayPrefix => Highlighted ? "▶ " : "  ";
    public string DisplayLine => string.Concat(ChromosomeLabel, " · ", HomologLabel, ": ", LociSummary);
    public string TitleText => string.Concat(DisplayPrefix, DisplayLine);
    public float Opacity => Highlighted ? 1f : 0.86f;
}

/// <summary>位点视图行：可见名称、结构地址、参考等位基因、实际状态及关联查询入口。</summary>
internal sealed class EngineeringLocusRow
{
    internal EngineeringLocusRow(string locusId, int chromosome, int position, string name, string addressLabel,
        string referenceLabel, string stateLabel, string associatedTraitsLabel, bool canLocateChromosome,
        string locateChromosomeLabel, bool canLocateTraits, string locateTraitsLabel, bool highlighted,
        bool homozygous, bool heterozygous, bool hasActualState, string highlightLabel)
    {
        LocusId = locusId;
        Chromosome = chromosome;
        Position = position;
        Name = name;
        AddressLabel = addressLabel;
        ReferenceLabel = referenceLabel;
        StateLabel = stateLabel;
        AssociatedTraitsLabel = associatedTraitsLabel;
        CanLocateChromosome = canLocateChromosome;
        LocateChromosomeLabel = locateChromosomeLabel;
        CanLocateTraits = canLocateTraits;
        LocateTraitsLabel = locateTraitsLabel;
        Highlighted = highlighted;
        IsHomozygous = homozygous;
        IsHeterozygous = heterozygous;
        HasActualState = hasActualState;
        HighlightLabel = highlightLabel;
    }

    internal string LocusId { get; }
    internal int Chromosome { get; }
    internal int Position { get; }
    internal bool IsHomozygous { get; }
    internal bool IsHeterozygous { get; }
    internal bool HasActualState { get; }
    public string Name { get; }
    public string AddressLabel { get; }
    public string ReferenceLabel { get; }
    public string StateLabel { get; }
    public string AssociatedTraitsLabel { get; }
    public bool CanLocateChromosome { get; }
    public string LocateChromosomeLabel { get; }
    public bool CanLocateTraits { get; }
    public string LocateTraitsLabel { get; }
    public bool Highlighted { get; }
    public string HighlightLabel { get; }
    public string DisplayPrefix => Highlighted ? "▶ " : "  ";
    public string TitleText => string.Concat(DisplayPrefix, Name);
    public float Opacity => Highlighted ? 1f : 0.88f;
}

/// <summary>位点视图精确地址行：相同等位基因按位点与副本地址区分。</summary>
internal sealed class EngineeringAddressRow
{
    internal EngineeringAddressRow(string locusId, int copyPosition, string locusName, string addressLabel,
        string alleleLabel, string stateLabel, string actionLabel, bool canSelect, bool highlighted, bool usedInPlan,
        string unavailableReason)
    {
        LocusId = locusId;
        CopyPosition = copyPosition;
        LocusName = locusName;
        AddressLabel = addressLabel;
        AlleleLabel = alleleLabel;
        StateLabel = stateLabel;
        ActionLabel = actionLabel;
        CanSelect = canSelect;
        Highlighted = highlighted;
        UsedInPlan = usedInPlan;
        UnavailableReason = unavailableReason;
    }

    internal string LocusId { get; }
    internal int CopyPosition { get; }
    internal string LocusName { get; }
    public string AddressLabel { get; }
    public string AlleleLabel { get; }
    public string StateLabel { get; }
    public string ActionLabel { get; }
    public bool CanSelect { get; }
    public bool Highlighted { get; }
    public bool UsedInPlan { get; }
    public string UnavailableReason { get; }
    public bool HasUnavailableReason => !string.IsNullOrWhiteSpace(UnavailableReason);
    public string DisplayPrefix => Highlighted ? "▶ " : "  ";
    public string DisplayLine => string.Concat(AddressLabel, " · ", AlleleLabel, " · ", StateLabel);
    public string TitleText => string.Concat(DisplayPrefix, DisplayLine);
    public string AlleleAndStateLine => string.Concat(AlleleLabel, " · ", StateLabel);
    public float Opacity => CanSelect ? (Highlighted || UsedInPlan ? 1f : 0.9f) : 0.65f;
}

/// <summary>性状视图行：可见名称、描述、数值/离散表现值及关联位点联动信息。</summary>
internal sealed class EngineeringTraitRow
{
    internal EngineeringTraitRow(string effectId, string name, string categoryLabel, string description,
        string typeLabel, string valueLabel, string relatedLociLabel, string polygenicLabel, bool canLocateLoci,
        string locateLabel, bool highlighted, bool changed, string changedLabel,
        IReadOnlyList<string> relatedLocusIds)
    {
        EffectId = effectId;
        Name = name;
        CategoryLabel = categoryLabel;
        Description = description;
        TypeLabel = typeLabel;
        ValueLabel = valueLabel;
        RelatedLociLabel = relatedLociLabel;
        PolygenicLabel = polygenicLabel;
        CanLocateLoci = canLocateLoci;
        LocateLabel = locateLabel;
        Highlighted = highlighted;
        Changed = changed;
        ChangedLabel = changedLabel;
        RelatedLocusIds = relatedLocusIds;
    }

    internal string EffectId { get; }
    internal IReadOnlyList<string> RelatedLocusIds { get; }
    public string Name { get; }
    public string CategoryLabel { get; }
    public string Description { get; }
    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
    public string TypeLabel { get; }
    public string ValueLabel { get; }
    public string RelatedLociLabel { get; }
    public string PolygenicLabel { get; }
    public bool HasPolygenicLabel => !string.IsNullOrWhiteSpace(PolygenicLabel);
    public bool CanLocateLoci { get; }
    public string LocateLabel { get; }
    public bool Highlighted { get; }
    public bool Changed { get; }
    public string ChangedLabel { get; }
    public bool HasChangedLabel => !string.IsNullOrWhiteSpace(ChangedLabel);
    public string DisplayPrefix => Highlighted ? "▶ " : "  ";
    public string TitleText => string.Concat(DisplayPrefix, Name, " · ", CategoryLabel);
    public string TypeAndValueLine => string.Concat(TypeLabel, " · ", ValueLabel);
    public float Opacity => Highlighted ? 1f : 0.9f;
}

/// <summary>遗传结构公共组件只读快照：由当前难度可见性、实际材料和目录推导，不保存隐藏字段。</summary>
internal sealed class EngineeringStructureView
{
    internal EngineeringStructureView(EngineeringStructureViewMode mode, bool hasMaterial, string materialName,
        string speciesName, string roleText, string sourceText, string quantityText, string ploidyText,
        bool ploidyVisible, string notice, IReadOnlyList<EngineeringChromosomeRow> chromosomes,
        string chromosomeNotice, IReadOnlyList<EngineeringLocusRow> loci, IReadOnlyList<EngineeringAddressRow> addresses,
        string locusNotice, IReadOnlyList<EngineeringTraitRow> traits, string traitNotice,
        bool showLocusFilter, string structureSummary)
    {
        Mode = mode;
        HasMaterial = hasMaterial;
        MaterialName = materialName;
        SpeciesName = speciesName;
        RoleText = roleText;
        SourceText = sourceText;
        QuantityText = quantityText;
        PloidyText = ploidyText;
        PloidyVisible = ploidyVisible;
        Notice = notice;
        Chromosomes = chromosomes;
        ChromosomeNotice = chromosomeNotice;
        Loci = loci;
        Addresses = addresses;
        LocusNotice = locusNotice;
        Traits = traits;
        TraitNotice = traitNotice;
        ShowLocusFilter = showLocusFilter;
        StructureSummary = structureSummary;
    }

    internal EngineeringStructureViewMode Mode { get; }
    public bool HasMaterial { get; }
    public bool ShowChromosomeView => Mode == EngineeringStructureViewMode.Chromosomes;
    public bool ShowLocusView => Mode == EngineeringStructureViewMode.Loci;
    public bool ShowTraitView => Mode == EngineeringStructureViewMode.Traits;
    public string MaterialName { get; }
    public string SpeciesName { get; }
    public string RoleText { get; }
    public string SourceText { get; }
    public string QuantityText { get; }
    public string MaterialLine => string.Join(" · ", new[] { MaterialName, SpeciesName, RoleText, SourceText, QuantityText }
        .Where(value => !string.IsNullOrWhiteSpace(value)));
    public bool HasRoleText => !string.IsNullOrWhiteSpace(RoleText);
    public bool HasSourceText => !string.IsNullOrWhiteSpace(SourceText);
    public bool HasQuantityText => !string.IsNullOrWhiteSpace(QuantityText);
    public string PloidyText { get; }
    public bool PloidyVisible { get; }
    public string Notice { get; }
    public bool HasNotice => !string.IsNullOrWhiteSpace(Notice);
    public IReadOnlyList<EngineeringChromosomeRow> Chromosomes { get; }
    public bool HasChromosomes => Chromosomes.Count > 0;
    public string ChromosomeNotice { get; }
    public bool HasChromosomeNotice => !string.IsNullOrWhiteSpace(ChromosomeNotice);
    public IReadOnlyList<EngineeringLocusRow> Loci { get; }
    public bool HasLoci => Loci.Count > 0;
    public IReadOnlyList<EngineeringAddressRow> Addresses { get; }
    public bool HasAddresses => Addresses.Count > 0;
    public string LocusNotice { get; }
    public bool HasLocusNotice => !string.IsNullOrWhiteSpace(LocusNotice);
    public IReadOnlyList<EngineeringTraitRow> Traits { get; }
    public bool HasTraits => Traits.Count > 0;
    public string TraitNotice { get; }
    public bool HasTraitNotice => !string.IsNullOrWhiteSpace(TraitNotice);
    public bool ShowLocusFilter { get; }
    public string StructureSummary { get; }
    public bool HasStructureSummary => !string.IsNullOrWhiteSpace(StructureSummary);
}

/// <summary>结构组件构建上下文；仅携带当前可见性所需输入，不含持久化状态。</summary>
internal sealed record EngineeringStructureContext(
    GeneticRecord? Record,
    string MaterialName,
    string? SourceText,
    string? RoleText,
    int Quantity,
    GeneticsCatalog? Catalog,
    IGeneticsQuery? Query,
    ResearchDifficulty Difficulty,
    GeneticsBrowserText Text,
    EngineeringStructureViewMode Mode = EngineeringStructureViewMode.Loci,
    string? SearchText = null,
    EngineeringLocusFilterMode LocusFilter = EngineeringLocusFilterMode.All,
    bool SelectionEnabled = false,
    string? AddressActionLabel = null,
    IReadOnlySet<EngineeringAddressKey>? PlannedAddresses = null,
    IReadOnlySet<string>? HighlightedLocusIds = null,
    int? HighlightedChromosome = null,
    int? HighlightedHomolog = null,
    IReadOnlySet<string>? HighlightedEffectIds = null,
    string? EmptyLabel = null);

/// <summary>
/// B6.4 遗传结构公共组件纯构建器：按 GeneticsVisibility 与四档难度生成染色体/位点/性状视图；
/// 隐藏字段不进入行、搜索文本或提示，未知/受限明确标记；不计算遗传合法性或执行任何写操作。
/// </summary>
internal static class EngineeringStructureBuilder
{
    private static readonly string[] MultiplierEffects =
    {
        "growth_speed", "regrowth_speed", "market_value_multiplier", "nutrition_multiplier", "healing_multiplier"
    };

    /// <summary>按上下文构建当前模式的只读结构视图。</summary>
    internal static EngineeringStructureView Build(EngineeringStructureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var text = context.Text ?? new GeneticsBrowserText();
        var access = GeneticsVisibility.AccessFor(context.Difficulty);
        bool showStructure = access.HasFlag(GeneticInfoAccess.ChromosomeStructure);
        bool showReferenceAlleles = access.HasFlag(GeneticInfoAccess.SpeciesAlleleReference);
        bool showActualAlleles = access.HasFlag(GeneticInfoAccess.ActualAlleles);
        bool showDominance = access.HasFlag(GeneticInfoAccess.AlleleDominance);
        bool showPloidy = access.HasFlag(GeneticInfoAccess.MaterialPloidy);
        bool showTraitConditions = access.HasFlag(GeneticInfoAccess.TraitConditions);
        var record = context.Record;
        string emptyLabel = context.EmptyLabel ?? text.Text("engineering.structure.empty");
        string materialName = string.IsNullOrWhiteSpace(context.MaterialName) ? text.Text("engineering.structure.no-selection") : context.MaterialName;
        if (record?.Material == null)
        {
            return EmptyView(context.Mode, materialName, emptyLabel, text, showActualAlleles);
        }
        var material = record.Material;
        // Normal 允许实际等位基因但不允许染色体结构/相位：展示副本独立排序，真实记录保持不变。
        if (showActualAlleles && showPloidy && !showStructure)
        {
            var canonicalGenes = material.Genes.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .ToDictionary(pair => pair.Key, pair => (IReadOnlyList<string>)Array.AsReadOnly(
                    pair.Value.OrderBy(allele => allele, StringComparer.Ordinal).ToArray()), StringComparer.Ordinal);
            var canonicalCopies = canonicalGenes.ToDictionary(pair => pair.Key,
                pair => (IReadOnlyList<int>)Array.AsReadOnly(Enumerable.Range(0, pair.Value.Count).ToArray()),
                StringComparer.Ordinal);
            material = new GeneticMaterial(material.Identity, material.Kind, material.Ploidy,
                material.Chromosomes, canonicalGenes) { CopyIndices = canonicalCopies };
        }
        var species = context.Catalog?.Species.FirstOrDefault(item =>
            string.Equals(item.Id, material.Identity.SpeciesId, StringComparison.Ordinal));
        var schema = context.Catalog?.Schemas.FirstOrDefault(item => item.Identity == material.Identity.Schema);
        if (context.Catalog == null || species == null || schema == null || species.Schema != material.Identity.Schema)
        {
            var baseName = string.IsNullOrWhiteSpace(material.Identity.SpeciesId)
                ? text.Text("species.unknown")
                : text.DisplaySpeciesName(material.Identity.SpeciesId);
            return new EngineeringStructureView(context.Mode, false, materialName, baseName,
                context.RoleText ?? string.Empty, context.SourceText ?? string.Empty,
                context.Quantity > 0 ? text.Format("engineering.structure.quantity", context.Quantity.ToString(CultureInfo.InvariantCulture)) : string.Empty,
                showPloidy ? text.PloidyText(material.Ploidy) : text.Text("codex.state.restricted"),
                showPloidy, text.Text("engineering.structure.unavailable"), Array.Empty<EngineeringChromosomeRow>(),
                text.Text("engineering.structure.unavailable"), Array.Empty<EngineeringLocusRow>(),
                Array.Empty<EngineeringAddressRow>(), text.Text("engineering.structure.unavailable"),
                Array.Empty<EngineeringTraitRow>(), text.Text("engineering.structure.unavailable"), false, string.Empty);
        }
        string speciesName = text.DisplaySpeciesName(species.Id);
        string ploidyText = showPloidy ? text.PloidyText(material.Ploidy) : text.Text("codex.state.restricted");
        bool emptyMaterial = material.Ploidy <= 0 || material.Genes.Count == 0;
        string notice = emptyMaterial
            ? text.Text("engineering.structure.empty-material")
            : showActualAlleles ? string.Empty : text.Text("engineering.structure.loci.restricted");
        string summary = showPloidy
            ? text.Format("engineering.structure.summary", speciesName, ploidyText)
            : speciesName;
        var planned = context.PlannedAddresses ?? new HashSet<EngineeringAddressKey>();
        var highlightedLoci = context.HighlightedLocusIds ?? new HashSet<string>(StringComparer.Ordinal);
        var search = context.SearchText?.Trim() ?? string.Empty;

        var chromosomes = new List<EngineeringChromosomeRow>();
        string chromosomeNotice = string.Empty;
        if (context.Mode == EngineeringStructureViewMode.Chromosomes)
        {
            if (!showStructure)
            {
                chromosomeNotice = text.Text("engineering.structure.chromosomes.restricted");
            }
            else if (schema.Chromosomes.Count == 0 || emptyMaterial)
            {
                chromosomeNotice = text.Text("engineering.structure.no-chromosomes");
            }
            else
            {
                foreach (var chromosome in schema.Chromosomes.OrderBy(item => item.Number))
                {
                    int copies = material.Chromosomes.TryGetValue(chromosome.Number, out int explicitCopies)
                        ? explicitCopies
                        : material.Ploidy;
                    if (copies <= 0)
                    {
                        string special = text.Text("engineering.structure.chromosome-absent");
                        string rowText = string.Concat(
                            text.Format("engineering.structure.chromosome-label", chromosome.Number), " · ", special);
                        if (Matches(search, rowText, special))
                        {
                            chromosomes.Add(new EngineeringChromosomeRow(chromosome.Number, 0, 0,
                                text.Format("engineering.structure.chromosome-label", chromosome.Number), special,
                                text.Text("engineering.structure.no-copies"), text.Text("engineering.structure.special-structure"),
                                special, context.HighlightedChromosome == chromosome.Number,
                                text.Text("engineering.action.highlight")));
                        }
                        continue;
                    }
                    for (int homolog = 0; homolog < copies; homolog++)
                    {
                        var parts = new List<string>();
                        foreach (var locus in schema.Loci.Where(item => item.Chromosome == chromosome.Number)
                            .OrderBy(item => item.Position).ThenBy(item => item.Id, StringComparer.Ordinal))
                        {
                            string locusName = text.LocusName(locus.Id);
                            if (!material.Genes.TryGetValue(locus.Id, out var alleles) || alleles.Count == 0)
                            {
                                parts.Add(string.Concat(locusName, "@", locus.Position.ToString(CultureInfo.InvariantCulture),
                                    text.Text("tooltip.pair-separator"), text.Text("engineering.structure.absent")));
                                continue;
                            }
                            if (!CopyPositions.TryGet(material, locus.Id, chromosome.Number, out var positions) ||
                                positions.Count != alleles.Count)
                            {
                                parts.Add(string.Concat(locusName, "@", locus.Position.ToString(CultureInfo.InvariantCulture),
                                    text.Text("tooltip.pair-separator"), text.Text("codex.state.unknown")));
                                continue;
                            }
                            int index = -1;
                            for (int i = 0; i < positions.Count; i++)
                                if (positions[i] == homolog) { index = i; break; }
                            string allele = showActualAlleles && index >= 0 && index < alleles.Count &&
                                !string.IsNullOrWhiteSpace(alleles[index])
                                ? alleles[index]
                                : text.Text(showActualAlleles ? "codex.state.unknown" : "codex.state.restricted");
                            parts.Add(string.Concat(locusName, "@", locus.Position.ToString(CultureInfo.InvariantCulture),
                                text.Text("tooltip.pair-separator"), allele));
                        }
                        string lociSummary = parts.Count == 0
                            ? text.Text("engineering.structure.no-loci")
                            : string.Join(text.Text("tooltip.separator"), parts);
                        string chromosomeLabel = text.Format("engineering.structure.chromosome-label", chromosome.Number);
                        string homologLabel = text.Format("engineering.structure.homolog-label",
                            (homolog + 1).ToString(CultureInfo.InvariantCulture), copies.ToString(CultureInfo.InvariantCulture));
                        bool specialStructure = copies != material.Ploidy;
                        string specialLabel = specialStructure ? text.Text("engineering.structure.special-structure") : string.Empty;
                        string note = specialStructure
                            ? text.Format("engineering.structure.special-note", copies.ToString(CultureInfo.InvariantCulture),
                                material.Ploidy.ToString(CultureInfo.InvariantCulture))
                            : string.Empty;
                        if (!Matches(search, chromosomeLabel, homologLabel, lociSummary, specialLabel, note)) continue;
                        bool highlighted = context.HighlightedChromosome == chromosome.Number &&
                            (context.HighlightedHomolog == null || context.HighlightedHomolog == homolog);
                        chromosomes.Add(new EngineeringChromosomeRow(chromosome.Number, homolog, copies,
                            chromosomeLabel, homologLabel, lociSummary, specialLabel, note, highlighted,
                            text.Text("engineering.action.highlight")));
                    }
                }
                if (chromosomes.Count == 0 && !string.IsNullOrWhiteSpace(search))
                    chromosomeNotice = text.Text("engineering.structure.search-empty");
            }
        }

        var loci = new List<EngineeringLocusRow>();
        var addresses = new List<EngineeringAddressRow>();
        string locusNotice = string.Empty;
        bool showLocusFilter = false;
        if (context.Mode == EngineeringStructureViewMode.Loci)
        {
            if (!showActualAlleles)
            {
                locusNotice = text.Text("engineering.structure.loci.restricted");
            }
            else if (emptyMaterial)
            {
                locusNotice = text.Text("engineering.structure.empty-material");
            }
            else
            {
                showLocusFilter = showPloidy && material.Ploidy > 1;
                IEnumerable<LocusSpec> ordered = showStructure
                    ? schema.Loci.OrderBy(item => item.Chromosome).ThenBy(item => item.Position)
                        .ThenBy(item => item.Id, StringComparer.Ordinal)
                    : schema.Loci.OrderBy(item => text.LocusName(item.Id), StringComparer.OrdinalIgnoreCase)
                        .ThenBy(item => item.Id, StringComparer.Ordinal);
                string actionLabel = context.AddressActionLabel ?? text.Text("engineering.action.select-address");
                foreach (var locus in ordered)
                {
                    string name = text.LocusName(locus.Id);
                    string addressLabel = showStructure
                        ? text.Format("engineering.structure.locus-address",
                            string.Equals(name, locus.Id, StringComparison.Ordinal) ? name : string.Concat(name, " (", locus.Id, ")"),
                            locus.Chromosome.ToString(CultureInfo.InvariantCulture),
                            locus.Position.ToString(CultureInfo.InvariantCulture))
                        : string.Equals(name, locus.Id, StringComparison.Ordinal) ? name : string.Concat(name, " (", locus.Id, ")");
                    string referenceLabel = showReferenceAlleles
                        ? string.Join(text.Text("tooltip.separator"), locus.Alleles
                            .OrderBy(allele => allele.Id, StringComparer.Ordinal)
                            .Select(allele => showDominance
                                ? string.Format(CultureInfo.InvariantCulture, "{0} ({1})", allele.Id, allele.Dominance)
                                : allele.Id))
                        : text.Text("codex.state.restricted");
                    string referenceLine = text.Format("engineering.structure.reference-alleles", referenceLabel);
                    bool present = material.Genes.TryGetValue(locus.Id, out var copies) && copies != null && copies.Count > 0;
                    bool phaseKnown = present && CopyPositions.TryGet(material, locus.Id, locus.Chromosome, out var positions) &&
                        positions != null && positions.Count == copies!.Count;
                    bool homozygous = false, heterozygous = false;
                    string stateLabel;
                    var addressRows = new List<(int Position, string Allele, string State)>();
                    if (!present)
                    {
                        stateLabel = text.Text("codex.state.unknown");
                    }
                    else if (!phaseKnown)
                    {
                        stateLabel = text.Text("engineering.structure.state.phase-unknown");
                    }
                    else if (copies!.Count <= 1)
                    {
                        stateLabel = string.Join(text.Text("tooltip.separator"), copies);
                        foreach (var pair in CopyPositions.TryGet(material, locus.Id, locus.Chromosome, out var positionList)
                            ? positionList.Zip(copies, (position, allele) => (position, allele))
                            : Array.Empty<(int, string)>())
                        {
                            addressRows.Add((pair.position, pair.allele, text.Text("codex.state.not-applicable")));
                        }
                    }
                    else
                    {
                        bool allSame = copies.Distinct(StringComparer.Ordinal).Count() == 1;
                        homozygous = allSame;
                        heterozygous = !allSame;
                        stateLabel = string.Concat(
                            text.Text(allSame ? "engineering.structure.state.homozygous" : "engineering.structure.state.heterozygous"),
                            " (", string.Join(" / ", copies), ")");
                        if (CopyPositions.TryGet(material, locus.Id, locus.Chromosome, out var positionList) &&
                            positionList != null)
                        {
                            for (int i = 0; i < copies.Count && i < positionList.Count; i++)
                                addressRows.Add((positionList[i], copies[i], stateLabel));
                        }
                    }
                    if (context.LocusFilter == EngineeringLocusFilterMode.Homozygous && !homozygous) continue;
                    if (context.LocusFilter == EngineeringLocusFilterMode.Heterozygous && !heterozygous) continue;
                    var linkedEffects = showTraitConditions
                        ? RelatedTraitIds(context.Catalog!, schema, species.Id, locus.Id)
                        : Array.Empty<string>();
                    string associatedTraitsLabel = showTraitConditions
                        ? linkedEffects.Count == 0
                            ? text.Text("engineering.structure.no-related-traits")
                            : text.Format("engineering.structure.associated-traits",
                                string.Join(text.Text("tooltip.separator"), linkedEffects.Select(text.EffectName)))
                        : text.Text("codex.state.restricted");
                    string locateTraitsLabel = text.Text("engineering.locate.traits");
                    if (!Matches(search, name, addressLabel, referenceLine, stateLabel,
                        showTraitConditions ? associatedTraitsLabel : string.Empty)) continue;
                    bool locusHighlighted = highlightedLoci.Contains(locus.Id);
                    var row = new EngineeringLocusRow(locus.Id, locus.Chromosome, locus.Position, name, addressLabel,
                        referenceLine, stateLabel, associatedTraitsLabel,
                        showStructure, text.Text("engineering.locate.chromosome"),
                        showTraitConditions && linkedEffects.Count > 0, locateTraitsLabel, locusHighlighted,
                        homozygous, heterozygous, present, text.Text("engineering.action.highlight"));
                    loci.Add(row);
                    foreach (var address in addressRows)
                    {
                        string copyLabel = text.Format("engineering.structure.copy-label",
                            address.Position.ToString(CultureInfo.InvariantCulture));
                        string addressText = showStructure
                            ? string.Concat(addressLabel, " · ", copyLabel)
                            : string.Concat(name, " · ", copyLabel);
                        bool canSelect = context.SelectionEnabled && phaseKnown;
                        string unavailable = canSelect ? string.Empty : text.Text("engineering.structure.selection-restricted");
                        var key = new EngineeringAddressKey(locus.Id, address.Position);
                        addresses.Add(new EngineeringAddressRow(locus.Id, address.Position, name, addressText,
                            address.Allele, address.State, actionLabel, canSelect,
                            locusHighlighted || planned.Contains(key), planned.Contains(key), unavailable));
                    }
                }
                if (loci.Count == 0 && !string.IsNullOrWhiteSpace(search))
                    locusNotice = text.Text("engineering.structure.search-empty");
            }
        }

        var traits = new List<EngineeringTraitRow>();
        string traitNotice = string.Empty;
        if (context.Mode == EngineeringStructureViewMode.Traits)
        {
            if (context.Query == null)
            {
                traitNotice = text.Text("engineering.structure.traits.unavailable");
            }
            else if (material.Kind != GeneticMaterialKind.Individual)
            {
                traitNotice = text.Text("codex.state.not-applicable");
            }
            else
            {
                try
                {
                    var effects = context.Query.EvaluatePhenotype(record);
                    foreach (var effect in effects
                        .Where(item => !string.IsNullOrWhiteSpace(item.EffectId))
                        .OrderBy(item => text.EffectName(item.EffectId), StringComparer.OrdinalIgnoreCase)
                        .ThenBy(item => item.EffectId, StringComparer.Ordinal))
                    {
                        string name = text.EffectName(effect.EffectId);
                        string category = text.EffectCategoryName(effect.EffectId);
                        string description = text.EffectDescription(effect.EffectId);
                        string typeLabel = effect.DiscreteValues.Count > 0
                            ? text.Text("engineering.structure.trait.type.discrete")
                            : effect.NumericValue.HasValue
                                ? text.Text("engineering.structure.trait.type.numeric")
                                : text.Text("engineering.structure.trait.type.none");
                        string valueLabel = FormatPhenotypeValue(effect, context.Difficulty, text);
                        var related = showTraitConditions
                            ? RelatedLoci(context.Catalog!, schema, species.Id, effect.EffectId)
                            : Array.Empty<string>();
                        string relatedLabel = showTraitConditions
                            ? related.Count == 0
                                ? text.Text("engineering.structure.no-related-loci")
                                : text.Format("engineering.structure.related-loci",
                                    string.Join(text.Text("tooltip.separator"), related.Select(text.LocusName)))
                            : text.Text("codex.state.restricted");
                        string polygenic = showTraitConditions && related.Count > 1
                            ? text.Format("engineering.structure.polygenic", related.Count.ToString(CultureInfo.InvariantCulture))
                            : string.Empty;
                        if (!Matches(search, name, category, description, typeLabel, valueLabel,
                            showTraitConditions ? relatedLabel : string.Empty, showTraitConditions ? polygenic : string.Empty))
                            continue;
                        bool highlighted = context.HighlightedEffectIds?.Contains(effect.EffectId) == true;
                        traits.Add(new EngineeringTraitRow(effect.EffectId, name, category, description, typeLabel,
                            valueLabel, relatedLabel, polygenic,
                            showTraitConditions && related.Count > 0, text.Text("engineering.locate.loci"),
                            highlighted, false, string.Empty, related));
                    }
                    if (traits.Count == 0 && !string.IsNullOrWhiteSpace(search))
                        traitNotice = text.Text("engineering.structure.search-empty");
                }
                catch (Exception)
                {
                    traitNotice = text.Text("engineering.structure.traits.unavailable");
                }
            }
        }

        return new EngineeringStructureView(context.Mode, true, materialName, speciesName,
            context.RoleText ?? string.Empty, context.SourceText ?? string.Empty,
            context.Quantity > 0
                ? text.Format("engineering.structure.quantity", context.Quantity.ToString(CultureInfo.InvariantCulture))
                : string.Empty,
            ploidyText, showPloidy, notice, chromosomes.AsReadOnly(), chromosomeNotice,
            loci.AsReadOnly(), addresses.AsReadOnly(), locusNotice, traits.AsReadOnly(), traitNotice,
            showLocusFilter, summary);
    }

    private static EngineeringStructureView EmptyView(EngineeringStructureViewMode mode, string materialName,
        string message, GeneticsBrowserText text, bool showLocusFilter) =>
        new(mode, false, materialName, string.Empty, string.Empty, string.Empty, string.Empty,
            text.Text("codex.state.unknown"), false, message, Array.Empty<EngineeringChromosomeRow>(),
            message, Array.Empty<EngineeringLocusRow>(), Array.Empty<EngineeringAddressRow>(), message,
            Array.Empty<EngineeringTraitRow>(), message, false, string.Empty);

    /// <summary>
    /// B6.5 仅按 Host 权威表型预测投影构建展示行；Base 不再本地重建候选或重新计算表型，
    /// 仅做可见性格式化与本地化，不泄露隐藏信息。
    /// </summary>
    internal static IReadOnlyList<EngineeringTraitRow> BuildPredictedTraits(GeneticRecord? reference,
        HostEngineeringPhenotypePrediction? prediction, GeneticsCatalog? catalog, ResearchDifficulty difficulty,
        GeneticsBrowserText text, IReadOnlyList<HostCropSeason>? nativeSeasons = null,
        Func<string,CropNativeTiming?>? cropTimingResolver=null)
    {
        if (prediction == null || prediction.Status != HostEngineeringPhenotypePredictionStatus.Known ||
            prediction.Effects == null || catalog == null)
            return Array.Empty<EngineeringTraitRow>();
        var species = reference?.Material != null
            ? catalog.Species.FirstOrDefault(item =>
                string.Equals(item.Id, reference.Material.Identity.SpeciesId, StringComparison.Ordinal))
            : null;
        var schema = reference?.Material != null
            ? catalog.Schemas.FirstOrDefault(item => item.Identity == reference.Material.Identity.Schema)
            : null;
        if (reference?.Material != null && (species == null || schema == null ||
            species.Schema != reference.Material.Identity.Schema ||
            reference.Material.Kind != GeneticMaterialKind.Individual))
            return Array.Empty<EngineeringTraitRow>();
        bool showConditions = GeneticsVisibility.Allows(difficulty, GeneticInfoAccess.TraitConditions);
        bool showResistanceBenefit = GeneticsVisibility.Allows(difficulty, GeneticInfoAccess.PhenotypeValues);
        string resistanceSummary = showResistanceBenefit
            ? CropResistancePresentation.BuildEngineeringSummary(prediction.Effects,
                nativeSeasons ?? CropSeasonSource.Resolve(species?.Id), text)
            : string.Empty;
        CropNativeTiming? cropTiming = showResistanceBenefit && species != null
            ? (cropTimingResolver??CropTraitSource.Resolve)(species.Id)
            : null;
        string cropTraitSummary = showResistanceBenefit
            ? CropTraitPresentation.BuildEngineeringSummary(prediction.Effects,cropTiming, text)
            : string.Empty;
        bool resistanceSummaryAdded = false;
        bool cropTraitSummaryAdded = false;
        string? resistanceGuideEffectId = string.IsNullOrWhiteSpace(resistanceSummary)
            ? null
            : prediction.Effects
                .Where(effect => effect != null && effect.After != null &&
                    CropResistanceRules.IsResistanceEffect(effect.EffectId))
                .OrderByDescending(effect => effect.Changed)
                .ThenBy(effect => text.EffectName(effect.EffectId), StringComparer.OrdinalIgnoreCase)
                .ThenBy(effect => effect.EffectId, StringComparer.Ordinal)
                .Select(effect => effect.EffectId).FirstOrDefault();
        string? cropTraitGuideEffectId = string.IsNullOrWhiteSpace(cropTraitSummary)
            ? null
            : prediction.Effects
                .Where(effect => effect != null && effect.After != null &&
                    (string.Equals(effect.EffectId, BaseOfficialContent.ContinuousHarvestEffectId,
                        StringComparison.Ordinal) ||
                     string.Equals(effect.EffectId, BaseOfficialContent.BirdResistanceEffectId,
                        StringComparison.Ordinal)))
                .OrderByDescending(effect => effect.Changed)
                .ThenBy(effect => text.EffectName(effect.EffectId), StringComparer.OrdinalIgnoreCase)
                .ThenBy(effect => effect.EffectId, StringComparer.Ordinal)
                .Select(effect => effect.EffectId).FirstOrDefault();
        var rows = new List<EngineeringTraitRow>();
        foreach (var effect in prediction.Effects
            .Where(item => item != null && !string.IsNullOrWhiteSpace(item.EffectId))
            .OrderBy(item => text.EffectName(item.EffectId), StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.EffectId, StringComparer.Ordinal))
        {
            var sample = effect.After ?? effect.Before;
            if (sample == null) continue;
            string name = text.EffectName(effect.EffectId);
            string description = text.EffectDescription(effect.EffectId);
            if (!cropTraitSummaryAdded && !string.IsNullOrWhiteSpace(cropTraitSummary) &&
                string.Equals(effect.EffectId, cropTraitGuideEffectId, StringComparison.Ordinal))
            {
                description = string.Concat(description, string.IsNullOrWhiteSpace(description) ? "" : "\n",
                    cropTraitSummary);
                cropTraitSummaryAdded = true;
            }
            if (!resistanceSummaryAdded && !string.IsNullOrWhiteSpace(resistanceSummary) &&
                string.Equals(effect.EffectId, resistanceGuideEffectId, StringComparison.Ordinal))
            {
                description = string.Concat(description, string.IsNullOrWhiteSpace(description) ? "" : "\n",
                    resistanceSummary);
                resistanceSummaryAdded = true;
            }
            string typeLabel = sample.DiscreteValues != null && sample.DiscreteValues.Count > 0
                ? text.Text("engineering.structure.trait.type.discrete")
                : sample.NumericValue.HasValue
                    ? text.Text("engineering.structure.trait.type.numeric")
                    : text.Text("engineering.structure.trait.type.none");
            string valueLabel = effect.After != null
                ? FormatPhenotypeValue(effect.EffectId, effect.After, difficulty, text)
                : text.Text("phenotype.value.none");
            bool changed = effect.Changed;
            string changedLabel = !changed ? string.Empty
                : effect.After == null ? text.Text("engineering.preview.lost") : text.Text("engineering.preview.changed");
            var related = showConditions && species != null && schema != null
                ? RelatedLoci(catalog, schema, species.Id, effect.EffectId)
                : Array.Empty<string>();
            string relatedLabel = showConditions
                ? related.Count == 0
                    ? text.Text("engineering.structure.no-related-loci")
                    : text.Format("engineering.structure.related-loci",
                        string.Join(text.Text("tooltip.separator"), related.Select(text.LocusName)))
                : text.Text("codex.state.restricted");
            string polygenic = showConditions && related.Count > 1
                ? text.Format("engineering.structure.polygenic", related.Count.ToString(CultureInfo.InvariantCulture))
                : string.Empty;
            rows.Add(new EngineeringTraitRow(effect.EffectId, name, text.EffectCategoryName(effect.EffectId),
                description, typeLabel, valueLabel, relatedLabel, polygenic, false, string.Empty,
                false, changed, changedLabel, related));
        }
        return rows.AsReadOnly();
    }

    /// <summary>按难度可见性格式化 Host 权威表型值；不重新计算或补全预测。</summary>
    internal static string FormatPhenotypeValue(string effectId, HostEngineeringPhenotypeValue? value,
        ResearchDifficulty difficulty, GeneticsBrowserText text)
    {
        if (value == null) return text.Text("phenotype.value.none");
        return FormatPhenotypeValueCore(effectId, value.NumericValue, value.DiscreteValues, value.Blocked,
            difficulty, text);
    }

    /// <summary>按难度可见性格式化表现值：数值不强制百分比，乘数使用倍率，离散使用本地化值，受限时降级定性描述。</summary>
    internal static string FormatPhenotypeValue(PhenotypeEffect effect, ResearchDifficulty difficulty,
        GeneticsBrowserText text)
    {
        ArgumentNullException.ThrowIfNull(effect);
        return FormatPhenotypeValueCore(effect.EffectId, effect.NumericValue, effect.DiscreteValues, effect.Blocked,
            difficulty, text);
    }

    private static string FormatPhenotypeValueCore(string effectId, double? numericValue,
        IReadOnlyList<string>? discreteValues, bool blocked, ResearchDifficulty difficulty,
        GeneticsBrowserText text)
    {
        if (blocked) return text.Text("phenotype.blocked");
        string shortId = GeneticsBrowserText.ShortId(effectId);
        if (discreteValues != null && discreteValues.Count > 0)
        {
            if (string.Equals(shortId, "flower_color", StringComparison.Ordinal))
                return string.Join(text.Text("tooltip.separator"), discreteValues.Select(value => text.ColorName(value)));
            return string.Join(text.Text("tooltip.separator"), discreteValues);
        }
        if (!numericValue.HasValue) return text.Text("phenotype.value.none");
        double value = numericValue.Value;
        bool multiplier = MultiplierEffects.Contains(shortId, StringComparer.Ordinal);
        if (!GeneticsVisibility.Allows(difficulty, GeneticInfoAccess.PhenotypeValues))
        {
            if (multiplier)
            {
                string key = value > 1.05 ? "phenotype.qualitative.elevated"
                    : value < 0.95 ? "phenotype.qualitative.reduced" : "phenotype.qualitative.normal";
                return text.Text(key);
            }
            string qualitative = value > 0.67 ? "phenotype.qualitative.strong"
                : value > 0.34 ? "phenotype.qualitative.medium"
                : value > 0.01 ? "phenotype.qualitative.weak" : "phenotype.qualitative.none";
            return text.Text(qualitative);
        }
        if (multiplier)
            return text.Format("phenotype.value.multiplier", value.ToString("0.##", CultureInfo.InvariantCulture));
        return value.ToString("0.###", CultureInfo.InvariantCulture);
    }

    /// <summary>枚举当前材料在可见性允许下的可寻址副本（位点 + 副本位置 + 等位基因）。</summary>
    internal static IReadOnlyList<EngineeringAddressKey> EnumerateAddresses(GeneticRecord? record, GeneticsCatalog? catalog)
    {
        if (record?.Material == null || catalog == null) return Array.Empty<EngineeringAddressKey>();
        var schema = catalog.Schemas.FirstOrDefault(item => item.Identity == record.Material.Identity.Schema);
        if (schema == null) return Array.Empty<EngineeringAddressKey>();
        return EnumerateAddresses(record, schema);
    }

    internal static IReadOnlyList<EngineeringAddressKey> EnumerateAddresses(GeneticRecord? record, GenomeSchema? schema)
    {
        if (record?.Material == null || schema == null) return Array.Empty<EngineeringAddressKey>();
        var material = record.Material;
        var result = new List<EngineeringAddressKey>();
        foreach (var locus in schema.Loci.OrderBy(item => item.Chromosome).ThenBy(item => item.Position))
        {
            if (!material.Genes.TryGetValue(locus.Id, out var alleles) || alleles == null || alleles.Count == 0) continue;
            if (!CopyPositions.TryGet(material, locus.Id, locus.Chromosome, out var positions) ||
                positions == null || positions.Count != alleles.Count) continue;
            foreach (int position in positions.Distinct())
                result.Add(new EngineeringAddressKey(locus.Id, position));
        }
        return result.AsReadOnly();
    }

    /// <summary>解析指定位点/副本位置的当前等位基因；仅在副本位置明确且存在时成功。</summary>
    internal static bool TryResolveAddress(GeneticRecord? record, GeneticsCatalog? catalog, string locusId,
        int copyPosition, out string allele)
    {
        allele = string.Empty;
        if (record?.Material == null || catalog == null || string.IsNullOrWhiteSpace(locusId) || copyPosition < 0)
            return false;
        var schema = catalog.Schemas.FirstOrDefault(item => item.Identity == record.Material.Identity.Schema);
        return TryResolveAddress(record, schema, locusId, copyPosition, out allele);
    }

    internal static bool TryResolveAddress(GeneticRecord? record, GenomeSchema? schema, string locusId,
        int copyPosition, out string allele)
    {
        allele = string.Empty;
        if (record?.Material == null || schema == null || string.IsNullOrWhiteSpace(locusId) || copyPosition < 0)
            return false;
        var material = record.Material;
        var locus = schema.Loci.FirstOrDefault(item => string.Equals(item.Id, locusId, StringComparison.Ordinal));
        if (locus == null) return false;
        if (!material.Genes.TryGetValue(locusId, out var alleles) || alleles == null || alleles.Count == 0) return false;
        if (!CopyPositions.TryGet(material, locusId, locus.Chromosome, out var positions) ||
            positions == null || positions.Count != alleles.Count) return false;
        for (int i = 0; i < positions.Count; i++)
        {
            if (positions[i] != copyPosition) continue;
            if (string.IsNullOrWhiteSpace(alleles[i])) return false;
            allele = alleles[i];
            return true;
        }
        return false;
    }

    /// <summary>查询与指定性状关联的位点标识（性状与剂量/互作规则合并，不宣称单一位点决定）。</summary>
    internal static IReadOnlyList<string> RelatedLoci(GeneticsCatalog catalog, GenomeSchema schema, string speciesId,
        string effectId)
    {
        var loci = new List<string>();
        void Add(string? locusId)
        {
            if (!string.IsNullOrWhiteSpace(locusId) && !loci.Contains(locusId, StringComparer.Ordinal))
                loci.Add(locusId!);
        }
        if (catalog == null || schema == null) return Array.Empty<string>();
        foreach (var rule in catalog.Traits)
        {
            if (rule == null || rule.Schema != schema.Identity || !string.Equals(rule.EffectId, effectId, StringComparison.Ordinal) ||
                rule.SpeciesId != null && !string.Equals(rule.SpeciesId, speciesId, StringComparison.Ordinal)) continue;
            foreach (var condition in rule.Conditions) Add(condition?.LocusId);
        }
        foreach (var rule in catalog.DosageTraits)
        {
            if (rule == null || rule.Schema != schema.Identity || !string.Equals(rule.EffectId, effectId, StringComparison.Ordinal) ||
                rule.SpeciesId != null && !string.Equals(rule.SpeciesId, speciesId, StringComparison.Ordinal)) continue;
            Add(rule.LocusId);
        }
        foreach (var rule in catalog.Interactions)
        {
            if (rule == null || rule.Schema != schema.Identity || rule.SpeciesId != null &&
                !string.Equals(rule.SpeciesId, speciesId, StringComparison.Ordinal)) continue;
            if (!string.Equals(rule.StageId, "phenotype", StringComparison.Ordinal) ||
                !string.Equals(rule.TargetId, effectId, StringComparison.Ordinal)) continue;
            foreach (var condition in rule.Conditions) Add(condition?.LocusId);
            foreach (var phase in rule.PhaseConditions)
                foreach (var allele in phase.Alleles) Add(allele?.LocusId);
        }
        return loci.OrderBy(id => id, StringComparer.Ordinal).ToArray();
    }

    /// <summary>查询与指定位点关联的性状效果标识；仅在性状条件可见时用于联动定位。</summary>
    internal static IReadOnlyList<string> RelatedTraitIds(GeneticsCatalog catalog, GenomeSchema schema,
        string speciesId, string locusId)
    {
        if (catalog == null || schema == null || string.IsNullOrWhiteSpace(locusId))
            return Array.Empty<string>();
        var effects = new List<string>();
        void Add(string? effectId)
        {
            if (!string.IsNullOrWhiteSpace(effectId) && !effects.Contains(effectId, StringComparer.Ordinal))
                effects.Add(effectId!);
        }
        foreach (var rule in catalog.Traits)
        {
            if (rule == null || rule.Schema != schema.Identity ||
                rule.SpeciesId != null && !string.Equals(rule.SpeciesId, speciesId, StringComparison.Ordinal)) continue;
            if (rule.Conditions.Any(condition => string.Equals(condition?.LocusId, locusId, StringComparison.Ordinal)))
                Add(rule.EffectId);
        }
        foreach (var rule in catalog.DosageTraits)
        {
            if (rule == null || rule.Schema != schema.Identity ||
                rule.SpeciesId != null && !string.Equals(rule.SpeciesId, speciesId, StringComparison.Ordinal)) continue;
            if (string.Equals(rule.LocusId, locusId, StringComparison.Ordinal)) Add(rule.EffectId);
        }
        foreach (var rule in catalog.Interactions)
        {
            if (rule == null || rule.Schema != schema.Identity ||
                rule.SpeciesId != null && !string.Equals(rule.SpeciesId, speciesId, StringComparison.Ordinal)) continue;
            if (!string.Equals(rule.StageId, "phenotype", StringComparison.Ordinal)) continue;
            if (rule.Conditions.Any(condition => string.Equals(condition?.LocusId, locusId, StringComparison.Ordinal)) ||
                rule.PhaseConditions.Any(phase => phase.Alleles.Any(allele =>
                    string.Equals(allele?.LocusId, locusId, StringComparison.Ordinal))))
                Add(rule.TargetId);
        }
        return effects.OrderBy(id => id, StringComparer.Ordinal).ToArray();
    }

    private static bool Matches(string search, params string?[] visibleParts)
    {
        if (string.IsNullOrWhiteSpace(search)) return true;
        foreach (var part in visibleParts)
            if (!string.IsNullOrWhiteSpace(part) && part!.Contains(search, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }
}
