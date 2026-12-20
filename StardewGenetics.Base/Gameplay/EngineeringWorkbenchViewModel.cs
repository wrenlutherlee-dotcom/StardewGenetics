using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>基因工程工作台访问状态；客机/未就绪/只读均给出明确原因。</summary>
internal enum EngineeringWorkbenchAccess
{
    Available = 0,
    ReadOnly = 1,
    GuestReadOnly = 2,
    Unavailable = 3
}

/// <summary>工作台双标签页；未解锁标签可见并显示条件。</summary>
internal enum EngineeringWorkbenchTab
{
    Extraction = 0,
    Editing = 1
}

/// <summary>输出位置策略：Auto 由 Host 优先释放槽位/原位置，Backpack 固定背包，GeneBank 指定种质库。</summary>
internal enum EngineeringOutputMode
{
    Auto = 0,
    Backpack = 1,
    GeneBank = 2
}

/// <summary>工作台反馈类别。</summary>
internal enum EngineeringOutcome
{
    None = 0,
    Info = 1,
    Success = 2,
    Failure = 3,
    PreviewStale = 4,
    Locked = 5,
    InsufficientGold = 6,
    InsufficientMaterials = 7,
    Unavailable = 8,
    Multiplayer = 9
}

/// <summary>Base 工程的权威 Host 调用边界；客机/只读及视图模型不直接提交写入。</summary>
internal interface IEngineeringOperations
{
    HostEngineeringPreviewResult Preview(HostEngineeringRequest request);
    HostEngineeringOperationResult Execute(HostEngineeringRequest request);
}

/// <summary>工作台刷新用的权威只读快照与本地上下文；不包含持久化状态。</summary>
internal sealed record EngineeringViewSource(
    EngineeringWorkbenchAccess Access,
    string? ErrorCode,
    string? ReadOnlyReason,
    bool CanWrite,
    bool EngineeringSupported,
    bool GeneBankOutputSupported,
    bool BatchExtractionSupported,
    long CoreRevision,
    long BankRevision,
    int PlayerMoney,
    long SaveGeneration,
    long CodexRevision,
    ResearchDifficulty Difficulty,
    int? SkillLevel,
    bool SkillAvailable,
    bool GeneEngineerActive,
    IReadOnlyList<EngineeringMaterialEntry> Entries,
    string? CarrierQueryErrorCode = null)
{
    /// <summary>B6.5 背包载体只读投影状态；非空表示旧 Host/查询失败，界面按未知候选处理。</summary>
    internal string? BackpackCarrierQueryErrorCode {get;init;}
    internal static EngineeringViewSource Unavailable(string? code = null) =>
        new(EngineeringWorkbenchAccess.Unavailable, code, null, false, false, false, false, 0, 0, 0, 0, 0,
            ResearchDifficulty.Normal, null, false, false, Array.Empty<EngineeringMaterialEntry>());
}

/// <summary>工作台标签按钮选项（持久对象，随刷新更新解锁状态）。</summary>
internal sealed class EngineeringTabOption : ObservableObject
{
    private bool selected;
    private bool locked;
    private string lockCondition = string.Empty;
    private string displayName;

    internal EngineeringTabOption(EngineeringWorkbenchTab tab, string name)
    {
        Tab = tab;
        Name = name;
        displayName = name;
    }

    internal EngineeringWorkbenchTab Tab { get; }
    public string Name { get; }
    public bool Selected
    {
        get => selected;
        internal set
        {
            if (selected == value) return;
            selected = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Opacity));
        }
    }
    public bool Locked
    {
        get => locked;
        internal set
        {
            if (locked == value) return;
            locked = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Unlocked));
            OnPropertyChanged(nameof(Opacity));
            OnPropertyChanged(nameof(Tooltip));
        }
    }
    public bool Unlocked => !locked;
    public string LockCondition
    {
        get => lockCondition;
        internal set
        {
            lockCondition = value ?? string.Empty;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasLockCondition));
            OnPropertyChanged(nameof(Tooltip));
        }
    }
    public bool HasLockCondition => !string.IsNullOrWhiteSpace(LockCondition);
    public string Tooltip => locked ? LockCondition : string.Empty;
    public string DisplayName
    {
        get => displayName;
        internal set
        {
            if (string.Equals(displayName, value ?? string.Empty, StringComparison.Ordinal)) return;
            displayName = value ?? string.Empty;
            OnPropertyChanged();
        }
    }
    public float Opacity => locked ? TechnologyUnlockResolver.LockedOptionOpacity : selected ? 1f : 0.86f;
}

/// <summary>统一材料选择角色按钮。</summary>
internal sealed class EngineeringPickerRoleOption
{
    internal EngineeringPickerRoleOption(EngineeringPickerRole role, string name, bool selected, string condition)
    {
        Role = role;
        Name = name;
        Selected = selected;
        Condition = condition;
        DisplayName = (selected ? "* " : "  ") + name + (string.IsNullOrWhiteSpace(condition) ? string.Empty : " [" + condition + "]");
    }
    internal EngineeringPickerRole Role { get; }
    public string Name { get; }
    public string Condition { get; }
    public bool HasCondition => !string.IsNullOrWhiteSpace(Condition);
    public bool Selected { get; }
    public string DisplayName { get; }
    public float Opacity => Selected ? 1f : 0.72f;
}

/// <summary>来源筛选按钮。</summary>
internal sealed class EngineeringSourceFilterOption
{
    internal EngineeringSourceFilterOption(EngineeringSourceFilter filter, string name, bool selected)
    {
        Filter = filter;
        Name = name;
        Selected = selected;
        DisplayName = (selected ? "* " : "  ") + name;
    }
    internal EngineeringSourceFilter Filter { get; }
    public string Name { get; }
    public bool Selected { get; }
    public string DisplayName { get; }
    public float Opacity => Selected ? 1f : 0.72f;
}

/// <summary>结构子视图按钮。</summary>
internal sealed class EngineeringStructureViewOption
{
    internal EngineeringStructureViewOption(EngineeringStructureViewMode mode, string name, bool selected)
    {
        Mode = mode;
        Name = name;
        Selected = selected;
        DisplayName = (selected ? "* " : "  ") + name;
    }
    internal EngineeringStructureViewMode Mode { get; }
    public string Name { get; }
    public bool Selected { get; }
    public string DisplayName { get; }
    public float Opacity => Selected ? 1f : 0.72f;
}

/// <summary>位点筛选按钮。</summary>
internal sealed class EngineeringLocusFilterOption
{
    internal EngineeringLocusFilterOption(EngineeringLocusFilterMode mode, string name, bool selected)
    {
        Mode = mode;
        Name = name;
        Selected = selected;
        DisplayName = (selected ? "* " : "  ") + name;
    }
    internal EngineeringLocusFilterMode Mode { get; }
    public string Name { get; }
    public bool Selected { get; }
    public string DisplayName { get; }
    public float Opacity => Selected ? 1f : 0.72f;
}

/// <summary>输出位置选择项；不支持的输出不会虚构。</summary>
internal sealed class EngineeringOutputOption
{
    internal EngineeringOutputOption(EngineeringOutputMode mode, string name, bool selected, bool available,
        string reason)
    {
        Mode = mode;
        Name = name;
        Selected = selected;
        Available = available;
        Reason = reason;
        DisplayName = (selected ? "* " : "  ") + name + (available ? string.Empty : " [" + reason + "]");
    }
    internal EngineeringOutputMode Mode { get; }
    public string Name { get; }
    public bool Selected { get; }
    public bool Available { get; }
    public string Reason { get; }
    public string DisplayName { get; }
    public float Opacity => Available ? (Selected ? 1f : 0.82f) : 0.58f;
}

/// <summary>临时提取清单行（当前 Host 仅支持单目标，列表恒为 0/1 项）。</summary>
internal sealed class EngineeringExtractionTargetRow
{
    internal EngineeringExtractionTargetRow(string locusId, int copyPosition, string locusName, string addressLabel,
        string alleleLabel, string removeLabel)
    {
        LocusId = locusId;
        CopyPosition = copyPosition;
        LocusName = locusName;
        AddressLabel = addressLabel;
        AlleleLabel = alleleLabel;
        RemoveLabel = removeLabel;
        DisplayLine = string.Concat(addressLabel, " · ", alleleLabel);
    }
    internal string LocusId { get; }
    internal int CopyPosition { get; }
    internal string LocusName { get; }
    public string AddressLabel { get; }
    public string AlleleLabel { get; }
    public string DisplayLine { get; }
    public string RemoveLabel { get; }
}

/// <summary>精准编辑草稿行：无效草稿不计入有效修改数，也不进入 Host 请求。</summary>
internal sealed class EngineeringModificationDraft
{
    internal EngineeringModificationDraft(string locusId, int copyPosition, string key, string addressLabel,
        string beforeLabel, string afterLabel, string carrierLabel, string statusLabel, string removeLabel,
        string selectLabel, bool valid, bool unverified, bool selected, bool hasCarrier, bool hasAfter)
    {
        LocusId = locusId;
        CopyPosition = copyPosition;
        Key = key;
        AddressLabel = addressLabel;
        BeforeLabel = beforeLabel;
        AfterLabel = afterLabel;
        CarrierLabel = carrierLabel;
        StatusLabel = statusLabel;
        RemoveLabel = removeLabel;
        SelectLabel = selectLabel;
        IsValid = valid;
        IsUnverified = unverified;
        Selected = selected;
        HasCarrier = hasCarrier;
        HasAfter = hasAfter;
    }
    internal string LocusId { get; }
    internal int CopyPosition { get; }
    internal string Key { get; }
    public string AddressLabel { get; }
    public string BeforeLabel { get; }
    public string AfterLabel { get; }
    public string CarrierLabel { get; }
    public string StatusLabel { get; }
    public bool HasStatusLabel => !string.IsNullOrWhiteSpace(StatusLabel);
    public string RemoveLabel { get; }
    public string SelectLabel { get; }
    public bool IsValid { get; }
    public bool IsUnverified { get; }
    public bool Selected { get; }
    public bool HasCarrier { get; }
    public bool HasAfter { get; }
    public string DisplayPrefix => Selected ? "▶ " : "  ";
    public string DisplayLine => string.Concat(AddressLabel, " · ", BeforeLabel, " → ", AfterLabel);
    public float Opacity => IsValid ? 1f : 0.66f;
}

/// <summary>预览基因型变化行（前/后分开展示以便着色）。</summary>
/// <summary>工程预览用途评价变化行；只展示基于 Host 权威预测表型的可见变化。</summary>
internal sealed class EngineeringPreviewUseRow
{
    internal EngineeringPreviewUseRow(string useName,string changeText)
    {
        UseName=useName;
        DisplayLine=string.Concat(useName,": ",changeText);
    }
    public string UseName {get;}
    public string DisplayLine {get;}
}

internal sealed class EngineeringPreviewChangeRow
{
    internal EngineeringPreviewChangeRow(string locusId, int copyPosition, string addressLabel, string beforeLabel,
        string afterLabel)
    {
        LocusId = locusId;
        CopyPosition = copyPosition;
        AddressLabel = addressLabel;
        BeforeLabel = beforeLabel;
        AfterLabel = afterLabel;
    }
    internal string LocusId { get; }
    internal int CopyPosition { get; }
    public string AddressLabel { get; }
    public string BeforeLabel { get; }
    public string AfterLabel { get; }
    public string DisplayLine => string.Concat(AddressLabel, " · ", BeforeLabel, " → ", AfterLabel);
}

/// <summary>Host 策略明细行。</summary>
internal sealed class EngineeringPolicyRow
{
    internal EngineeringPolicyRow(string displayLine, bool active, bool effective)
    {
        DisplayLine = displayLine;
        Active = active;
        Effective = effective;
    }
    public string DisplayLine { get; }
    public bool Active { get; }
    public bool Effective { get; }
    public float Opacity => Effective ? 1f : 0.72f;
}

/// <summary>
/// B6.4 基因工程工作台正式视图模型：双标签页、统一材料选择、遗传结构联动、Host 权威预览/执行、
/// 预览失效与重复提交防护、不可逆确认、生命周期清理与只读/多人门禁；不自行计算遗传、费用或合法性。
/// </summary>
internal sealed class EngineeringWorkbenchViewModel : ObservableObject
{
    private sealed class ModificationState
    {
        internal string LocusId { get; init; } = string.Empty;
        internal int CopyPosition { get; init; }
        internal string? CarrierKey { get; set; }
        internal string Key => string.Concat(LocusId, ":", CopyPosition.ToString(CultureInfo.InvariantCulture));
    }

    private sealed record DraftEvaluation(ModificationState State, EngineeringMaterialEntry? Target,
        EngineeringMaterialEntry? Carrier, EngineeringCarrierMatchContext? Context, bool AddressValid,
        bool Valid, bool Unverified, string? BeforeAllele, string? AfterAllele, string Status);

    private sealed record PreviewState(EngineeringWorkbenchTab Tab, HostEngineeringRequest Request,
        HostEngineeringPreviewResult Result, string Fingerprint, bool Available);

    private const int SuccessAnimationDuration = 24;
    private readonly Func<EngineeringViewSource> sourceReader;
    private readonly IGeneticsQuery? query;
    private readonly GeneticsCatalog? catalog;
    private BreedingContentPack config;
    private readonly Func<BreedingContentPack?>? liveConfigProvider;
    private readonly double geneEngineerCostMultiplier;
    private readonly GeneticsBrowserText text;
    private readonly IEngineeringOperations operations;
    private readonly Action<string>? playSound;
    private readonly List<EngineeringTabOption> tabs;
    private readonly List<ModificationState> modifications = new();
    private EngineeringViewSource source = EngineeringViewSource.Unavailable();
    private string sourceFingerprint = string.Empty;
    private bool closed;
    private bool executing;
    private EngineeringWorkbenchTab tab = EngineeringWorkbenchTab.Extraction;
    private bool hasActiveTab;
    private EngineeringStructureViewMode structureMode = EngineeringStructureViewMode.Loci;
    private EngineeringPickerRole pickerRole = EngineeringPickerRole.ExtractionDonor;
    private EngineeringSourceFilter sourceFilter = EngineeringSourceFilter.All;
    private string pickerSearch = string.Empty;
    private bool showUnavailable;
    private string structureSearch = string.Empty;
    private EngineeringLocusFilterMode locusFilter = EngineeringLocusFilterMode.All;
    private string? selectedDonorKey;
    private string? selectedBlankKey;
    private string? selectedTargetKey;
    private EngineeringAddressKey? extractionTarget;
    private EngineeringOutputMode extractionOutput = EngineeringOutputMode.Backpack;
    private EngineeringOutputMode editingOutput = EngineeringOutputMode.Auto;
    private EngineeringAddressKey? activeEditAddress;
    private string? selectedModificationKey;
    private HashSet<string> highlightedLocusIds = new(StringComparer.Ordinal);
    private int? highlightedChromosome;
    private int? highlightedHomolog;
    private HashSet<string> highlightedEffectIds = new(StringComparer.Ordinal);
    private PreviewState? preview;
    private bool confirmPending;
    private bool previewStaleNotice;
    private string statusMessage = string.Empty;
    private string? lastError;
    private EngineeringOutcome outcome = EngineeringOutcome.None;
    private int successAnimationTicks;

    // Cached view rows/properties rebuilt by RebuildView.
    private IReadOnlyList<EngineeringPickerRoleOption> pickerRoles = Array.Empty<EngineeringPickerRoleOption>();
    private IReadOnlyList<EngineeringSourceFilterOption> sourceFilters = Array.Empty<EngineeringSourceFilterOption>();
    private IReadOnlyList<EngineeringPickerRow> pickerEntries = Array.Empty<EngineeringPickerRow>();
    private IReadOnlyList<EngineeringStructureViewOption> structureViews = Array.Empty<EngineeringStructureViewOption>();
    private IReadOnlyList<EngineeringLocusFilterOption> locusFilters = Array.Empty<EngineeringLocusFilterOption>();
    private EngineeringStructureView structure = EmptyStructure();
    private IReadOnlyList<EngineeringExtractionTargetRow> extractionRows = Array.Empty<EngineeringExtractionTargetRow>();
    private IReadOnlyList<EngineeringModificationDraft> drafts = Array.Empty<EngineeringModificationDraft>();
    private IReadOnlyList<EngineeringOutputOption> extractionOutputOptions = Array.Empty<EngineeringOutputOption>();
    private IReadOnlyList<EngineeringOutputOption> editingOutputOptions = Array.Empty<EngineeringOutputOption>();
    private IReadOnlyList<EngineeringPreviewChangeRow> previewChanges = Array.Empty<EngineeringPreviewChangeRow>();
    private IReadOnlyList<EngineeringTraitRow> previewTraits = Array.Empty<EngineeringTraitRow>();
    private IReadOnlyList<EngineeringPreviewUseRow> previewUseRows = Array.Empty<EngineeringPreviewUseRow>();
    private string previewUsesNotice = string.Empty;
    private IReadOnlyDictionary<string,TastingEffectRange>? evaluationEffectRanges;
    private readonly EvaluationService? evaluationService;
    private readonly Func<EvaluationRuleSet?>? evaluationRuleSetProvider;
    private readonly Func<string>? saveScopeProvider;
    private readonly int evaluationDisplayDecimals;
    private IReadOnlyList<EngineeringPolicyRow> previewPolicies = Array.Empty<EngineeringPolicyRow>();
    private IReadOnlyList<DraftEvaluation> evaluatedDrafts = Array.Empty<DraftEvaluation>();
    private string donorSummary = string.Empty;
    private string blankSummary = string.Empty;
    private string targetSummary = string.Empty;
    private int validDraftCount;
    private int invalidDraftCount;
    private bool previewAvailable;
    private string executeConfirmationText = string.Empty;
    private string previewResultText = string.Empty;
    private string previewTargetText = string.Empty;
    private string previewGoldBaseText = string.Empty;
    private string previewSurchargeText = string.Empty;
    private string previewMultiplierText = string.Empty;
    private string previewGoldFinalText = string.Empty;
    private string previewSourceCostText = string.Empty;
    private string previewBlankCostText = string.Empty;
    private string previewCarrierCostText = string.Empty;
    private string previewTraitsNotice = string.Empty;
    private bool previewHasExpectedResult;

    internal EngineeringWorkbenchViewModel(Func<EngineeringViewSource> sourceReader, IGeneticsQuery? query,
        GeneticsCatalog? catalog, BreedingContentPack config, GeneticsSkillConfig skillConfig,
        GeneticsBrowserText text, IEngineeringOperations operations, Action<string>? playSound = null,
        EvaluationService? evaluationService = null, Func<EvaluationRuleSet?>? evaluationRuleSetProvider = null,
        Func<string>? saveScopeProvider = null, int evaluationDisplayDecimals = 1,
        Func<BreedingContentPack?>? liveConfigProvider = null)
    {
        this.sourceReader = sourceReader ?? throw new ArgumentNullException(nameof(sourceReader));
        this.query = query;
        this.catalog = catalog;
        this.config = config ?? BaseBreedingConfig.Default();
        this.liveConfigProvider = liveConfigProvider;
        var effectiveSkill = skillConfig ?? GeneticsSkillConfig.Default();
        geneEngineerCostMultiplier = effectiveSkill.Effects?.GeneEngineeringCostMultiplier ?? 1d;
        this.text = text ?? throw new ArgumentNullException(nameof(text));
        this.operations = operations ?? throw new ArgumentNullException(nameof(operations));
        this.playSound = playSound;
        this.evaluationService = evaluationService;
        this.evaluationRuleSetProvider = evaluationRuleSetProvider;
        this.saveScopeProvider = saveScopeProvider;
        this.evaluationDisplayDecimals = Math.Clamp(evaluationDisplayDecimals, 0, 2);
        tabs = new List<EngineeringTabOption>
        {
            new(EngineeringWorkbenchTab.Extraction, text.Text("engineering.tab.extraction")),
            new(EngineeringWorkbenchTab.Editing, text.Text("engineering.tab.editing"))
        };
        Refresh();
    }

    // ---------------------------------------------------------------- text / header
    public string Title => text.Text("engineering.title");
    public string Subtitle => text.Text("engineering.subtitle");
    public IReadOnlyList<EngineeringTabOption> Tabs => tabs;
    public string ActiveTabName => text.Text(tab == EngineeringWorkbenchTab.Extraction ? "engineering.tab.extraction" : "engineering.tab.editing");
    public bool HasActiveTab => hasActiveTab;
    public bool ShowExtractionPlan => hasActiveTab && tab == EngineeringWorkbenchTab.Extraction;
    public bool ShowEditingPlan => hasActiveTab && tab == EngineeringWorkbenchTab.Editing;
    public bool IsActiveTabLocked => !hasActiveTab || !IsTabUnlocked(tab);
    public string ActiveTabLockCondition => LockCondition(tab);
    public bool ShowLockedNotice => IsActiveTabLocked;
    public string LockedNoticeText => IsActiveTabLocked
        ? text.Format("engineering.locked.notice", LockCondition(tab))
        : string.Empty;
    public string PickerHeader => text.Text("engineering.picker.header");
    public IReadOnlyList<EngineeringPickerRoleOption> PickerRoles => pickerRoles;
    public IReadOnlyList<EngineeringSourceFilterOption> SourceFilters => sourceFilters;
    public string PickerSearchText
    {
        get => pickerSearch;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(pickerSearch, next, StringComparison.Ordinal)) return;
            pickerSearch = next;
            RebuildPicker();
            OnPropertyChanged();
            OnPropertyChanged(nameof(PickerEntries));
            OnPropertyChanged(nameof(IsPickerEmpty));
            OnPropertyChanged(nameof(PickerEntriesHeader));
        }
    }
    public string PickerSearchPlaceholder => text.Text("engineering.picker.search-placeholder");
    public string ShowUnavailableLabel => text.Text(showUnavailable
        ? "engineering.picker.hide-unavailable"
        : "engineering.picker.show-unavailable");
    public IReadOnlyList<EngineeringPickerRow> PickerEntries => pickerEntries;
    public bool IsPickerEmpty => pickerEntries.Count == 0;
    public string PickerEmptyMessage => text.Text("engineering.picker.empty");
    public string PickerEntriesHeader => text.Format("engineering.picker.entries",
        pickerEntries.Count.ToString(CultureInfo.InvariantCulture));
    public string PickerSectionHeader => IsPickerEmpty ? string.Empty : PickerEntriesHeader;

    // ---------------------------------------------------------------- structure
    public string StructureHeader => text.Text("engineering.structure.header");
    public string StructureSearchPlaceholder => text.Text("engineering.structure.search-placeholder");
    public string StructureSearchText
    {
        get => structureSearch;
        set
        {
            string next = value ?? string.Empty;
            if (string.Equals(structureSearch, next, StringComparison.Ordinal)) return;
            structureSearch = next;
            RebuildStructure();
            OnPropertyChanged();
            NotifyStructure();
        }
    }
    public IReadOnlyList<EngineeringStructureViewOption> StructureViews => structureViews;
    public IReadOnlyList<EngineeringLocusFilterOption> LocusFilters => locusFilters;
    public bool ShowLocusFilter => structure.ShowLocusFilter && structure.ShowLocusView;
    public bool HasStructureMaterial => structure.HasMaterial;
    public bool ShowStructurePlaceholder => !structure.HasMaterial;
    public bool ShowChromosomeView => structure.ShowChromosomeView;
    public bool ShowLocusView => structure.ShowLocusView;
    public bool ShowTraitView => structure.ShowTraitView;
    public string StructureMaterialName => structure.MaterialName;
    public string StructureMaterialLine => structure.MaterialLine;
    public string StructureSpeciesLine => string.IsNullOrWhiteSpace(structure.SpeciesName)
        ? string.Empty
        : text.Format("engineering.structure.species-line", structure.SpeciesName);
    public string StructurePloidyLine => structure.PloidyVisible
        ? text.Format("engineering.structure.ploidy-line", structure.PloidyText)
        : text.Format("engineering.structure.ploidy-line", text.Text("codex.state.restricted"));
    public string StructureNotice => structure.Notice;
    public bool HasStructureNotice => structure.HasNotice;
    public string StructureSummary => structure.StructureSummary;
    public bool HasStructureSummary => structure.HasStructureSummary;
    public IReadOnlyList<EngineeringChromosomeRow> Chromosomes => structure.Chromosomes;
    public bool HasChromosomes => structure.HasChromosomes;
    public string ChromosomeNotice => structure.ChromosomeNotice;
    public bool HasChromosomeNotice => structure.HasChromosomeNotice;
    public IReadOnlyList<EngineeringLocusRow> LocusRows => structure.Loci;
    public bool HasLocusRows => structure.HasLoci;
    public IReadOnlyList<EngineeringAddressRow> AddressRows => structure.Addresses;
    public bool HasAddressRows => structure.HasAddresses;
    public string LocusNotice => structure.LocusNotice;
    public bool HasLocusNotice => structure.HasLocusNotice;
    public IReadOnlyList<EngineeringTraitRow> TraitRows => structure.Traits;
    public bool HasTraitRows => structure.HasTraits;
    public string TraitNotice => structure.TraitNotice;
    public bool HasTraitNotice => structure.HasTraitNotice;

    // ---------------------------------------------------------------- plan
    public string ExtractionPlanHeader => text.Text("engineering.plan.extraction.header");
    public string EditingPlanHeader => text.Text("engineering.plan.editing.header");
    public string DonorLabel => text.Text("engineering.plan.donor");
    public string TargetLabel => text.Text("engineering.plan.target");
    public string BlankLabel => text.Text("engineering.plan.blank");
    public string ModificationsLabel => text.Text("engineering.plan.modifications");
    public string OutputLabel => text.Text("engineering.plan.output");
    public bool HasDonor => !string.IsNullOrWhiteSpace(donorSummary);
    public string DonorSummary => string.IsNullOrWhiteSpace(donorSummary) ? text.Text("engineering.plan.no-selection") : donorSummary;
    public bool DonorSelected => !string.IsNullOrWhiteSpace(donorSummary);
    public string BlankSummary => string.IsNullOrWhiteSpace(blankSummary) ? text.Text("engineering.plan.no-selection") : blankSummary;
    public bool BlankAutoSelected => string.IsNullOrWhiteSpace(selectedBlankKey);
    public string UseAutoBlankLabel => text.Text("engineering.plan.blank-auto-action");
    public string AutoBlankHint => BlankAutoSelected ? text.Text("engineering.plan.blank-auto") : string.Empty;
    public bool ShowAutoBlankHint => BlankAutoSelected;
    public string ExtractionListHeader => text.Text("engineering.plan.extraction-list");
    public string ExtractionEmptyMessage => text.Text("engineering.plan.extraction-empty");
    public string ExtractionLimitNotice => text.Text("engineering.plan.extraction-limit");
    public IReadOnlyList<EngineeringExtractionTargetRow> ExtractionList => extractionRows;
    public bool HasExtractionList => extractionRows.Count > 0;
    public bool IsExtractionListEmpty => extractionRows.Count == 0;
    public string TargetSummary => string.IsNullOrWhiteSpace(targetSummary) ? text.Text("engineering.plan.no-selection") : targetSummary;
    public bool TargetSelected => !string.IsNullOrWhiteSpace(targetSummary);
    public IReadOnlyList<EngineeringModificationDraft> Modifications => drafts;
    public bool HasModifications => drafts.Count > 0;
    public bool IsModificationsEmpty => drafts.Count == 0;
    public string ModificationsEmptyMessage => text.Text("engineering.plan.modifications-empty");
    public string ClearModificationsLabel => text.Text("engineering.plan.clear-modifications");
    public string PlannedModificationCountText => text.Format("engineering.plan.modification-count",
        validDraftCount.ToString(CultureInfo.InvariantCulture));
    public string InvalidModificationCountText => invalidDraftCount > 0
        ? text.Format("engineering.plan.modification-invalid-count", invalidDraftCount.ToString(CultureInfo.InvariantCulture))
        : string.Empty;
    public bool HasInvalidModificationCount => invalidDraftCount > 0;
    public IReadOnlyList<EngineeringOutputOption> ExtractionOutputOptions => extractionOutputOptions;
    public IReadOnlyList<EngineeringOutputOption> EditingOutputOptions => editingOutputOptions;
    public string PreviewLabel => text.Text("engineering.action.preview");
    public string ExecuteReviewLabel => text.Text("engineering.action.review-execute");
    public string ConfirmExecuteLabel => text.Text("engineering.action.confirm-execute");
    public string CancelExecuteLabel => text.Text("engineering.action.cancel-execute");
    public bool CanRequestPreview => !closed && !executing && !IsActiveTabLocked && IsHostReadable;
    public bool CanRequestExecute => previewAvailable && !confirmPending && !executing && !closed && CanWriteActive;
    public bool ShowExecuteConfirmation => confirmPending && previewAvailable && !executing;
    public string ExecuteConfirmationText => executeConfirmationText;
    public bool IsExecuting => executing;

    // ---------------------------------------------------------------- preview
    public string PreviewHeader => text.Text("engineering.preview.header");
    public string PreviewEmptyMessage => text.Text("engineering.preview.empty");
    public string ArrowLabel => text.Text("engineering.preview.arrow");
    public bool HasPreview => preview != null;
    public bool ShowPreviewEmpty => preview == null;
    public string PreviewStaleNoticeText => text.Text("engineering.preview.stale");
    public string AddressesHeader => text.Text("engineering.structure.addresses");
    public bool IsPreviewAvailable => previewAvailable;
    public bool HasPreviewFailure => preview != null && !previewAvailable;
    public string PreviewStatusText => preview == null
        ? PreviewEmptyMessage
        : previewAvailable
            ? text.Text("engineering.status.preview-ready")
            : ErrorText(preview.Result.ErrorCode, null, preview.Result.Status);
    public bool HasPreviewExpectedResult => previewHasExpectedResult;
    public string PreviewResultText => previewResultText;
    public string PreviewResultHeader => text.Text("engineering.preview.result");
    public string PreviewTargetText => previewTargetText;
    public string PreviewGoldBaseText => previewGoldBaseText;
    public string PreviewSurchargeText => previewSurchargeText;
    public string PreviewMultiplierText => previewMultiplierText;
    public string PreviewGoldFinalText => previewGoldFinalText;
    public string PreviewSourceCostText => previewSourceCostText;
    public string PreviewBlankCostText => previewBlankCostText;
    public string PreviewCarrierCostText => previewCarrierCostText;
    public string PreviewChangesHeader => text.Text("engineering.preview.changes");
    public IReadOnlyList<EngineeringPreviewChangeRow> PreviewChanges => previewChanges;
    public bool HasPreviewChanges => previewChanges.Count > 0;
    public string PreviewChangesNotice => HasPreviewChanges ? string.Empty : text.Text("engineering.preview.changes-restricted");
    public bool ShowPreviewChangesNotice => !HasPreviewChanges && preview != null && previewAvailable;
    public string PreviewTraitsHeader => text.Text("engineering.preview.predicted-traits");
    public IReadOnlyList<EngineeringTraitRow> PreviewTraits => previewTraits;
    public bool HasPreviewTraits => previewTraits.Count > 0;
    public string PreviewTraitsNotice => previewTraitsNotice;
    public bool ShowPreviewTraitsNotice => !string.IsNullOrWhiteSpace(previewTraitsNotice);
    public string PreviewUsesHeader => text.Text("engineering.preview.uses");
    public IReadOnlyList<EngineeringPreviewUseRow> PreviewUseRows => previewUseRows;
    public bool HasPreviewUseRows => previewUseRows.Count > 0;
    public string PreviewUsesNotice => previewUsesNotice;
    public bool ShowPreviewUsesNotice => !string.IsNullOrWhiteSpace(previewUsesNotice);
    public bool ShowPreviewUsesSection => HasPreviewUseRows || ShowPreviewUsesNotice;
    public string PreviewPoliciesHeader => text.Text("engineering.preview.policies");
    public IReadOnlyList<EngineeringPolicyRow> PreviewPolicies => previewPolicies;
    public bool HasPreviewPolicies => previewPolicies.Count > 0;
    public string PreviewNoPoliciesText => text.Text("engineering.preview.no-policies");
    public bool ShowPreviewNoPolicies => preview != null && previewPolicies.Count == 0;
    public bool ShowPreviewStaleNotice => previewStaleNotice;

    // ---------------------------------------------------------------- bottom / status
    public string SkillLabel
    {
        get
        {
            if (!source.SkillAvailable || !source.SkillLevel.HasValue)
                return text.Text("engineering.bottom.skill-unknown");
            string skillName = text.Text("skill.genetics.name");
            return text.Format("engineering.bottom.skill", string.Concat(skillName, " Lv.",
                source.SkillLevel.Value.ToString(CultureInfo.InvariantCulture)));
        }
    }
    public string ProfessionLabel => source.GeneEngineerActive
        ? text.Format("engineering.bottom.profession-active", FormatMultiplier((decimal)geneEngineerCostMultiplier))
        : text.Text("engineering.bottom.profession-inactive");
    public bool ProfessionActive => source.GeneEngineerActive;
    public string FeeParametersLabel => text.Format("engineering.bottom.fees",
        FormatMoney(config.ExtractionFee), FormatMoney(config.GeneEditingFee),
        FormatMoney(config.GeneEditingModificationSurcharge));
    public string ExtractionUnlockLabel => text.Format("engineering.bottom.unlock-extraction",
        RequirementFor(EngineeringWorkbenchTab.Extraction).ToString(CultureInfo.InvariantCulture),
        IsTabUnlocked(EngineeringWorkbenchTab.Extraction) ? text.Text("engineering.bottom.unlocked") : text.Text("engineering.bottom.locked"));
    public string EditingUnlockLabel => text.Format("engineering.bottom.unlock-editing",
        RequirementFor(EngineeringWorkbenchTab.Editing).ToString(CultureInfo.InvariantCulture),
        IsTabUnlocked(EngineeringWorkbenchTab.Editing) ? text.Text("engineering.bottom.unlocked") : text.Text("engineering.bottom.locked"));
    public string StatusLabel => statusMessage;
    public bool HasStatus => !string.IsNullOrWhiteSpace(statusMessage);
    public string LastErrorLabel => lastError ?? string.Empty;
    public bool HasError => !string.IsNullOrWhiteSpace(lastError);
    public EngineeringOutcome Outcome => outcome;
    public string SuccessBadgeLabel => text.Text("engineering.success.badge");
    public bool ShowSuccessBadge => successAnimationTicks > 0;
    public float SuccessBadgeOpacity => successAnimationTicks <= 0 ? 0f : (float)successAnimationTicks / SuccessAnimationDuration;
    public bool CanWrite => !closed && source.Access == EngineeringWorkbenchAccess.Available && source.CanWrite;
    public bool IsReadOnly => !CanWrite;
    public bool IsGuestReadOnly => source.Access == EngineeringWorkbenchAccess.GuestReadOnly;
    public string ReadOnlyHeader => text.Text("engineering.readonly.header");
    public string ReadOnlyReason => ReadOnlyReasonText();
    public bool ShowReadOnlyNotice => IsReadOnly;
    public bool ShowGuestNotice => source.Access == EngineeringWorkbenchAccess.GuestReadOnly;
    private bool CanWriteActive => CanWrite;
    private bool IsHostReadable => source.Access is EngineeringWorkbenchAccess.Available or EngineeringWorkbenchAccess.ReadOnly &&
        source.EngineeringSupported;
    public string ActiveTabLockLabel => IsActiveTabLocked ? LockCondition(tab) : string.Empty;

    // ---------------------------------------------------------------- lifecycle
    /// <summary>菜单关闭/销毁时清理全部未提交意图、预览与确认状态；不触发任何 Host 写入。</summary>
    internal void OnClosed()
    {
        closed = true;
        executing = false;
        confirmPending = false;
        preview = null;
        previewAvailable = false;
        previewStaleNotice = false;
        modifications.Clear();
        selectedModificationKey = null;
        activeEditAddress = null;
        extractionTarget = null;
        selectedDonorKey = null;
        selectedBlankKey = null;
        selectedTargetKey = null;
        executeConfirmationText = string.Empty;
        successAnimationTicks = 0;
        pickerEntries = Array.Empty<EngineeringPickerRow>();
        extractionRows = Array.Empty<EngineeringExtractionTargetRow>();
        drafts = Array.Empty<EngineeringModificationDraft>();
        extractionOutputOptions = Array.Empty<EngineeringOutputOption>();
        editingOutputOptions = Array.Empty<EngineeringOutputOption>();
        previewChanges = Array.Empty<EngineeringPreviewChangeRow>();
        previewTraits = Array.Empty<EngineeringTraitRow>();
        previewPolicies = Array.Empty<EngineeringPolicyRow>();
        donorSummary = string.Empty;
        blankSummary = string.Empty;
        targetSummary = string.Empty;
        validDraftCount = 0;
        invalidDraftCount = 0;
        previewHasExpectedResult = false;
        previewResultText = string.Empty;
        previewTargetText = string.Empty;
        previewGoldBaseText = string.Empty;
        previewSurchargeText = string.Empty;
        previewMultiplierText = string.Empty;
        previewGoldFinalText = string.Empty;
        previewSourceCostText = string.Empty;
        previewBlankCostText = string.Empty;
        previewCarrierCostText = string.Empty;
        previewTraitsNotice = string.Empty;
    }

    /// <summary>由更新 tick 驱动的短成功动画衰减；不阻塞/不等待事务，不影响 Host 权威状态。</summary>
    internal void AdvanceAnimation()
    {
        if (successAnimationTicks <= 0) return;
        successAnimationTicks--;
        OnPropertyChanged(nameof(SuccessBadgeOpacity));
        OnPropertyChanged(nameof(ShowSuccessBadge));
    }

    /// <summary>从权威只读源刷新；来源/版本/库存/难度等影响有效性的变化会使旧预览失效并尽量保留合法意图。</summary>
    public void Refresh()
    {
        if (closed) return;
        LoadSourceFromReader(notify: true);
    }

    private void LoadSourceFromReader(bool notify)
    {
        EngineeringViewSource next;
        try { next = sourceReader() ?? EngineeringViewSource.Unavailable(); }
        catch (Exception) { next = EngineeringViewSource.Unavailable("host.engineering.internal"); }
        bool configChanged = false;
        var live = liveConfigProvider?.Invoke();
        if (live != null && live.Valid())
        {
            configChanged = TechnologyUnlockResolver.PolicySnapshot(live.Progression) !=
                TechnologyUnlockResolver.PolicySnapshot(config.Progression);
            config = live;
        }
        string nextFingerprint = ComputeSourceFingerprint(next);
        bool changed = configChanged || !string.Equals(nextFingerprint, sourceFingerprint, StringComparison.Ordinal);
        if (changed)
        {
            bool hadPreview = preview != null || confirmPending;
            if (hadPreview) InvalidatePreview(showNotice: true, clearNotice: false);
            preview = null;
            confirmPending = false;
            source = next;
            sourceFingerprint = nextFingerprint;
            EnsureActiveTabUnlocked();
            ReconcileSelections(hadPreview);
            if (source.Access is EngineeringWorkbenchAccess.GuestReadOnly or EngineeringWorkbenchAccess.Unavailable)
            {
                successAnimationTicks = 0;
            }
        }
        else
        {
            source = next;
        }
        if (source.Access == EngineeringWorkbenchAccess.GuestReadOnly && outcome != EngineeringOutcome.Multiplayer)
        {
            outcome = EngineeringOutcome.Multiplayer;
            statusMessage = text.Text("engineering.readonly.guest");
            lastError = null;
        }
        else if (source.Access == EngineeringWorkbenchAccess.Available && outcome == EngineeringOutcome.Multiplayer)
        {
            outcome = EngineeringOutcome.None;
            statusMessage = string.Empty;
        }
        RebuildView();
        if (notify) NotifyAll();
    }

    private bool EnsureActiveTabUnlocked()
    {
        if (hasActiveTab && IsTabUnlocked(tab)) return false;
        var first = tabs.FirstOrDefault(item => IsTabUnlocked(item.Tab));
        if (first == null)
        {
            bool wasActive = hasActiveTab;
            hasActiveTab = false;
            if (wasActive)
            {
                ClearHighlights();
                ClearConfirmationOnly();
                preview = null;
                previewAvailable = false;
                previewStaleNotice = false;
                selectedDonorKey = null;
                selectedBlankKey = null;
                selectedTargetKey = null;
                extractionTarget = null;
                modifications.Clear();
                selectedModificationKey = null;
                activeEditAddress = null;
            }
            return wasActive;
        }
        bool switched = !hasActiveTab || tab != first.Tab;
        tab = first.Tab;
        hasActiveTab = true;
        if (!switched) return false;
        pickerRole = tab == EngineeringWorkbenchTab.Extraction
            ? EngineeringPickerRole.ExtractionDonor
            : EngineeringPickerRole.EditTarget;
        structureMode = EngineeringStructureViewMode.Loci;
        structureSearch = string.Empty;
        locusFilter = EngineeringLocusFilterMode.All;
        ClearHighlights();
        ClearConfirmationOnly();
        preview = null;
        previewAvailable = false;
        previewStaleNotice = false;
        selectedDonorKey = null;
        selectedBlankKey = null;
        selectedTargetKey = null;
        extractionTarget = null;
        modifications.Clear();
        selectedModificationKey = null;
        activeEditAddress = null;
        return true;
    }

    private void ReconcileSelections(bool hadPreview)
    {
        bool dropped = false;
        bool canSelectAddress = CanSelectStructureAddress();
        if (!string.IsNullOrWhiteSpace(selectedDonorKey))
        {
            var donor = FindEntry(selectedDonorKey);
            var eligibility = donor == null
                ? EngineeringEligibility.Denied(string.Empty)
                : EngineeringMaterialRules.Evaluate(donor, EngineeringPickerRole.ExtractionDonor, catalog, text);
            if (!eligibility.Available)
            {
                selectedDonorKey = null;
                if (tab == EngineeringWorkbenchTab.Extraction) pickerRole = EngineeringPickerRole.ExtractionDonor;
                dropped = true;
            }
        }
        if (!string.IsNullOrWhiteSpace(selectedBlankKey))
        {
            var blank = FindEntry(selectedBlankKey);
            var eligibility = blank == null
                ? EngineeringEligibility.Denied(string.Empty)
                : EngineeringMaterialRules.Evaluate(blank, EngineeringPickerRole.BlankCarrier, catalog, text);
            if (!eligibility.Available)
            {
                selectedBlankKey = null;
                dropped = true;
            }
        }
        if (!string.IsNullOrWhiteSpace(selectedTargetKey))
        {
            var target = FindEntry(selectedTargetKey);
            var eligibility = target == null
                ? EngineeringEligibility.Denied(string.Empty)
                : EngineeringMaterialRules.Evaluate(target, EngineeringPickerRole.EditTarget, catalog, text);
            if (!eligibility.Available)
            {
                selectedTargetKey = null;
                modifications.Clear();
                selectedModificationKey = null;
                activeEditAddress = null;
                if (tab == EngineeringWorkbenchTab.Editing) pickerRole = EngineeringPickerRole.EditTarget;
                dropped = true;
            }
        }
        if (extractionTarget is { } ext)
        {
            var donor = FindEntry(selectedDonorKey);
            if (donor?.Record == null || !canSelectAddress ||
                !EngineeringStructureBuilder.TryResolveAddress(donor.Record, catalog, ext.LocusId, ext.CopyPosition, out _))
            {
                extractionTarget = null;
                dropped = true;
            }
        }
        if (!canSelectAddress)
        {
            if (extractionTarget != null || modifications.Count > 0)
            {
                extractionTarget = null;
                modifications.Clear();
                selectedModificationKey = null;
                activeEditAddress = null;
                dropped = true;
            }
        }
        else if (modifications.Count > 0)
        {
            var target = FindEntry(selectedTargetKey);
            for (int i = modifications.Count - 1; i >= 0; i--)
            {
                var state = modifications[i];
                bool addressValid = target?.Record != null &&
                    EngineeringStructureBuilder.TryResolveAddress(target.Record, catalog, state.LocusId, state.CopyPosition, out _);
                if (!addressValid)
                {
                    modifications.RemoveAt(i);
                    dropped = true;
                    if (string.Equals(selectedModificationKey, state.Key, StringComparison.Ordinal))
                        selectedModificationKey = null;
                    continue;
                }
                if (!string.IsNullOrWhiteSpace(state.CarrierKey))
                {
                    var carrier = FindEntry(state.CarrierKey);
                    bool carrierUsable = carrier != null && EngineeringMaterialRules.Evaluate(carrier,
                        EngineeringPickerRole.LegalCarrier, catalog, text,
                        CarrierContextFor(state.LocusId, state.CopyPosition)).Available;
                    if (!carrierUsable)
                    {
                        state.CarrierKey = null;
                        dropped = true;
                    }
                }
            }
            if (!string.IsNullOrWhiteSpace(selectedModificationKey) &&
                !modifications.Any(item => string.Equals(item.Key, selectedModificationKey, StringComparison.Ordinal)))
                selectedModificationKey = modifications.Count > 0 ? modifications[^1].Key : null;
            if (activeEditAddress is { } active &&
                !modifications.Any(item => string.Equals(item.Key,
                    string.Concat(active.LocusId, ":", active.CopyPosition.ToString(CultureInfo.InvariantCulture)), StringComparison.Ordinal)))
                activeEditAddress = null;
        }
        if (dropped)
        {
            if (previewStaleNotice || hadPreview)
                statusMessage = text.Text("engineering.status.selection-removed");
            else if (outcome != EngineeringOutcome.Success)
                statusMessage = text.Text("engineering.status.selection-removed");
        }
    }

    // ---------------------------------------------------------------- navigation / filters
    public void SelectTab(EngineeringTabOption? option)
    {
        if (closed || option == null) return;
        if (!IsTabUnlocked(option.Tab) || option.Locked) return;
        if (hasActiveTab && tab == option.Tab) return;
        tab = option.Tab;
        hasActiveTab = true;
        pickerRole = tab == EngineeringWorkbenchTab.Extraction
            ? EngineeringPickerRole.ExtractionDonor
            : EngineeringPickerRole.EditTarget;
        structureMode = EngineeringStructureViewMode.Loci;
        structureSearch = string.Empty;
        locusFilter = EngineeringLocusFilterMode.All;
        ClearHighlights();
        ClearConfirmationOnly();
        preview = null;
        previewAvailable = false;
        previewStaleNotice = false;
        RebuildView();
        NotifyAll();
    }

    public void SelectStructureView(EngineeringStructureViewOption? option)
    {
        if (closed || option == null) return;
        structureMode = option.Mode;
        if (structureMode != EngineeringStructureViewMode.Loci) locusFilter = EngineeringLocusFilterMode.All;
        RebuildView();
        NotifyStructure();
    }

    public void SelectLocusFilter(EngineeringLocusFilterOption? option)
    {
        if (closed || option == null) return;
        if (locusFilter == option.Mode) return;
        locusFilter = option.Mode;
        RebuildStructure();
        RebuildStructureOptions();
        NotifyStructure();
    }

    public void SelectPickerRole(EngineeringPickerRoleOption? option)
    {
        if (closed || option == null) return;
        if (!RoleAvailableForTab(option.Role)) return;
        pickerRole = option.Role;
        RebuildPicker();
        RebuildPickerOptions();
        NotifyPicker();
    }

    public void SelectSourceFilter(EngineeringSourceFilterOption? option)
    {
        if (closed || option == null) return;
        if (sourceFilter == option.Filter) return;
        sourceFilter = option.Filter;
        RebuildPicker();
        RebuildPickerOptions();
        NotifyPicker();
    }

    public void ToggleShowUnavailable()
    {
        if (closed) return;
        showUnavailable = !showUnavailable;
        RebuildPicker();
        OnPropertyChanged(nameof(ShowUnavailableLabel));
        OnPropertyChanged(nameof(PickerEntries));
        OnPropertyChanged(nameof(IsPickerEmpty));
        OnPropertyChanged(nameof(PickerEntriesHeader));
        OnPropertyChanged(nameof(PickerSectionHeader));
    }

    // ---------------------------------------------------------------- selection
    public void SelectEntry(EngineeringPickerRow? row)
    {
        if (closed || row == null) return;
        var entry = FindEntry(row.EntryKey);
        if (entry == null)
        {
            SetError(text.Text("engineering.status.selection-removed"));
            return;
        }
        if (!row.Available || !row.CanSelect)
        {
            SetError(!string.IsNullOrWhiteSpace(row.StatusLabel)
                ? row.StatusLabel
                : text.Text("engineering.error.failed"));
            return;
        }
        switch (pickerRole)
        {
            case EngineeringPickerRole.ExtractionDonor:
                SelectDonor(entry);
                break;
            case EngineeringPickerRole.BlankCarrier:
                SelectBlank(entry);
                break;
            case EngineeringPickerRole.EditTarget:
                SelectEditTarget(entry);
                break;
            case EngineeringPickerRole.LegalCarrier:
                AssignCarrierToActive(entry);
                break;
        }
    }

    private void SelectDonor(EngineeringMaterialEntry entry)
    {
        var eligibility = EngineeringMaterialRules.Evaluate(entry, EngineeringPickerRole.ExtractionDonor, catalog, text);
        if (!eligibility.Available)
        {
            SetError(eligibility.Reason ?? text.Text("engineering.error.failed"));
            return;
        }
        bool changed = !string.Equals(selectedDonorKey, entry.Key, StringComparison.Ordinal);
        if (!changed)
        {
            lastError = null;
            RebuildView();
            NotifyAll();
            return;
        }
        selectedDonorKey = entry.Key;
        extractionTarget = null;
        if (highlightedLocusIds.Count > 0 || highlightedChromosome != null || highlightedEffectIds.Count > 0)
            ClearHighlights();
        InvalidatePreview(showNotice: true, clearNotice: false);
        lastError = null;
        outcome = EngineeringOutcome.Info;
        statusMessage = text.Text("engineering.status.donor-selected");
        SafePlay("button_click");
        RebuildView();
        NotifyAll();
    }

    private void SelectBlank(EngineeringMaterialEntry entry)
    {
        var eligibility = EngineeringMaterialRules.Evaluate(entry, EngineeringPickerRole.BlankCarrier, catalog, text);
        if (!eligibility.Available)
        {
            SetError(eligibility.Reason ?? text.Text("engineering.error.blank_carrier_insufficient"));
            return;
        }
        selectedBlankKey = entry.Key;
        InvalidatePreview(showNotice: true, clearNotice: false);
        lastError = null;
        outcome = EngineeringOutcome.Info;
        statusMessage = text.Text("engineering.status.blank-selected");
        SafePlay("button_click");
        RebuildView();
        NotifyAll();
    }

    public void SelectBlankAuto()
    {
        if (closed) return;
        if (selectedBlankKey == null) return;
        selectedBlankKey = null;
        InvalidatePreview(showNotice: true, clearNotice: false);
        lastError = null;
        outcome = EngineeringOutcome.Info;
        statusMessage = text.Text("engineering.plan.blank-auto");
        SafePlay("button_click");
        RebuildView();
        NotifyAll();
    }

    private void SelectEditTarget(EngineeringMaterialEntry entry)
    {
        var eligibility = EngineeringMaterialRules.Evaluate(entry, EngineeringPickerRole.EditTarget, catalog, text);
        if (!eligibility.Available)
        {
            SetError(eligibility.Reason ?? text.Text("engineering.error.target_changed"));
            return;
        }
        bool changed = !string.Equals(selectedTargetKey, entry.Key, StringComparison.Ordinal);
        if (!changed)
        {
            lastError = null;
            RebuildView();
            NotifyAll();
            return;
        }
        selectedTargetKey = entry.Key;
        modifications.Clear();
        selectedModificationKey = null;
        activeEditAddress = null;
        pickerRole = EngineeringPickerRole.LegalCarrier;
        if (highlightedLocusIds.Count > 0 || highlightedChromosome != null || highlightedEffectIds.Count > 0)
            ClearHighlights();
        InvalidatePreview(showNotice: true, clearNotice: false);
        lastError = null;
        outcome = EngineeringOutcome.Info;
        statusMessage = text.Text("engineering.status.target-selected");
        SafePlay("button_click");
        RebuildView();
        NotifyAll();
    }

    private void AssignCarrierToActive(EngineeringMaterialEntry entry)
    {
        if (tab != EngineeringWorkbenchTab.Editing || string.IsNullOrWhiteSpace(selectedTargetKey) ||
            modifications.Count == 0)
        {
            SetError(text.Text("engineering.status.select-address-first"));
            return;
        }
        string key = !string.IsNullOrWhiteSpace(selectedModificationKey)
            ? selectedModificationKey!
            : modifications[^1].Key;
        var state = modifications.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.Ordinal));
        if (state == null)
        {
            SetError(text.Text("engineering.status.select-address-first"));
            return;
        }
        var context = CarrierContextFor(state.LocusId, state.CopyPosition);
        var eligibility = EngineeringMaterialRules.Evaluate(entry, EngineeringPickerRole.LegalCarrier, catalog, text, context);
        if (!eligibility.Available)
        {
            SetError(eligibility.Reason ?? text.Text("engineering.error.carrier_invalid"));
            return;
        }
        int usedElsewhere = CountCarrierUsageExcluding(entry.Key, state.Key);
        if (usedElsewhere + 1 > entry.Quantity)
        {
            SetError(text.Format("engineering.draft.reason.carrier-quantity",
                (usedElsewhere + 1).ToString(CultureInfo.InvariantCulture),
                entry.Quantity.ToString(CultureInfo.InvariantCulture)));
            return;
        }
        state.CarrierKey = entry.Key;
        activeEditAddress = new EngineeringAddressKey(state.LocusId, state.CopyPosition);
        InvalidatePreview(showNotice: true, clearNotice: false);
        lastError = null;
        outcome = EngineeringOutcome.Info;
        statusMessage = eligibility.Unverified
            ? text.Text("engineering.status.carrier-unverified-selected")
            : text.Text("engineering.status.carrier-assigned");
        SafePlay("button_click");
        RebuildView();
        NotifyAll();
    }

    private int CountCarrierUsageExcluding(string carrierKey, string? excludeDraftKey)
    {
        int count = 0;
        foreach (var evaluation in EvaluateDrafts())
        {
            if (!evaluation.Valid) continue;
            if (excludeDraftKey != null && string.Equals(evaluation.State.Key, excludeDraftKey, StringComparison.Ordinal))
                continue;
            if (evaluation.Carrier != null && string.Equals(evaluation.Carrier.Key, carrierKey, StringComparison.Ordinal))
                count++;
        }
        return count;
    }

    // ---------------------------------------------------------------- structure interactions
    public void SelectChromosome(EngineeringChromosomeRow? row)
    {
        if (closed || row == null) return;
        highlightedChromosome = row.ChromosomeNumber;
        highlightedHomolog = row.HomologIndex;
        RebuildStructure();
        NotifyStructure();
    }

    public void LocateLocusChromosome(EngineeringLocusRow? row)
    {
        if (closed || row == null) return;
        if (!row.CanLocateChromosome)
        {
            SetError(text.Text("engineering.structure.chromosomes.restricted"));
            return;
        }
        structureMode = EngineeringStructureViewMode.Chromosomes;
        highlightedChromosome = row.Chromosome;
        highlightedHomolog = null;
        highlightedLocusIds = new HashSet<string>(StringComparer.Ordinal) { row.LocusId };
        RebuildView();
        NotifyStructure();
    }

    public void SelectLocusRow(EngineeringLocusRow? row)
    {
        if (closed || row == null) return;
        highlightedLocusIds = new HashSet<string>(StringComparer.Ordinal) { row.LocusId };
        RebuildStructure();
        NotifyStructure();
    }

    public void SelectLocusAddress(EngineeringAddressRow? row)
    {
        if (closed || row == null) return;
        if (!row.CanSelect)
        {
            SetError(string.IsNullOrWhiteSpace(row.UnavailableReason)
                ? text.Text("engineering.structure.selection-restricted")
                : row.UnavailableReason);
            return;
        }
        if (!CanSelectStructureAddress())
        {
            SetError(text.Text("engineering.error.structure_restricted"));
            return;
        }
        if (tab == EngineeringWorkbenchTab.Extraction)
        {
            if (string.IsNullOrWhiteSpace(selectedDonorKey))
            {
                SetError(text.Text("engineering.plan.extraction-empty"));
                return;
            }
            var target = new EngineeringAddressKey(row.LocusId, row.CopyPosition);
            bool replaced = extractionTarget is { } existing && existing != target;
            extractionTarget = target;
            InvalidatePreview(showNotice: true, clearNotice: false);
            lastError = null;
            outcome = EngineeringOutcome.Info;
            statusMessage = replaced
                ? text.Text("engineering.status.target-replaced")
                : text.Text("engineering.status.target-selected");
            ActiveSound("button_click");
            RebuildView();
            NotifyAll();
        }
        else
        {
            if (string.IsNullOrWhiteSpace(selectedTargetKey))
            {
                SetError(text.Text("engineering.plan.modifications-empty"));
                return;
            }
            string key = string.Concat(row.LocusId, ":", row.CopyPosition.ToString(CultureInfo.InvariantCulture));
            var state = modifications.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.Ordinal));
            bool isNew = state == null;
            if (isNew)
            {
                state = new ModificationState { LocusId = row.LocusId, CopyPosition = row.CopyPosition };
                modifications.Add(state);
            }
            selectedModificationKey = state!.Key;
            activeEditAddress = new EngineeringAddressKey(state.LocusId, state.CopyPosition);
            pickerRole = EngineeringPickerRole.LegalCarrier;
            string? autoMatchStatus = null;
            if (isNew || string.IsNullOrWhiteSpace(state.CarrierKey))
            {
                var auto = AutoMatchCarrier(state.LocusId, state.CopyPosition, state.Key);
                if (auto.Entry != null)
                {
                    state.CarrierKey = auto.Entry.Key;
                    autoMatchStatus = text.Text("engineering.status.carrier-auto");
                }
                else
                {
                    autoMatchStatus = auto.RequiresManual
                        ? text.Text("engineering.status.carrier-manual")
                        : text.Text("engineering.status.carrier-none");
                }
            }
            InvalidatePreview(showNotice: true, clearNotice: false);
            lastError = null;
            outcome = EngineeringOutcome.Info;
            statusMessage = autoMatchStatus ?? text.Text("engineering.status.address-selected");
            SafePlay("button_click");
            RebuildView();
            NotifyAll();
        }
    }

    private (EngineeringMaterialEntry? Entry, bool RequiresManual) AutoMatchCarrier(string locusId, int copyPosition,
        string? excludeDraftKey)
    {
        var context = CarrierContextFor(locusId, copyPosition);
        if (context == null) return (null, false);
        var candidates = new List<EngineeringMaterialEntry>();
        bool hasUnverified = false;
        foreach (var entry in source.Entries)
        {
            var eligibility = EngineeringMaterialRules.Evaluate(entry, EngineeringPickerRole.LegalCarrier, catalog, text, context);
            if (!eligibility.Available) continue;
            if (eligibility.Unverified)
            {
                hasUnverified = true;
                continue;
            }
            int used = CountCarrierUsageExcluding(entry.Key, excludeDraftKey);
            if (used >= entry.Quantity) continue;
            if (!candidates.Any(item => string.Equals(item.Key, entry.Key, StringComparison.Ordinal)))
                candidates.Add(entry);
        }
        // 多个已确认候选同样必须手动选择，不能误报为“没有合法载体”。
        return candidates.Count == 1 ? (candidates[0], hasUnverified) : (null, hasUnverified || candidates.Count > 1);
    }

    public void SelectModification(EngineeringModificationDraft? draft)
    {
        if (closed || draft == null) return;
        var state = modifications.FirstOrDefault(item => string.Equals(item.Key, draft.Key, StringComparison.Ordinal));
        if (state == null) return;
        selectedModificationKey = state.Key;
        activeEditAddress = new EngineeringAddressKey(state.LocusId, state.CopyPosition);
        pickerRole = EngineeringPickerRole.LegalCarrier;
        RebuildView();
        NotifyAll();
    }

    public void RemoveModification(EngineeringModificationDraft? draft)
    {
        if (closed || draft == null) return;
        var state = modifications.FirstOrDefault(item => string.Equals(item.Key, draft.Key, StringComparison.Ordinal));
        if (state == null) return;
        modifications.Remove(state);
        if (string.Equals(selectedModificationKey, state.Key, StringComparison.Ordinal))
            selectedModificationKey = modifications.Count > 0 ? modifications[^1].Key : null;
        if (activeEditAddress is { } active && string.Equals(
            string.Concat(active.LocusId, ":", active.CopyPosition.ToString(CultureInfo.InvariantCulture)),
            state.Key, StringComparison.Ordinal))
            activeEditAddress = modifications.Count > 0
                ? new EngineeringAddressKey(modifications[^1].LocusId, modifications[^1].CopyPosition)
                : null;
        InvalidatePreview(showNotice: true, clearNotice: false);
        lastError = null;
        SafePlay("button_click");
        RebuildView();
        NotifyAll();
    }

    public void ClearModifications()
    {
        if (closed) return;
        if (modifications.Count == 0) return;
        modifications.Clear();
        selectedModificationKey = null;
        activeEditAddress = null;
        InvalidatePreview(showNotice: true, clearNotice: false);
        lastError = null;
        SafePlay("button_click");
        RebuildView();
        NotifyAll();
    }

    public void RemoveExtractionTarget(EngineeringExtractionTargetRow? row)
    {
        if (closed || row == null || extractionTarget == null) return;
        if (!string.Equals(extractionTarget.Value.LocusId, row.LocusId, StringComparison.Ordinal) ||
            extractionTarget.Value.CopyPosition != row.CopyPosition) return;
        extractionTarget = null;
        InvalidatePreview(showNotice: true, clearNotice: false);
        lastError = null;
        SafePlay("button_click");
        RebuildView();
        NotifyAll();
    }

    public void ClearExtractionList()
    {
        if (closed || extractionTarget == null) return;
        extractionTarget = null;
        InvalidatePreview(showNotice: true, clearNotice: false);
        lastError = null;
        SafePlay("button_click");
        RebuildView();
        NotifyAll();
    }

    public void LocateTraitLoci(EngineeringTraitRow? row)
    {
        if (closed || row == null) return;
        if (!row.CanLocateLoci || row.RelatedLocusIds.Count == 0)
        {
            SetError(text.Text("codex.state.restricted"));
            return;
        }
        structureMode = EngineeringStructureViewMode.Loci;
        highlightedLocusIds = new HashSet<string>(row.RelatedLocusIds, StringComparer.Ordinal);
        highlightedChromosome = null;
        highlightedHomolog = null;
        highlightedEffectIds = new HashSet<string>(StringComparer.Ordinal);
        lastError = null;
        outcome = EngineeringOutcome.Info;
        statusMessage = text.Text("engineering.status.located-trait-loci");
        RebuildView();
        NotifyStructure();
    }

    public void LocateLocusTraits(EngineeringLocusRow? row)
    {
        if (closed || row == null) return;
        if (!row.CanLocateTraits)
        {
            SetError(text.Text("codex.state.restricted"));
            return;
        }
        var schema = catalog?.Schemas.FirstOrDefault(item => item?.Identity == SelectedStructureEntry()?.Record?.Material.Identity.Schema);
        var speciesId = SelectedStructureEntry()?.SpeciesId;
        if (catalog == null || schema == null || string.IsNullOrWhiteSpace(speciesId))
        {
            SetError(text.Text("codex.state.restricted"));
            return;
        }
        var effectIds = EngineeringStructureBuilder.RelatedTraitIds(catalog, schema, speciesId!, row.LocusId);
        if (effectIds.Count == 0)
        {
            SetError(text.Text("codex.state.restricted"));
            return;
        }
        structureMode = EngineeringStructureViewMode.Traits;
        highlightedEffectIds = new HashSet<string>(effectIds, StringComparer.Ordinal);
        highlightedLocusIds = new HashSet<string>(StringComparer.Ordinal) { row.LocusId };
        highlightedChromosome = null;
        highlightedHomolog = null;
        lastError = null;
        outcome = EngineeringOutcome.Info;
        statusMessage = text.Text("engineering.status.located-locus-traits");
        RebuildView();
        NotifyStructure();
    }

    public void SelectOutput(EngineeringOutputOption? option)
    {
        if (closed || option == null) return;
        if (!option.Available)
        {
            SetError(string.IsNullOrWhiteSpace(option.Reason) ? text.Text("engineering.error.output_invalid") : option.Reason);
            return;
        }
        if (tab == EngineeringWorkbenchTab.Extraction)
        {
            if (option.Mode == EngineeringOutputMode.Auto) return;
            if (extractionOutput == option.Mode) return;
            extractionOutput = option.Mode;
        }
        else
        {
            if (editingOutput == option.Mode) return;
            editingOutput = option.Mode;
        }
        InvalidatePreview(showNotice: true, clearNotice: false);
        lastError = null;
        SafePlay("button_click");
        RebuildView();
        NotifyAll();
    }

    // ---------------------------------------------------------------- preview
    public void Preview()
    {
        if (closed || executing) return;
        if (!IsHostReadable)
        {
            SetOutcomeError(EngineeringOutcome.Unavailable, ReadOnlyReasonText());
            return;
        }
        if (IsActiveTabLocked)
        {
            SetOutcomeError(EngineeringOutcome.Locked, LockCondition(tab));
            return;
        }
        if (!TryBuildRequest(out var request, out string? error, out EngineeringOutcome outcomeCode))
        {
            SetOutcomeError(outcomeCode, error ?? text.Text("engineering.error.invalid_request"));
            return;
        }
        HostEngineeringPreviewResult result;
        try { result = operations.Preview(request); }
        catch (Exception)
        {
            result = new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable, "host.engineering.internal");
        }
        bool available = result != null && result.Status == HostEngineeringPreviewStatus.Available &&
            result.Unlocked && !string.IsNullOrWhiteSpace(result.PlanToken);
        if (result == null)
            result = new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable, "host.engineering.internal");
        preview = new PreviewState(tab, request, result, ComputeInputFingerprint(), available);
        previewAvailable = available;
        confirmPending = false;
        previewStaleNotice = false;
        if (available)
        {
            outcome = EngineeringOutcome.Info;
            lastError = null;
            statusMessage = text.Text("engineering.status.preview-ready");
            SafePlay("button_click");
        }
        else
        {
            var mapped = MapPreviewFailure(result, out var category);
            outcome = category;
            lastError = mapped;
            statusMessage = text.Text("engineering.status.preview-blocked");
            SafePlay("cancel");
        }
        RebuildView();
        NotifyAll();
    }

    public void BeginExecute()
    {
        if (closed) return;
        if (executing)
        {
            return;
        }
        LoadSourceFromReader(notify: false);
        if (!CanWrite)
        {
            SetOutcomeError(source.Access == EngineeringWorkbenchAccess.GuestReadOnly
                ? EngineeringOutcome.Multiplayer
                : source.Access == EngineeringWorkbenchAccess.Unavailable
                    ? EngineeringOutcome.Unavailable
                    : EngineeringOutcome.Failure, ReadOnlyReasonText());
            return;
        }
        if (IsActiveTabLocked)
        {
            SetOutcomeError(EngineeringOutcome.Locked, LockCondition(tab));
            return;
        }
        if (!PreviewStillValid())
        {
            ClearPreviewWithStaleNotice();
            return;
        }
        confirmPending = true;
        executeConfirmationText = BuildConfirmationText(preview!.Result);
        lastError = null;
        outcome = EngineeringOutcome.Info;
        statusMessage = text.Text("engineering.status.confirm-required");
        SafePlay("button_click");
        RebuildView();
        NotifyAll();
    }

    public void CancelExecute()
    {
        if (closed || !confirmPending) return;
        confirmPending = false;
        executeConfirmationText = string.Empty;
        outcome = EngineeringOutcome.Info;
        statusMessage = text.Text("engineering.status.confirm-cancelled");
        SafePlay("cancel");
        RebuildView();
        NotifyAll();
    }

    public void ConfirmExecute()
    {
        if (closed) return;
        if (executing) return;
        LoadSourceFromReader(notify: false);
        if (!CanWrite)
        {
            SetOutcomeError(source.Access == EngineeringWorkbenchAccess.GuestReadOnly
                ? EngineeringOutcome.Multiplayer
                : source.Access == EngineeringWorkbenchAccess.Unavailable
                    ? EngineeringOutcome.Unavailable
                    : EngineeringOutcome.Failure, ReadOnlyReasonText());
            return;
        }
        if (IsActiveTabLocked)
        {
            SetOutcomeError(EngineeringOutcome.Locked, LockCondition(tab));
            return;
        }
        if (preview == null || !PreviewStillValid())
        {
            if (previewStaleNotice || preview == null && confirmPending)
            {
                ClearPreviewWithStaleNotice();
                return;
            }
            SetOutcomeError(EngineeringOutcome.Failure, text.Text("engineering.error.confirmation_required"));
            return;
        }
        if (!confirmPending)
        {
            SetOutcomeError(EngineeringOutcome.Failure, text.Text("engineering.error.confirmation_required"));
            return;
        }
        var active = preview!;
        var executeRequest = active.Request with
        {
            ExpectedGoldCost = active.Result.GoldCost,
            ExpectedPlanToken = active.Result.PlanToken
        };
        executing = true;
        confirmPending = false;
        OnPropertyChanged(nameof(IsExecuting));
        OnPropertyChanged(nameof(ShowExecuteConfirmation));
        OnPropertyChanged(nameof(CanRequestExecute));
        HostEngineeringOperationResult? result = null;
        try
        {
            result = operations.Execute(executeRequest);
        }
        catch (Exception)
        {
            result = new HostEngineeringOperationResult(HostOperationStatus.Unavailable, "host.engineering.internal");
        }
        executing = false;
        preview = null;
        previewAvailable = false;
        previewStaleNotice = false;
        executeConfirmationText = string.Empty;
        bool success = result != null &&
            result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused;
        if (success)
        {
            ClearSubmittedPlan(active.Tab);
            LoadSourceWithoutNotify();
            outcome = EngineeringOutcome.Success;
            lastError = null;
            statusMessage = text.Text(result!.Status == HostOperationStatus.Reused
                ? "engineering.status.success_reused"
                : "engineering.status.success");
            successAnimationTicks = SuccessAnimationDuration;
            SafePlay("purchase");
        }
        else
        {
            string? errorCode = result?.ErrorCode;
            var mapped = MapOperationFailure(result, out var category);
            LoadSourceWithoutNotify();
            outcome = category;
            lastError = mapped;
            statusMessage = text.Text("engineering.status.failed");
            if (errorCode is "host.engineering.plan_changed" or "host.engineering.preview_stale"
                or "host.engineering.stale_revision" or "host.request.conflict")
                previewStaleNotice = true;
            SafePlay("cancel");
        }
        RebuildView();
        NotifyAll();
    }

    private void LoadSourceWithoutNotify()
    {
        EngineeringViewSource next;
        try { next = sourceReader() ?? EngineeringViewSource.Unavailable(); }
        catch (Exception) { next = EngineeringViewSource.Unavailable("host.engineering.internal"); }
        string nextFingerprint = ComputeSourceFingerprint(next);
        if (!string.Equals(nextFingerprint, sourceFingerprint, StringComparison.Ordinal))
        {
            source = next;
            sourceFingerprint = nextFingerprint;
            ReconcileSelections(hadPreview: false);
        }
        else source = next;
    }

    private void ClearSubmittedPlan(EngineeringWorkbenchTab submittedTab)
    {
        preview = null;
        previewAvailable = false;
        confirmPending = false;
        executeConfirmationText = string.Empty;
        if (submittedTab == EngineeringWorkbenchTab.Extraction)
        {
            selectedDonorKey = null;
            selectedBlankKey = null;
            extractionTarget = null;
            extractionOutput = EngineeringOutputMode.Backpack;
            pickerRole = EngineeringPickerRole.ExtractionDonor;
        }
        else
        {
            selectedTargetKey = null;
            modifications.Clear();
            selectedModificationKey = null;
            activeEditAddress = null;
            editingOutput = EngineeringOutputMode.Auto;
            pickerRole = EngineeringPickerRole.EditTarget;
        }
        structureMode = EngineeringStructureViewMode.Loci;
        structureSearch = string.Empty;
        locusFilter = EngineeringLocusFilterMode.All;
        ClearHighlights();
    }

    private bool PreviewStillValid()
    {
        if (preview == null || !preview.Available || preview.Tab != tab) return false;
        if (preview.Result.Status != HostEngineeringPreviewStatus.Available || !preview.Result.Unlocked ||
            string.IsNullOrWhiteSpace(preview.Result.PlanToken)) return false;
        return string.Equals(ComputeInputFingerprint(), preview.Fingerprint, StringComparison.Ordinal);
    }

    private void ClearPreviewWithStaleNotice()
    {
        preview = null;
        previewAvailable = false;
        confirmPending = false;
        executeConfirmationText = string.Empty;
        previewStaleNotice = true;
        outcome = EngineeringOutcome.PreviewStale;
        lastError = text.Text("engineering.preview.stale");
        statusMessage = text.Text("engineering.status.invalidated");
        SafePlay("cancel");
        RebuildView();
        NotifyAll();
    }

    private void InvalidatePreview(bool showNotice, bool clearNotice)
    {
        bool had = preview != null || confirmPending;
        preview = null;
        previewAvailable = false;
        confirmPending = false;
        executeConfirmationText = string.Empty;
        if (had && showNotice) previewStaleNotice = true;
        if (clearNotice) previewStaleNotice = false;
    }

    private void ClearConfirmationOnly()
    {
        confirmPending = false;
        executeConfirmationText = string.Empty;
    }

    private bool TryBuildRequest(out HostEngineeringRequest request, out string? error,
        out EngineeringOutcome outcomeCode)
    {
        request = null!;
        error = null;
        outcomeCode = EngineeringOutcome.Failure;
        if (!CanSelectStructureAddress())
        {
            error = text.Text("engineering.error.structure_restricted");
            outcomeCode = EngineeringOutcome.Failure;
            return false;
        }
        string requestId = "eng-preview-" + Guid.NewGuid().ToString("N");
        var visibility = EngineeringContent.HostVisibilityFor(source.Difficulty);
        if (tab == EngineeringWorkbenchTab.Extraction)
        {
            var donor = FindEntry(selectedDonorKey);
            if (donor == null)
            {
                error = text.Text("engineering.plan.extraction-empty");
                return false;
            }
            var donorEligibility = EngineeringMaterialRules.Evaluate(donor, EngineeringPickerRole.ExtractionDonor, catalog, text);
            if (!donorEligibility.Available)
            {
                error = donorEligibility.Reason ?? text.Text("engineering.error.source_changed");
                return false;
            }
            if (extractionTarget is not { } target)
            {
                error = text.Text("engineering.plan.extraction-empty");
                return false;
            }
            if (!EngineeringStructureBuilder.TryResolveAddress(donor.Record, catalog, target.LocusId, target.CopyPosition, out _))
            {
                error = text.Text("engineering.error.structure_invalid");
                return false;
            }
            if (!TryResolveCarrierDefinition(out var definition, out string? definitionError))
            {
                error = definitionError ?? text.Text("engineering.error.blank_carrier_insufficient");
                return false;
            }
            var blank = selectedBlankKey == null ? null : FindEntry(selectedBlankKey);
            if (selectedBlankKey != null && (blank == null ||
                !EngineeringMaterialRules.Evaluate(blank, EngineeringPickerRole.BlankCarrier, catalog, text).Available))
            {
                error = text.Text("engineering.error.blank_carrier_insufficient");
                outcomeCode = EngineeringOutcome.InsufficientMaterials;
                return false;
            }
            if (extractionOutput == EngineeringOutputMode.GeneBank && !source.GeneBankOutputSupported)
            {
                error = text.Text("engineering.error.output_invalid");
                return false;
            }
            if (extractionOutput == EngineeringOutputMode.Auto)
            {
                error = text.Text("engineering.error.output_invalid");
                return false;
            }
            request = new HostEngineeringRequest(
                RequestId: requestId,
                Operation: HostEngineeringOperation.Extraction,
                ExpectedCoreRevision: source.CoreRevision,
                Source: donor.Slot,
                Role: donor.RoleFor(EngineeringPickerRole.ExtractionDonor) ?? string.Empty,
                LocusId: target.LocusId,
                CopyPosition: target.CopyPosition,
                CarrierDefinitionId: definition.Id,
                Replacements: null,
                BlankCarrier: blank?.Slot,
                Output: OutputRef(extractionOutput),
                Visibility: visibility);
            return true;
        }
        else
        {
            var targetEntry = FindEntry(selectedTargetKey);
            if (targetEntry == null)
            {
                error = text.Text("engineering.plan.modifications-empty");
                return false;
            }
            var targetEligibility = EngineeringMaterialRules.Evaluate(targetEntry, EngineeringPickerRole.EditTarget, catalog, text);
            if (!targetEligibility.Available)
            {
                error = targetEligibility.Reason ?? text.Text("engineering.error.target_changed");
                return false;
            }
            var evaluations = EvaluateDrafts();
            var valid = evaluations.Where(item => item.Valid && item.Carrier != null).ToArray();
            if (valid.Length == 0)
            {
                error = text.Text("engineering.plan.modifications-empty");
                return false;
            }
            if (editingOutput == EngineeringOutputMode.GeneBank && !source.GeneBankOutputSupported)
            {
                error = text.Text("engineering.error.output_invalid");
                return false;
            }
            var replacements = valid.Select(item => new HostEngineeringReplacement(item.State.LocusId,
                item.State.CopyPosition, item.Carrier!.Slot)).ToArray();
            request = new HostEngineeringRequest(
                RequestId: requestId,
                Operation: HostEngineeringOperation.GeneEditing,
                ExpectedCoreRevision: source.CoreRevision,
                Source: targetEntry.Slot,
                Role: targetEntry.RoleFor(EngineeringPickerRole.EditTarget) ?? string.Empty,
                Replacements: replacements,
                Output: OutputRef(editingOutput),
                Visibility: visibility);
            return true;
        }
    }

    private HostEngineeringSlotRef? OutputRef(EngineeringOutputMode mode) => mode switch
    {
        EngineeringOutputMode.Backpack => new HostEngineeringSlotRef("player", string.Empty),
        EngineeringOutputMode.GeneBank => new HostEngineeringSlotRef("gene-bank", string.Empty),
        _ => null
    };

    private bool TryResolveCarrierDefinition(out InheritanceCarrierDefinition definition, out string? error)
    {
        definition = null!;
        error = null;
        var definitions = catalog?.InheritanceCarriers?
            .Where(item => item != null && !string.IsNullOrWhiteSpace(item.Id))
            .OrderBy(item => item.Id, StringComparer.Ordinal).ToArray() ?? Array.Empty<InheritanceCarrierDefinition>();
        if (definitions.Length == 0)
        {
            error = text.Text("engineering.error.capability_unavailable");
            return false;
        }
        if (!string.IsNullOrWhiteSpace(selectedBlankKey))
        {
            var blank = FindEntry(selectedBlankKey);
            if (blank == null)
            {
                error = text.Text("engineering.error.blank_carrier_insufficient");
                return false;
            }
            var match = definitions.FirstOrDefault(item =>
                string.Equals(item.BlankResourceId, blank.ItemId, StringComparison.Ordinal));
            if (match == null)
            {
                error = text.Text("engineering.error.blank_carrier_insufficient");
                return false;
            }
            definition = match;
            return true;
        }
        foreach (var candidate in definitions)
        {
            bool held = source.Entries.Any(entry => entry.Kind == EngineeringMaterialKind.BlankCarrier &&
                !entry.FromGeneBank && string.Equals(entry.ItemId, candidate.BlankResourceId, StringComparison.Ordinal) &&
                string.IsNullOrWhiteSpace(entry.UnavailableReason) && entry.Quantity > 0);
            if (held)
            {
                definition = candidate;
                return true;
            }
        }
        definition = definitions[0];
        return true;
    }

    private string BuildConfirmationText(HostEngineeringPreviewResult result)
    {
        var parts = new List<string>
        {
            text.Format("engineering.preview.confirm", FormatMoney(result.GoldCost)),
            text.Format("engineering.preview.confirm-cost",
                FormatMoney(result.GoldCost),
                result.SourceMaterialCost.ToString(CultureInfo.InvariantCulture),
                result.BlankCarrierCost.ToString(CultureInfo.InvariantCulture),
                result.LoadedCarrierCost.ToString(CultureInfo.InvariantCulture))
        };
        if (result.TargetSlot != null)
            parts.Add(text.Format("engineering.preview.target", FormatTarget(result.TargetSlot)));
        return string.Join("\n", parts);
    }

    // ---------------------------------------------------------------- helper lookups / evaluation
    private EngineeringMaterialEntry? FindEntry(string? key)
    {
        if (string.IsNullOrWhiteSpace(key)) return null;
        return source.Entries.FirstOrDefault(entry => entry != null &&
            string.Equals(entry.Key, key, StringComparison.Ordinal));
    }

    private EngineeringMaterialEntry? SelectedStructureEntry()
    {
        if (closed) return null;
        return tab == EngineeringWorkbenchTab.Extraction
            ? FindEntry(selectedDonorKey)
            : FindEntry(selectedTargetKey);
    }

    private bool CanSelectStructureAddress()
    {
        if (source.Access is EngineeringWorkbenchAccess.GuestReadOnly or EngineeringWorkbenchAccess.Unavailable)
            return false;
        return GeneticsVisibility.Allows(source.Difficulty, GeneticInfoAccess.ActualAlleles);
    }

    private EngineeringCarrierMatchContext? CarrierContextFor(string locusId, int copyPosition)
    {
        var target = FindEntry(selectedTargetKey);
        if (target?.Record?.Material == null || catalog == null) return null;
        if (!target.Record.Material.Genes.ContainsKey(locusId)) return null;
        if (!EngineeringStructureBuilder.TryResolveAddress(target.Record, catalog, locusId, copyPosition, out var before))
            return null;
        return new EngineeringCarrierMatchContext(target.SpeciesId ?? target.Record.Material.Identity.SpeciesId,
            target.Record.Material.Identity.Schema, locusId, copyPosition, before, target.Record.Material.Ploidy);
    }

    private List<DraftEvaluation> EvaluateDrafts()
    {
        var result = new List<DraftEvaluation>();
        var target = FindEntry(selectedTargetKey);
        var targetEligible = target != null &&
            EngineeringMaterialRules.Evaluate(target, EngineeringPickerRole.EditTarget, catalog, text).Available;
        bool showAlleles = GeneticsVisibility.Allows(source.Difficulty, GeneticInfoAccess.ActualAlleles);
        var seenAddresses = new HashSet<string>(StringComparer.Ordinal);
        var usage = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var state in modifications)
        {
            EngineeringMaterialEntry? carrier = !string.IsNullOrWhiteSpace(state.CarrierKey)
                ? FindEntry(state.CarrierKey)
                : null;
            bool addressValid = targetEligible && target?.Record != null && showAlleles &&
                EngineeringStructureBuilder.TryResolveAddress(target.Record, catalog, state.LocusId, state.CopyPosition, out _);
            string? before = null;
            if (addressValid && target?.Record != null)
                EngineeringStructureBuilder.TryResolveAddress(target.Record, catalog, state.LocusId, state.CopyPosition, out before);
            var context = addressValid ? new EngineeringCarrierMatchContext(target!.SpeciesId ?? string.Empty,
                target.Record!.Material.Identity.Schema, state.LocusId, state.CopyPosition, before,
                target.Record.Material.Ploidy) : null;
            bool duplicate = !seenAddresses.Add(string.Concat(state.LocusId, ":",
                state.CopyPosition.ToString(CultureInfo.InvariantCulture)));
            EngineeringEligibility carrierEligibility = carrier == null
                ? EngineeringEligibility.Denied(text.Text("engineering.plan.no-selection"))
                : EngineeringMaterialRules.Evaluate(carrier, EngineeringPickerRole.LegalCarrier, catalog, text, context);
            bool baseValid = addressValid && !duplicate && carrier != null && carrierEligibility.Available;
            bool valid = baseValid;
            string status;
            int used = 0;
            if (!addressValid)
                status = text.Text("engineering.draft.reason.address-invalid");
            else if (duplicate)
                status = text.Text("engineering.draft.reason.duplicate-address");
            else if (carrier == null)
                status = text.Text("engineering.draft.reason.carrier-missing");
            else if (!carrierEligibility.Available)
                status = carrierEligibility.Reason ?? text.Text("engineering.error.carrier_invalid");
            else
            {
                used = usage.GetValueOrDefault(carrier.Key);
                if (used + 1 > carrier.Quantity)
                {
                    valid = false;
                    status = text.Format("engineering.draft.reason.carrier-quantity",
                        (used + 1).ToString(CultureInfo.InvariantCulture), carrier.Quantity.ToString(CultureInfo.InvariantCulture));
                }
                else
                {
                    status = carrierEligibility.Unverified ? carrierEligibility.Reason ?? string.Empty : string.Empty;
                }
            }
            if (valid)
            {
                usage[carrier!.Key] = used + 1;
            }
            string? after = valid && !carrierEligibility.Unverified ? carrierEligibility.MappedAfterAllele : null;
            result.Add(new DraftEvaluation(state, target, carrier, context, addressValid, valid,
                valid && carrierEligibility.Unverified, before, after, status));
        }
        return result;
    }

    // ---------------------------------------------------------------- rebuild view
    private void RebuildView()
    {
        foreach (var item in tabs)
        {
            item.Selected = hasActiveTab && item.Tab == tab;
            item.Locked = !IsTabUnlocked(item.Tab);
            item.LockCondition = item.Locked ? LockCondition(item.Tab) : string.Empty;
            item.DisplayName = (item.Selected ? "* " : "  ") + item.Name +
                (item.Locked ? " [" + text.Format("technology.lock.suffix",
                    RequirementFor(item.Tab).ToString(CultureInfo.InvariantCulture)) + "]" : string.Empty);
        }
        evaluatedDrafts = EvaluateDrafts();
        validDraftCount = evaluatedDrafts.Count(item => item.Valid);
        invalidDraftCount = modifications.Count - validDraftCount;
        RebuildPickerOptions();
        RebuildPicker();
        RebuildStructureOptions();
        RebuildStructure();
        RebuildPlan();
        RebuildPreview();
    }

    private void RebuildPickerOptions()
    {
        var roles = new List<EngineeringPickerRoleOption>();
        if (tab == EngineeringWorkbenchTab.Extraction)
        {
            roles.Add(new EngineeringPickerRoleOption(EngineeringPickerRole.ExtractionDonor,
                text.Text("engineering.picker.role.extraction-donor"),
                pickerRole == EngineeringPickerRole.ExtractionDonor, string.Empty));
            roles.Add(new EngineeringPickerRoleOption(EngineeringPickerRole.BlankCarrier,
                text.Text("engineering.picker.role.blank-carrier"),
                pickerRole == EngineeringPickerRole.BlankCarrier, string.Empty));
            if (pickerRole is not (EngineeringPickerRole.ExtractionDonor or EngineeringPickerRole.BlankCarrier))
                pickerRole = EngineeringPickerRole.ExtractionDonor;
        }
        else
        {
            roles.Add(new EngineeringPickerRoleOption(EngineeringPickerRole.EditTarget,
                text.Text("engineering.picker.role.edit-target"),
                pickerRole == EngineeringPickerRole.EditTarget, string.Empty));
            roles.Add(new EngineeringPickerRoleOption(EngineeringPickerRole.LegalCarrier,
                text.Text("engineering.picker.role.legal-carrier"),
                pickerRole == EngineeringPickerRole.LegalCarrier, string.Empty));
            if (pickerRole is not (EngineeringPickerRole.EditTarget or EngineeringPickerRole.LegalCarrier))
                pickerRole = EngineeringPickerRole.EditTarget;
        }
        pickerRoles = roles.AsReadOnly();
        sourceFilters = new ReadOnlyCollection<EngineeringSourceFilterOption>(new[]
        {
            new EngineeringSourceFilterOption(EngineeringSourceFilter.All, text.Text("engineering.picker.source.all"),
                sourceFilter == EngineeringSourceFilter.All),
            new EngineeringSourceFilterOption(EngineeringSourceFilter.Backpack, text.Text("engineering.picker.source.backpack"),
                sourceFilter == EngineeringSourceFilter.Backpack),
            new EngineeringSourceFilterOption(EngineeringSourceFilter.GeneBank, text.Text("engineering.picker.source.gene-bank"),
                sourceFilter == EngineeringSourceFilter.GeneBank)
        });
    }

    private EngineeringCarrierMatchContext? ActiveDraftCarrierContext()
    {
        if (tab != EngineeringWorkbenchTab.Editing) return null;
        var key = selectedModificationKey;
        if (string.IsNullOrWhiteSpace(key) && activeEditAddress is { } active)
            key = string.Concat(active.LocusId, ":", active.CopyPosition.ToString(CultureInfo.InvariantCulture));
        if (string.IsNullOrWhiteSpace(key) && modifications.Count > 0) key = modifications[^1].Key;
        if (string.IsNullOrWhiteSpace(key)) return null;
        var state = modifications.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.Ordinal));
        return state == null ? null : CarrierContextFor(state.LocusId, state.CopyPosition);
    }

    private void RebuildPicker()
    {
        string? selectedKey = pickerRole switch
        {
            EngineeringPickerRole.ExtractionDonor => selectedDonorKey,
            EngineeringPickerRole.BlankCarrier => selectedBlankKey,
            EngineeringPickerRole.EditTarget => selectedTargetKey,
            _ => null
        };
        var input = new EngineeringMaterialPickerInput(source.Entries, pickerRole, sourceFilter, pickerSearch,
            showUnavailable, catalog, text, source.Difficulty, ActiveDraftCarrierContext(), selectedKey);
        pickerEntries = EngineeringMaterialPickerLogic.BuildRows(input);
    }

    private void RebuildStructureOptions()
    {
        structureViews = new ReadOnlyCollection<EngineeringStructureViewOption>(new[]
        {
            new EngineeringStructureViewOption(EngineeringStructureViewMode.Chromosomes,
                text.Text("engineering.structure.view.chromosomes"), structureMode == EngineeringStructureViewMode.Chromosomes),
            new EngineeringStructureViewOption(EngineeringStructureViewMode.Loci,
                text.Text("engineering.structure.view.loci"), structureMode == EngineeringStructureViewMode.Loci),
            new EngineeringStructureViewOption(EngineeringStructureViewMode.Traits,
                text.Text("engineering.structure.view.traits"), structureMode == EngineeringStructureViewMode.Traits)
        });
        var filters = new List<EngineeringLocusFilterOption>
        {
            new(EngineeringLocusFilterMode.All, text.Text("engineering.structure.filter.all"),
                locusFilter == EngineeringLocusFilterMode.All)
        };
        if (GeneticsVisibility.Allows(source.Difficulty, GeneticInfoAccess.ActualAlleles) &&
            GeneticsVisibility.Allows(source.Difficulty, GeneticInfoAccess.MaterialPloidy))
        {
            filters.Add(new EngineeringLocusFilterOption(EngineeringLocusFilterMode.Homozygous,
                text.Text("engineering.structure.filter.homozygous"), locusFilter == EngineeringLocusFilterMode.Homozygous));
            filters.Add(new EngineeringLocusFilterOption(EngineeringLocusFilterMode.Heterozygous,
                text.Text("engineering.structure.filter.heterozygous"), locusFilter == EngineeringLocusFilterMode.Heterozygous));
        }
        else locusFilter = EngineeringLocusFilterMode.All;
        locusFilters = filters.AsReadOnly();
    }

    private void RebuildStructure()
    {
        var entry = SelectedStructureEntry();
        var planned = new HashSet<EngineeringAddressKey>();
        if (tab == EngineeringWorkbenchTab.Extraction && extractionTarget is { } ext) planned.Add(ext);
        if (tab == EngineeringWorkbenchTab.Editing)
            foreach (var evaluation in evaluatedDrafts.Where(item => item.Valid))
                planned.Add(new EngineeringAddressKey(evaluation.State.LocusId, evaluation.State.CopyPosition));
        var highlighted = new HashSet<string>(highlightedLocusIds, StringComparer.Ordinal);
        if (selectedModificationKey != null && activeEditAddress is { } active)
            highlighted.Add(active.LocusId);
        if (string.IsNullOrWhiteSpace(entry?.Key))
        {
            structure = EngineeringStructureBuilder.Build(new EngineeringStructureContext(
                null, string.Empty, null, null, 0, catalog, query, source.Difficulty, text,
                structureMode, structureSearch, locusFilter, false,
                text.Text("engineering.action.select-address"), planned, highlighted,
                highlightedChromosome, highlightedHomolog, highlightedEffectIds,
                text.Text("engineering.structure.empty")));
            return;
        }
        string materialName = string.IsNullOrWhiteSpace(entry.DisplayName) ? text.Text("engineering.structure.no-selection") : entry.DisplayName;
        string addressAction = tab == EngineeringWorkbenchTab.Extraction
            ? text.Text("engineering.action.select-extraction-target")
            : text.Text("engineering.action.add-modification");
        structure = EngineeringStructureBuilder.Build(new EngineeringStructureContext(
            entry.Record, materialName, EngineeringMaterialRules.SourceBadge(entry, text),
            text.RoleName(entry.Role), entry.Quantity, catalog, query, source.Difficulty, text,
            structureMode, structureSearch, locusFilter, CanSelectStructureAddress(), addressAction,
            planned, highlighted, highlightedChromosome, highlightedHomolog, highlightedEffectIds,
            entry.Kind == EngineeringMaterialKind.BlankCarrier
                ? text.Text("engineering.structure.empty-blank")
                : text.Text("engineering.structure.empty")));
    }

    private void RebuildPlan()
    {
        var donor = FindEntry(selectedDonorKey);
        donorSummary = donor == null
            ? string.Empty
            : string.Concat(donor.DisplayName, " x", donor.Quantity.ToString(CultureInfo.InvariantCulture), " · ",
                EngineeringMaterialRules.BuildSummary(donor, catalog, text), " · ",
                EngineeringMaterialRules.SourceBadge(donor, text));
        if (selectedBlankKey == null)
            blankSummary = text.Text("engineering.plan.blank-auto");
        else
        {
            var blank = FindEntry(selectedBlankKey);
            blankSummary = blank == null
                ? text.Text("engineering.plan.no-selection")
                : string.Concat(blank.DisplayName, " x", blank.Quantity.ToString(CultureInfo.InvariantCulture), " · ",
                    EngineeringMaterialRules.SourceBadge(blank, text));
        }
        var target = FindEntry(selectedTargetKey);
        targetSummary = target == null
            ? string.Empty
            : string.Concat(target.DisplayName, " x", target.Quantity.ToString(CultureInfo.InvariantCulture), " · ",
                EngineeringMaterialRules.BuildSummary(target, catalog, text), " · ",
                EngineeringMaterialRules.SourceBadge(target, text));
        var rows = new List<EngineeringExtractionTargetRow>();
        if (tab == EngineeringWorkbenchTab.Extraction && extractionTarget is { } ext && donor?.Record != null)
        {
            var schema = catalog?.Schemas.FirstOrDefault(item => item?.Identity == donor.Record!.Material.Identity.Schema);
            string name = text.LocusName(ext.LocusId);
            string address = BuildAddressDisplay(donor.Record, schema, ext.LocusId, ext.CopyPosition, name);
            string allele = GeneticsVisibility.Allows(source.Difficulty, GeneticInfoAccess.ActualAlleles) &&
                EngineeringStructureBuilder.TryResolveAddress(donor.Record, catalog, ext.LocusId, ext.CopyPosition, out var value)
                ? value
                : text.Text("codex.state.restricted");
            rows.Add(new EngineeringExtractionTargetRow(ext.LocusId, ext.CopyPosition, name, address, allele,
                text.Text("engineering.action.remove")));
        }
        extractionRows = rows.AsReadOnly();
        bool showAlleles = GeneticsVisibility.Allows(source.Difficulty, GeneticInfoAccess.ActualAlleles);
        var targetSchema = catalog?.Schemas.FirstOrDefault(item =>
            item?.Identity == target?.Record?.Material.Identity.Schema);
        var draftRows = new List<EngineeringModificationDraft>();
        foreach (var evaluation in evaluatedDrafts)
        {
            var state = evaluation.State;
            string locusName = text.LocusName(state.LocusId);
            string address = BuildAddressDisplay(target?.Record, targetSchema, state.LocusId, state.CopyPosition, locusName);
            string before = showAlleles && evaluation.BeforeAllele != null ? evaluation.BeforeAllele : text.Text(showAlleles ? "codex.state.unknown" : "codex.state.restricted");
            string after;
            if (!showAlleles)
                after = text.Text("codex.state.restricted");
            else if (evaluation.Valid && evaluation.Unverified)
                after = text.Text("codex.state.unknown");
            else if (evaluation.Valid && evaluation.AfterAllele != null)
                after = evaluation.AfterAllele;
            else if (!evaluation.Valid && !string.IsNullOrWhiteSpace(evaluation.Status))
                after = text.Text("codex.state.unknown");
            else
                after = text.Text("codex.state.unknown");
            string carrier = evaluation.Carrier == null
                ? text.Text("engineering.plan.carrier-auto-not-set")
                : string.Concat(evaluation.Carrier.DisplayName, " · ",
                    EngineeringMaterialRules.SourceBadge(evaluation.Carrier, text));
            draftRows.Add(new EngineeringModificationDraft(state.LocusId, state.CopyPosition, state.Key, address,
                before, after, carrier, evaluation.Status, text.Text("engineering.action.remove"),
                text.Text("engineering.action.select-item"),
                evaluation.Valid, evaluation.Unverified,
                string.Equals(selectedModificationKey, state.Key, StringComparison.Ordinal),
                evaluation.Carrier != null, after != text.Text("codex.state.unknown")));
        }
        drafts = draftRows.AsReadOnly();
        var extractionOptions = new List<EngineeringOutputOption>
        {
            new(EngineeringOutputMode.Backpack, text.Text("engineering.output.backpack"),
                extractionOutput == EngineeringOutputMode.Backpack, true, string.Empty),
            new(EngineeringOutputMode.GeneBank, text.Text("engineering.output.gene-bank"),
                extractionOutput == EngineeringOutputMode.GeneBank, source.GeneBankOutputSupported,
                source.GeneBankOutputSupported ? string.Empty : text.Text("engineering.output.unsupported"))
        };
        extractionOutputOptions = extractionOptions.AsReadOnly();
        var editingOptions = new List<EngineeringOutputOption>
        {
            new(EngineeringOutputMode.Auto, text.Text("engineering.output.auto"),
                editingOutput == EngineeringOutputMode.Auto, true, string.Empty),
            new(EngineeringOutputMode.Backpack, text.Text("engineering.output.backpack"),
                editingOutput == EngineeringOutputMode.Backpack, true, string.Empty),
            new(EngineeringOutputMode.GeneBank, text.Text("engineering.output.gene-bank"),
                editingOutput == EngineeringOutputMode.GeneBank, source.GeneBankOutputSupported,
                source.GeneBankOutputSupported ? string.Empty : text.Text("engineering.output.unsupported"))
        };
        editingOutputOptions = editingOptions.AsReadOnly();
    }

    private string BuildAddressDisplay(GeneticRecord? record, GenomeSchema? schema, string locusId, int copyPosition,
        string locusName)
    {
        string copy = text.Format("engineering.structure.copy-label", copyPosition.ToString(CultureInfo.InvariantCulture));
        bool showStructure = GeneticsVisibility.Allows(source.Difficulty, GeneticInfoAccess.ChromosomeStructure);
        if (showStructure && schema != null)
        {
            var locus = schema.Loci.FirstOrDefault(item => string.Equals(item.Id, locusId, StringComparison.Ordinal));
            if (locus != null)
                return string.Concat(text.Format("engineering.structure.locus-address", locusName,
                    locus.Chromosome.ToString(CultureInfo.InvariantCulture), locus.Position.ToString(CultureInfo.InvariantCulture)),
                    " · ", copy);
        }
        return string.Concat(locusName, " · ", copy);
    }

    private void RebuildPreview()
    {
        previewChanges = Array.Empty<EngineeringPreviewChangeRow>();
        previewTraits = Array.Empty<EngineeringTraitRow>();
        previewUseRows = Array.Empty<EngineeringPreviewUseRow>();
        previewUsesNotice = string.Empty;
        previewPolicies = Array.Empty<EngineeringPolicyRow>();
        previewHasExpectedResult = false;
        previewResultText = string.Empty;
        previewTargetText = string.Empty;
        previewGoldBaseText = string.Empty;
        previewSurchargeText = string.Empty;
        previewMultiplierText = string.Empty;
        previewGoldFinalText = string.Empty;
        previewSourceCostText = string.Empty;
        previewBlankCostText = string.Empty;
        previewCarrierCostText = string.Empty;
        previewTraitsNotice = string.Empty;
        if (preview == null)
        {
            previewAvailable = false;
            return;
        }
        var result = preview.Result;
        previewAvailable = preview.Available;
        previewGoldBaseText = text.Format("engineering.preview.gold-base", FormatMoney(result.GoldBaseCost));
        previewSurchargeText = text.Format("engineering.preview.surcharge", FormatMoney(result.ModificationSurcharge));
        previewMultiplierText = text.Format("engineering.preview.multiplier", FormatMultiplier(result.GoldMultiplier));
        previewGoldFinalText = text.Format("engineering.preview.gold-final", FormatMoney(result.GoldCost));
        previewSourceCostText = text.Format("engineering.preview.source-cost",
            result.SourceMaterialCost.ToString(CultureInfo.InvariantCulture));
        previewBlankCostText = text.Format("engineering.preview.blank-cost",
            result.BlankCarrierCost.ToString(CultureInfo.InvariantCulture));
        previewCarrierCostText = text.Format("engineering.preview.carrier-cost",
            result.LoadedCarrierCost.ToString(CultureInfo.InvariantCulture));
        previewTargetText = result.TargetSlot != null
            ? text.Format("engineering.preview.target", FormatTarget(result.TargetSlot))
            : text.Format("engineering.preview.target", text.Text("engineering.preview.unknown"));
        var policies = new List<EngineeringPolicyRow>();
        foreach (var policy in result.Policies ?? Array.Empty<HostGameplayPolicyLine>())
        {
            if (policy == null) continue;
            string line = !policy.Active
                ? text.Format("workbench.policy.inactive", policy.Name)
                : policy.Effective
                    ? text.Format("workbench.policy.active", FormatMultiplier(policy.Multiplier), policy.Name)
                    : text.Format("workbench.policy.neutral", policy.Name);
            if (!string.IsNullOrWhiteSpace(policy.Description)) line = string.Concat(line, " — ", policy.Description);
            if (!string.IsNullOrWhiteSpace(policy.Note)) line = string.Concat(line, " (", policy.Note, ")");
            policies.Add(new EngineeringPolicyRow(line, policy.Active, policy.Effective));
        }
        previewPolicies = policies.AsReadOnly();
        if (result.ExpectedResult == null || !preview.Available)
        {
            previewTraitsNotice = string.Empty;
            return;
        }
        previewHasExpectedResult = true;
        var expected = result.ExpectedResult;
        bool showAlleles = GeneticsVisibility.Allows(source.Difficulty, GeneticInfoAccess.ActualAlleles);
        bool showStructure = GeneticsVisibility.Allows(source.Difficulty, GeneticInfoAccess.ChromosomeStructure);
        if (tab == EngineeringWorkbenchTab.Extraction || preview.Tab == EngineeringWorkbenchTab.Extraction)
        {
            string species = string.IsNullOrWhiteSpace(expected.SpeciesId)
                ? text.Text("species.unknown")
                : text.DisplaySpeciesName(expected.SpeciesId);
            string locus = showAlleles && !string.IsNullOrWhiteSpace(expected.LocusId)
                ? text.LocusName(expected.LocusId)
                : text.Text(showAlleles ? "codex.state.unknown" : "codex.state.restricted");
            string allele = showAlleles && !string.IsNullOrWhiteSpace(expected.AlleleId)
                ? expected.AlleleId
                : text.Text(showAlleles ? "codex.state.unknown" : "codex.state.restricted");
            previewResultText = text.Format("engineering.preview.result-extraction", species, locus, allele);
            previewTraitsNotice = text.Text("engineering.preview.predicted-traits-extraction");
            return;
        }
        string editSpecies = string.IsNullOrWhiteSpace(expected.SpeciesId)
            ? text.Text("species.unknown")
            : text.DisplaySpeciesName(expected.SpeciesId);
        string ploidy = expected.Ploidy.HasValue
            ? text.PloidyText(expected.Ploidy.Value)
            : text.Text("codex.state.unknown");
        previewResultText = text.Format("engineering.preview.result-edit", editSpecies, ploidy);
        var changes = new List<EngineeringPreviewChangeRow>();
        var targetEntry = FindEntry(selectedTargetKey);
        var targetSchema = catalog?.Schemas.FirstOrDefault(item =>
            item?.Identity == targetEntry?.Record?.Material.Identity.Schema);
        if (expected.Changes != null)
        {
            foreach (var change in expected.Changes)
            {
                if (change == null) continue;
                string locusName = text.LocusName(change.LocusId);
                string address = string.Concat(locusName, " · ",
                    text.Format("engineering.structure.copy-label", change.CopyPosition.ToString(CultureInfo.InvariantCulture)));
                changes.Add(new EngineeringPreviewChangeRow(change.LocusId, change.CopyPosition, address,
                    change.BeforeAllele, change.AfterAllele));
            }
        }
        previewChanges = changes.AsReadOnly();
        // B6.5 预测性状仅展示 Host 权威表型投影；Base 不再重建候选或调用本地表型计算。
        var prediction = result.PredictedPhenotype;
        if (prediction == null)
        {
            previewTraitsNotice = text.Text("engineering.preview.predicted-traits-unknown");
            return;
        }
        switch (prediction.Status)
        {
            case HostEngineeringPhenotypePredictionStatus.Restricted:
                previewTraitsNotice = text.Text("engineering.preview.predicted-traits-restricted");
                break;
            case HostEngineeringPhenotypePredictionStatus.Unknown:
                previewTraitsNotice = text.Text("engineering.preview.predicted-traits-unknown");
                break;
            case HostEngineeringPhenotypePredictionStatus.Known:
                previewTraits = EngineeringStructureBuilder.BuildPredictedTraits(targetEntry?.Record, prediction,
                    catalog, source.Difficulty, text);
                previewTraitsNotice = previewTraits.Count > 0
                    ? text.Text("engineering.preview.predicted-traits-deterministic")
                    : text.Text("engineering.preview.predicted-traits-none");
                break;
            default:
                previewTraitsNotice = text.Text("engineering.preview.predicted-traits-unknown");
                break;
        }
        BuildPreviewUseComparison(result, targetEntry, prediction);
        _ = showStructure;
    }

    private IReadOnlyDictionary<string,TastingEffectRange> EffectRanges()
    {
        if (evaluationEffectRanges != null) return evaluationEffectRanges;
        try { evaluationEffectRanges = TastingEffectRanges.FromCatalog(catalog); }
        catch (Exception) { evaluationEffectRanges = new Dictionary<string,TastingEffectRange>(StringComparer.Ordinal); }
        return evaluationEffectRanges;
    }

    private static PhenotypeEntry? ToPhenotypeEntry(HostEngineeringPhenotypeValue? value)
    {
        if (value == null) return null;
        if (value.Blocked) return PhenotypeEntry.Blocked();
        if (value.DiscreteValues != null && value.DiscreteValues.Count > 0)
            return PhenotypeEntry.Discrete(value.DiscreteValues);
        if (value.NumericValue is double numeric && double.IsFinite(numeric))
        {
            try { return PhenotypeEntry.Numeric((decimal)numeric); }
            catch (OverflowException) { return PhenotypeEntry.Blocked(); }
        }
        return PhenotypeEntry.Blocked();
    }

    private void BuildPreviewUseComparison(HostEngineeringPreviewResult result, EngineeringMaterialEntry? targetEntry,
        HostEngineeringPhenotypePrediction? prediction)
    {
        if (evaluationService == null || evaluationRuleSetProvider == null) return;
        if (prediction == null)
        {
            previewUsesNotice = text.Text("engineering.preview.uses-unknown");
            return;
        }
        if (prediction.Status == HostEngineeringPhenotypePredictionStatus.Restricted)
        {
            previewUsesNotice = text.Text("engineering.preview.uses-restricted");
            return;
        }
        if (prediction.Status != HostEngineeringPhenotypePredictionStatus.Known || prediction.Effects == null)
        {
            previewUsesNotice = text.Text("engineering.preview.uses-unknown");
            return;
        }
        EvaluationRuleSet? ruleSet = null;
        try { ruleSet = evaluationRuleSetProvider.Invoke(); }
        catch (Exception) { ruleSet = null; }
        if (ruleSet == null || !ruleSet.IsTrusted)
        {
            previewUsesNotice = text.Text("engineering.preview.uses-unavailable");
            return;
        }
        var beforeEffects = new Dictionary<string,PhenotypeEntry>(StringComparer.Ordinal);
        var afterEffects = new Dictionary<string,PhenotypeEntry>(StringComparer.Ordinal);
        foreach (var effect in prediction.Effects)
        {
            if (effect == null || string.IsNullOrWhiteSpace(effect.EffectId)) continue;
            var beforeEntry = ToPhenotypeEntry(effect.Before);
            var afterEntry = ToPhenotypeEntry(effect.After);
            if (beforeEntry != null) beforeEffects[effect.EffectId] = beforeEntry;
            if (afterEntry != null) afterEffects[effect.EffectId] = afterEntry;
        }
        var beforeInput = EvaluationPhenotypeInput.Trusted(beforeEffects);
        var afterInput = EvaluationPhenotypeInput.Trusted(afterEffects);
        var speciesId = targetEntry?.SpeciesId;
        if (string.IsNullOrWhiteSpace(speciesId) && targetEntry?.Record?.Material?.Identity != null)
            speciesId = targetEntry.Record.Material.Identity.SpeciesId;
        var subject = EvaluationSubjectFactory.RawMaterial(speciesId, targetEntry?.ItemId,
            targetEntry?.SubjectCategory);
        string scope = "default";
        try
        {
            var provided = saveScopeProvider?.Invoke();
            if (!string.IsNullOrWhiteSpace(provided)) scope = provided!;
        }
        catch (Exception)
        {
        }
        IReadOnlyList<UseEvaluationItem> beforeItems;
        IReadOnlyList<UseEvaluationItem> afterItems;
        try
        {
            beforeItems = UseEvaluationPresenter.EvaluateAll(evaluationService, ruleSet, subject, beforeInput,
                EvaluationAuthority.HostAuthoritative, evaluationDisplayDecimals, scope, true, null,
                source.Difficulty, text, EffectRanges());
            afterItems = UseEvaluationPresenter.EvaluateAll(evaluationService, ruleSet, subject, afterInput,
                EvaluationAuthority.HostAuthoritative, evaluationDisplayDecimals, scope, true, null,
                source.Difficulty, text, EffectRanges());
        }
        catch (Exception)
        {
            previewUsesNotice = text.Text("engineering.preview.uses-unavailable");
            return;
        }
        var beforeById = beforeItems.ToDictionary(item => item.UseId, StringComparer.Ordinal);
        var rows = new List<EngineeringPreviewUseRow>();
        foreach (var after in afterItems)
        {
            if (!beforeById.TryGetValue(after.UseId, out var before)) continue;
            if (before.State == UseEvaluationDisplayState.NotApplicable &&
                after.State == UseEvaluationDisplayState.NotApplicable) continue;
            var lines = new List<string>();
            if (before.State != after.State)
            {
                lines.Add(text.Format("engineering.preview.use-status-change", before.StateLabel, after.StateLabel));
            }
            if (before.Grade != after.Grade)
            {
                lines.Add(text.Format("engineering.preview.use-grade-change",
                    before.Grade.HasValue ? before.GradeLabel : before.StateLabel,
                    after.Grade.HasValue ? after.GradeLabel : after.StateLabel));
            }
            if (before.ShowScore && after.ShowScore &&
                before.VisibleScoreFixed.HasValue && after.VisibleScoreFixed.HasValue &&
                before.VisibleScoreFixed.Value != after.VisibleScoreFixed.Value)
            {
                int difference = after.VisibleScoreFixed.Value - before.VisibleScoreFixed.Value;
                string delta = string.Concat(difference > 0 ? "+" : "-",
                    EvaluationMath.FormatDisplayScore(Math.Abs(difference), evaluationDisplayDecimals));
                lines.Add(text.Format("engineering.preview.use-score-change",
                    before.DisplayScoreText, after.DisplayScoreText, delta));
            }
            var beforeAdvantages = before.Advantages.Where(item => item.Direction == "strength")
                .Select(item => item.EffectId).ToHashSet(StringComparer.Ordinal);
            var afterAdvantages = after.Advantages.Where(item => item.Direction == "strength")
                .Select(item => item.EffectId).ToHashSet(StringComparer.Ordinal);
            var addedAdvantages = after.Advantages.Where(item => item.Direction == "strength" &&
                !beforeAdvantages.Contains(item.EffectId)).Select(item => item.EffectName).Distinct().ToArray();
            var removedAdvantages = before.Advantages.Where(item => item.Direction == "strength" &&
                !afterAdvantages.Contains(item.EffectId)).Select(item => item.EffectName).Distinct().ToArray();
            if (addedAdvantages.Length > 0 || removedAdvantages.Length > 0)
            {
                string none = text.Text("engineering.preview.value-none");
                lines.Add(text.Format("engineering.preview.use-advantages-change",
                    addedAdvantages.Length > 0 ? string.Join(text.Text("tooltip.list-separator"), addedAdvantages) : none,
                    removedAdvantages.Length > 0 ? string.Join(text.Text("tooltip.list-separator"), removedAdvantages) : none));
            }
            var beforeImprovements = before.Improvements
                .Select(item => item.EffectId + "|" + item.Direction).ToHashSet(StringComparer.Ordinal);
            var afterImprovements = after.Improvements
                .Select(item => item.EffectId + "|" + item.Direction).ToHashSet(StringComparer.Ordinal);
            var addedImprovements = after.Improvements.Where(item =>
                !beforeImprovements.Contains(item.EffectId + "|" + item.Direction)).Select(item => item.Text)
                .Distinct().ToArray();
            var resolvedImprovements = before.Improvements.Where(item =>
                !afterImprovements.Contains(item.EffectId + "|" + item.Direction)).Select(item => item.Text)
                .Distinct().ToArray();
            if (addedImprovements.Length > 0 || resolvedImprovements.Length > 0)
            {
                string none = text.Text("engineering.preview.value-none");
                lines.Add(text.Format("engineering.preview.use-improvements-change",
                    addedImprovements.Length > 0 ? string.Join(text.Text("tooltip.list-separator"), addedImprovements) : none,
                    resolvedImprovements.Length > 0 ? string.Join(text.Text("tooltip.list-separator"), resolvedImprovements) : none));
            }
            var beforeLimitations = before.LimitingFactors.Select(item => item.EffectId + "|" + item.Reason)
                .ToHashSet(StringComparer.Ordinal);
            var afterLimitations = after.LimitingFactors.Select(item => item.EffectId + "|" + item.Reason)
                .ToHashSet(StringComparer.Ordinal);
            var addedLimitations = after.LimitingFactors.Where(item =>
                !beforeLimitations.Contains(item.EffectId + "|" + item.Reason))
                .Select(item => item.EffectName).Distinct().ToArray();
            var removedLimitations = before.LimitingFactors.Where(item =>
                !afterLimitations.Contains(item.EffectId + "|" + item.Reason))
                .Select(item => item.EffectName).Distinct().ToArray();
            if (addedLimitations.Length > 0 || removedLimitations.Length > 0)
            {
                string none = text.Text("engineering.preview.value-none");
                lines.Add(text.Format("engineering.preview.use-limitations-change",
                    addedLimitations.Length > 0 ? string.Join(text.Text("tooltip.list-separator"), addedLimitations) : none,
                    removedLimitations.Length > 0 ? string.Join(text.Text("tooltip.list-separator"), removedLimitations) : none));
            }
            if (lines.Count > 0) rows.Add(new EngineeringPreviewUseRow(after.UseName, string.Join("; ", lines)));
        }
        previewUseRows = rows.AsReadOnly();
        previewUsesNotice = rows.Count > 0
            ? text.Text("engineering.preview.uses-deterministic")
            : text.Text("engineering.preview.uses-no-change");
    }

    private string FormatTarget(HostEngineeringSlotRef slot)
    {
        string container = slot.Container == "player"
            ? text.Text("engineering.preview.container.backpack")
            : slot.Container == "gene-bank"
                ? text.Text("engineering.preview.container.gene-bank")
                : slot.Container;
        if (string.IsNullOrWhiteSpace(slot.Slot)) return container;
        if (int.TryParse(slot.Slot, NumberStyles.None, CultureInfo.InvariantCulture, out int index))
            return string.Concat(container, " · ", text.Format("engineering.preview.slot-index",
                (index + 1).ToString(CultureInfo.InvariantCulture)));
        return string.Concat(container, " · #", slot.Slot);
    }

    // ---------------------------------------------------------------- fingerprint / lock / text helpers
    private string ComputeInputFingerprint()
    {
        var builder = new StringBuilder();
        builder.Append(sourceFingerprint).Append("|tab=").Append((int)tab)
            .Append("|donor=").Append(selectedDonorKey ?? string.Empty)
            .Append("|blank=").Append(selectedBlankKey ?? "auto")
            .Append("|target=").Append(selectedTargetKey ?? string.Empty)
            .Append("|x=").Append(extractionTarget is { } ext ? string.Concat(ext.LocusId, ":", ext.CopyPosition.ToString(CultureInfo.InvariantCulture)) : string.Empty)
            .Append("|xout=").Append((int)extractionOutput)
            .Append("|eout=").Append((int)editingOutput)
            .Append("|mods=");
        foreach (var state in modifications)
            builder.Append(state.Key).Append('=').Append(state.CarrierKey ?? string.Empty).Append(';');
        return builder.ToString();
    }

    private static string ComputeSourceFingerprint(EngineeringViewSource source)
    {
        var builder = new StringBuilder();
        builder.Append((int)source.Access).Append('|').Append(source.ErrorCode ?? string.Empty)
            .Append('|').Append(source.CanWrite ? 1 : 0).Append('|').Append(source.EngineeringSupported ? 1 : 0)
            .Append('|').Append(source.GeneBankOutputSupported ? 1 : 0)
            .Append('|').Append(source.BatchExtractionSupported ? 1 : 0)
            .Append('|').Append(source.CoreRevision.ToString(CultureInfo.InvariantCulture))
            .Append('|').Append(source.BankRevision.ToString(CultureInfo.InvariantCulture))
            .Append('|').Append(source.PlayerMoney.ToString(CultureInfo.InvariantCulture))
            .Append('|').Append(source.SaveGeneration.ToString(CultureInfo.InvariantCulture))
            .Append('|').Append(source.CodexRevision.ToString(CultureInfo.InvariantCulture))
            .Append('|').Append((int)source.Difficulty)
            .Append('|').Append(source.SkillLevel?.ToString(CultureInfo.InvariantCulture) ?? "null")
            .Append('|').Append(source.SkillAvailable ? 1 : 0)
            .Append('|').Append(source.GeneEngineerActive ? 1 : 0)
            .Append('|').Append(source.CarrierQueryErrorCode ?? string.Empty)
            .Append('|').Append(source.BackpackCarrierQueryErrorCode ?? string.Empty);
        foreach (var entry in (source.Entries ?? Array.Empty<EngineeringMaterialEntry>())
            .Where(item => item != null).OrderBy(item => item.Key, StringComparer.Ordinal))
        {
            builder.Append("||").Append(entry.Key).Append(':').Append(entry.ItemId).Append(':')
                .Append(entry.Quantity.ToString(CultureInfo.InvariantCulture)).Append(':')
                .Append(entry.MaterialId ?? string.Empty).Append(':')
                .Append(entry.CarrierMaterialId ?? string.Empty).Append(':')
                .Append(entry.Role ?? string.Empty).Append(':').Append(entry.SpeciesId ?? string.Empty).Append(':')
                .Append(entry.UnavailableReason ?? string.Empty).Append(':')
                .Append(MaterialSignature(entry.Record?.Material));
            if (entry.Carrier != null)
                builder.Append(":C").Append(entry.Carrier.PayloadKnown ? 1 : 0)
                    .Append(entry.Carrier.SourceSpeciesId ?? string.Empty).Append(':')
                    .Append(entry.Carrier.LocusId ?? string.Empty).Append(':')
                    .Append(entry.Carrier.AlleleId ?? string.Empty).Append(':')
                    .Append(entry.Carrier.DefinitionId ?? string.Empty).Append(':')
                    .Append(entry.Carrier.SourceCopyPosition?.ToString(CultureInfo.InvariantCulture) ?? string.Empty)
                    .Append(entry.Carrier.RestrictedByVisibility ? '1' : '0');
        }
        return builder.ToString();
    }

    private static string MaterialSignature(GeneticMaterial? material)
    {
        if (material == null) return string.Empty;
        var builder = new StringBuilder();
        builder.Append(material.Identity.SpeciesId).Append('|').Append(material.Identity.Schema.Id).Append(':')
            .Append(material.Identity.Schema.Version.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append((int)material.Kind).Append('|').Append(material.Ploidy.ToString(CultureInfo.InvariantCulture));
        foreach (var pair in material.Chromosomes.OrderBy(item => item.Key))
            builder.Append("|c").Append(pair.Key.ToString(CultureInfo.InvariantCulture)).Append('=')
                .Append(pair.Value.ToString(CultureInfo.InvariantCulture));
        foreach (var pair in material.Genes.OrderBy(item => item.Key, StringComparer.Ordinal))
            builder.Append("|g").Append(pair.Key).Append('=').Append(string.Join(",", pair.Value));
        foreach (var pair in material.CopyIndices.OrderBy(item => item.Key, StringComparer.Ordinal))
            builder.Append("|p").Append(pair.Key).Append('=').Append(string.Join(",", pair.Value));
        return builder.ToString();
    }

    private bool RoleAvailableForTab(EngineeringPickerRole role) => tab == EngineeringWorkbenchTab.Extraction
        ? role is EngineeringPickerRole.ExtractionDonor or EngineeringPickerRole.BlankCarrier
        : role is EngineeringPickerRole.EditTarget or EngineeringPickerRole.LegalCarrier;

    private int RequirementFor(EngineeringWorkbenchTab targetTab) =>
        GameplayProfessionPolicies.RequiredEngineeringLevel(config, targetTab == EngineeringWorkbenchTab.Extraction
            ? HostEngineeringOperation.Extraction
            : HostEngineeringOperation.GeneEditing);

    private static TechnologyKey RequirementKeyFor(EngineeringWorkbenchTab targetTab) =>
        targetTab == EngineeringWorkbenchTab.Extraction
            ? TechnologyKey.GeneEngineeringBasic
            : TechnologyKey.GeneEngineeringAdvanced;

    private int? EffectiveSkillLevel => source.SkillAvailable ? source.SkillLevel : null;

    private bool IsTabUnlocked(EngineeringWorkbenchTab targetTab) =>
        TechnologyUnlockResolver.IsUnlocked(config.Progression, EffectiveSkillLevel, RequirementKeyFor(targetTab));

    private string LockCondition(EngineeringWorkbenchTab targetTab) =>
        TechnologyUnlockResolver.DescribeRequirement(text, config.Progression, EffectiveSkillLevel,
            RequirementKeyFor(targetTab));

    private string ReadOnlyReasonText()
    {
        if (source.Access == EngineeringWorkbenchAccess.GuestReadOnly)
            return string.IsNullOrWhiteSpace(source.ReadOnlyReason) ? text.Text("engineering.readonly.guest") : source.ReadOnlyReason!;
        if (source.Access == EngineeringWorkbenchAccess.Unavailable)
        {
            if (!string.IsNullOrWhiteSpace(source.ReadOnlyReason)) return source.ReadOnlyReason!;
            if (!string.IsNullOrWhiteSpace(source.ErrorCode)) return ErrorText(source.ErrorCode, null, null);
            return text.Text("engineering.readonly.unavailable");
        }
        if (source.Access == EngineeringWorkbenchAccess.ReadOnly || !source.EngineeringSupported ||
            !source.CanWrite)
            return string.IsNullOrWhiteSpace(source.ReadOnlyReason) ? text.Text("engineering.readonly.default") : source.ReadOnlyReason!;
        return string.Empty;
    }

    private string MapPreviewFailure(HostEngineeringPreviewResult result, out EngineeringOutcome category)
    {
        category = EngineeringOutcome.Failure;
        if (!result.Unlocked || result.ErrorCode == "host.engineering.locked")
        {
            category = EngineeringOutcome.Locked;
            string condition = LockCondition(tab);
            if (result.FailedUnlocks != null && result.FailedUnlocks.Count > 0)
            {
                bool editFailed = result.FailedUnlocks.Contains(GameplayProfessionPolicies.EngineeringEditUnlockId);
                bool extractionFailed = result.FailedUnlocks.Contains(GameplayProfessionPolicies.EngineeringExtractionUnlockId);
                bool allKnown = result.FailedUnlocks.All(id => id == GameplayProfessionPolicies.EngineeringEditUnlockId ||
                    id == GameplayProfessionPolicies.EngineeringExtractionUnlockId);
                if (allKnown)
                    condition = editFailed && !extractionFailed
                        ? LockCondition(EngineeringWorkbenchTab.Editing)
                        : extractionFailed && !editFailed
                            ? LockCondition(EngineeringWorkbenchTab.Extraction)
                            : LockCondition(tab);
                else
                    condition = text.Text("engineering.error.locked");
            }
            return text.Format("engineering.locked.notice", condition);
        }
        if (result.ErrorCode == "host.engineering.gold_insufficient")
        {
            category = EngineeringOutcome.InsufficientGold;
            return ErrorText(result.ErrorCode, null, result.Status);
        }
        if (result.ErrorCode is "host.engineering.blank_carrier_insufficient" or "host.engineering.carrier_insufficient"
            or "core.inheritance.carrier_insufficient")
        {
            category = EngineeringOutcome.InsufficientMaterials;
            return ErrorText(result.ErrorCode, null, result.Status);
        }
        if (result.Status is HostEngineeringPreviewStatus.Unauthorized)
        {
            category = EngineeringOutcome.Multiplayer;
            return ErrorText(result.ErrorCode, null, result.Status);
        }
        if (result.Status is HostEngineeringPreviewStatus.Unavailable or HostEngineeringPreviewStatus.Uninitialized)
        {
            category = EngineeringOutcome.Unavailable;
            return ErrorText(result.ErrorCode, null, result.Status);
        }
        return ErrorText(result.ErrorCode, null, result.Status);
    }

    private string MapOperationFailure(HostEngineeringOperationResult? result, out EngineeringOutcome category)
    {
        category = EngineeringOutcome.Failure;
        if (result == null)
        {
            category = EngineeringOutcome.Unavailable;
            return text.Text("engineering.error.failed");
        }
        if (result.ErrorCode == "host.engineering.gold_insufficient")
        {
            category = EngineeringOutcome.InsufficientGold;
            return ErrorText(result.ErrorCode, result.Status, null);
        }
        if (result.ErrorCode is "host.engineering.blank_carrier_insufficient" or "host.engineering.carrier_insufficient"
            or "core.inheritance.carrier_insufficient")
        {
            category = EngineeringOutcome.InsufficientMaterials;
            return ErrorText(result.ErrorCode, result.Status, null);
        }
        if (result.Status == HostOperationStatus.Unauthorized)
        {
            category = EngineeringOutcome.Multiplayer;
            return ErrorText(result.ErrorCode, result.Status, null);
        }
        if (result.Status is HostOperationStatus.Unavailable or HostOperationStatus.Uninitialized
            or HostOperationStatus.Unsupported)
        {
            category = EngineeringOutcome.Unavailable;
            return ErrorText(result.ErrorCode, result.Status, null);
        }
        if (result.ErrorCode is "host.engineering.plan_changed" or "host.engineering.preview_stale"
            or "host.engineering.stale_revision" or "host.request.conflict")
            category = EngineeringOutcome.PreviewStale;
        else if (result.ErrorCode == "host.engineering.locked")
            category = EngineeringOutcome.Locked;
        return ErrorText(result.ErrorCode, result.Status, null);
    }

    internal string ErrorText(string? code, HostOperationStatus? operationStatus = null,
        HostEngineeringPreviewStatus? previewStatus = null)
    {
        if (!string.IsNullOrWhiteSpace(code))
        {
            string? key = code switch
            {
                "host.engineering.locked" => "engineering.error.locked",
                "host.engineering.gold_insufficient" => "engineering.error.gold_insufficient",
                "host.engineering.blank_carrier_insufficient" => "engineering.error.blank_carrier_insufficient",
                "host.engineering.carrier_insufficient" or "core.inheritance.carrier_insufficient" => "engineering.error.carrier_insufficient",
                "host.engineering.no_output_space" => "engineering.error.no_output_space",
                "host.engineering.plan_changed" or "host.engineering.preview_stale" or "host.engineering.stale_revision" => "engineering.error.preview_stale",
                "host.engineering.target_changed" => "engineering.error.target_changed",
                "host.engineering.source_changed" => "engineering.error.source_changed",
                "host.engineering.role_invalid" or "core.inheritance.source_role_not_allowed" or "core.inheritance.target_role_not_allowed"
                    or "core.inheritance.plant_not_allowed" or "core.inheritance.unsupported_source" or "core.inheritance.unsupported_target" => "engineering.error.role_invalid",
                "core.inheritance.no_change" => "engineering.error.no_change",
                "core.inheritance.duplicate_target" => "engineering.error.duplicate_target",
                "core.inheritance.phase_unknown" or "core.inheritance.structure_change_forbidden" or "core.inheritance.unknown_locus"
                    or "core.inheritance.unknown_allele" or "core.inheritance.invalid_selection" => "engineering.error.structure_invalid",
                "host.engineering.carrier_changed" or "core.inheritance.carrier_mismatch" or "core.inheritance.invalid_carrier"
                    or "core.inheritance.inactive_carrier" or "core.inheritance.cross_species_forbidden"
                    or "core.inheritance.cross_species_allele_forbidden" or "core.inheritance.missing_carrier"
                    or "core.inheritance.carrier_not_material" or "core.inheritance.material_not_carrier" => "engineering.error.carrier_invalid",
                "host.engineering.invalid_request" or "host.request.invalid" or "core.inheritance.invalid_request" => "engineering.error.invalid_request",
                "host.engineering.container_unsupported" or "host.engineering.container_forbidden"
                    or "host.engineering.container_unavailable" or "host.engineering.target_invalid" => "engineering.error.output_invalid",
                "host.engineering.policy_unavailable" or "host.engineering.unsupported" or "host.gameplay_policy.unsupported" => "engineering.error.capability_unavailable",
                "host.engineering.recovery_required" or "host.transaction.recovery_required" => "engineering.error.recovery_required",
                "host.request.conflict" => "engineering.error.request_conflict",
                "host.alpha.single_player_only" => "runtime.alpha.single-player-only",
                "host.main_player_required" or "host.owner.unauthorized" => "engineering.error.multiplayer",
                "host.save.unavailable" or "host.api.uninitialized" or "host.world.unavailable" => "engineering.error.host_unavailable",
                "host.write.unavailable" or "host.transaction_gate_closed" => "engineering.error.write_unavailable",
                "host.engineering.invalid_state" or "host.engineering.inventory_invalid" or "host.engineering.invalid_stack_binding"
                    or "core.inheritance.invalid_material" or "core.inheritance.inactive_material" or "core.inheritance.missing_material"
                    or "core.inheritance.missing_dependency" or "core.inheritance.state_conflict" => "engineering.error.source_changed",
                "host.engineering.internal" or "host.engineering.unavailable" or "host.engineering.transaction_rejected"
                    or "host.operation.failed" or "host.operation.empty_result" => "engineering.error.failed",
                _ => null
            };
            if (key != null) return text.Text(key);
        }
        if (operationStatus.HasValue)
        {
            return operationStatus.Value switch
            {
                HostOperationStatus.Rejected => text.Text("engineering.error.rejected"),
                HostOperationStatus.Unavailable or HostOperationStatus.Uninitialized => text.Text("engineering.error.unavailable"),
                HostOperationStatus.Unauthorized => text.Text("engineering.error.unauthorized"),
                HostOperationStatus.Unsupported => text.Text("engineering.error.unsupported"),
                HostOperationStatus.InvalidRequest => text.Text("engineering.error.invalid_request"),
                HostOperationStatus.RecoveryRequired => text.Text("engineering.error.recovery_required"),
                HostOperationStatus.ConfirmationRequired => text.Text("engineering.error.confirmation_required"),
                _ => text.Text("engineering.error.failed")
            };
        }
        if (previewStatus.HasValue)
        {
            return previewStatus.Value switch
            {
                HostEngineeringPreviewStatus.Unauthorized => text.Text("engineering.error.multiplayer"),
                HostEngineeringPreviewStatus.Unavailable or HostEngineeringPreviewStatus.Uninitialized => text.Text("engineering.error.unavailable"),
                HostEngineeringPreviewStatus.InvalidRequest => text.Text("engineering.error.invalid_request"),
                HostEngineeringPreviewStatus.Blocked => text.Text("engineering.error.rejected"),
                _ => text.Text("engineering.error.failed")
            };
        }
        return text.Text("engineering.error.failed");
    }

    private void SetError(string message)
    {
        lastError = message;
        outcome = EngineeringOutcome.Failure;
        statusMessage = message;
        SafePlay("cancel");
        RebuildView();
        NotifyAll();
    }

    private void SetOutcomeError(EngineeringOutcome category, string message)
    {
        outcome = category;
        lastError = message;
        statusMessage = message;
        preview = null;
        previewAvailable = false;
        confirmPending = false;
        executeConfirmationText = string.Empty;
        SafePlay("cancel");
        RebuildView();
        NotifyAll();
    }

    private void ClearHighlights()
    {
        highlightedLocusIds = new HashSet<string>(StringComparer.Ordinal);
        highlightedChromosome = null;
        highlightedHomolog = null;
        highlightedEffectIds = new HashSet<string>(StringComparer.Ordinal);
    }

    private void ActiveSound(string cue) => SafePlay(cue);

    private void SafePlay(string cue)
    {
        if (playSound == null || string.IsNullOrWhiteSpace(cue)) return;
        try { playSound(cue); }
        catch (Exception) { }
    }

    private string FormatMoney(int amount) => text.Format("workbench.money", amount.ToString(CultureInfo.InvariantCulture));
    private static string FormatMultiplier(decimal value) => value.ToString("0.############", CultureInfo.InvariantCulture);

    private static EngineeringStructureView EmptyStructure() =>
        new(EngineeringStructureViewMode.Loci, false, string.Empty, string.Empty, string.Empty, string.Empty,
            string.Empty, string.Empty, false, string.Empty, Array.Empty<EngineeringChromosomeRow>(), string.Empty,
            Array.Empty<EngineeringLocusRow>(), Array.Empty<EngineeringAddressRow>(), string.Empty,
            Array.Empty<EngineeringTraitRow>(), string.Empty, false, string.Empty);

    private void NotifyStructure()
    {
        foreach (var name in new[]
        {
            nameof(StructureViews), nameof(LocusFilters), nameof(ShowLocusFilter), nameof(HasStructureMaterial),
            nameof(ShowStructurePlaceholder), nameof(ShowChromosomeView), nameof(ShowLocusView), nameof(ShowTraitView),
            nameof(StructureMaterialName), nameof(StructureMaterialLine), nameof(StructureSpeciesLine),
            nameof(StructurePloidyLine), nameof(StructureNotice), nameof(HasStructureNotice), nameof(StructureSummary),
            nameof(HasStructureSummary), nameof(Chromosomes), nameof(HasChromosomes), nameof(ChromosomeNotice),
            nameof(HasChromosomeNotice), nameof(LocusRows), nameof(HasLocusRows), nameof(AddressRows),
            nameof(HasAddressRows), nameof(LocusNotice), nameof(HasLocusNotice), nameof(TraitRows), nameof(HasTraitRows),
            nameof(TraitNotice), nameof(HasTraitNotice), nameof(StatusLabel), nameof(HasStatus), nameof(LastErrorLabel),
            nameof(HasError)
        }) OnPropertyChanged(name);
    }

    private void NotifyPicker()
    {
        foreach (var name in new[]
        {
            nameof(PickerRoles), nameof(SourceFilters), nameof(PickerEntries), nameof(IsPickerEmpty),
            nameof(PickerEntriesHeader), nameof(PickerSectionHeader), nameof(ShowUnavailableLabel)
        }) OnPropertyChanged(name);
    }

    private void NotifyAll()
    {
        foreach (var name in new[]
        {
            nameof(Title), nameof(Subtitle), nameof(Tabs), nameof(ActiveTabName), nameof(HasActiveTab),
            nameof(ShowExtractionPlan), nameof(ShowEditingPlan), nameof(IsActiveTabLocked),
            nameof(ActiveTabLockCondition), nameof(ShowLockedNotice),
            nameof(LockedNoticeText), nameof(ActiveTabLockLabel),
            nameof(PickerHeader), nameof(PickerRoles), nameof(SourceFilters), nameof(PickerSearchText),
            nameof(PickerSearchPlaceholder), nameof(ShowUnavailableLabel), nameof(PickerEntries), nameof(IsPickerEmpty),
            nameof(PickerEmptyMessage), nameof(PickerEntriesHeader), nameof(PickerSectionHeader),
            nameof(StructureHeader), nameof(StructureSearchPlaceholder), nameof(StructureSearchText),
            nameof(StructureViews), nameof(LocusFilters), nameof(ShowLocusFilter), nameof(HasStructureMaterial),
            nameof(ShowStructurePlaceholder), nameof(ShowChromosomeView), nameof(ShowLocusView), nameof(ShowTraitView),
            nameof(StructureMaterialName), nameof(StructureMaterialLine), nameof(StructureSpeciesLine),
            nameof(StructurePloidyLine), nameof(StructureNotice), nameof(HasStructureNotice), nameof(StructureSummary),
            nameof(HasStructureSummary), nameof(Chromosomes), nameof(HasChromosomes), nameof(ChromosomeNotice),
            nameof(HasChromosomeNotice), nameof(LocusRows), nameof(HasLocusRows), nameof(AddressRows),
            nameof(HasAddressRows), nameof(LocusNotice), nameof(HasLocusNotice), nameof(TraitRows), nameof(HasTraitRows),
            nameof(TraitNotice), nameof(HasTraitNotice),
            nameof(ExtractionPlanHeader), nameof(EditingPlanHeader), nameof(DonorLabel), nameof(TargetLabel),
            nameof(BlankLabel), nameof(ModificationsLabel), nameof(OutputLabel), nameof(HasDonor), nameof(DonorSummary),
            nameof(DonorSelected), nameof(BlankSummary), nameof(BlankAutoSelected), nameof(UseAutoBlankLabel),
            nameof(AutoBlankHint), nameof(ShowAutoBlankHint), nameof(ExtractionListHeader), nameof(ExtractionEmptyMessage),
            nameof(ExtractionLimitNotice), nameof(ExtractionList), nameof(HasExtractionList), nameof(IsExtractionListEmpty),
            nameof(TargetSummary), nameof(TargetSelected), nameof(Modifications), nameof(HasModifications),
            nameof(IsModificationsEmpty), nameof(ModificationsEmptyMessage), nameof(ClearModificationsLabel),
            nameof(PlannedModificationCountText), nameof(InvalidModificationCountText), nameof(HasInvalidModificationCount),
            nameof(ExtractionOutputOptions), nameof(EditingOutputOptions), nameof(PreviewLabel), nameof(ExecuteReviewLabel),
            nameof(ConfirmExecuteLabel), nameof(CancelExecuteLabel), nameof(CanRequestPreview), nameof(CanRequestExecute),
            nameof(ShowExecuteConfirmation), nameof(ExecuteConfirmationText), nameof(IsExecuting),
            nameof(PreviewHeader), nameof(PreviewEmptyMessage), nameof(HasPreview), nameof(ShowPreviewEmpty),
            nameof(PreviewStaleNoticeText), nameof(AddressesHeader), nameof(ArrowLabel), nameof(IsPreviewAvailable),
            nameof(HasPreviewFailure), nameof(PreviewStatusText), nameof(HasPreviewExpectedResult), nameof(PreviewResultText),
            nameof(PreviewResultHeader), nameof(PreviewTargetText), nameof(PreviewGoldBaseText), nameof(PreviewSurchargeText),
            nameof(PreviewMultiplierText), nameof(PreviewGoldFinalText), nameof(PreviewSourceCostText),
            nameof(PreviewBlankCostText), nameof(PreviewCarrierCostText), nameof(PreviewChangesHeader),
            nameof(PreviewChanges), nameof(HasPreviewChanges), nameof(PreviewChangesNotice),
            nameof(ShowPreviewChangesNotice), nameof(PreviewTraitsHeader), nameof(PreviewTraits), nameof(HasPreviewTraits),
            nameof(PreviewTraitsNotice), nameof(ShowPreviewTraitsNotice),
            nameof(PreviewUsesHeader), nameof(PreviewUseRows), nameof(HasPreviewUseRows),
            nameof(PreviewUsesNotice), nameof(ShowPreviewUsesNotice), nameof(ShowPreviewUsesSection),
            nameof(PreviewPoliciesHeader),
            nameof(PreviewPolicies), nameof(HasPreviewPolicies), nameof(PreviewNoPoliciesText), nameof(ShowPreviewNoPolicies),
            nameof(ShowPreviewStaleNotice),
            nameof(SkillLabel), nameof(ProfessionLabel), nameof(ProfessionActive), nameof(FeeParametersLabel),
            nameof(ExtractionUnlockLabel), nameof(EditingUnlockLabel), nameof(StatusLabel), nameof(HasStatus),
            nameof(LastErrorLabel), nameof(HasError), nameof(Outcome), nameof(SuccessBadgeLabel), nameof(ShowSuccessBadge),
            nameof(SuccessBadgeOpacity), nameof(CanWrite), nameof(IsReadOnly), nameof(IsGuestReadOnly), nameof(ReadOnlyHeader),
            nameof(ReadOnlyReason), nameof(ShowReadOnlyNotice), nameof(ShowGuestNotice)
        }) OnPropertyChanged(name);
    }
}
