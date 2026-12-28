using System.Globalization;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

internal enum GeneBankViewMode
{
    All,
    Favorites,
    Protected
}

internal enum GeneBankSortMode
{
    Name,
    Quality,
    Quantity
}

/// <summary>背包槽的只读展示模型；仅包含可存入性判断所需信息。</summary>
internal sealed record GeneBankInventoryItem(
    int SlotIndex,
    string ItemName,
    int Quantity,
    int Quality,
    string QualityLabel,
    bool CanDeposit,
    string? MaterialId,
    string RoleLabel,
    string? ReasonLabel=null);

/// <summary>种质库界面刷新使用的权威只读源快照；客机只读源可来自经过过滤的主机共享展示。</summary>
internal sealed record GeneBankViewSource(
    HostGeneBankReadStatus Status,
    string? ErrorCode,
    long CoreRevision,
    long BankRevision,
    IReadOnlyList<GeneBankRecordView> Records,
    IReadOnlyList<GeneBankInventoryItem> Inventory,
    bool CanWrite,
    bool IsGuestReadOnly,
    string? ReadOnlyReason)
{
    /// <summary>来源快照当前科研难度；用于按需评价投影（默认 Normal 兼容既有构造调用）。</summary>
    internal ResearchDifficulty Difficulty {get;init;}=ResearchDifficulty.Normal;
    internal static GeneBankViewSource Unavailable(string? code=null)=>new(
        HostGeneBankReadStatus.Unavailable,code,0,0,Array.Empty<GeneBankRecordView>(),
        Array.Empty<GeneBankInventoryItem>(),false,false,null);
}

/// <summary>Base 到 Host 种质库受限操作的调用边界；客机只读实现不提交权威写入。</summary>
internal interface IGeneBankOperations
{
    HostGeneBankOperationResult Submit(HostGeneBankRequest request);
}

internal sealed class GeneBankChoiceOption : ObservableObject
{
    private bool selected;
    internal GeneBankChoiceOption(string? key,string name)
    {
        Key=key;
        Name=name;
    }
    internal string? Key {get;}
    public string Name {get;}
    public bool Selected
    {
        get=>selected;
        internal set
        {
            if(selected==value)return;
            selected=value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DisplayName));
            OnPropertyChanged(nameof(Opacity));
        }
    }
    public float Opacity=>selected?1f:0.6f;
    public string DisplayName=>(selected?"* ":"  ")+Name;
}

internal sealed class GeneBankViewOption : ObservableObject
{
    private bool selected;
    internal GeneBankViewOption(GeneBankViewMode mode,string name)
    {
        Mode=mode;
        Name=name;
    }
    internal GeneBankViewMode Mode {get;}
    public string Name {get;}
    public bool Selected
    {
        get=>selected;
        internal set
        {
            if(selected==value)return;
            selected=value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DisplayName));
            OnPropertyChanged(nameof(Opacity));
        }
    }
    public float Opacity=>selected?1f:0.65f;
    public string DisplayName=>(selected?"* ":"  ")+Name;
}

internal sealed class GeneBankGroupModeOption : ObservableObject
{
    private bool selected;
    internal GeneBankGroupModeOption(GeneBankGroupMode mode,string name)
    {
        Mode=mode;
        Name=name;
    }
    internal GeneBankGroupMode Mode {get;}
    public string Name {get;}
    public bool Selected
    {
        get=>selected;
        internal set
        {
            if(selected==value)return;
            selected=value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DisplayName));
            OnPropertyChanged(nameof(Opacity));
        }
    }
    public float Opacity=>selected?1f:0.65f;
    public string DisplayName=>(selected?"* ":"  ")+Name;
}

internal sealed class GeneBankSortOption : ObservableObject
{
    private bool selected;
    internal GeneBankSortOption(GeneBankSortMode mode,string name)
    {
        Mode=mode;
        Name=name;
    }
    internal GeneBankSortMode Mode {get;}
    public string Name {get;}
    public bool Selected
    {
        get=>selected;
        internal set
        {
            if(selected==value)return;
            selected=value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DisplayName));
            OnPropertyChanged(nameof(Opacity));
        }
    }
    public float Opacity=>selected?1f:0.65f;
    public string DisplayName=>(selected?"* ":"  ")+Name;
}

internal sealed class GeneBankRecordItem : ObservableObject
{
    private bool favorite;
    private bool batchSelected;
    private bool compareSelected;
    internal GeneBankRecordItem(GeneBankRecordView view,bool favorite,GeneticsBrowserText text)
    {
        View=view;
        this.favorite=favorite;
        Text=text;
    }
    internal GeneBankRecordView View {get;}
    private GeneticsBrowserText Text {get;}
    public string RecordId=>View.RecordId;
    public string ItemName=>View.ItemName;
    public string QuantityText=>View.Quantity.ToString(CultureInfo.InvariantCulture);
    public string QualityLabel=>View.QualityLabel;
    public string SpeciesName=>View.SpeciesName;
    public string KnowledgeLabel=>View.KnowledgeLabel;
    public string StatusLine=>string.Concat(View.ItemName," ×",QuantityText," [",QualityLabel,"]");
    public string DisplayLine=>string.Concat(StatusLine,
        string.IsNullOrWhiteSpace(View.VisibleVarietyName)?string.Empty:string.Concat(" [",View.VisibleVarietyName,"]"),
        favorite?string.Concat(" [",Text.Text("bank.marker.favorite"),"]"):string.Empty,
        View.Protected?string.Concat(" [",Text.Text("bank.marker.protected"),"]"):string.Empty);
    public string Summary=>BuildSummary();
    public string ProtectionLabel=>GeneBankPresentation.ProtectionLabel(View.Protected,Text);
    public string CoverageLabel=>View.IsCarrier
        ?(string.IsNullOrWhiteSpace(View.CarrierSummary)?Text.Text("bank.carrier.restricted"):View.CarrierSummary)
        :View.VisibleTraits.Count==0
            ?Text.Text("material.value.no-phenotype")
            :string.Join(Text.Text("tooltip.list-separator"),
                View.VisibleTraits.Select(row=>string.Concat(row.Label,Text.Text("tooltip.pair-separator"),row.Value)));
    public string PloidyLine=>string.Concat(Text.Text("material.field.ploidy"),Text.Text("tooltip.pair-separator"),
        View.VisiblePloidyText);
    public string GenotypeLine=>string.Concat(Text.Text("material.field.genotype"),Text.Text("tooltip.pair-separator"),
        View.VisibleGenotypeText);
    public bool Protected=>View.Protected;
    public bool Favorite
    {
        get=>favorite;
        internal set
        {
            if(favorite==value)return;
            favorite=value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FavoriteLabel));
            OnPropertyChanged(nameof(DisplayLine));
        }
    }
    public string FavoriteLabel=>Text.Text(favorite?"bank.favorite.active":"bank.favorite.inactive");
    public bool BatchSelected
    {
        get=>batchSelected;
        internal set
        {
            if(batchSelected==value)return;
            batchSelected=value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(BatchLabel));
        }
    }
    public string BatchLabel=>Text.Text(batchSelected?"bank.batch.deselect":"bank.batch.select");
    public bool CompareSelected
    {
        get=>compareSelected;
        internal set
        {
            if(compareSelected==value)return;
            compareSelected=value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CompareLabel));
        }
    }
    public string CompareLabel=>Text.Text(compareSelected?"bank.compare.remove":"bank.compare.add");
    public string WithdrawStackLabel=>Text.Text("bank.action.withdraw-stack");
    public string WithdrawOneLabel=>Text.Text("bank.action.withdraw-one");
    public string ProtectLabel=>Text.Text(View.Protected?"bank.action.unprotect":"bank.action.protect");
    public string ProtectActionLabel=>ProtectLabel;

    private string BuildSummary()
    {
        var parts=new List<string>{View.SpeciesName};
        if(!string.IsNullOrWhiteSpace(View.VisibleVarietyName))parts.Add(View.VisibleVarietyName!);
        if(!string.IsNullOrWhiteSpace(View.RoleLabel))parts.Add(View.RoleLabel);
        if(View.IsCarrier)
        {
            parts.Add(string.IsNullOrWhiteSpace(View.CarrierSummary)
                ?Text.Text("bank.carrier.restricted"):View.CarrierSummary);
            return string.Join(Text.Text("tooltip.separator"),parts);
        }
        if(View.VisibleTraits.Count>0)
            parts.Add(string.Join(Text.Text("tooltip.list-separator"),
                View.VisibleTraits.Select(row=>string.Concat(row.Label,Text.Text("tooltip.pair-separator"),row.Value))));
        else
            parts.Add(Text.Text("material.value.no-phenotype"));
        if(View.GenotypeAllowed)parts.Add(View.VisibleGenotypeText);
        else parts.Add(Text.Text("codex.state.restricted"));
        return string.Join(Text.Text("tooltip.separator"),parts);
    }
}

internal sealed class GeneBankInventorySlotItem
{
    internal GeneBankInventorySlotItem(GeneBankInventoryItem item,GeneticsBrowserText text)
    {
        Item=item;
        DisplayLine=string.Concat(item.ItemName," ×",
            item.Quantity.ToString(CultureInfo.InvariantCulture)," [",item.QualityLabel,"]");
        StatusLabel=item.CanDeposit
            ?text.Text("bank.inventory.eligible")
            :(!string.IsNullOrWhiteSpace(item.ReasonLabel)
                ?item.ReasonLabel!
                :text.Text("bank.inventory.ineligible"));
        DepositStackLabel=text.Text("bank.action.deposit-stack");
        DepositOneLabel=text.Text("bank.action.deposit-one");
    }
    internal GeneBankInventoryItem Item {get;}
    public int SlotIndex=>Item.SlotIndex;
    public string ItemName=>Item.ItemName;
    public string QuantityText=>Item.Quantity.ToString(CultureInfo.InvariantCulture);
    public string QualityLabel=>Item.QualityLabel;
    public bool CanDeposit=>Item.CanDeposit;
    public string? MaterialId=>Item.MaterialId;
    public string DisplayLine {get;}
    public string StatusLabel {get;}
    public string DepositStackLabel {get;}
    public string DepositOneLabel {get;}
    public float Opacity=>CanDeposit?1f:0.55f;
}

internal sealed class GeneBankViewModel : ObservableObject
{
    private const int PageSize=10;
    private const int MaximumCompare=4;
    private const int MaximumMergeAttempts=256;

    private sealed class PendingOperation
    {
        internal HostGeneBankRequest Request {get;init;} =null!;
        internal HostGeneBankOperationResult Result {get;init;} =null!;
        internal Action<HostGeneBankOperationResult>? OnConfirmed {get;init;}
        internal Action? OnCancelled {get;init;}
        internal string Message {get;init;}="";
        internal string CancelMessage {get;init;}="";
    }

    private sealed class GeneBankBatchCounts
    {
        internal int Completed;
        internal int SkippedUnsupported;
        internal int SkippedProtected;
        internal int Incompatible;
        internal int Failed;
        internal int Remaining;
        internal bool SpaceFull;
        internal bool StoppedRecovery;
        internal bool CancelledMixed;
        internal bool LimitReached;
        internal string? LastErrorCode;
    }

    private sealed class MergeState
    {
        internal int Completed;
        internal int SkippedProtected;
        internal int Incompatible;
        internal int Failed;
        internal int Attempts;
        internal int CancelledMixed;
        internal bool LimitReached;
        internal bool StoppedRecovery;
        internal string? LastErrorCode;
        internal readonly HashSet<string> TriedPairs=new(StringComparer.Ordinal);
    }

    private readonly Func<GeneBankViewSource> sourceProvider;
    private readonly IGeneBankOperations operations;
    private readonly GeneBankFavoritesState favorites;
    private readonly string playerId;
    private readonly Action? favoritesChanged;
    private readonly GeneticsBrowserText text;
    private readonly Func<string> requestIdFactory;
    private readonly Func<EvaluationRuleSet?>? evaluationRuleSetProvider;
    private readonly EvaluationService? evaluationService;
    private readonly EvaluationAuthority evaluationAuthority;
    private readonly Func<string>? saveScopeProvider;
    private readonly Func<IReadOnlyDictionary<string,TastingEffectRange>?>? effectRangesProvider;
    private readonly int evaluationDisplayDecimals;
    private readonly UseEvaluationFilterPanel useFilterPanel=new();
    private EvaluationRuleSet? currentRuleSet;
    private string? lazyEvaluatedUseId;
    private Dictionary<string,UseEvaluationItem> lazyUseSummaries=new(StringComparer.Ordinal);
    private string? lazyDetailRecordId;
    private string? lazyDetailRuleFingerprint;
    private string? lazyDetailScope;
    private ResearchDifficulty lazyDetailDifficulty;
    private IReadOnlyList<PresentationSection>? lazyDetailSections;
    private GeneBankViewSource source;
    private readonly List<GeneBankRecordItem> allItems=new();
    private readonly Dictionary<string,GeneBankRecordItem> itemsById=new(StringComparer.Ordinal);
    private List<GeneBankRecordItem> filtered=new();
    private readonly List<GeneBankInventorySlotItem> inventoryItems=new();
    private readonly HashSet<string> selectedRecordIds=new(StringComparer.Ordinal);
    private readonly List<string> compareOrder=new();
    private readonly HashSet<string> compareIds=new(StringComparer.Ordinal);
    private readonly HashSet<string> batchSelectedIds=new(StringComparer.Ordinal);
    private readonly HashSet<string> alleleVocabulary=new(StringComparer.Ordinal);
    private GeneBankInventorySlotItem[] inventoryView=Array.Empty<GeneBankInventorySlotItem>();

    private GeneBankViewMode viewMode=GeneBankViewMode.All;
    private GeneBankGroupMode groupMode=GeneBankGroupMode.Species;
    private GeneBankSortMode sortMode=GeneBankSortMode.Name;
    private string? speciesFilter;
    private string? groupFilter;
    private string? lineageFilter;
    private string? traitFilter;
    private int? qualityFilter;
    private int? ploidyFilter;
    private int? generationFilter;
    private string searchText="";
    private string withdrawQuantityText="1";
    private ResearchDifficulty lastSourceDifficulty=(ResearchDifficulty)(-1);
    private int pageIndex;
    private string? selectedRecordId;
    private GeneBankRecordItem? selectedRecord;
    private PendingOperation? pending;
    private GeneBankBatchCounts lastBatch=new();

    private GeneBankViewOption[] views=Array.Empty<GeneBankViewOption>();
    private GeneBankGroupModeOption[] groupModes=Array.Empty<GeneBankGroupModeOption>();
    private GeneBankSortOption[] sortModes=Array.Empty<GeneBankSortOption>();
    private GeneBankChoiceOption[] speciesFilters=Array.Empty<GeneBankChoiceOption>();
    private GeneBankChoiceOption[] qualityFilters=Array.Empty<GeneBankChoiceOption>();
    private GeneBankChoiceOption[] ploidyFilters=Array.Empty<GeneBankChoiceOption>();
    private GeneBankChoiceOption[] lineageFilters=Array.Empty<GeneBankChoiceOption>();
    private GeneBankChoiceOption[] generationFilters=Array.Empty<GeneBankChoiceOption>();
    private GeneBankChoiceOption[] traitFilters=Array.Empty<GeneBankChoiceOption>();
    private GeneBankChoiceOption[] groupFilters=Array.Empty<GeneBankChoiceOption>();

    internal GeneBankViewModel(Func<GeneBankViewSource> sourceProvider,IGeneBankOperations operations,
        GeneBankFavoritesState favorites,string playerId,Action? favoritesChanged,GeneticsBrowserText text,
        Func<string>? requestIdFactory=null,Func<EvaluationRuleSet?>? ruleSetProvider=null,
        EvaluationService? evaluationService=null,EvaluationAuthority evaluationAuthority=EvaluationAuthority.HostAuthoritative,
        Func<string>? saveScopeProvider=null,
        Func<IReadOnlyDictionary<string,TastingEffectRange>?>? effectRangesProvider=null,
        int evaluationDisplayDecimals=1)
    {
        this.sourceProvider=sourceProvider??throw new ArgumentNullException(nameof(sourceProvider));
        this.operations=operations??throw new ArgumentNullException(nameof(operations));
        this.favorites=favorites??throw new ArgumentNullException(nameof(favorites));
        if(string.IsNullOrWhiteSpace(playerId))throw new ArgumentException("Player ID required.",nameof(playerId));
        this.playerId=playerId;
        this.favoritesChanged=favoritesChanged;
        this.text=text??throw new ArgumentNullException(nameof(text));
        this.requestIdFactory=requestIdFactory??(()=>Guid.NewGuid().ToString("N"));
        this.evaluationRuleSetProvider=ruleSetProvider;
        this.evaluationService=evaluationService;
        this.evaluationAuthority=evaluationAuthority;
        this.saveScopeProvider=saveScopeProvider;
        this.effectRangesProvider=effectRangesProvider;
        this.evaluationDisplayDecimals=Math.Clamp(evaluationDisplayDecimals,0,2);
        source=GeneBankViewSource.Unavailable();
        InitializeStaticOptions();
        Refresh();
    }

    private void InitializeStaticOptions()
    {
        views=new[]
        {
            new GeneBankViewOption(GeneBankViewMode.All,text.Text("bank.view.all")),
            new GeneBankViewOption(GeneBankViewMode.Favorites,text.Text("bank.view.favorites")),
            new GeneBankViewOption(GeneBankViewMode.Protected,text.Text("bank.view.protected"))
        };
        views[0].Selected=true;
        groupModes=new[]
        {
            new GeneBankGroupModeOption(GeneBankGroupMode.Species,text.Text("bank.group.species")),
            new GeneBankGroupModeOption(GeneBankGroupMode.VisiblePhenotype,text.Text("bank.group.phenotype")),
            new GeneBankGroupModeOption(GeneBankGroupMode.Genotype,text.Text("bank.group.genotype"))
        };
        groupModes[0].Selected=true;
        sortModes=new[]
        {
            new GeneBankSortOption(GeneBankSortMode.Name,text.Text("bank.sort.name")),
            new GeneBankSortOption(GeneBankSortMode.Quality,text.Text("bank.sort.quality")),
            new GeneBankSortOption(GeneBankSortMode.Quantity,text.Text("bank.sort.quantity"))
        };
        sortModes[0].Selected=true;
    }

    public string Title=>text.Text("bank.title");
    public string Subtitle=>text.Text("bank.subtitle");
    public string ViewsHeader=>text.Text("bank.header.views");
    public string FiltersHeader=>text.Text("bank.header.filters");
    public string SpeciesHeader=>text.Text("bank.header.species");
    public string QualityHeader=>text.Text("bank.header.quality");
    public string PloidyHeader=>text.Text("bank.header.ploidy");
    public string LineageHeader=>text.Text("bank.header.lineage");
    public string GenerationHeader=>text.Text("bank.header.generation");
    public string TraitHeader=>text.Text("bank.header.trait");
    public string GroupHeader=>text.Text("bank.header.group");
    public string GroupModeHeader=>text.Text("bank.header.group-mode");
    public string SortHeader=>text.Text("bank.header.sort");
    public string InventoryHeader=>text.Text("bank.header.inventory");
    public string BankHeader=>text.Text("bank.header.bank");
    public string DetailHeader=>text.Text("bank.header.detail");
    public string CompareHeader=>text.Text("bank.header.compare");
    public string BatchHeader=>text.Text("bank.header.batch");
    public string SearchPlaceholder=>text.Text("bank.search.placeholder");
    public string QuantityLabel=>text.Text("bank.field.quantity");
    public string HelpText=>text.Text("bank.help");
    public string DepositAllLabel=>text.Text("bank.action.deposit-all");
    public string MergeAllLabel=>text.Text("bank.action.merge");
    public string WithdrawBatchLabel=>text.Text("bank.action.withdraw-batch");
    public string ClearFiltersLabel=>text.Text("bank.action.clear-filters");
    public string CompareClearLabel=>text.Text("bank.action.clear-compare");
    public string ConfirmLabel=>text.Text("bank.action.confirm");
    public string CancelLabel=>text.Text("bank.action.cancel");
    public string DepositStackLabel=>text.Text("bank.action.deposit-stack");
    public string DepositOneLabel=>text.Text("bank.action.deposit-one");
    public string WithdrawStackLabel=>text.Text("bank.action.withdraw-stack");
    public string WithdrawOneLabel=>text.Text("bank.action.withdraw-one");
    public string WithdrawQuantityLabel=>text.Text("bank.action.withdraw-quantity");
    public string ProtectLabel=>text.Text("bank.action.protect-toggle");
    public string UnprotectLabel=>text.Text("bank.action.unprotect");
    public string FavoriteToggleLabel=>text.Text("bank.favorite.toggle");
    public string CompareToggleLabel=>text.Text("bank.compare.toggle");
    public string BatchToggleLabel=>text.Text("bank.batch.toggle");
    public string PreviousPageLabel=>text.Text("bank.action.previous-page");
    public string NextPageLabel=>text.Text("bank.action.next-page");

    public IReadOnlyList<GeneBankViewOption> Views=>views;
    public IReadOnlyList<GeneBankGroupModeOption> GroupModes=>groupModes;
    public IReadOnlyList<GeneBankSortOption> SortModes=>sortModes;
    public IReadOnlyList<GeneBankChoiceOption> SpeciesFilters=>speciesFilters;
    public IReadOnlyList<GeneBankChoiceOption> QualityFilters=>qualityFilters;
    public IReadOnlyList<GeneBankChoiceOption> PloidyFilters=>ploidyFilters;
    public IReadOnlyList<GeneBankChoiceOption> LineageFilters=>lineageFilters;
    public IReadOnlyList<GeneBankChoiceOption> GenerationFilters=>generationFilters;
    public IReadOnlyList<GeneBankChoiceOption> TraitFilters=>traitFilters;
    public IReadOnlyList<GeneBankChoiceOption> GroupFilters=>groupFilters;
    public bool HasUseFilter=>!source.IsGuestReadOnly&&useFilterPanel.HasUseOptions;
    public string UseFilterHeader=>text.Text("bank.header.use");
    public IReadOnlyList<UseEvaluationUseOption> UseFilters=>useFilterPanel.UseOptions;
    public string MinGradeHeader=>text.Text("bank.header.min-grade");
    public IReadOnlyList<UseEvaluationGradeOption> MinGradeFilters=>useFilterPanel.GradeOptions;
    public string EvaluationStatusHeader=>text.Text("bank.header.evaluation-status");
    public IReadOnlyList<UseEvaluationStatusOption> EvaluationStatusFilters=>useFilterPanel.StatusOptions;
    public string UseSortHeader=>text.Text("bank.header.use-sort");
    public IReadOnlyList<UseEvaluationSortOption> UseSortOptions=>useFilterPanel.SortOptions;
    public bool HasSpeciesFilter=>speciesFilters.Length>1;
    public bool HasQualityFilter=>qualityFilters.Length>1;
    public bool HasPloidyFilter=>ploidyFilters.Length>1;
    public bool HasLineageFilter=>lineageFilters.Length>1;
    public bool HasGenerationFilter=>generationFilters.Length>1;
    public bool HasTraitFilter=>traitFilters.Length>1;
    public bool HasGroupFilter=>groupFilters.Length>1;

    public string SearchText
    {
        get=>searchText;
        set
        {
            var normalized=value??string.Empty;
            if(string.Equals(searchText,normalized,StringComparison.Ordinal))return;
            searchText=normalized;
            pageIndex=0;
            OnPropertyChanged();
            ApplyFilters();
            NotifyDynamic();
        }
    }

    public string WithdrawQuantityText
    {
        get=>withdrawQuantityText;
        set
        {
            var normalized=value??string.Empty;
            if(string.Equals(withdrawQuantityText,normalized,StringComparison.Ordinal))return;
            withdrawQuantityText=normalized;
            OnPropertyChanged();
        }
    }

    public IReadOnlyList<GeneBankInventorySlotItem> InventoryItems=>inventoryView;
    public bool HasInventory=>inventoryView.Length>0;
    public bool IsInventoryEmpty=>inventoryView.Length==0;
    public string InventoryEmptyMessage=>text.Text("bank.inventory.empty");
    public IReadOnlyList<GeneBankRecordItem> Entries=>filtered.Skip(pageIndex*PageSize).Take(PageSize).ToArray();
    public bool HasEntries=>filtered.Count>0;
    public bool IsEmpty=>filtered.Count==0;
    public int TotalEntries=>filtered.Count;
    public int TotalPages=>Math.Max(1,(filtered.Count+PageSize-1)/PageSize);
    public int CurrentPage=>pageIndex+1;
    public string PageInfo=>text.Format("bank.page",CurrentPage,TotalPages,TotalEntries);
    public string EntriesHeader=>text.Format("bank.results",TotalEntries);
    public string EmptyMessage {get;private set;}="";
    public bool HasSelection=>selectedRecord!=null;
    public bool HasBatchSelection=>batchSelectedIds.Count>0;
    public GeneBankRecordItem? SelectedRecordItem=>selectedRecord;
    public string SelectedTitle=>selectedRecord?.View.ItemName??text.Text("bank.detail.empty-title");
    public string SelectedSubtitle=>selectedRecord==null?string.Empty:
        string.Concat(selectedRecord.View.SpeciesName,text.Text("tooltip.separator"),
            selectedRecord.View.QualityLabel);
    public string SelectedStatusLabel=>selectedRecord?.View.KnowledgeLabel??string.Empty;
    public string SelectedProtectionLabel=>selectedRecord==null?string.Empty:
        GeneBankPresentation.ProtectionLabel(selectedRecord.View.Protected,text);
    public string SelectedFavoriteLabel=>selectedRecord==null?string.Empty:
        text.Text(selectedRecord.Favorite?"bank.favorite.active":"bank.favorite.inactive");
    public string SelectedGenotypeLine=>selectedRecord?.GenotypeLine??string.Empty;
    public string SelectedPloidyLine=>selectedRecord?.PloidyLine??string.Empty;
    public IReadOnlyList<PresentationSection> SelectedSections=>GetSelectedSections();
    public string SelectedNote=>selectedRecord?.View.Detail.Note??string.Empty;
    public IReadOnlyList<GeneBankComparisonRow> ComparisonRows=>BuildComparisonRows();
    public bool HasComparison=>compareOrder.Count>=2;
    public string ComparisonHeader=>text.Format("bank.compare.header",compareOrder.Count);
    public bool CanWrite=>source.CanWrite;
    public bool IsReadOnly=>!source.CanWrite;
    public bool IsGuestReadOnly=>source.IsGuestReadOnly;
    public string ReadOnlyReason=>!source.CanWrite
        ?(!string.IsNullOrWhiteSpace(source.ReadOnlyReason)
            ?source.ReadOnlyReason
            :text.Text(source.IsGuestReadOnly?"bank.readonly.guest":"bank.readonly.unavailable"))
        :string.Empty;
    public string StatusMessage {get;private set;}="";
    public bool HasStatus=>!string.IsNullOrWhiteSpace(StatusMessage);
    public bool HasPendingConfirmation=>pending!=null;
    public string PendingConfirmationText=>pending?.Message??string.Empty;
    public string PendingCancelText=>pending?.CancelMessage??string.Empty;
    public string SourceStatusText=>source.IsGuestReadOnly
        ?text.Text("bank.sync.guest")
        :source.CanWrite?text.Text("bank.sync.host"):text.Text("bank.sync.unavailable");

    public int LastBatchCompleted=>lastBatch.Completed;
    public int LastBatchSkipped=>lastBatch.SkippedUnsupported+lastBatch.SkippedProtected+lastBatch.Incompatible;
    public int LastBatchFailed=>lastBatch.Failed;
    public int LastBatchRemaining=>lastBatch.Remaining;
    public int LastBatchProtectedSkipped=>lastBatch.SkippedProtected;
    public bool LastBatchSpaceFull=>lastBatch.SpaceFull;
    public bool LastBatchStoppedRecovery=>lastBatch.StoppedRecovery;
    public bool LastBatchCancelledMixed=>lastBatch.CancelledMixed;
    public bool LastMergeCancelledMixed=>lastBatch.CancelledMixed;
    public int LastMergeCompleted=>lastBatch.Completed;
    public int LastMergeIncompatible=>lastBatch.Incompatible;
    public int LastMergeSkippedProtected=>lastBatch.SkippedProtected;

    /// <summary>重新读取权威只读源并重建可见模型、筛选选项与当前页。</summary>
    public void Refresh()
    {
        source=SafeSource();
        var difficulty=source.Difficulty;
        bool difficultyChanged=lastSourceDifficulty!=(ResearchDifficulty)(-1)&&lastSourceDifficulty!=difficulty;
        lastSourceDifficulty=difficulty;
        if(difficultyChanged)
        {
            // 切换科研难度后清除可能指向旧可见字段的自由搜索与分组过滤；其余选项由 RebuildOptions 重新投影/失效。
            searchText=string.Empty;
            groupFilter=null;
            pageIndex=0;
        }
        lazyEvaluatedUseId=null;
        lazyUseSummaries=new Dictionary<string,UseEvaluationItem>(StringComparer.Ordinal);
        lazyDetailRecordId=null;
        lazyDetailRuleFingerprint=null;
        lazyDetailScope=null;
        lazyDetailSections=null;
        RebuildItems();
        RebuildInventory();
        RebuildOptions();
        ApplyFilters();
        NotifyAll();
        if(difficultyChanged)OnPropertyChanged(nameof(SearchText));
    }

    private GeneBankViewSource SafeSource()
    {
        try
        {
            return sourceProvider()??GeneBankViewSource.Unavailable();
        }
        catch(Exception)
        {
            return GeneBankViewSource.Unavailable();
        }
    }

    private void RebuildItems()
    {
        string? previousSelected=selectedRecordId;
        var previousBatch=new HashSet<string>(batchSelectedIds,StringComparer.Ordinal);
        var previousCompare=new HashSet<string>(compareIds,StringComparer.Ordinal);
        var favoriteIds=favorites.ForPlayer(playerId).ToHashSet(StringComparer.Ordinal);
        allItems.Clear();
        itemsById.Clear();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var view in source.Records??Array.Empty<GeneBankRecordView>())
        {
            if(view==null||string.IsNullOrWhiteSpace(view.RecordId)||!seen.Add(view.RecordId))continue;
            var item=new GeneBankRecordItem(view,favoriteIds.Contains(view.RecordId),text);
            item.BatchSelected=previousBatch.Contains(view.RecordId);
            allItems.Add(item);
            itemsById[view.RecordId]=item;
        }
        batchSelectedIds.RemoveWhere(id=>!seen.Contains(id));
        compareOrder.RemoveAll(id=>!seen.Contains(id));
        compareIds.RemoveWhere(id=>!seen.Contains(id));
        foreach(var item in allItems)
        {
            item.CompareSelected=compareIds.Contains(item.RecordId)&&previousCompare.Contains(item.RecordId);
            item.BatchSelected=previousBatch.Contains(item.RecordId);
        }
        selectedRecordId=previousSelected!=null&&seen.Contains(previousSelected)?previousSelected:null;
        selectedRecord=null;
        alleleVocabulary.Clear();
        foreach(var item in allItems)
            foreach(var gene in item.View.GeneSearch)
                foreach(var allele in gene.Alleles)
                    if(!string.IsNullOrWhiteSpace(allele))alleleVocabulary.Add(allele);
    }

    private void RebuildInventory()
    {
        inventoryItems.Clear();
        foreach(var item in source.Inventory??Array.Empty<GeneBankInventoryItem>())
        {
            if(item==null)continue;
            inventoryItems.Add(new GeneBankInventorySlotItem(item,text));
        }
        inventoryView=inventoryItems.ToArray();
    }

    private void RebuildOptions()
    {
        var viewsSeen=allItems.Select(item=>item.View).ToArray();
        speciesFilters=BuildChoiceOptions(speciesFilter,
            viewsSeen.Select(view=>(view.SpeciesId,view.SpeciesName))
                .Where(pair=>!string.IsNullOrEmpty(pair.Item1))
                .Distinct()
                .OrderBy(pair=>pair.Item2,StringComparer.Ordinal).ThenBy(pair=>pair.Item1,StringComparer.Ordinal),
            "bank.filter.all-species",out speciesFilter);
        qualityFilters=BuildChoiceOptions(qualityFilter?.ToString(CultureInfo.InvariantCulture),
            viewsSeen.Select(view=>view.Quality).Distinct().OrderBy(value=>value)
                .Select(value=>(value.ToString(CultureInfo.InvariantCulture),GeneBankPresentation.QualityLabel(value,text))),
            "bank.filter.all-quality",out string? qualityKey);
        qualityFilter=qualityKey!=null&&int.TryParse(qualityKey,NumberStyles.None,CultureInfo.InvariantCulture,
            out int parsedQuality)?parsedQuality:null;
        ploidyFilters=BuildChoiceOptions(ploidyFilter?.ToString(CultureInfo.InvariantCulture),
            viewsSeen.Where(view=>view.PloidyVisible&&view.VisiblePloidy.HasValue)
                .Select(view=>view.VisiblePloidy!.Value).Distinct().OrderBy(value=>value)
                .Select(value=>(value.ToString(CultureInfo.InvariantCulture),text.PloidyText(value))),
            "bank.filter.all-ploidy",out string? ploidyKey);
        ploidyFilter=ploidyKey!=null&&int.TryParse(ploidyKey,NumberStyles.None,CultureInfo.InvariantCulture,
            out int parsedPloidy)?parsedPloidy:null;
        lineageFilters=BuildChoiceOptions(lineageFilter,
            viewsSeen.Where(view=>view.LineageAllowed&&!string.IsNullOrEmpty(view.VisibleLineageKey))
                .Select(view=>(view.VisibleLineageKey,view.VisibleLineageText)).Distinct()
                .OrderBy(pair=>pair.Item2,StringComparer.Ordinal),
            "bank.filter.all-lineage",out lineageFilter);
        generationFilters=BuildChoiceOptions(generationFilter?.ToString(CultureInfo.InvariantCulture),
            viewsSeen.Where(view=>view.LineageAllowed&&view.VisibleGeneration.HasValue)
                .Select(view=>view.VisibleGeneration!.Value).Distinct().OrderBy(value=>value)
                .Select(value=>(value.ToString(CultureInfo.InvariantCulture),
                    text.Format("lineage.generation",value))),
            "bank.filter.all-generation",out string? generationKey);
        generationFilter=generationKey!=null&&int.TryParse(generationKey,NumberStyles.None,
            CultureInfo.InvariantCulture,out int parsedGeneration)?parsedGeneration:null;
        traitFilters=BuildChoiceOptions(traitFilter,
            viewsSeen.SelectMany(view=>view.VisibleTraits)
                .GroupBy(trait=>trait.EffectId,StringComparer.Ordinal)
                .Select(group=>(group.Key,group.First().Label))
                .OrderBy(pair=>pair.Item2,StringComparer.Ordinal).ThenBy(pair=>pair.Key,StringComparer.Ordinal),
            "bank.filter.all-traits",out traitFilter);
        groupFilters=BuildChoiceOptions(groupFilter,
            viewsSeen.GroupBy(view=>GeneBankGrouping.GroupKey(view,groupMode),StringComparer.Ordinal)
                .Select(group=>(group.Key,GeneBankGrouping.GroupLabel(group.First(),groupMode,text)))
                .OrderBy(pair=>pair.Item2,StringComparer.Ordinal).ThenBy(pair=>pair.Key,StringComparer.Ordinal),
            "bank.filter.all-groups",out groupFilter);
        currentRuleSet=SafeRuleSet();
        useFilterPanel.Rebuild(currentRuleSet,text,!source.IsGuestReadOnly&&evaluationRuleSetProvider!=null);
        foreach(var option in views)option.Selected=option.Mode==viewMode;
        foreach(var option in groupModes)option.Selected=option.Mode==groupMode;
        foreach(var option in sortModes)option.Selected=option.Mode==sortMode;
    }

    private GeneBankChoiceOption[] BuildChoiceOptions(string? selectedKey,
        IEnumerable<(string Key,string Label)> sourceOptions,string allKey,out string? resolvedKey)
    {
        var list=new List<(string Key,string Label)>{(string.Empty,text.Text(allKey))};
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var pair in sourceOptions)
        {
            if(string.IsNullOrEmpty(pair.Key)||!seen.Add(pair.Key))continue;
            list.Add(pair);
        }
        resolvedKey=!string.IsNullOrEmpty(selectedKey)&&list.Any(pair=>pair.Key==selectedKey)?selectedKey:null;
        var result=new GeneBankChoiceOption[list.Count];
        for(int i=0;i<list.Count;i++)
        {
            result[i]=new GeneBankChoiceOption(list[i].Key.Length==0?null:list[i].Key,list[i].Label)
            {
                Selected=list[i].Key.Length==0?selectedKey==null:selectedKey==list[i].Key
            };
        }
        return result;
    }

    private EvaluationRuleSet? SafeRuleSet()
    {
        try
        {
            var rules=evaluationRuleSetProvider?.Invoke();
            return rules!=null&&rules.IsTrusted?rules:null;
        }
        catch(Exception)
        {
            return null;
        }
    }

    private string CurrentSaveScope()
    {
        try
        {
            var scope=saveScopeProvider?.Invoke();
            if(!string.IsNullOrWhiteSpace(scope))return scope!;
        }
        catch(Exception)
        {
        }
        return "default";
    }

    private UseEvaluationItem? EvaluationFor(GeneBankRecordItem item,string? useId)
    {
        if(string.IsNullOrWhiteSpace(useId))return null;
        if(lazyUseSummaries.TryGetValue(item.RecordId,out var lazy))return lazy;
        return item.View.UseEvaluations.TryGetValue(useId!,out var eager)?eager:null;
    }

    /// <summary>
    /// 按需为当前选中的单一用途生成轻量投影摘要；同一规范上下文内重复筛选/排序直接复用，
    /// 不预计算未选择用途、贡献项、限制因素或改良建议。
    /// </summary>
    private void EnsureUseSummaries(string selectedUse)
    {
        if(evaluationService==null||currentRuleSet==null||!currentRuleSet.IsTrusted)return;
        if(string.Equals(lazyEvaluatedUseId,selectedUse,StringComparison.Ordinal))return;
        lazyEvaluatedUseId=selectedUse;
        var summaries=new Dictionary<string,UseEvaluationItem>(StringComparer.Ordinal);
        var difficulty=source.Difficulty;
        string scope=CurrentSaveScope();
        foreach(var item in allItems)
        {
            var view=item.View;
            if(view.IsCarrier||view.EvaluationPhenotype==null)continue;
            try
            {
                var subject=EvaluationSubjectFactory.RawMaterial(view.SpeciesId,view.EvaluationItemId,
                    view.EvaluationCategory);
                summaries[item.RecordId]=UseEvaluationPresenter.EvaluateSummary(evaluationService,currentRuleSet,
                    subject,view.EvaluationPhenotype,selectedUse,evaluationAuthority,evaluationDisplayDecimals,
                    scope,true,null,difficulty,text);
            }
            catch(Exception)
            {
            }
        }
        lazyUseSummaries=summaries;
    }

    private IReadOnlyList<PresentationSection> GetSelectedSections()
    {
        var record=selectedRecord;
        if(record==null)return Array.Empty<PresentationSection>();
        var baseSections=record.View.Detail.Sections;
        if(evaluationService==null||currentRuleSet==null||!currentRuleSet.IsTrusted||
            record.View.IsCarrier||record.View.EvaluationPhenotype==null)return baseSections;
        string evaluationHeader=text.Text("material.section.evaluation");
        if(baseSections.Any(section=>section.Header==evaluationHeader))return baseSections;
        string scope=CurrentSaveScope();
        string fingerprint=currentRuleSet.Fingerprint;
        var difficulty=source.Difficulty;
        if(lazyDetailSections!=null&&
            string.Equals(lazyDetailRecordId,record.RecordId,StringComparison.Ordinal)&&
            string.Equals(lazyDetailRuleFingerprint,fingerprint,StringComparison.Ordinal)&&
            string.Equals(lazyDetailScope,scope,StringComparison.Ordinal)&&
            lazyDetailDifficulty==difficulty)
            return lazyDetailSections;
        IReadOnlyList<PresentationSection> sections=baseSections;
        try
        {
            var subject=EvaluationSubjectFactory.RawMaterial(record.View.SpeciesId,record.View.EvaluationItemId,
                record.View.EvaluationCategory);
            IReadOnlyDictionary<string,TastingEffectRange>? ranges=null;
            try{ranges=effectRangesProvider?.Invoke();}catch(Exception){ranges=null;}
            var items=UseEvaluationPresenter.EvaluateAll(evaluationService,currentRuleSet,subject,
                record.View.EvaluationPhenotype,evaluationAuthority,evaluationDisplayDecimals,scope,true,null,
                difficulty,text,ranges);
            var rows=UseEvaluationText.BuildMaterialRows(items,text,subject.Category);
            if(rows.Count>0)
            {
                var combined=new List<PresentationSection>(baseSections.Count+1);
                combined.AddRange(baseSections);
                combined.Add(new PresentationSection(evaluationHeader,rows));
                sections=combined.AsReadOnly();
            }
        }
        catch(Exception)
        {
            sections=baseSections;
        }
        lazyDetailRecordId=record.RecordId;
        lazyDetailRuleFingerprint=fingerprint;
        lazyDetailScope=scope;
        lazyDetailDifficulty=difficulty;
        lazyDetailSections=sections;
        return sections;
    }

    private void ApplyFilters()
    {
        IEnumerable<GeneBankRecordItem> query=allItems;
        if(viewMode==GeneBankViewMode.Favorites)query=query.Where(item=>item.Favorite);
        else if(viewMode==GeneBankViewMode.Protected)query=query.Where(item=>item.View.Protected);
        if(!string.IsNullOrEmpty(speciesFilter))
            query=query.Where(item=>string.Equals(item.View.SpeciesId,speciesFilter,StringComparison.Ordinal));
        if(groupFilter!=null)
            query=query.Where(item=>string.Equals(GeneBankGrouping.GroupKey(item.View,groupMode),groupFilter,
                StringComparison.Ordinal));
        if(qualityFilter.HasValue)query=query.Where(item=>item.View.Quality==qualityFilter.Value);
        if(ploidyFilter.HasValue)
            query=query.Where(item=>item.View.PloidyVisible&&item.View.VisiblePloidy==ploidyFilter.Value);
        if(lineageFilter!=null)
            query=query.Where(item=>item.View.LineageAllowed&&
                string.Equals(item.View.VisibleLineageKey,lineageFilter,StringComparison.Ordinal));
        if(generationFilter.HasValue)
            query=query.Where(item=>item.View.LineageAllowed&&item.View.VisibleGeneration==generationFilter.Value);
        if(traitFilter!=null)
            query=query.Where(item=>item.View.VisibleTraits.Any(trait=>
                string.Equals(trait.EffectId,traitFilter,StringComparison.Ordinal)));
        string trimmed=searchText.Trim();
        if(trimmed.Length>0)
            query=query.Where(item=>GeneBankSearch.Matches(item.View,trimmed,alleleVocabulary));
        var filterState=useFilterPanel.State;
        bool useFilterActive=HasUseFilter&&filterState.IsActive;
        if(useFilterActive)
        {
            string selectedUse=filterState.UseId!;
            EnsureUseSummaries(selectedUse);
            query=UseEvaluationFilterEngine.Filter(query,filterState,
                item=>EvaluationFor(item,selectedUse));
        }
        var ordered=sortMode switch
        {
            GeneBankSortMode.Quality=>query.OrderBy(item=>item.View.Quality)
                .ThenBy(item=>item.View.ItemName,StringComparer.Ordinal)
                .ThenBy(item=>item.RecordId,StringComparer.Ordinal).ToList(),
            GeneBankSortMode.Quantity=>query.OrderBy(item=>item.View.Quantity)
                .ThenBy(item=>item.View.ItemName,StringComparer.Ordinal)
                .ThenBy(item=>item.RecordId,StringComparer.Ordinal).ToList(),
            _=>query.OrderBy(item=>item.View.ItemName,StringComparer.Ordinal)
                .ThenBy(item=>item.RecordId,StringComparer.Ordinal).ToList()
        };
        if(useFilterActive)
        {
            string selectedUse=filterState.UseId!;
            ordered=UseEvaluationFilterEngine.Sort(ordered,filterState,
                item=>EvaluationFor(item,selectedUse)).ToList();
        }
        filtered=ordered;
        int pages=Math.Max(1,(filtered.Count+PageSize-1)/PageSize);
        if(pageIndex>=pages)pageIndex=pages-1;
        if(pageIndex<0)pageIndex=0;
        if(selectedRecordId!=null)
            selectedRecord=filtered.FirstOrDefault(item=>item.RecordId==selectedRecordId);
        if(selectedRecord==null&&filtered.Count>0)
        {
            selectedRecord=filtered[0];
            selectedRecordId=selectedRecord.RecordId;
        }
        if(selectedRecord==null)
        {
            selectedRecordId=null;
            selectedRecord=null;
        }
        EmptyMessage=source.Status!=HostGeneBankReadStatus.Available
            ?EmptyMessageFor(source.Status)
            :allItems.Count==0
                ?(source.IsGuestReadOnly?text.Text("bank.empty.waiting"):text.Text("bank.empty.records"))
                :text.Text("bank.empty.filtered");
    }

    private string EmptyMessageFor(HostGeneBankReadStatus status)=>status switch
    {
        HostGeneBankReadStatus.Corrupt=>text.Text("bank.empty.corrupt"),
        HostGeneBankReadStatus.Unauthorized=>text.Text("bank.empty.unauthorized"),
        HostGeneBankReadStatus.Uninitialized=>text.Text("bank.empty.unavailable"),
        _=>text.Text("bank.empty.unavailable")
    };

    private IReadOnlyList<GeneBankComparisonRow> BuildComparisonRows()
    {
        if(!HasComparison)return Array.Empty<GeneBankComparisonRow>();
        var records=compareOrder
            .Select(id=>allItems.FirstOrDefault(item=>item.RecordId==id))
            .Where(item=>item!=null)
            .Select(item=>item!.View).ToArray();
        return records.Length>=2
            ?GeneBankPresentation.BuildComparison(records,text)
            :Array.Empty<GeneBankComparisonRow>();
    }

    public void SelectView(GeneBankViewOption? option)
    {
        if(option==null||!views.Contains(option))return;
        viewMode=option.Mode;
        foreach(var item in views)item.Selected=ReferenceEquals(item,option);
        pageIndex=0;
        ApplyFilters();
        NotifyDynamic();
    }

    public void SelectSpecies(GeneBankChoiceOption? option) =>
        SelectChoice(speciesFilters,option,value=>speciesFilter=value);

    public void SelectQuality(GeneBankChoiceOption? option) =>
        SelectChoice(qualityFilters,option,value=>qualityFilter=value==null?null:
            int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out int parsed)?parsed:null);

    public void SelectPloidy(GeneBankChoiceOption? option) =>
        SelectChoice(ploidyFilters,option,value=>ploidyFilter=value==null?null:
            int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out int parsed)?parsed:null);

    public void SelectLineage(GeneBankChoiceOption? option) =>
        SelectChoice(lineageFilters,option,value=>lineageFilter=value);

    public void SelectGeneration(GeneBankChoiceOption? option) =>
        SelectChoice(generationFilters,option,value=>generationFilter=value==null?null:
            int.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out int parsed)?parsed:null);

    public void SelectTrait(GeneBankChoiceOption? option) =>
        SelectChoice(traitFilters,option,value=>traitFilter=value);

    public void SelectGroup(GeneBankChoiceOption? option) =>
        SelectChoice(groupFilters,option,value=>groupFilter=value);

    /// <summary>选择单一目标用途筛选；联动最低等级、状态与用途排序选项。</summary>
    public void SelectUse(UseEvaluationUseOption? option)
    {
        if(!HasUseFilter||option==null)return;
        useFilterPanel.SelectUse(option);
        pageIndex=0;
        ApplyFilters();
        NotifyDynamic();
    }

    /// <summary>选择最低评价等级筛选；隐藏/不可评价项目不会被当作低等级。</summary>
    public void SelectMinGrade(UseEvaluationGradeOption? option)
    {
        if(!HasUseFilter||option==null)return;
        useFilterPanel.SelectMinGrade(option);
        pageIndex=0;
        ApplyFilters();
        NotifyDynamic();
    }

    /// <summary>选择合法可见评价状态筛选。</summary>
    public void SelectEvaluationStatus(UseEvaluationStatusOption? option)
    {
        if(!HasUseFilter||option==null)return;
        useFilterPanel.SelectStatus(option);
        pageIndex=0;
        ApplyFilters();
        NotifyDynamic();
    }

    /// <summary>选择用途评价升序/降序排序；同等级保持现有稳定排序规则。</summary>
    public void SelectUseSort(UseEvaluationSortOption? option)
    {
        if(!HasUseFilter||option==null)return;
        useFilterPanel.SelectSort(option);
        pageIndex=0;
        ApplyFilters();
        NotifyDynamic();
    }

    private void SelectChoice(GeneBankChoiceOption[] options,GeneBankChoiceOption? option,Action<string?> apply)
    {
        if(option==null||!options.Contains(option))return;
        apply(option.Key);
        foreach(var item in options)item.Selected=ReferenceEquals(item,option);
        pageIndex=0;
        ApplyFilters();
        NotifyDynamic();
    }

    public void SelectGroupMode(GeneBankGroupModeOption? option)
    {
        if(option==null||!groupModes.Contains(option))return;
        groupMode=option.Mode;
        groupFilter=null;
        foreach(var item in groupModes)item.Selected=ReferenceEquals(item,option);
        RebuildOptions();
        ApplyFilters();
        NotifyAll();
    }

    public void SelectSort(GeneBankSortOption? option)
    {
        if(option==null||!sortModes.Contains(option))return;
        sortMode=option.Mode;
        foreach(var item in sortModes)item.Selected=ReferenceEquals(item,option);
        ApplyFilters();
        NotifyDynamic();
    }

    public void ClearFilters()
    {
        speciesFilter=null;
        groupFilter=null;
        lineageFilter=null;
        traitFilter=null;
        qualityFilter=null;
        ploidyFilter=null;
        generationFilter=null;
        searchText=string.Empty;
        useFilterPanel.Clear();
        pageIndex=0;
        RebuildOptions();
        ApplyFilters();
        OnPropertyChanged(nameof(SearchText));
        NotifyAll();
    }

    public void NextPage()
    {
        if(pageIndex+1>=TotalPages)return;
        pageIndex++;
        ApplyFilters();
        NotifyDynamic();
    }

    public void PreviousPage()
    {
        if(pageIndex<=0)return;
        pageIndex--;
        ApplyFilters();
        NotifyDynamic();
    }

    public void SelectRecord(GeneBankRecordItem? item)
    {
        if(item==null||!allItems.Contains(item))return;
        selectedRecord=item;
        selectedRecordId=item.RecordId;
        NotifySelection();
    }

    public void ToggleFavorite(GeneBankRecordItem? item)
    {
        if(item==null)return;
        var current=FindItem(item.RecordId);
        if(current==null)return;
        if(!ToggleFavoriteInternal(current.RecordId))return;
        ApplyFilters();
        NotifyAll();
    }

    private bool ToggleFavoriteInternal(string recordId)
    {
        bool added;
        try{added=favorites.Toggle(playerId,recordId);}
        catch(InvalidOperationException)
        {
            SetStatus(text.Text("bank.error.favorite_limit"));
            return false;
        }
        try{favoritesChanged?.Invoke();}catch{}
        var item=FindItem(recordId);
        if(item!=null)item.Favorite=added;
        return true;
    }

    public void ToggleProtection(GeneBankRecordItem? item)
    {
        if(item==null||!EnsureWritable())return;
        if(HasPendingConfirmation){SetStatus(text.Text("bank.error.pending_confirmation"));return;}
        ReloadSource();
        var current=FindItem(item.RecordId);
        if(current==null){SetStatus(text.Text("bank.error.record_missing"));return;}
        var request=new HostGeneBankRequest(RequestId(),HostGeneBankAction.SetProtection,
            source.CoreRevision,source.BankRevision,RecordId:current.RecordId,Quantity:1,
            ExpectedQuantity:current.View.Quantity,ProtectionValue:!current.View.Protected);
        var result=Submit(request);
        if(result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused)
            SetStatus(text.Format("bank.status.protection",current.View.ItemName,
                text.Text(current.View.Protected?"bank.protected.no":"bank.protected.yes")));
        else SetStatus(ErrorText(result.ErrorCode));
        ReloadSource();
    }

    public void ToggleBatch(GeneBankRecordItem? item)
    {
        if(item==null)return;
        var current=FindItem(item.RecordId);
        if(current==null)return;
        if(current.BatchSelected)
        {
            batchSelectedIds.Remove(current.RecordId);
            current.BatchSelected=false;
        }
        else
        {
            batchSelectedIds.Add(current.RecordId);
            current.BatchSelected=true;
        }
        OnPropertyChanged(nameof(HasBatchSelection));
    }

    public void ToggleCompare(GeneBankRecordItem? item)
    {
        if(item==null)return;
        var current=FindItem(item.RecordId);
        if(current==null)return;
        if(compareIds.Contains(current.RecordId))
        {
            compareIds.Remove(current.RecordId);
            compareOrder.Remove(current.RecordId);
            current.CompareSelected=false;
        }
        else
        {
            if(compareOrder.Count>=MaximumCompare)
            {
                SetStatus(text.Text("bank.error.compare_limit"));
                return;
            }
            compareIds.Add(current.RecordId);
            compareOrder.Add(current.RecordId);
            current.CompareSelected=true;
        }
        OnPropertyChanged(nameof(ComparisonRows));
        OnPropertyChanged(nameof(HasComparison));
        OnPropertyChanged(nameof(ComparisonHeader));
    }

    public void ClearComparison()
    {
        compareIds.Clear();
        compareOrder.Clear();
        foreach(var item in allItems)item.CompareSelected=false;
        OnPropertyChanged(nameof(ComparisonRows));
        OnPropertyChanged(nameof(HasComparison));
        OnPropertyChanged(nameof(ComparisonHeader));
    }

    private sealed record DepositIntent(int SlotIndex,string? MaterialId,int Quantity,int Quality,
        string ItemName,bool CanDeposit)
    {
        internal static DepositIntent Capture(GeneBankInventoryItem item)=>
            new(item.SlotIndex,item.MaterialId,item.Quantity,item.Quality,item.ItemName,item.CanDeposit);
        internal bool Matches(GeneBankInventorySlotItem current)=>
            current.SlotIndex==SlotIndex&&current.CanDeposit==CanDeposit&&
            string.Equals(current.Item.MaterialId,MaterialId,StringComparison.Ordinal)&&
            current.Item.Quantity==Quantity&&current.Item.Quality==Quality&&
            string.Equals(current.Item.ItemName,ItemName,StringComparison.Ordinal);
    }

    public void DepositStack(GeneBankInventorySlotItem? item)=>DepositInventory(item,whole:true);
    public void DepositOne(GeneBankInventorySlotItem? item)=>DepositInventory(item,whole:false);

    private void DepositInventory(GeneBankInventorySlotItem? item,bool whole)
    {
        if(!EnsureWritable())return;
        if(HasPendingConfirmation){SetStatus(text.Text("bank.error.pending_confirmation"));return;}
        if(item==null){SetStatus(text.Text("bank.error.source_changed"));return;}
        var intent=DepositIntent.Capture(item.Item);
        ReloadSource();
        var current=inventoryItems.FirstOrDefault(candidate=>candidate.SlotIndex==intent.SlotIndex);
        if(current==null||!intent.Matches(current))
        {
            SetStatus(text.Text("bank.error.source_changed"));
            return;
        }
        if(!current.CanDeposit||string.IsNullOrWhiteSpace(current.MaterialId))
        {
            SetStatus(text.Text("bank.status.skipped_unsupported"));
            return;
        }
        int quantity=whole?current.Item.Quantity:1;
        if(quantity<=0){SetStatus(text.Text("bank.error.invalid_quantity"));return;}
        var request=new HostGeneBankRequest(RequestId(),HostGeneBankAction.DepositInventory,
            source.CoreRevision,source.BankRevision,SourceSlot:intent.SlotIndex,Quantity:quantity,
            ExpectedMaterialId:intent.MaterialId,ExpectedQuantity:intent.Quantity);
        var result=Submit(request);
        if(result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused)
        {
            if(viewMode==GeneBankViewMode.Favorites)AutoFavorite(result.AffectedRecordIds);
            SetStatus(text.Format("bank.status.deposited",quantity,current.ItemName));
        }
        else
        {
            SetStatus(ErrorText(result.ErrorCode));
        }
        ReloadSource();
    }

    public void DepositAll()
    {
        if(!EnsureWritable())return;
        if(HasPendingConfirmation){SetStatus(text.Text("bank.error.pending_confirmation"));return;}
        ReloadSource();
        var queue=new Queue<DepositIntent>(inventoryItems.Select(item=>DepositIntent.Capture(item.Item)));
        var counts=new GeneBankBatchCounts { Remaining=queue.Count };
        CompleteDepositBatch(queue,counts);
    }

    private void CompleteDepositBatch(Queue<DepositIntent> queue,GeneBankBatchCounts counts)
    {
        while(queue.Count>0)
        {
            counts.Remaining=queue.Count;
            var intent=queue.Dequeue();
            var current=inventoryItems.FirstOrDefault(item=>item.SlotIndex==intent.SlotIndex);
            if(current==null||!intent.Matches(current))
            {
                if(intent.CanDeposit)
                {
                    counts.Failed++;
                    counts.LastErrorCode="host.bank.source_changed";
                    counts.Remaining=queue.Count;
                    break;
                }
                counts.SkippedUnsupported++;
                counts.Remaining=queue.Count;
                continue;
            }
            if(!current.CanDeposit||string.IsNullOrWhiteSpace(current.MaterialId))
            {
                counts.SkippedUnsupported++;
                counts.Remaining=queue.Count;
                continue;
            }
            var request=new HostGeneBankRequest(RequestId(),HostGeneBankAction.DepositInventory,
                source.CoreRevision,source.BankRevision,SourceSlot:intent.SlotIndex,
                Quantity:intent.Quantity,ExpectedMaterialId:intent.MaterialId,
                ExpectedQuantity:intent.Quantity);
            var result=Submit(request);
            if(result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused)
            {
                counts.Completed++;
                if(viewMode==GeneBankViewMode.Favorites)AutoFavorite(result.AffectedRecordIds);
                ReloadBatchSource(rebuildInventory:true);
                counts.Remaining=queue.Count;
                continue;
            }
            if(IsRecoveryLike(result.Status)||result.Status is HostOperationStatus.Unavailable or
                HostOperationStatus.Unauthorized or HostOperationStatus.Uninitialized or
                HostOperationStatus.Unsupported)
            {
                counts.StoppedRecovery=true;
                counts.LastErrorCode=result.ErrorCode;
                counts.Remaining=queue.Count+1;
                break;
            }
            counts.Failed++;
            counts.LastErrorCode=result.ErrorCode;
            counts.Remaining=queue.Count;
            break;
        }
        lastBatch=counts;
        SetStatus(BuildBatchStatus(counts));
        NotifyBatch();
        ReloadSource();
    }

    public void WithdrawStack(GeneBankRecordItem? item)=>SubmitWithdraw(item,0,wholeStack:true);
    public void WithdrawOne(GeneBankRecordItem? item)=>SubmitWithdraw(item,1);
    public void WithdrawStackSelected()=>SubmitWithdraw(selectedRecord,0,wholeStack:true);
    public void WithdrawOneSelected()=>SubmitWithdraw(selectedRecord,1);
    public void ToggleFavoriteSelected()=>ToggleFavorite(selectedRecord);
    public void ToggleProtectionSelected()=>ToggleProtection(selectedRecord);
    public void ToggleBatchSelected()=>ToggleBatch(selectedRecord);
    public void ToggleCompareSelected()=>ToggleCompare(selectedRecord);

    public void WithdrawQuantitySelected()
    {
        if(!int.TryParse(withdrawQuantityText.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out int quantity)||
            quantity<=0)
        {
            SetStatus(text.Text("bank.error.invalid_quantity"));
            return;
        }
        SubmitWithdraw(selectedRecord,quantity);
    }

    public void WithdrawQuantity(GeneBankRecordItem? item)
    {
        if(!int.TryParse(withdrawQuantityText.Trim(),NumberStyles.None,CultureInfo.InvariantCulture,out int quantity)||
            quantity<=0)
        {
            SetStatus(text.Text("bank.error.invalid_quantity"));
            return;
        }
        SubmitWithdraw(item,quantity);
    }

    private void SubmitWithdraw(GeneBankRecordItem? item,int quantity,bool wholeStack=false)
    {
        if(!EnsureWritable())return;
        if(HasPendingConfirmation){SetStatus(text.Text("bank.error.pending_confirmation"));return;}
        if(item==null){SetStatus(text.Text("bank.error.record_missing"));return;}
        ReloadSource();
        var current=FindItem(item.RecordId);
        if(current==null){SetStatus(text.Text("bank.error.record_missing"));return;}
        if(wholeStack)quantity=current.View.Quantity;
        if(quantity<=0||quantity>current.View.Quantity)
        {
            SetStatus(text.Text("bank.error.invalid_quantity"));
            return;
        }
        var request=BuildWithdrawRequest(current.View,quantity,-1,null,0,null,manualOperation:true);
        var result=Submit(request);
        if(result.Status==HostOperationStatus.ConfirmationRequired)
        {
            int targetSlot=result.TargetSlot;
            string message=BuildConfirmationMessage(result.Confirmations,current.View.ItemName,quantity,targetSlot);
            SetPending(request,result,
                confirmed=>
                {
                    SetStatus(text.Format("bank.status.withdrawn",quantity,current.View.ItemName,
                        targetSlot>=0?targetSlot+1:0));
                    ReloadSource();
                },
                ()=>
                {
                    SetStatus(text.Text("bank.status.cancelled"));
                    ReloadSource();
                },message,text.Text("bank.status.cancelled"));
            return;
        }
        if(result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused)
        {
            SetStatus(text.Format("bank.status.withdrawn",quantity,current.View.ItemName,
                result.TargetSlot>=0?result.TargetSlot+1:0));
        }
        else SetStatus(ErrorText(result.ErrorCode));
        ReloadSource();
    }

    public void WithdrawBatchSelected()
    {
        if(!EnsureWritable())return;
        if(HasPendingConfirmation){SetStatus(text.Text("bank.error.pending_confirmation"));return;}
        ReloadSource();
        var counts=new GeneBankBatchCounts();
        var selected=allItems.Where(item=>batchSelectedIds.Contains(item.RecordId)).ToArray();
        var queue=new Queue<string>();
        foreach(var item in selected)
        {
            if(item.View.Protected)
            {
                counts.SkippedProtected++;
                continue;
            }
            queue.Enqueue(item.RecordId);
        }
        var ordered=queue.OrderBy(id=>QualityRank(FindItem(id)?.View.Quality??0))
            .ThenBy(id=>id,StringComparer.Ordinal).ToArray();
        var pendingQueue=new Queue<string>(ordered);
        counts.Remaining=pendingQueue.Count;
        if(pendingQueue.Count==0)
        {
            lastBatch=counts;
            SetStatus(BuildBatchStatus(counts));
            NotifyBatch();
            return;
        }
        ProcessWithdrawBatch(pendingQueue,counts);
    }

    private void ProcessWithdrawBatch(Queue<string> queue,GeneBankBatchCounts counts)
    {
        while(queue.Count>0)
        {
            counts.Remaining=queue.Count;
            var current=FindItem(queue.Peek());
            if(current==null)
            {
                counts.Failed++;
                counts.LastErrorCode="host.bank.record_missing";
                queue.Dequeue();
                counts.Remaining=queue.Count;
                continue;
            }
            if(current.View.Protected)
            {
                counts.SkippedProtected++;
                queue.Dequeue();
                counts.Remaining=queue.Count;
                continue;
            }
            var request=BuildWithdrawRequest(current.View,current.View.Quantity,-1,null,0,null);
            var result=Submit(request);
            if(result.Status==HostOperationStatus.ConfirmationRequired)
            {
                string message=BuildConfirmationMessage(result.Confirmations,current.View.ItemName,
                    current.View.Quantity,result.TargetSlot);
                SetPending(request,result,
                    confirmed=>
                    {
                        counts.Completed++;
                        queue.Dequeue();
                        ReloadBatchSource(rebuildInventory:false);
                        ProcessWithdrawBatch(queue,counts);
                    },
                    ()=>
                    {
                        counts.CancelledMixed=true;
                        counts.Remaining=queue.Count;
                        FinishWithdrawBatch(counts);
                    },message,text.Text("bank.status.cancelled_batch"));
                return;
            }
            if(result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused)
            {
                counts.Completed++;
                queue.Dequeue();
                ReloadBatchSource(rebuildInventory:false);
                counts.Remaining=queue.Count;
                continue;
            }
            if(IsNoSpace(result.ErrorCode))
            {
                counts.SpaceFull=true;
                counts.LastErrorCode=result.ErrorCode;
                break;
            }
            if(IsRecoveryLike(result.Status)||result.Status is HostOperationStatus.Unavailable or
                HostOperationStatus.Unauthorized or HostOperationStatus.Uninitialized or
                HostOperationStatus.Unsupported)
            {
                counts.StoppedRecovery=true;
                counts.LastErrorCode=result.ErrorCode;
                break;
            }
            counts.Failed++;
            counts.LastErrorCode=result.ErrorCode;
            break;
        }
        counts.Remaining=queue.Count;
        FinishWithdrawBatch(counts);
    }

    private void FinishWithdrawBatch(GeneBankBatchCounts counts)
    {
        counts.Remaining=counts.Remaining>=0?counts.Remaining:0;
        lastBatch=counts;
        SetStatus(BuildBatchStatus(counts));
        NotifyBatch();
        ReloadSource();
    }

    public void MergeOneClick()
    {
        if(!EnsureWritable())return;
        if(HasPendingConfirmation){SetStatus(text.Text("bank.error.pending_confirmation"));return;}
        ReloadSource();
        var state=new MergeState();
        ProcessMerge(state);
    }

    private void ProcessMerge(MergeState state)
    {
        while(state.Attempts<MaximumMergeAttempts)
        {
            var groups=allItems.Where(item=>!item.View.Protected)
                .GroupBy(item=>GeneBankGrouping.GroupKey(item.View,groupMode),StringComparer.Ordinal)
                .Where(group=>group.Count()>=2)
                .OrderBy(group=>group.Key,StringComparer.Ordinal)
                .Select(group=>group
                    .OrderBy(item=>QualityRank(item.View.Quality))
                    .ThenBy(item=>item.View.PhenotypeSignature,StringComparer.Ordinal)
                    .ThenBy(item=>item.View.VisibleGenotypeKey??string.Empty,StringComparer.Ordinal)
                    .ThenBy(item=>item.RecordId,StringComparer.Ordinal)
                    .ToArray())
                .Where(group=>group.Length>=2)
                .ToArray();
            state.SkippedProtected=Math.Max(state.SkippedProtected,
                allItems.Count(item=>item.View.Protected));
            if(groups.Length==0)break;
            bool progressed=false;
            foreach(var group in groups)
            {
                for(int i=0;i<group.Length&&!progressed&&!state.LimitReached;i++)
                {
                    for(int j=i+1;j<group.Length&&!progressed&&!state.LimitReached;j++)
                    {
                        if(state.Attempts>=MaximumMergeAttempts)
                        {
                            state.LimitReached=true;
                            break;
                        }
                        var first=group[i];
                        var second=group[j];
                        string pairKey=first.RecordId+"|"+second.RecordId;
                        if(!state.TriedPairs.Add(pairKey))continue;
                        state.Attempts++;
                        var currentFirst=FindItem(first.RecordId);
                        var currentSecond=FindItem(second.RecordId);
                        if(currentFirst==null||currentSecond==null)continue;
                        var request=BuildMergeRequest(currentFirst.View,currentSecond.View,null);
                        var result=Submit(request);
                        if(result.Status==HostOperationStatus.ConfirmationRequired)
                        {
                            string message=BuildConfirmationMessage(result.Confirmations,
                                currentFirst.View.ItemName,currentFirst.View.Quantity,result.TargetSlot,
                                currentSecond.View.ItemName,currentSecond.View.Quantity);
                            SetPending(request,result,
                                confirmed=>
                                {
                                    state.Completed++;
                                    state.TriedPairs.Clear();
                                    ReloadBatchSource(rebuildInventory:false);
                                    ProcessMerge(state);
                                },
                                ()=>
                                {
                                    state.CancelledMixed++;
                                    FinishMerge(state);
                                },message,text.Text("bank.status.cancelled_batch"));
                            return;
                        }
                        if(result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused)
                        {
                            state.Completed++;
                            state.TriedPairs.Clear();
                            ReloadBatchSource(rebuildInventory:false);
                            progressed=true;
                            break;
                        }
                        if(IsRecoveryLike(result.Status)||result.Status is HostOperationStatus.Unavailable or
                            HostOperationStatus.Unauthorized or HostOperationStatus.Uninitialized or
                            HostOperationStatus.Unsupported)
                        {
                            state.StoppedRecovery=true;
                            state.LastErrorCode=result.ErrorCode;
                            FinishMerge(state);
                            return;
                        }
                        if(IsMergeProtectedForbidden(result.ErrorCode))
                        {
                            state.SkippedProtected++;
                            ReloadBatchSource(rebuildInventory:false);
                            progressed=true;
                            break;
                        }
                        if(IsMergeIncompatible(result.ErrorCode)||IsMergeOverflow(result.ErrorCode))
                        {
                            state.Incompatible++;
                            continue;
                        }
                        state.Failed++;
                        state.LastErrorCode=result.ErrorCode;
                        FinishMerge(state);
                        return;
                    }
                }
                if(state.LimitReached)break;
            }
            if(state.LimitReached||!progressed)break;
        }
        if(state.Attempts>=MaximumMergeAttempts)state.LimitReached=true;
        FinishMerge(state);
    }

    private void FinishMerge(MergeState state)
    {
        var counts=new GeneBankBatchCounts
        {
            Completed=state.Completed,
            SkippedProtected=state.SkippedProtected,
            Incompatible=state.Incompatible,
            Failed=state.Failed,
            Remaining=allItems.Count(item=>!item.View.Protected),
            StoppedRecovery=state.StoppedRecovery,
            CancelledMixed=state.CancelledMixed>0,
            LimitReached=state.LimitReached,
            LastErrorCode=state.LastErrorCode
        };
        lastBatch=counts;
        SetStatus(BuildBatchStatus(counts));
        NotifyBatch();
        ReloadSource();
    }

    private HostGeneBankRequest BuildWithdrawRequest(GeneBankRecordView record,int quantity,int targetSlot,
        string? targetMaterial,int targetQuantity,string? token,bool manualOperation=false)=>
        new(RequestId(),HostGeneBankAction.WithdrawToInventory,source.CoreRevision,source.BankRevision,
            RecordId:record.RecordId,TargetSlot:targetSlot,Quantity:quantity,
            ExpectedMaterialId:record.MaterialId,ExpectedQuantity:record.Quantity,
            ExpectedTargetMaterialId:targetMaterial,ExpectedTargetQuantity:targetQuantity,
            ConfirmationToken:token,ManualOperation:manualOperation);

    private HostGeneBankRequest BuildMergeRequest(GeneBankRecordView sourceRecord,GeneBankRecordView targetRecord,
        string? token)=>
        new(RequestId(),HostGeneBankAction.MergeRecords,
            this.source.CoreRevision,this.source.BankRevision,RecordId:sourceRecord.RecordId,
            TargetRecordId:targetRecord.RecordId,Quantity:1,ExpectedQuantity:sourceRecord.Quantity,
            ExpectedTargetQuantity:targetRecord.Quantity,ConfirmationToken:token);

    private HostGeneBankOperationResult Submit(HostGeneBankRequest request)
    {
        try
        {
            return operations.Submit(request)??new(HostOperationStatus.Unavailable,"host.operation.empty_result");
        }
        catch(Exception)
        {
            return new(HostOperationStatus.RecoveryRequired,"host.operation.failed");
        }
    }

    private bool EnsureWritable()
    {
        if(!source.CanWrite)
        {
            SetStatus(ReadOnlyReason);
            return false;
        }
        return true;
    }

    private void SetPending(HostGeneBankRequest request,HostGeneBankOperationResult result,
        Action<HostGeneBankOperationResult>? onConfirmed,Action? onCancelled,string message,string cancelMessage)
    {
        pending=new PendingOperation
        {
            Request=request,
            Result=result,
            OnConfirmed=onConfirmed,
            OnCancelled=onCancelled,
            Message=message,
            CancelMessage=cancelMessage
        };
        OnPropertyChanged(nameof(HasPendingConfirmation));
        OnPropertyChanged(nameof(PendingConfirmationText));
        OnPropertyChanged(nameof(PendingCancelText));
    }

    public void ConfirmPending()
    {
        if(pending==null)return;
        var operation=pending;
        pending=null;
        NotifyPending();
        var confirmed=operation.Request with {ConfirmationToken=operation.Result.ConfirmationToken};
        var result=Submit(confirmed);
        if(result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused)
        {
            operation.OnConfirmed?.Invoke(result);
        }
        else
        {
            operation.OnCancelled?.Invoke();
            string error=ErrorText(result.ErrorCode);
            SetStatus(string.IsNullOrWhiteSpace(StatusMessage)?error:StatusMessage+" "+error);
            ReloadSource();
        }
        NotifyPending();
        NotifyAll();
    }

    public void CancelPending()
    {
        if(pending==null)return;
        var operation=pending;
        pending=null;
        NotifyPending();
        if(operation.OnCancelled!=null)
            operation.OnCancelled();
        else
            SetStatus(string.IsNullOrWhiteSpace(operation.CancelMessage)
                ?text.Text("bank.status.cancelled"):operation.CancelMessage);
        NotifyPending();
        NotifyAll();
    }

    private void AutoFavorite(IReadOnlyList<string>? recordIds)
    {
        if(recordIds==null||recordIds.Count==0)return;
        string id=recordIds[0];
        if(string.IsNullOrWhiteSpace(id))return;
        try
        {
            if(favorites.Contains(playerId,id))return;
            favorites.Toggle(playerId,id);
            favoritesChanged?.Invoke();
        }
        catch(Exception)
        {
        }
    }

    private GeneBankRecordItem? FindItem(string? recordId)=>recordId==null
        ?null
        :itemsById.TryGetValue(recordId,out var item)?item:null;

    private string RequestId()=>requestIdFactory();

    private static int QualityRank(int quality)=>quality switch
    {
        1=>1,
        2=>2,
        4=>3,
        _=>0
    };

    private static bool IsRecoveryLike(HostOperationStatus status)=>
        status is HostOperationStatus.RecoveryRequired;

    private static bool IsNoSpace(string? code)=>
        code is "host.bank.no_space" or "host.bank.inventory_full";

    private static bool IsMergeIncompatible(string? code)=>code=="host.bank.merge_incompatible";

    private static bool IsMergeProtectedForbidden(string? code)=>code=="host.bank.protected_merge_forbidden";

    private static bool IsMergeOverflow(string? code)=>code=="host.bank.merge_overflow";

    private string BuildConfirmationMessage(HostGeneBankConfirmationFlags flags,string itemName,int quantity,
        int targetSlot,string? targetItemName=null,int targetQuantity=0)
    {
        bool protectedFlag=(flags&HostGeneBankConfirmationFlags.ProtectedRecord)!=0;
        bool mixed=(flags&HostGeneBankConfirmationFlags.MixedLineage)!=0;
        if(protectedFlag&&mixed)
            return text.Format("bank.confirm.protected_mixed",itemName,quantity,
                targetSlot>=0?targetSlot+1:0);
        if(protectedFlag)
            return text.Format("bank.confirm.protected",itemName,quantity);
        if(mixed)
        {
            if(!string.IsNullOrWhiteSpace(targetItemName))
                return text.Format("bank.confirm.mixed_merge",itemName,quantity,targetItemName,targetQuantity);
            return text.Format("bank.confirm.mixed",itemName,quantity,targetSlot>=0?targetSlot+1:0);
        }
        return text.Text("bank.confirm.generic");
    }

    private string BuildBatchStatus(GeneBankBatchCounts counts)
    {
        var parts=new List<string>
        {
            text.Format("bank.batch.summary",counts.Completed,
                counts.SkippedUnsupported+counts.SkippedProtected+counts.Incompatible,
                counts.Failed,counts.Remaining)
        };
        if(counts.SkippedProtected>0)
            parts.Add(text.Format("bank.batch.note.protected",counts.SkippedProtected));
        if(counts.Incompatible>0)
            parts.Add(text.Format("bank.batch.note.incompatible",counts.Incompatible));
        if(counts.SpaceFull)parts.Add(text.Text("bank.batch.note.space_full"));
        if(counts.CancelledMixed)parts.Add(text.Text("bank.batch.note.mixed_cancelled"));
        if(counts.StoppedRecovery)parts.Add(text.Text("bank.batch.note.recovery"));
        if(counts.LimitReached)parts.Add(text.Text("bank.batch.note.limit"));
        if(!string.IsNullOrWhiteSpace(counts.LastErrorCode))parts.Add(ErrorText(counts.LastErrorCode));
        return string.Join(" ",parts);
    }

    internal string ErrorText(string? code)
    {
        string key=code switch
        {
            "host.bank.stale" or "host.bank.record_changed" or
                "host.bank.target_changed" or "host.bank.plan_invalid" or "host.bank.transaction_rejected"
                =>"bank.error.stale",
            "host.bank.source_changed"
                =>"bank.error.source_changed",
            "host.bank.record_missing" or "host.bank.material_missing"
                =>"bank.error.record_missing",
            "host.bank.unsupported_item" or "host.bank.template_mapping" or "host.bank.material_kind"
                =>"bank.error.unsupported_item",
            "host.bank.invalid_quantity" or "host.bank.invalid_request"
                =>"bank.error.invalid_quantity",
            "host.bank.no_space" or "host.bank.inventory_full" or "host.bank.target_unavailable"
                =>"bank.error.no_space",
            "host.bank.merge_incompatible" or "host.bank.payload_invalid" or "host.bank.material_state"
                =>"bank.error.merge_incompatible",
            "host.bank.merge_overflow"
                =>"bank.error.merge_overflow",
            "host.bank.protected_merge_forbidden"
                =>"bank.error.protected_merge_forbidden",
            "host.bank.manual_operation_required"
                =>"bank.error.manual_operation_required",
            "host.bank.confirmation_stale" or "host.bank.confirmation_unexpected"
                =>"bank.error.confirmation_stale",
            "host.transaction.recovery_required" or "host.operation.failed" or
                "host.bank.post_commit_mismatch" or "host.operation.empty_result"
                =>"bank.error.recovery_required",
            "host.main_player_required" or "host.owner.unauthorized"
                =>"bank.error.host_only",
            "host.request.conflict"
                =>"bank.error.request_conflict",
            "host.save.unavailable" or "host.world.unavailable" or
                "host.transaction_gate_closed" or "host.write.unavailable" or
                "host.api.uninitialized" or "host.bank.unavailable" or
                "host.bank.inventory_unavailable" or "host.bank.corrupt" or
                "host.bank.extension_version" or "host.bank.invariant_failed"
                =>"bank.error.unavailable",
            _=>"bank.error.generic"
        };
        return text.Text(key);
    }

    private void ReloadSource()
    {
        Refresh();
    }

    /// <summary>
    /// 批量操作逐项成功后仅重载权威视图模型，避免每一项都重建筛选选项并向界面广播全量通知；
    /// 批量结束仍走一次完整 <see cref="Refresh"/> 统一刷新筛选、背包与界面状态。
    /// </summary>
    private void ReloadBatchSource(bool rebuildInventory)
    {
        source=SafeSource();
        RebuildItems();
        if(rebuildInventory)RebuildInventory();
    }

    private void SetStatus(string? message)
    {
        StatusMessage=message??string.Empty;
        OnPropertyChanged(nameof(StatusMessage));
        OnPropertyChanged(nameof(HasStatus));
    }

    private void NotifyPending()
    {
        OnPropertyChanged(nameof(HasPendingConfirmation));
        OnPropertyChanged(nameof(PendingConfirmationText));
        OnPropertyChanged(nameof(PendingCancelText));
    }

    private void NotifyBatch()
    {
        OnPropertyChanged(nameof(HasBatchSelection));
        OnPropertyChanged(nameof(LastBatchCompleted));
        OnPropertyChanged(nameof(LastBatchSkipped));
        OnPropertyChanged(nameof(LastBatchFailed));
        OnPropertyChanged(nameof(LastBatchRemaining));
        OnPropertyChanged(nameof(LastBatchProtectedSkipped));
        OnPropertyChanged(nameof(LastBatchSpaceFull));
        OnPropertyChanged(nameof(LastBatchStoppedRecovery));
        OnPropertyChanged(nameof(LastBatchCancelledMixed));
        OnPropertyChanged(nameof(LastMergeCancelledMixed));
        OnPropertyChanged(nameof(LastMergeCompleted));
        OnPropertyChanged(nameof(LastMergeIncompatible));
        OnPropertyChanged(nameof(LastMergeSkippedProtected));
    }

    private void NotifySelection()
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(HasBatchSelection));
        OnPropertyChanged(nameof(SelectedRecordItem));
        OnPropertyChanged(nameof(SelectedTitle));
        OnPropertyChanged(nameof(SelectedSubtitle));
        OnPropertyChanged(nameof(SelectedStatusLabel));
        OnPropertyChanged(nameof(SelectedProtectionLabel));
        OnPropertyChanged(nameof(SelectedFavoriteLabel));
        OnPropertyChanged(nameof(SelectedGenotypeLine));
        OnPropertyChanged(nameof(SelectedPloidyLine));
        OnPropertyChanged(nameof(SelectedSections));
        OnPropertyChanged(nameof(SelectedNote));
    }

    private void NotifyDynamic()
    {
        OnPropertyChanged(nameof(Entries));
        OnPropertyChanged(nameof(HasEntries));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(TotalEntries));
        OnPropertyChanged(nameof(TotalPages));
        OnPropertyChanged(nameof(CurrentPage));
        OnPropertyChanged(nameof(PageInfo));
        OnPropertyChanged(nameof(EntriesHeader));
        OnPropertyChanged(nameof(EmptyMessage));
        OnPropertyChanged(nameof(ComparisonRows));
        OnPropertyChanged(nameof(HasComparison));
        OnPropertyChanged(nameof(ComparisonHeader));
        NotifySelection();
    }

    private void NotifyAll()
    {
        OnPropertyChanged(nameof(Views));
        OnPropertyChanged(nameof(GroupModes));
        OnPropertyChanged(nameof(SortModes));
        OnPropertyChanged(nameof(SpeciesFilters));
        OnPropertyChanged(nameof(QualityFilters));
        OnPropertyChanged(nameof(PloidyFilters));
        OnPropertyChanged(nameof(LineageFilters));
        OnPropertyChanged(nameof(GenerationFilters));
        OnPropertyChanged(nameof(TraitFilters));
        OnPropertyChanged(nameof(GroupFilters));
        OnPropertyChanged(nameof(HasUseFilter));
        OnPropertyChanged(nameof(UseFilters));
        OnPropertyChanged(nameof(MinGradeFilters));
        OnPropertyChanged(nameof(EvaluationStatusFilters));
        OnPropertyChanged(nameof(UseSortOptions));
        OnPropertyChanged(nameof(HasSpeciesFilter));
        OnPropertyChanged(nameof(HasQualityFilter));
        OnPropertyChanged(nameof(HasPloidyFilter));
        OnPropertyChanged(nameof(HasLineageFilter));
        OnPropertyChanged(nameof(HasGenerationFilter));
        OnPropertyChanged(nameof(HasTraitFilter));
        OnPropertyChanged(nameof(HasGroupFilter));
        OnPropertyChanged(nameof(InventoryItems));
        OnPropertyChanged(nameof(HasInventory));
        OnPropertyChanged(nameof(IsInventoryEmpty));
        OnPropertyChanged(nameof(InventoryEmptyMessage));
        OnPropertyChanged(nameof(CanWrite));
        OnPropertyChanged(nameof(IsReadOnly));
        OnPropertyChanged(nameof(IsGuestReadOnly));
        OnPropertyChanged(nameof(ReadOnlyReason));
        OnPropertyChanged(nameof(SourceStatusText));
        OnPropertyChanged(nameof(SelectedFavoriteLabel));
        OnPropertyChanged(nameof(SelectedProtectionLabel));
        NotifyPending();
        NotifyBatch();
        NotifyDynamic();
    }
}
