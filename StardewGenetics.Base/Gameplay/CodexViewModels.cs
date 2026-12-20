using System.ComponentModel;
using System.Runtime.CompilerServices;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Base;

/// <summary>图鉴类别筛选项。</summary>
internal enum CodexCategory
{
    All,
    Species,
    Traits,
    Ploidy,
    Alleles,
    Genotypes
}

/// <summary>属性变化通知基类。</summary>
internal abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName=null)=>
        PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(propertyName));
}

/// <summary>图鉴类别按钮选项。</summary>
internal sealed class CodexCategoryOption : ObservableObject
{
    private bool selected;
    internal CodexCategoryOption(CodexCategory category,string name)
    {
        Category=category;
        Name=name;
    }
    internal CodexCategory Category {get;}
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

/// <summary>图鉴知识等级筛选项。</summary>
internal sealed class CodexLevelOption : ObservableObject
{
    private bool selected;
    internal CodexLevelOption(KnowledgeLevel? level,string name)
    {
        Level=level;
        Name=name;
    }
    internal KnowledgeLevel? Level {get;}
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

/// <summary>科研难度按钮选项。</summary>
internal sealed class CodexDifficultyOption : ObservableObject
{
    private bool selected;
    internal CodexDifficultyOption(ResearchDifficulty difficulty,string name,string description)
    {
        Difficulty=difficulty;
        Name=name;
        Description=description;
    }
    internal ResearchDifficulty Difficulty {get;}
    public string Name {get;}
    public string Description {get;}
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

/// <summary>图鉴列表条目视图模型；只携带过滤后的可见字段与可见评价摘要。</summary>
internal sealed class CodexEntryItem
{
    private string evaluationSummary="";
    internal CodexEntryItem(CodexEntryData data)=>Data=data;
    internal CodexEntryData Data {get;}
    internal IReadOnlyDictionary<string,UseEvaluationItem> UseEvaluations {get;set;}=
        new Dictionary<string,UseEvaluationItem>(StringComparer.Ordinal);
    internal UseEvaluationItem? EvaluationFor(string? useId)=>
        !string.IsNullOrWhiteSpace(useId)&&UseEvaluations.TryGetValue(useId!,out var item)?item:null;
    internal void SetEvaluationSummary(string summary)=>evaluationSummary=summary??string.Empty;
    public string Title=>Data.Title;
    public string Subtitle=>Data.Subtitle;
    public string KindLabel=>Data.KindLabel;
    public string StatusLabel=>Data.StatusLabel;
    public string CategoryLabel=>Data.CategoryLabel;
    public string DisplayLine
    {
        get
        {
            string line=string.Concat("[",Data.KindLabel,"] ",Data.Title,"  [",Data.StatusLabel,"]");
            if(!string.IsNullOrWhiteSpace(Data.Subtitle))
                line=string.Concat(line," — ",Data.Subtitle);
            if(!string.IsNullOrEmpty(evaluationSummary))
                line=string.Concat(line,"  ",evaluationSummary);
            return line;
        }
    }
}

/// <summary>科研概览行视图模型：仅携带已过滤本地化文本，不暴露内部事实键。</summary>
internal sealed class ResearchOverviewLineItem
{
    internal ResearchOverviewLineItem(string text)=>Text=text;
    public string Text {get;}
}

/// <summary>科研概览分组视图模型。</summary>
internal sealed class ResearchOverviewGroupItem
{
    internal ResearchOverviewGroupItem(ProgressionOverviewGroup group)
    {
        Title=group.Header;
        Lines=group.Lines.Select(line=>new ResearchOverviewLineItem(line)).ToArray();
    }
    public string Title {get;}
    public IReadOnlyList<ResearchOverviewLineItem> Lines {get;}
}

/// <summary>
/// 正式玩家遗传图鉴视图模型：完全由可见性过滤后的数据构建，
/// 支持分类、搜索、等级筛选、详情、帮助；科研难度控件仅在可选 GMCM 不可用时回退显示。
/// </summary>
internal sealed class CodexViewModel : ObservableObject
{
    private readonly CodexSession session;
    private readonly GeneticsCatalog? catalog;
    private readonly IGeneticsQuery? query;
    private readonly BaseConfig config;
    private readonly GeneticsBrowserText text;
    private readonly Action? onSharedStateChanged;
    private readonly Action? openGeneBank;
    private readonly Func<ProgressionOverview>? progressionOverview;
    private readonly EvaluationService? evaluationService;
    private readonly Func<EvaluationRuleSet?>? ruleSetProvider;
    private readonly EvaluationAuthority evaluationAuthority;
    private readonly Func<string>? saveScopeProvider;
    private readonly int evaluationDisplayDecimals;
    private readonly VarietyPageViewModel? varietyPage;
    private readonly NpcPreferencePageViewModel? npcPreferencePage;
    private readonly bool showDifficultyControls;
    private bool showingVarieties;
    private bool showingNpcPreferences;
    private readonly UseEvaluationFilterPanel evaluationFilterPanel=new();
    private EvaluationRuleSet? currentRuleSet;
    private string? lazyEvaluatedUseId;
    private Dictionary<string,EvaluationPhenotypeInput?> lazyEntryPhenotypes=new(StringComparer.Ordinal);
    private readonly CodexCategoryOption[] categories;
    private readonly CodexLevelOption[] levels;
    private readonly CodexDifficultyOption[] difficulties;
    private List<CodexEntryItem> allEntries=new();
    private IReadOnlyList<CodexEntryItem> entries=Array.Empty<CodexEntryItem>();
    private IReadOnlyList<ResearchOverviewGroupItem> researchOverviewGroups=Array.Empty<ResearchOverviewGroupItem>();
    private string researchOverviewTitle="";
    private string researchOverviewSettlement="";
    private CodexCategory? category=null;
    private KnowledgeLevel? levelFilter=null;
    private string searchText="";
    private ResearchDifficulty? lastDifficulty;
    private string? selectedEntryKey;
    private CodexEntryItem? selectedEntry;

    internal CodexViewModel(CodexSession session,GeneticsCatalog? catalog,IGeneticsQuery? query,BaseConfig config,
        GeneticsBrowserText text,Action? onSharedStateChanged=null,Action? onConfigChanged=null,
        Action? openGeneBank=null,Func<ProgressionOverview>? progressionOverview=null,
        EvaluationService? evaluationService=null,Func<EvaluationRuleSet?>? ruleSetProvider=null,
        EvaluationAuthority evaluationAuthority=EvaluationAuthority.HostAuthoritative,
        Func<string>? saveScopeProvider=null,
        IReadOnlyDictionary<string,TastingEffectRange>? effectRanges=null,int evaluationDisplayDecimals=1,
        VarietyPageViewModel? varietyPage=null,bool showDifficultyControls=true,
        NpcPreferencePageViewModel? npcPreferencePage=null)
    {
        this.session=session??throw new ArgumentNullException(nameof(session));
        this.varietyPage=varietyPage;
        this.npcPreferencePage=npcPreferencePage;
        if(this.varietyPage!=null)this.varietyPage.PropertyChanged+=(_,_)=>NotifyVarietyAll();
        if(this.npcPreferencePage!=null)this.npcPreferencePage.PropertyChanged+=(_,_)=>NotifyNpcAll();
        this.catalog=catalog;
        this.query=query;
        this.config=config??throw new ArgumentNullException(nameof(config));
        this.text=text??throw new ArgumentNullException(nameof(text));
        this.onSharedStateChanged=onSharedStateChanged;
        _=onConfigChanged;
        this.showDifficultyControls=showDifficultyControls;
        this.openGeneBank=openGeneBank;
        this.progressionOverview=progressionOverview;
        this.evaluationService=evaluationService;
        this.ruleSetProvider=ruleSetProvider;
        this.evaluationAuthority=evaluationAuthority;
        this.saveScopeProvider=saveScopeProvider;
        this.evaluationDisplayDecimals=Math.Clamp(evaluationDisplayDecimals,0,2);
        Title=text.Text("codex.title");
        Subtitle=text.Text("codex.subtitle");
        SearchPlaceholder=text.Text("codex.search.placeholder");
        CategoriesHeader=text.Text("codex.header.categories");
        LevelsHeader=text.Text("codex.header.levels");
        DifficultyHeader=text.Text("codex.header.difficulty");
        HelpTitle=text.Text("codex.header.help");
        DetailHeader=text.Text("codex.header.detail");
        EmptyRecordsMessage=text.Text("codex.empty.records");
        WaitingMessage=text.Text("codex.sync.waiting");
        UnavailableMessage=text.Text("codex.unavailable");
        categories=new[]
        {
            new CodexCategoryOption(CodexCategory.All,text.Text("codex.category.all")),
            new CodexCategoryOption(CodexCategory.Species,text.Text("codex.category.species")),
            new CodexCategoryOption(CodexCategory.Traits,text.Text("codex.category.traits")),
            new CodexCategoryOption(CodexCategory.Ploidy,text.Text("codex.category.ploidy")),
            new CodexCategoryOption(CodexCategory.Alleles,text.Text("codex.category.alleles")),
            new CodexCategoryOption(CodexCategory.Genotypes,text.Text("codex.category.genotypes"))
        };
        levels=new[]
        {
            new CodexLevelOption(null,text.Text("codex.filter.level-all")),
            new CodexLevelOption(KnowledgeLevel.Encountered,text.Text("codex.status.encountered")),
            new CodexLevelOption(KnowledgeLevel.Observed,text.Text("codex.status.observed")),
            new CodexLevelOption(KnowledgeLevel.Mastered,text.Text("codex.status.mastered"))
        };
        difficulties=GeneticsVisibility.All.Select(difficulty=>
            new CodexDifficultyOption(difficulty,text.DifficultyName(difficulty),
                text.DifficultyDescription(difficulty))).ToArray();
        categories[0].Selected=true;
        levels[0].Selected=true;
        Refresh();
    }

    public string Title {get;}
    public string Subtitle {get;}
    public string SearchPlaceholder {get;}
    public string CategoriesHeader {get;}
    public string LevelsHeader {get;}
    public string DifficultyHeader {get;}
    public string HelpTitle {get;}
    public string DetailHeader {get;}
    public string EmptyRecordsMessage {get;}
    public string WaitingMessage {get;}
    public string UnavailableMessage {get;}
    public IReadOnlyList<CodexCategoryOption> Categories=>categories;
    public IReadOnlyList<CodexLevelOption> LevelFilters=>levels;
    public IReadOnlyList<CodexDifficultyOption> DifficultyOptions=>difficulties;
    public bool HasUseFilter=>evaluationService!=null&&evaluationFilterPanel.HasUseOptions;
    public string UseFilterHeader=>text.Text("codex.header.use");
    public IReadOnlyList<UseEvaluationUseOption> UseFilters=>evaluationFilterPanel.UseOptions;
    public string MinGradeHeader=>text.Text("codex.header.min-grade");
    public IReadOnlyList<UseEvaluationGradeOption> MinGradeFilters=>evaluationFilterPanel.GradeOptions;
    public string EvaluationStatusHeader=>text.Text("codex.header.evaluation-status");
    public IReadOnlyList<UseEvaluationStatusOption> EvaluationStatusFilters=>evaluationFilterPanel.StatusOptions;
    public string UseSortHeader=>text.Text("codex.header.use-sort");
    public IReadOnlyList<UseEvaluationSortOption> UseSortOptions=>evaluationFilterPanel.SortOptions;
    public string SearchText
    {
        get=>searchText;
        set
        {
            var normalized=value??string.Empty;
            if(string.Equals(searchText,normalized,StringComparison.Ordinal))return;
            searchText=normalized;
            OnPropertyChanged();
            ApplyFilters();
            NotifyDynamic();
        }
    }
    public IReadOnlyList<CodexEntryItem> Entries=>entries;
    public bool HasEntries=>entries.Count>0;
    public bool IsEmpty=>entries.Count==0;
    public string EmptyMessage {get;private set;}="";
    public string EntriesHeader=>text.Format("codex.results",entries.Count);
    public bool HasSelection=>selectedEntry!=null;
    public string ResearchOverviewTitle=>researchOverviewTitle;
    public string ResearchOverviewSettlement=>researchOverviewSettlement;
    public IReadOnlyList<ResearchOverviewGroupItem> ResearchOverviewGroups=>researchOverviewGroups;
    public string SelectedEntryTitle=>selectedEntry?.Title??text.Text("codex.detail.empty-title");
    public string SelectedEntryKindLabel=>selectedEntry?.KindLabel??string.Empty;
    public string SelectedEntrySubtitle=>selectedEntry?.Subtitle??string.Empty;
    public string SelectedEntryStatusLabel=>selectedEntry?.StatusLabel??string.Empty;
    public IReadOnlyList<PresentationSection> SelectedSections=>
        selectedEntry?.Data.Sections??Array.Empty<PresentationSection>();
    public bool ShowDifficultyControls=>showDifficultyControls;
    public bool CanChangeDifficulty=>showDifficultyControls&&session.CanWriteSharedState;
    public string CurrentDifficultyName=>session.State!=null
        ?text.DifficultyName(session.State.Difficulty):text.Text("codex.difficulty.unknown");
    public string CurrentDifficultyDescription=>session.State!=null
        ?text.DifficultyDescription(session.State.Difficulty):string.Empty;
    public string DifficultyNote=>session.RuntimeWriteSuspended
        ?text.Text("codex.difficulty.multiplayer-unsupported")
        :session.Role==CodexSessionRole.Guest
            ?text.Text("codex.difficulty.guest-readonly")
            :!session.CanWriteSharedState?text.Text("codex.difficulty.readonly"):
            !showDifficultyControls?text.Text("codex.difficulty.gmcm-note"):text.Text("codex.difficulty.host-note");
    public string SyncStatusText=>session.RuntimeWriteSuspended
        ?text.Text("codex.sync.multiplayer-unsupported")
        :session.Role==CodexSessionRole.Guest
            ?(session.IsSynchronized?text.Text("codex.sync.synced"):text.Text("codex.sync.waiting"))
            :text.Text("codex.sync.local");
    public bool IsGuestReadOnly=>session.Role==CodexSessionRole.Guest;
    public string KeyHelpText=>text.Format("codex.setting.keys",config.OpenCodexKey,config.InspectKey);
    public bool CanOpenGeneBank=>openGeneBank!=null;
    public string GeneBankEntryLabel=>text.Text("codex.action.open-bank");
    public IReadOnlyList<string> HelpLines=>new[]
    {
        HelpLine1,HelpLine2,HelpLine3,HelpLine4
    };
    public string HelpLine1=>text.Text("codex.help.line1");
    public string HelpLine2=>text.Text("codex.help.line2");
    public string HelpLine3=>text.Text("codex.help.line3");
    public string HelpLine4=>text.Text("codex.help.line4");

    public bool HasVarietyPage=>varietyPage!=null;
    public bool IsCodexPage=>(!showingVarieties||varietyPage==null)&&
        (!showingNpcPreferences||npcPreferencePage==null);
    public bool IsVarietyPage=>showingVarieties&&varietyPage!=null;
    public bool HasNpcPreferencePage=>npcPreferencePage!=null;
    public bool IsNpcPreferencePage=>showingNpcPreferences&&npcPreferencePage!=null;
    public string NpcPreferenceEntryLabel=>npcPreferencePage?.OpenEntryLabel??string.Empty;
    public string NpcPreferenceBackLabel=>npcPreferencePage?.BackToCodexLabel??string.Empty;
    public string NpcPreferenceTitle=>npcPreferencePage?.Title??string.Empty;
    public string NpcPreferenceSubtitle=>npcPreferencePage?.Subtitle??string.Empty;
    public string NpcPreferenceListHeader=>npcPreferencePage?.ListHeader??string.Empty;
    public string NpcPreferenceDetailHeader=>npcPreferencePage?.DetailHeader??string.Empty;
    public string NpcPreferenceEmptyMessage=>npcPreferencePage?.EmptyMessage??string.Empty;
    public string NpcPreferenceEntriesHeader=>npcPreferencePage?.EntriesHeader??string.Empty;
    public IReadOnlyList<NpcPreferenceEntryItem> NpcPreferenceEntries=>
        npcPreferencePage?.Entries??Array.Empty<NpcPreferenceEntryItem>();
    public bool HasNpcPreferenceEntries=>npcPreferencePage?.HasEntries==true;
    public bool IsNpcPreferenceEmpty=>npcPreferencePage==null||npcPreferencePage.IsEmpty;
    public bool HasSelectedNpcPreference=>npcPreferencePage?.HasSelected==true;
    public string SelectedNpcPreferenceTitle=>npcPreferencePage?.SelectedTitle??string.Empty;
    public string SelectedNpcPreferenceSubtitle=>npcPreferencePage?.SelectedSubtitle??string.Empty;
    public string SelectedNpcPreferenceNote=>npcPreferencePage?.SelectedNote??string.Empty;
    public bool HasSelectedNpcPreferenceNote=>npcPreferencePage?.HasSelectedNote==true;
    public IReadOnlyList<PresentationSection> SelectedNpcPreferenceSections=>
        npcPreferencePage?.SelectedSections??Array.Empty<PresentationSection>();
    public string VarietyPageEntryLabel=>varietyPage?.OpenEntryLabel??string.Empty;
    public string VarietyPageBackLabel=>varietyPage?.BackToCodexLabel??string.Empty;
    public string VarietyTitle=>varietyPage?.Title??string.Empty;
    public string VarietySubtitle=>varietyPage?.Subtitle??string.Empty;
    public string VarietySearchPlaceholder=>varietyPage?.SearchPlaceholder??string.Empty;
    public string VarietySpeciesHeader=>varietyPage?.SpeciesHeader??string.Empty;
    public string VarietyDetailHeader=>varietyPage?.DetailHeader??string.Empty;
    public string VarietyRegisterHeader=>varietyPage?.RegisterHeader??string.Empty;
    public string VarietyCandidatesHeader=>varietyPage?.CandidatesHeader??string.Empty;
    public string VarietyCandidateEmptyMessage=>varietyPage?.CandidateEmptyMessage??string.Empty;
    public string VarietyNewNamePlaceholder=>varietyPage?.NewNamePlaceholder??string.Empty;
    public string VarietyRenamePlaceholder=>varietyPage?.RenamePlaceholder??string.Empty;
    public IReadOnlyList<VarietySpeciesFilterOption> VarietySpeciesFilters=>
        varietyPage?.SpeciesFilters??Array.Empty<VarietySpeciesFilterOption>();
    public string VarietySearchText
    {
        get=>varietyPage?.SearchText??string.Empty;
        set
        {
            if(varietyPage==null)return;
            varietyPage.SearchText=value??string.Empty;
        }
    }
    public string VarietyEntriesHeader=>varietyPage?.EntriesHeader??string.Empty;
    public IReadOnlyList<VarietyEntryItem> VarietyEntries=>
        varietyPage?.Entries??Array.Empty<VarietyEntryItem>();
    public bool HasVarietyEntries=>varietyPage?.HasEntries==true;
    public bool IsVarietyEmpty=>varietyPage==null||varietyPage.IsEmpty;
    public string VarietyEmptyMessage=>varietyPage?.EmptyMessage??string.Empty;
    public IReadOnlyList<VarietyCandidateItem> VarietyCandidates=>
        varietyPage?.Candidates??Array.Empty<VarietyCandidateItem>();
    public bool HasVarietyCandidates=>varietyPage?.HasCandidates==true;
    public bool IsVarietyCandidateEmpty=>varietyPage==null||varietyPage.IsCandidateEmpty;
    public bool HasSelectedVarietyCandidate=>varietyPage?.HasSelectedCandidate==true;
    public string VarietySelectedCandidateLine=>varietyPage?.SelectedCandidateLine??string.Empty;
    public string VarietyNewName
    {
        get=>varietyPage?.NewName??string.Empty;
        set
        {
            if(varietyPage==null)return;
            varietyPage.NewName=value??string.Empty;
        }
    }
    public string VarietyRegisterLabel=>varietyPage?.RegisterLabel??string.Empty;
    public string VarietyRegisterFeedback=>varietyPage?.RegisterFeedback??string.Empty;
    public bool HasVarietyRegisterFeedback=>varietyPage?.HasRegisterFeedback==true;
    public bool HasVarietySelected=>varietyPage?.HasSelectedVariety==true;
    public string VarietySelectedTitle=>varietyPage?.SelectedVarietyTitle??string.Empty;
    public string VarietySelectedSubtitle=>varietyPage?.SelectedVarietySubtitle??string.Empty;
    public string VarietySelectedNote=>varietyPage?.SelectedVarietyNote??string.Empty;
    public bool HasVarietySelectedNote=>varietyPage?.HasSelectedVarietyNote==true;
    public IReadOnlyList<PresentationSection> VarietySelectedSections=>
        varietyPage?.SelectedSections??Array.Empty<PresentationSection>();
    public string VarietyRenameHeader=>varietyPage?.RenameHeader??string.Empty;
    public string VarietyRenameText
    {
        get=>varietyPage?.RenameText??string.Empty;
        set
        {
            if(varietyPage==null)return;
            varietyPage.RenameText=value??string.Empty;
        }
    }
    public string VarietyRenameLabel=>varietyPage?.RenameLabel??string.Empty;
    public string VarietyUnregisterLabel=>varietyPage?.UnregisterLabel??string.Empty;
    public string VarietyConfirmLabel=>varietyPage?.ConfirmLabel??string.Empty;
    public string VarietyCancelLabel=>varietyPage?.CancelLabel??string.Empty;
    public string VarietyOperationFeedback=>varietyPage?.OperationFeedback??string.Empty;
    public bool HasVarietyOperationFeedback=>varietyPage?.HasOperationFeedback==true;
    public bool VarietyHasPendingUnregister=>varietyPage?.HasPendingUnregister==true;
    public string VarietyPendingUnregisterText=>varietyPage?.PendingUnregisterText??string.Empty;
    public bool VarietyCanModify=>varietyPage?.CanModify==true;
    public bool VarietyIsReadOnly=>varietyPage==null||varietyPage.IsReadOnly;
    public string VarietyReadOnlyReason=>varietyPage?.ReadOnlyReason??string.Empty;

    /// <summary>切换到品种登记页面并刷新列表与候选。</summary>
    public void OpenVarietiesPage()
    {
        if(varietyPage==null)return;
        showingVarieties=true;
        showingNpcPreferences=false;
        varietyPage.Refresh();
        OnPropertyChanged(nameof(IsCodexPage));
        OnPropertyChanged(nameof(IsVarietyPage));
        OnPropertyChanged(nameof(IsNpcPreferencePage));
        NotifyVarietyAll();
    }

    /// <summary>打开图鉴内嵌的居民遗传偏好只读页面并刷新当前难度投影。</summary>
    public void OpenNpcPreferencePage()
    {
        if(npcPreferencePage==null)return;
        showingNpcPreferences=true;
        showingVarieties=false;
        npcPreferencePage.Refresh();
        OnPropertyChanged(nameof(IsCodexPage));
        OnPropertyChanged(nameof(IsVarietyPage));
        OnPropertyChanged(nameof(IsNpcPreferencePage));
        NotifyNpcAll();
    }

    public void SelectNpcPreferenceEntry(NpcPreferenceEntryItem? item)=>npcPreferencePage?.SelectEntry(item);

    /// <summary>返回遗传图鉴主页。</summary>
    public void OpenCodexPage()
    {
        showingVarieties=false;
        showingNpcPreferences=false;
        OnPropertyChanged(nameof(IsCodexPage));
        OnPropertyChanged(nameof(IsVarietyPage));
        OnPropertyChanged(nameof(IsNpcPreferencePage));
    }

    public void SelectVarietySpecies(VarietySpeciesFilterOption? option)=>varietyPage?.SelectSpecies(option);

    public void SelectVarietyEntry(VarietyEntryItem? item)=>varietyPage?.SelectEntry(item);

    public void SelectVarietyCandidate(VarietyCandidateItem? item)=>varietyPage?.SelectCandidate(item);

    public void RegisterSelectedVariety()=>varietyPage?.RegisterSelected();

    public void RenameSelectedVariety()=>varietyPage?.RenameSelected();

    public void RequestUnregisterVariety()=>varietyPage?.RequestUnregister();

    public void ConfirmUnregisterVariety()=>varietyPage?.ConfirmUnregister();

    public void CancelUnregisterVariety()=>varietyPage?.CancelUnregister();

    private void NotifyVarietyAll()
    {
        if(varietyPage==null)return;
        foreach(var property in new[]
                {
                    nameof(VarietySpeciesFilters),nameof(VarietySearchText),nameof(VarietyEntriesHeader),
                    nameof(VarietyEntries),nameof(HasVarietyEntries),nameof(IsVarietyEmpty),
                    nameof(VarietyEmptyMessage),nameof(VarietyCandidates),nameof(HasVarietyCandidates),
                    nameof(IsVarietyCandidateEmpty),nameof(HasSelectedVarietyCandidate),
                    nameof(VarietySelectedCandidateLine),nameof(VarietyNewName),
                    nameof(VarietyRegisterFeedback),nameof(HasVarietyRegisterFeedback),
                    nameof(HasVarietySelected),nameof(VarietySelectedTitle),nameof(VarietySelectedSubtitle),
                    nameof(VarietySelectedNote),nameof(HasVarietySelectedNote),
                    nameof(VarietySelectedSections),nameof(VarietyRenameText),
                    nameof(VarietyOperationFeedback),nameof(HasVarietyOperationFeedback),
                    nameof(VarietyHasPendingUnregister),nameof(VarietyPendingUnregisterText),
                    nameof(VarietyCanModify),nameof(VarietyIsReadOnly),nameof(VarietyReadOnlyReason)
                })
            OnPropertyChanged(property);
    }

    private void NotifyNpcAll()
    {
        if(npcPreferencePage==null)return;
        foreach(var property in new[]
                {
                    nameof(NpcPreferenceEntriesHeader),nameof(NpcPreferenceEntries),
                    nameof(HasNpcPreferenceEntries),nameof(IsNpcPreferenceEmpty),
                    nameof(HasSelectedNpcPreference),nameof(SelectedNpcPreferenceTitle),
                    nameof(SelectedNpcPreferenceSubtitle),nameof(SelectedNpcPreferenceNote),
                    nameof(HasSelectedNpcPreferenceNote),nameof(SelectedNpcPreferenceSections)
                })
            OnPropertyChanged(property);
    }

    /// <summary>重新从会话状态构建全部过滤后条目的显示模型。</summary>
    public void Refresh()
    {
        varietyPage?.Refresh();
        npcPreferencePage?.Refresh();
        var state=session.State;
        var difficulty=state?.Difficulty??ResearchDifficulty.Normal;
        bool difficultyChanged=lastDifficulty.HasValue&&lastDifficulty.Value!=difficulty;
        lastDifficulty=difficulty;
        if(difficultyChanged)
        {
            // 难度切换后清除可能指向旧可见字段的搜索/筛选与选择，重新投影当前可见条目。
            searchText=string.Empty;
            category=null;
            levelFilter=null;
            selectedEntryKey=null;
            selectedEntry=null;
            foreach(var item in categories)item.Selected=item.Category==CodexCategory.All;
            foreach(var item in levels)item.Selected=item.Level==null;
            OnPropertyChanged(nameof(SearchText));
        }
        currentRuleSet=SafeRuleSet();
        lazyEvaluatedUseId=null;
        lazyEntryPhenotypes=new Dictionary<string,EvaluationPhenotypeInput?>(StringComparer.Ordinal);
        evaluationFilterPanel.Rebuild(currentRuleSet,text,evaluationService!=null);
        // B7.4-R1：默认浏览不提前生成用途评价；仅在用户选择单一用途筛选/排序时按需评价该用途。
        allEntries=CodexPresentation.BuildCodexEntries(catalog,query,state,difficulty,text)
            .Select(data=>new CodexEntryItem(data)).ToList();
        RefreshResearchOverview();
        UpdateOptionSelections(state?.Difficulty);
        ApplyFilters();
        NotifyDynamic();
    }

    private EvaluationRuleSet? SafeRuleSet()
    {
        try
        {
            var rules=ruleSetProvider?.Invoke();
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

    private void EnsureEntrySummaries(string selectedUse)
    {
        if(evaluationService==null||currentRuleSet==null||!currentRuleSet.IsTrusted)return;
        if(string.Equals(lazyEvaluatedUseId,selectedUse,StringComparison.Ordinal))return;
        lazyEvaluatedUseId=selectedUse;
        var difficulty=session.State?.Difficulty??ResearchDifficulty.Normal;
        string scope=CurrentSaveScope();
        foreach(var item in allEntries)
        {
            var data=item.Data;
            if(data==null)continue;
            try
            {
                var parts=data.Key.Split('|');
                string? speciesId=parts.Length>1?parts[1]:null;
                EvaluationPhenotypeInput? phenotype=null;
                if(data.Kind==CodexEntryKind.Genotype)
                {
                    if(!lazyEntryPhenotypes.TryGetValue(data.Key,out phenotype))
                    {
                        phenotype=BuildGenotypePhenotype(session.State,parts);
                        lazyEntryPhenotypes[data.Key]=phenotype;
                    }
                }
                var subject=EvaluationSubjectFactory.RawMaterial(speciesId,null,null);
                var summary=UseEvaluationPresenter.EvaluateSummary(evaluationService,currentRuleSet,subject,
                    phenotype,selectedUse,evaluationAuthority,evaluationDisplayDecimals,scope,true,null,
                    difficulty,text);
                item.UseEvaluations=new Dictionary<string,UseEvaluationItem>(StringComparer.Ordinal)
                {
                    [selectedUse]=summary
                };
            }
            catch(Exception)
            {
                item.UseEvaluations=new Dictionary<string,UseEvaluationItem>(StringComparer.Ordinal);
            }
        }
    }

    private EvaluationPhenotypeInput BuildGenotypePhenotype(CodexSaveState? state,string[] parts)
    {
        if(state==null||catalog==null||query==null||parts.Length<5)return EvaluationPhenotypeInput.Unavailable();
        string speciesId=parts[1],schemaId=parts[2],genotypeKey=parts[4];
        if(!int.TryParse(parts[3],System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,out int schemaVersion))return EvaluationPhenotypeInput.Unavailable();
        var entry=state.Genotypes.FirstOrDefault(candidate=>
            string.Equals(candidate.SpeciesId,speciesId,StringComparison.Ordinal)&&
            string.Equals(candidate.SchemaId,schemaId,StringComparison.Ordinal)&&
            candidate.SchemaVersion==schemaVersion&&
            string.Equals(candidate.GenotypeKey,genotypeKey,StringComparison.Ordinal));
        if(entry==null||entry.Ploidy<=0||entry.Genes.Count==0)return EvaluationPhenotypeInput.Unavailable();
        var species=catalog.Species.FirstOrDefault(candidate=>
            string.Equals(candidate.Id,speciesId,StringComparison.Ordinal)&&
            string.Equals(candidate.Schema.Id,schemaId,StringComparison.Ordinal)&&
            candidate.Schema.Version==schemaVersion);
        var schema=catalog.Schemas.FirstOrDefault(candidate=>
            string.Equals(candidate.Identity.Id,schemaId,StringComparison.Ordinal)&&
            candidate.Identity.Version==schemaVersion);
        if(species==null||schema==null||species.Schema!=schema.Identity)
            return EvaluationPhenotypeInput.Unavailable();
        try
        {
            var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
            foreach(var gene in entry.Genes)
            {
                if(string.IsNullOrWhiteSpace(gene.LocusId)||gene.Alleles.Count==0)return EvaluationPhenotypeInput.Unavailable();
                genes[gene.LocusId]=Array.AsReadOnly(gene.Alleles.ToArray());
            }
            var chromosomes=new Dictionary<int,int>();
            foreach(var chromosome in schema.Chromosomes)chromosomes[chromosome.Number]=entry.Ploidy;
            var material=new GeneticMaterial(new GeneticIdentity(speciesId,schema.Identity),GeneticMaterialKind.Individual,
                entry.Ploidy,chromosomes,genes);
            var record=new GeneticRecord(1,material);
            var errors=query.Validate(record);
            if(errors==null||errors.Count!=0)return EvaluationPhenotypeInput.Unavailable();
            var effects=query.EvaluatePhenotype(record);
            return EvaluationPhenotypeAdapter.FromCore(effects,record,catalog);
        }
        catch(Exception)
        {
            return EvaluationPhenotypeInput.Unavailable();
        }
    }

    /// <summary>选择用途筛选项；仅对合法可见评价进行筛选。</summary>
    public void SelectUse(UseEvaluationUseOption? option)
    {
        if(!HasUseFilter||option==null)return;
        evaluationFilterPanel.SelectUse(option);
        ApplyFilters();
        NotifyDynamic();
    }

    /// <summary>选择最低评价等级筛选；隐藏或不可评价项目不会被当成低等级或零分。</summary>
    public void SelectMinGrade(UseEvaluationGradeOption? option)
    {
        if(!HasUseFilter||option==null)return;
        evaluationFilterPanel.SelectMinGrade(option);
        ApplyFilters();
        NotifyDynamic();
    }

    /// <summary>选择合法可见评价状态筛选。</summary>
    public void SelectEvaluationStatus(UseEvaluationStatusOption? option)
    {
        if(!HasUseFilter||option==null)return;
        evaluationFilterPanel.SelectStatus(option);
        ApplyFilters();
        NotifyDynamic();
    }

    /// <summary>选择用途评价升序/降序排序。</summary>
    public void SelectUseSort(UseEvaluationSortOption? option)
    {
        if(!HasUseFilter||option==null)return;
        evaluationFilterPanel.SelectSort(option);
        ApplyFilters();
        NotifyDynamic();
    }

    private void RefreshResearchOverview()
    {
        ProgressionOverview data;
        try
        {
            data=progressionOverview?.Invoke()??ProgressionOverviewBuilder.Build(session,
                ProgressionConfig.Default(),GeneticsSkillConfig.Default(),text,null,null,null);
        }
        catch(Exception)
        {
            data=ProgressionOverviewBuilder.Build(session,ProgressionConfig.Default(),
                GeneticsSkillConfig.Default(),text,null,null,null);
        }
        researchOverviewTitle=data.Title;
        researchOverviewSettlement=data.SettlementStatus;
        researchOverviewGroups=data.Groups.Select(group=>new ResearchOverviewGroupItem(group)).ToArray();
        OnPropertyChanged(nameof(ResearchOverviewTitle));
        OnPropertyChanged(nameof(ResearchOverviewSettlement));
        OnPropertyChanged(nameof(ResearchOverviewGroups));
    }

    /// <summary>选择图鉴类别筛选项。</summary>
    public void SelectCategory(CodexCategoryOption? option)
    {
        if(option==null||!categories.Contains(option))return;
        category=option.Category==CodexCategory.All?null:option.Category;
        foreach(var item in categories)item.Selected=ReferenceEquals(item,option);
        ApplyFilters();
        NotifyDynamic();
    }

    /// <summary>选择知识等级筛选项。</summary>
    public void SelectLevel(CodexLevelOption? option)
    {
        if(option==null||!levels.Contains(option))return;
        levelFilter=option.Level;
        foreach(var item in levels)item.Selected=ReferenceEquals(item,option);
        ApplyFilters();
        NotifyDynamic();
    }

    /// <summary>选择图鉴条目并更新详情区域。</summary>
    public void SelectEntry(CodexEntryItem? item)
    {
        if(item==null||!entries.Contains(item))return;
        selectedEntryKey=item.Data.Key;
        selectedEntry=item;
        NotifySelection();
    }

    /// <summary>请求切换存档科研难度；客机与只读状态拒绝写入且不删除已有知识。</summary>
    public void SelectDifficulty(CodexDifficultyOption? option)
    {
        if(option==null||!difficulties.Contains(option)||!showDifficultyControls)return;
        var result=session.SetDifficulty(option.Difficulty);
        if(result==CodexMutationResult.Applied)
        {
            onSharedStateChanged?.Invoke();
            Refresh();
            return;
        }
        UpdateOptionSelections(session.State?.Difficulty);
        NotifyDifficulty();
    }

    /// <summary>从图鉴入口打开官方种质资源库。</summary>
    public void OpenGeneBank()
    {
        if(!CanOpenGeneBank)return;
        openGeneBank?.Invoke();
    }

    private void UpdateOptionSelections(ResearchDifficulty? current)
    {
        foreach(var option in difficulties)
            option.Selected=current.HasValue&&option.Difficulty==current.Value;
    }

    private void ApplyFilters()
    {
        var trimmed=searchText.Trim();
        var filtered=allEntries.Where(entry=>
                (category==null||entry.Data.Kind==MappedKind(category.Value))&&
                (levelFilter==null||entry.Data.Level==levelFilter.Value)&&
                (trimmed.Length==0||entry.Data.SearchText.Contains(trimmed,StringComparison.OrdinalIgnoreCase)))
            .ToList();
        var filterState=evaluationFilterPanel.State;
        if(HasUseFilter&&filterState.IsActive)
        {
            string selectedUse=filterState.UseId!;
            EnsureEntrySummaries(selectedUse);
            filtered=UseEvaluationFilterEngine.Filter(filtered,filterState,
                item=>item.EvaluationFor(selectedUse)).ToList();
            filtered=UseEvaluationFilterEngine.Sort(filtered,filterState,
                item=>item.EvaluationFor(selectedUse)).ToList();
        }
        else
        {
            lazyEvaluatedUseId=null;
            foreach(var item in allEntries)
                if(item.UseEvaluations.Count>0)
                    item.UseEvaluations=new Dictionary<string,UseEvaluationItem>(StringComparer.Ordinal);
        }
        foreach(var item in allEntries)
            item.SetEvaluationSummary(BuildEvaluationSummary(item,
                HasUseFilter&&filterState.IsActive?filterState.UseId:null));
        entries=filtered.ToArray();
        if(selectedEntryKey!=null)
        {
            selectedEntry=entries.FirstOrDefault(item=>
                string.Equals(item.Data.Key,selectedEntryKey,StringComparison.Ordinal));
        }
        if(selectedEntry==null&&entries.Count>0)
        {
            selectedEntry=entries[0];
            selectedEntryKey=selectedEntry.Data.Key;
        }
        if(entries.Count==0)
        {
            selectedEntry=null;
            selectedEntryKey=null;
        }
        EmptyMessage=session.State==null
            ?(session.Role==CodexSessionRole.Guest?WaitingMessage:UnavailableMessage)
            :entries.Count>0?string.Empty
            :allEntries.Count==0?EmptyRecordsMessage
            :text.Text("codex.empty.filtered");
    }

    private string BuildEvaluationSummary(CodexEntryItem item,string? selectedUse)
    {
        if(string.IsNullOrWhiteSpace(selectedUse))return string.Empty;
        var evaluation=item.EvaluationFor(selectedUse);
        if(evaluation==null)return string.Empty;
        string value=evaluation.State==UseEvaluationDisplayState.Evaluated
            ?(evaluation.ShowScore&&!string.IsNullOrWhiteSpace(evaluation.DisplayScoreText)
                ?string.Concat(evaluation.GradeLabel,text.Text("tooltip.separator"),evaluation.DisplayScoreText)
                :evaluation.GradeLabel)
            :string.IsNullOrWhiteSpace(evaluation.DisplayStateText)?evaluation.StateLabel:evaluation.DisplayStateText;
        return string.Concat(evaluation.UseName,": ",value);
    }

    private static CodexEntryKind MappedKind(CodexCategory category)=>category switch
    {
        CodexCategory.Species=>CodexEntryKind.Species,
        CodexCategory.Traits=>CodexEntryKind.Trait,
        CodexCategory.Ploidy=>CodexEntryKind.Ploidy,
        CodexCategory.Alleles=>CodexEntryKind.Allele,
        CodexCategory.Genotypes=>CodexEntryKind.Genotype,
        _=>CodexEntryKind.Species
    };

    private void NotifyDynamic()
    {
        OnPropertyChanged(nameof(Entries));
        OnPropertyChanged(nameof(HasEntries));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyMessage));
        OnPropertyChanged(nameof(EntriesHeader));
        NotifySelection();
        NotifyDifficulty();
    }

    private void NotifySelection()
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(SelectedEntryTitle));
        OnPropertyChanged(nameof(SelectedEntryKindLabel));
        OnPropertyChanged(nameof(SelectedEntrySubtitle));
        OnPropertyChanged(nameof(SelectedEntryStatusLabel));
        OnPropertyChanged(nameof(SelectedSections));
    }

    private void NotifyDifficulty()
    {
        OnPropertyChanged(nameof(ShowDifficultyControls));
        OnPropertyChanged(nameof(CanChangeDifficulty));
        OnPropertyChanged(nameof(CurrentDifficultyName));
        OnPropertyChanged(nameof(CurrentDifficultyDescription));
        OnPropertyChanged(nameof(DifficultyNote));
        OnPropertyChanged(nameof(SyncStatusText));
        OnPropertyChanged(nameof(IsGuestReadOnly));
    }
}
