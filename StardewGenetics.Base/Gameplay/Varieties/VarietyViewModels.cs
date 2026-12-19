using System.Globalization;

namespace StardewGenetics.Base;

/// <summary>品种页面数据源模式；仅 Ready 允许操作，损坏/客机/未就绪保持只读并说明原因。</summary>
internal enum VarietyViewMode
{
    Ready=0,
    ReadOnly=1,
    Unavailable=2
}

/// <summary>可登记材料候选的只读展示条目；候选 ID 仅用于运行期重新解析当前背包槽位。</summary>
internal sealed record VarietyCandidateMaterialView(string CandidateId,string DisplayLine,string StatusLabel);

/// <summary>品种页面视图数据源；列表与详情构建均由运行期或测试注入。</summary>
internal sealed class VarietyPageSource
{
    internal VarietyViewMode Mode {get;init;}=VarietyViewMode.Unavailable;
    internal string ReadOnlyReason {get;init;}="";
    internal IReadOnlyList<VarietyRecord> Varieties {get;init;}=Array.Empty<VarietyRecord>();
    internal IReadOnlyList<VarietyCandidateMaterialView> Candidates {get;init;}=Array.Empty<VarietyCandidateMaterialView>();
    internal Func<VarietyRecord,VarietyDetailView>? DetailBuilder {get;init;}

    internal static VarietyPageSource Unavailable(string reason="")=>new()
    {
        Mode=VarietyViewMode.Unavailable,
        ReadOnlyReason=reason
    };
}

/// <summary>品种页面操作边界；运行期适配器负责只读/写入门禁与当前材料重校验，测试可注入假实现。</summary>
internal interface IVarietyPageOperations
{
    VarietyMutationResult Register(string candidateId,string? name);
    VarietyMutationResult Rename(string varietyId,string? name);
    VarietyMutationResult Unregister(string varietyId);
}

/// <summary>品种操作结果到本地化反馈文本的统一映射；不暴露隐藏基因型或内部键。</summary>
internal static class VarietyFeedbackFormatter
{
    internal static string Describe(VarietyMutationResult? result,GeneticsBrowserText text)
    {
        var status=result?.Status??VarietyMutationStatus.Unavailable;
        string name=result?.Record?.Name??string.Empty;
        return status switch
        {
            VarietyMutationStatus.Registered=>text.Format("variety.feedback.registered",name),
            VarietyMutationStatus.Duplicate=>result?.Record!=null
                ?text.Format("variety.feedback.duplicate",name)
                :text.Text("variety.feedback.duplicate-hidden"),
            VarietyMutationStatus.Renamed=>text.Format("variety.feedback.renamed",name),
            VarietyMutationStatus.Removed=>text.Format("variety.feedback.removed",name),
            VarietyMutationStatus.NoChange=>text.Text("variety.feedback.unchanged"),
            VarietyMutationStatus.NotFound=>text.Text("variety.feedback.not-found"),
            VarietyMutationStatus.NameEmpty=>text.Text("variety.error.name-empty"),
            VarietyMutationStatus.NameTooLong=>text.Format("variety.error.name-too-long",
                VarietyContract.MaxNameLength.ToString(CultureInfo.InvariantCulture)),
            VarietyMutationStatus.NameInvalidCharacters=>text.Text("variety.error.name-invalid"),
            VarietyMutationStatus.InvalidMaterial=>text.Text("variety.error.invalid-material"),
            VarietyMutationStatus.UnsupportedMaterial=>text.Text("variety.error.unsupported-material"),
            VarietyMutationStatus.ContentOutdated=>text.Text("variety.error.content-outdated"),
            VarietyMutationStatus.CapacityExceeded=>text.Text("variety.error.capacity"),
            VarietyMutationStatus.SizeLimitExceeded=>text.Text("variety.error.size-limit"),
            VarietyMutationStatus.ReadOnly=>text.Text("variety.error.readonly"),
            VarietyMutationStatus.GenotypeNotVisible=>text.Text("variety.error.genotype-not-visible"),
            VarietyMutationStatus.GenotypeNotKnown=>text.Text("variety.error.genotype-not-known"),
            _=>text.Text("variety.error.unavailable")
        };
    }
}

/// <summary>品种物种筛选项。</summary>
internal sealed class VarietySpeciesFilterOption : ObservableObject
{
    private bool selected;
    internal VarietySpeciesFilterOption(string? speciesId,string name)
    {
        SpeciesId=speciesId;
        Name=name;
    }
    internal string? SpeciesId {get;}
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
    public string DisplayName=>(selected?"* ":"  ")+Name;
    public float Opacity=>selected?1f:0.62f;
}

/// <summary>品种列表条目；仅公开名称、物种显示名、登记日期与安全展示行，不公开基因型键。</summary>
internal sealed class VarietyEntryItem
{
    internal VarietyEntryItem(VarietyRecord record,string speciesName,string dateText)
    {
        Record=record;
        SpeciesName=speciesName;
        DateText=dateText;
        DisplayLine=string.Concat(record.Name," · ",speciesName," · ",dateText);
    }
    internal VarietyRecord Record {get;}
    public string Name=>Record.Name;
    public string SpeciesName {get;}
    public string DateText {get;}
    public string DisplayLine {get;}
}

/// <summary>可登记材料候选项。</summary>
internal sealed class VarietyCandidateItem : ObservableObject
{
    private bool selected;
    internal VarietyCandidateItem(VarietyCandidateMaterialView view)
    {
        View=view;
    }
    internal VarietyCandidateMaterialView View {get;}
    internal string CandidateId=>View.CandidateId;
    public string DisplayLine=>View.DisplayLine;
    public string StatusLabel=>View.StatusLabel;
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
    public string DisplayName=>(selected?"* ":"  ")+DisplayLine;
    public float Opacity=>selected?1f:0.78f;
}

/// <summary>
/// 品种登记与管理页面视图模型：列表/搜索/物种筛选/详情/登记/改名/注销确认全部经统一操作与反馈；
/// 仅暴露可见性过滤后的详情分组，不自行反序列化基因型。
/// </summary>
internal sealed class VarietyPageViewModel : ObservableObject
{
    private readonly Func<VarietyPageSource> sourceReader;
    private readonly IVarietyPageOperations operations;
    private readonly GeneticsBrowserText text;
    private VarietyPageSource source=VarietyPageSource.Unavailable();
    private IReadOnlyList<VarietySpeciesFilterOption> speciesFilters=Array.Empty<VarietySpeciesFilterOption>();
    private IReadOnlyList<VarietyEntryItem> entries=Array.Empty<VarietyEntryItem>();
    private IReadOnlyList<VarietyCandidateItem> candidates=Array.Empty<VarietyCandidateItem>();
    private string? selectedSpeciesFilter;
    private string? selectedVarietyId;
    private VarietyRecord? selectedVariety;
    private VarietyDetailView? selectedDetail;
    private string? selectedCandidateId;
    private VarietyCandidateItem? selectedCandidate;
    private string? pendingUnregisterId;
    private string searchText="";
    private string newName="";
    private string renameText="";
    private string registerFeedback="";
    private string operationFeedback="";
    private string emptyMessage="";

    internal VarietyPageViewModel(Func<VarietyPageSource> sourceReader,IVarietyPageOperations operations,
        GeneticsBrowserText text)
    {
        this.sourceReader=sourceReader??throw new ArgumentNullException(nameof(sourceReader));
        this.operations=operations??throw new ArgumentNullException(nameof(operations));
        this.text=text??throw new ArgumentNullException(nameof(text));
        Refresh();
    }

    public string Title=>text.Text("variety.title");
    public string Subtitle=>text.Text("variety.subtitle");
    public string OpenEntryLabel=>text.Text("variety.page.open");
    public string BackToCodexLabel=>text.Text("variety.page.back");
    public string SearchPlaceholder=>text.Text("variety.search.placeholder");
    public string SpeciesHeader=>text.Text("variety.header.species");
    public string DetailHeader=>text.Text("variety.header.detail");
    public string RegisterHeader=>text.Text("variety.header.register");
    public string CandidatesHeader=>text.Text("variety.header.candidates");
    public string CandidateEmptyMessage=>text.Text("variety.candidates.empty");
    public string RegisterLabel=>text.Text("variety.action.register");
    public string RenameHeader=>text.Text("variety.header.rename");
    public string RenameLabel=>text.Text("variety.action.rename");
    public string UnregisterLabel=>text.Text("variety.action.unregister");
    public string ConfirmLabel=>text.Text("variety.action.confirm");
    public string CancelLabel=>text.Text("variety.action.cancel");
    public string NewNamePlaceholder=>text.Text("variety.placeholder.new-name");
    public string RenamePlaceholder=>text.Text("variety.placeholder.rename");

    public IReadOnlyList<VarietySpeciesFilterOption> SpeciesFilters=>speciesFilters;
    public IReadOnlyList<VarietyEntryItem> Entries=>entries;
    public bool HasEntries=>entries.Count>0;
    public bool IsEmpty=>entries.Count==0;
    public string EmptyMessage {get=>emptyMessage;private set=>emptyMessage=value;}
    public string EntriesHeader=>text.Format("variety.results",entries.Count);
    public string SearchText
    {
        get=>searchText;
        set
        {
            var normalized=value??string.Empty;
            if(string.Equals(searchText,normalized,StringComparison.Ordinal))return;
            searchText=normalized;
            OnPropertyChanged();
            ClearPendingUnregister();
            ApplyFilters();
            NotifyDynamic();
        }
    }

    public IReadOnlyList<VarietyCandidateItem> Candidates=>candidates;
    public bool HasCandidates=>candidates.Count>0;
    public bool IsCandidateEmpty=>candidates.Count==0;
    public bool HasSelectedCandidate=>selectedCandidate!=null;
    public string SelectedCandidateLine=>selectedCandidate!=null
        ?selectedCandidate.DisplayLine
        :text.Text("variety.candidate.none");
    public string NewName
    {
        get=>newName;
        set
        {
            var normalized=value??string.Empty;
            if(string.Equals(newName,normalized,StringComparison.Ordinal))return;
            newName=normalized;
            OnPropertyChanged();
        }
    }
    public string RegisterFeedback=>registerFeedback;
    public bool HasRegisterFeedback=>!string.IsNullOrWhiteSpace(registerFeedback);

    public bool HasSelectedVariety=>selectedVariety!=null;
    public string SelectedVarietyTitle=>selectedVariety?.Name??text.Text("variety.detail.empty-title");
    public string SelectedVarietySubtitle=>selectedVariety==null
        ?string.Empty
        :string.Concat(text.DisplaySpeciesName(selectedVariety.SpeciesId)," · ",
            VarietyPresentation.FormatRegisteredDay(selectedVariety.RegisteredDay,text));
    public string SelectedVarietyNote=>selectedDetail?.Note??string.Empty;
    public bool HasSelectedVarietyNote=>!string.IsNullOrWhiteSpace(SelectedVarietyNote);
    public IReadOnlyList<PresentationSection> SelectedSections=>
        selectedDetail?.Sections??Array.Empty<PresentationSection>();
    public string RenameText
    {
        get=>renameText;
        set
        {
            var normalized=value??string.Empty;
            if(string.Equals(renameText,normalized,StringComparison.Ordinal))return;
            renameText=normalized;
            OnPropertyChanged();
        }
    }
    public string OperationFeedback=>operationFeedback;
    public bool HasOperationFeedback=>!string.IsNullOrWhiteSpace(operationFeedback);
    public bool HasPendingUnregister=>pendingUnregisterId!=null;
    public string PendingUnregisterText=>selectedVariety!=null&&pendingUnregisterId!=null
        ?text.Format("variety.confirm.unregister",selectedVariety.Name)
        :string.Empty;
    public bool CanModify=>source.Mode==VarietyViewMode.Ready;
    public bool IsReadOnly=>source.Mode!=VarietyViewMode.Ready;
    public string ReadOnlyReason
    {
        get
        {
            if(source.Mode==VarietyViewMode.Ready)return string.Empty;
            if(!string.IsNullOrWhiteSpace(source.ReadOnlyReason))return source.ReadOnlyReason;
            return source.Mode==VarietyViewMode.Unavailable
                ?text.Text("variety.unavailable"):text.Text("variety.readonly");
        }
    }

    /// <summary>重新读取数据源并保持搜索、筛选、已选品种与反馈；变更加载或存档切换时调用。</summary>
    public void Refresh()
    {
        VarietyPageSource next;
        try{next=sourceReader()??VarietyPageSource.Unavailable();}
        catch(Exception){next=VarietyPageSource.Unavailable();}
        source=next;
        RebuildFilters();
        candidates=(source.Candidates??Array.Empty<VarietyCandidateMaterialView>())
            .Where(item=>item!=null&&!string.IsNullOrWhiteSpace(item.CandidateId))
            .Select(item=>new VarietyCandidateItem(item)).ToArray();
        selectedCandidate=candidates.FirstOrDefault(item=>
            string.Equals(item.CandidateId,selectedCandidateId,StringComparison.Ordinal));
        if(selectedCandidate==null&&candidates.Count>0)
        {
            selectedCandidate=candidates.FirstOrDefault(item=>
                string.Equals(item.View.StatusLabel,string.Empty,StringComparison.Ordinal))??candidates[0];
            selectedCandidateId=selectedCandidate?.CandidateId;
        }
        foreach(var item in candidates)item.Selected=ReferenceEquals(item,selectedCandidate);
        ApplyFilters(forceDetail:true);
        NotifyDynamic();
    }

    public void SelectSpecies(VarietySpeciesFilterOption? option)
    {
        if(option==null||!speciesFilters.Contains(option))return;
        selectedSpeciesFilter=option.SpeciesId;
        foreach(var item in speciesFilters)item.Selected=ReferenceEquals(item,option);
        ClearOperationFeedback();
        ClearPendingUnregister();
        ApplyFilters();
        NotifyDynamic();
    }

    public void SelectEntry(VarietyEntryItem? item)
    {
        if(item==null||!entries.Contains(item))return;
        selectedVarietyId=item.Record.VarietyId;
        ClearOperationFeedback();
        ClearPendingUnregister();
        ApplyFilters(forceDetail:true);
        NotifyDynamic();
    }

    public void SelectCandidate(VarietyCandidateItem? item)
    {
        if(item==null||!candidates.Contains(item))return;
        selectedCandidateId=item.CandidateId;
        selectedCandidate=item;
        foreach(var candidate in candidates)candidate.Selected=ReferenceEquals(candidate,item);
        registerFeedback=string.Empty;
        NotifyDynamic();
    }

    public void RegisterSelected()
    {
        if(!CanModify)
        {
            registerFeedback=VarietyFeedbackFormatter.Describe(
                new(VarietyMutationStatus.ReadOnly),text);
            NotifyDynamic();
            return;
        }
        if(selectedCandidate==null)
        {
            registerFeedback=text.Text("variety.error.no-candidate");
            NotifyDynamic();
            return;
        }
        VarietyMutationResult result;
        try{result=operations.Register(selectedCandidate.CandidateId,newName);}
        catch(Exception){result=new(VarietyMutationStatus.Unavailable);}
        registerFeedback=VarietyFeedbackFormatter.Describe(result,text);
        if(result.Changed||result.Status==VarietyMutationStatus.Duplicate)
        {
            if(result.Record!=null)selectedVarietyId=result.Record.VarietyId;
            if(result.Changed)NewName=string.Empty;
            Refresh();
        }
        else NotifyDynamic();
    }

    public void RenameSelected()
    {
        if(!CanModify)
        {
            operationFeedback=VarietyFeedbackFormatter.Describe(new(VarietyMutationStatus.ReadOnly),text);
            NotifyDynamic();
            return;
        }
        if(selectedVariety==null)
        {
            operationFeedback=VarietyFeedbackFormatter.Describe(new(VarietyMutationStatus.NotFound),text);
            NotifyDynamic();
            return;
        }
        VarietyMutationResult result;
        try{result=operations.Rename(selectedVariety.VarietyId,renameText);}
        catch(Exception){result=new(VarietyMutationStatus.Unavailable);}
        operationFeedback=VarietyFeedbackFormatter.Describe(result,text);
        ClearPendingUnregister();
        if(result.Changed||result.Status==VarietyMutationStatus.NoChange)
        {
            selectedVarietyId=result.Record?.VarietyId??selectedVariety.VarietyId;
            Refresh();
        }
        else NotifyDynamic();
    }

    public void RequestUnregister()
    {
        if(!CanModify||selectedVariety==null)return;
        pendingUnregisterId=selectedVariety.VarietyId;
        operationFeedback=string.Empty;
        OnPropertyChanged(nameof(HasPendingUnregister));
        OnPropertyChanged(nameof(PendingUnregisterText));
    }

    public void CancelUnregister()
    {
        ClearPendingUnregister();
        OnPropertyChanged(nameof(HasPendingUnregister));
        OnPropertyChanged(nameof(PendingUnregisterText));
    }

    public void ConfirmUnregister()
    {
        if(!CanModify)
        {
            operationFeedback=VarietyFeedbackFormatter.Describe(new(VarietyMutationStatus.ReadOnly),text);
            NotifyDynamic();
            return;
        }
        string? target=pendingUnregisterId;
        if(target==null||selectedVariety==null||
            !string.Equals(target,selectedVariety.VarietyId,StringComparison.Ordinal))
        {
            ClearPendingUnregister();
            NotifyDynamic();
            return;
        }
        VarietyMutationResult result;
        try{result=operations.Unregister(target);}
        catch(Exception){result=new(VarietyMutationStatus.Unavailable);}
        ClearPendingUnregister();
        operationFeedback=VarietyFeedbackFormatter.Describe(result,text);
        if(result.Changed)
        {
            selectedVarietyId=null;
            selectedVariety=null;
            selectedDetail=null;
            renameText=string.Empty;
            Refresh();
        }
        else NotifyDynamic();
    }

    private void RebuildFilters()
    {
        var speciesIds=(source.Varieties??Array.Empty<VarietyRecord>())
            .Where(record=>record!=null&&!string.IsNullOrWhiteSpace(record.SpeciesId))
            .Select(record=>record.SpeciesId).Distinct(StringComparer.Ordinal)
            .OrderBy(id=>text.DisplaySpeciesName(id),StringComparer.Ordinal)
            .ThenBy(id=>id,StringComparer.Ordinal).ToArray();
        if(selectedSpeciesFilter!=null&&!speciesIds.Contains(selectedSpeciesFilter,StringComparer.Ordinal))
            selectedSpeciesFilter=null;
        var filters=new List<VarietySpeciesFilterOption>
        {
            new(null,text.Text("variety.filter.all-species"))
        };
        foreach(var speciesId in speciesIds)
            filters.Add(new VarietySpeciesFilterOption(speciesId,text.DisplaySpeciesName(speciesId)));
        foreach(var filter in filters)
            filter.Selected=string.Equals(filter.SpeciesId,selectedSpeciesFilter,StringComparison.Ordinal);
        speciesFilters=filters.ToArray();
    }

    private void ApplyFilters(bool forceDetail=false)
    {
        var records=source.Varieties??Array.Empty<VarietyRecord>();
        string trimmed=searchText.Trim();
        var filtered=records.Where(record=>record!=null&&
                (selectedSpeciesFilter==null||string.Equals(record.SpeciesId,selectedSpeciesFilter,StringComparison.Ordinal))&&
                (trimmed.Length==0||record.Name.Contains(trimmed,StringComparison.OrdinalIgnoreCase)))
            .OrderBy(record=>record.Name,StringComparer.OrdinalIgnoreCase)
            .ThenBy(record=>record.VarietyId,StringComparer.Ordinal)
            .Select(record=>new VarietyEntryItem(record,text.DisplaySpeciesName(record.SpeciesId),
                VarietyPresentation.FormatRegisteredDay(record.RegisteredDay,text)))
            .ToArray();
        entries=filtered;
        string? previousId=selectedVarietyId;
        VarietyEntryItem? selected=previousId==null?null:
            entries.FirstOrDefault(item=>string.Equals(item.Record.VarietyId,previousId,StringComparison.Ordinal));
        if(selected==null&&entries.Count>0)selected=entries[0];
        selectedVarietyId=selected?.Record.VarietyId;
        var recordValue=selected?.Record;
        bool selectionChanged=!Equals(recordValue,selectedVariety);
        selectedVariety=recordValue;
        if(selectedVariety==null)
        {
            selectedDetail=null;
            renameText=string.Empty;
            ClearPendingUnregister();
        }
        else
        {
            if(selectionChanged||forceDetail)
            {
                try
                {
                    selectedDetail=source.DetailBuilder?.Invoke(selectedVariety)??new VarietyDetailView(false,
                        text.Text("variety.detail.unavailable.content"),Array.Empty<PresentationSection>());
                }
                catch(Exception)
                {
                    selectedDetail=new VarietyDetailView(false,text.Text("variety.detail.unavailable.content"),
                        Array.Empty<PresentationSection>());
                }
            }
            if(selectionChanged)renameText=selectedVariety.Name;
            if(pendingUnregisterId!=null&&!string.Equals(pendingUnregisterId,selectedVariety.VarietyId,StringComparison.Ordinal))
                ClearPendingUnregister();
        }
        EmptyMessage=source.Mode==VarietyViewMode.Unavailable
            ?text.Text("variety.unavailable")
            :records.Count==0
                ?text.Text("variety.empty.none")
                :text.Text("variety.empty.filtered");
    }

    private void ClearPendingUnregister()=>pendingUnregisterId=null;

    private void ClearOperationFeedback()=>operationFeedback=string.Empty;

    private void NotifyDynamic()
    {
        OnPropertyChanged(nameof(SpeciesFilters));
        OnPropertyChanged(nameof(Entries));
        OnPropertyChanged(nameof(HasEntries));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(EmptyMessage));
        OnPropertyChanged(nameof(EntriesHeader));
        OnPropertyChanged(nameof(Candidates));
        OnPropertyChanged(nameof(HasCandidates));
        OnPropertyChanged(nameof(IsCandidateEmpty));
        OnPropertyChanged(nameof(HasSelectedCandidate));
        OnPropertyChanged(nameof(SelectedCandidateLine));
        OnPropertyChanged(nameof(RegisterFeedback));
        OnPropertyChanged(nameof(HasRegisterFeedback));
        OnPropertyChanged(nameof(HasSelectedVariety));
        OnPropertyChanged(nameof(SelectedVarietyTitle));
        OnPropertyChanged(nameof(SelectedVarietySubtitle));
        OnPropertyChanged(nameof(SelectedVarietyNote));
        OnPropertyChanged(nameof(HasSelectedVarietyNote));
        OnPropertyChanged(nameof(SelectedSections));
        OnPropertyChanged(nameof(RenameText));
        OnPropertyChanged(nameof(OperationFeedback));
        OnPropertyChanged(nameof(HasOperationFeedback));
        OnPropertyChanged(nameof(HasPendingUnregister));
        OnPropertyChanged(nameof(PendingUnregisterText));
        OnPropertyChanged(nameof(CanModify));
        OnPropertyChanged(nameof(IsReadOnly));
        OnPropertyChanged(nameof(ReadOnlyReason));
    }
}
