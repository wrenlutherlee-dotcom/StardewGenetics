using System.ComponentModel;
using System.Runtime.CompilerServices;
using StardewGenetics.Core.Api;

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

/// <summary>图鉴列表条目视图模型；只携带过滤后的可见字段。</summary>
internal sealed class CodexEntryItem
{
    internal CodexEntryItem(CodexEntryData data)=>Data=data;
    internal CodexEntryData Data {get;}
    public string Title=>Data.Title;
    public string Subtitle=>Data.Subtitle;
    public string StatusLabel=>Data.StatusLabel;
    public string CategoryLabel=>Data.CategoryLabel;
    public string DisplayLine=>string.Concat(Data.Title,"  [",Data.StatusLabel,"]");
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
/// 支持分类、搜索、等级筛选、详情、难度切换、帮助与本地偏好入口。
/// </summary>
internal sealed class CodexViewModel : ObservableObject
{
    private readonly CodexSession session;
    private readonly GeneticsCatalog? catalog;
    private readonly IGeneticsQuery? query;
    private readonly BaseConfig config;
    private readonly GeneticsBrowserText text;
    private readonly Action? onSharedStateChanged;
    private readonly Action? onConfigChanged;
    private readonly Action? openGeneBank;
    private readonly Func<ProgressionOverview>? progressionOverview;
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
    private string? selectedEntryKey;
    private CodexEntryItem? selectedEntry;

    internal CodexViewModel(CodexSession session,GeneticsCatalog? catalog,IGeneticsQuery? query,BaseConfig config,
        GeneticsBrowserText text,Action? onSharedStateChanged=null,Action? onConfigChanged=null,
        Action? openGeneBank=null,Func<ProgressionOverview>? progressionOverview=null)
    {
        this.session=session??throw new ArgumentNullException(nameof(session));
        this.catalog=catalog;
        this.query=query;
        this.config=config??throw new ArgumentNullException(nameof(config));
        this.text=text??throw new ArgumentNullException(nameof(text));
        this.onSharedStateChanged=onSharedStateChanged;
        this.onConfigChanged=onConfigChanged;
        this.openGeneBank=openGeneBank;
        this.progressionOverview=progressionOverview;
        Title=text.Text("codex.title");
        Subtitle=text.Text("codex.subtitle");
        SearchPlaceholder=text.Text("codex.search.placeholder");
        CategoriesHeader=text.Text("codex.header.categories");
        LevelsHeader=text.Text("codex.header.levels");
        DifficultyHeader=text.Text("codex.header.difficulty");
        SettingsTitle=text.Text("codex.header.settings");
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
    public string SettingsTitle {get;}
    public string HelpTitle {get;}
    public string DetailHeader {get;}
    public string EmptyRecordsMessage {get;}
    public string WaitingMessage {get;}
    public string UnavailableMessage {get;}
    public IReadOnlyList<CodexCategoryOption> Categories=>categories;
    public IReadOnlyList<CodexLevelOption> LevelFilters=>levels;
    public IReadOnlyList<CodexDifficultyOption> DifficultyOptions=>difficulties;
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
    public string SelectedEntrySubtitle=>selectedEntry?.Subtitle??string.Empty;
    public string SelectedEntryStatusLabel=>selectedEntry?.StatusLabel??string.Empty;
    public IReadOnlyList<PresentationSection> SelectedSections=>
        selectedEntry?.Data.Sections??Array.Empty<PresentationSection>();
    public bool CanChangeDifficulty=>session.Role==CodexSessionRole.Host&&session.IsWritable;
    public string CurrentDifficultyName=>session.State!=null
        ?text.DifficultyName(session.State.Difficulty):text.Text("codex.difficulty.unknown");
    public string CurrentDifficultyDescription=>session.State!=null
        ?text.DifficultyDescription(session.State.Difficulty):string.Empty;
    public string DifficultyNote=>session.Role==CodexSessionRole.Guest
        ?text.Text("codex.difficulty.guest-readonly")
        :!session.CanWriteSharedState?text.Text("codex.difficulty.readonly"):text.Text("codex.difficulty.host-note");
    public string SyncStatusText=>session.Role==CodexSessionRole.Guest
        ?(session.IsSynchronized?text.Text("codex.sync.synced"):text.Text("codex.sync.waiting"))
        :text.Text("codex.sync.local");
    public bool IsGuestReadOnly=>session.Role==CodexSessionRole.Guest;
    public string TooltipToggleLabel=>text.Text(config.ShowGeneticTooltips
        ?"codex.setting.tooltip-on":"codex.setting.tooltip-off");
    public string HintToggleLabel=>text.Text(config.ShowInspectHints
        ?"codex.setting.hint-on":"codex.setting.hint-off");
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

    /// <summary>重新从会话状态构建全部过滤后条目的显示模型。</summary>
    public void Refresh()
    {
        var state=session.State;
        var difficulty=state?.Difficulty??ResearchDifficulty.Normal;
        allEntries=CodexPresentation.BuildCodexEntries(catalog,query,state,difficulty,text)
            .Select(data=>new CodexEntryItem(data)).ToList();
        RefreshResearchOverview();
        UpdateOptionSelections(state?.Difficulty);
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
        if(option==null||!difficulties.Contains(option))return;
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

    /// <summary>切换本地悬停提示偏好；不影响存档知识或主机权威难度。</summary>
    public void ToggleTooltips()
    {
        config.ShowGeneticTooltips=!config.ShowGeneticTooltips;
        onConfigChanged?.Invoke();
        OnPropertyChanged(nameof(TooltipToggleLabel));
    }

    /// <summary>切换本地详情入口提示偏好；不影响存档知识或主机权威难度。</summary>
    public void ToggleInspectHints()
    {
        config.ShowInspectHints=!config.ShowInspectHints;
        onConfigChanged?.Invoke();
        OnPropertyChanged(nameof(HintToggleLabel));
    }

    /// <summary>从图鉴入口打开官方种质资源库。</summary>
    public void OpenGeneBank()=>openGeneBank?.Invoke();

    private void UpdateOptionSelections(ResearchDifficulty? current)
    {
        foreach(var option in difficulties)
            option.Selected=current.HasValue&&option.Difficulty==current.Value;
    }

    private void ApplyFilters()
    {
        var trimmed=searchText.Trim();
        entries=allEntries.Where(entry=>
                (category==null||entry.Data.Kind==MappedKind(category.Value))&&
                (levelFilter==null||entry.Data.Level==levelFilter.Value)&&
                (trimmed.Length==0||entry.Data.SearchText.Contains(trimmed,StringComparison.OrdinalIgnoreCase)))
            .ToArray();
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
        OnPropertyChanged(nameof(SelectedEntrySubtitle));
        OnPropertyChanged(nameof(SelectedEntryStatusLabel));
        OnPropertyChanged(nameof(SelectedSections));
    }

    private void NotifyDifficulty()
    {
        OnPropertyChanged(nameof(CanChangeDifficulty));
        OnPropertyChanged(nameof(CurrentDifficultyName));
        OnPropertyChanged(nameof(CurrentDifficultyDescription));
        OnPropertyChanged(nameof(DifficultyNote));
        OnPropertyChanged(nameof(SyncStatusText));
        OnPropertyChanged(nameof(IsGuestReadOnly));
    }
}
