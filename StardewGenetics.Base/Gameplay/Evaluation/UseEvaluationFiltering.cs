namespace StardewGenetics.Base;

/// <summary>用途评价排序方向；None 表示保持现有排序规则。</summary>
internal enum UseEvaluationSortDirection
{
    None=0,
    Ascending=1,
    Descending=2
}

/// <summary>用途筛选与排序状态；仅包含当前玩家合法选择的公开选项。</summary>
internal sealed record UseEvaluationFilterState(
    string? UseId,
    EvaluationGrade? MinGrade,
    UseEvaluationDisplayState? Status,
    UseEvaluationSortDirection SortDirection)
{
    internal static UseEvaluationFilterState Empty {get;}=new(null,null,null,UseEvaluationSortDirection.None);
    internal bool IsActive=>!string.IsNullOrWhiteSpace(UseId);
}

/// <summary>用途选择项。</summary>
internal sealed class UseEvaluationUseOption : ObservableObject
{
    private bool selected;
    internal UseEvaluationUseOption(string? useId,string name)
    {
        UseId=useId;
        Name=name;
    }
    internal string? UseId {get;}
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

/// <summary>最低评价等级选择项。</summary>
internal sealed class UseEvaluationGradeOption : ObservableObject
{
    private bool selected;
    internal UseEvaluationGradeOption(EvaluationGrade? grade,string name)
    {
        Grade=grade;
        Name=name;
    }
    internal EvaluationGrade? Grade {get;}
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

/// <summary>合法可见评价状态选择项。</summary>
internal sealed class UseEvaluationStatusOption : ObservableObject
{
    private bool selected;
    internal UseEvaluationStatusOption(UseEvaluationDisplayState? status,string name)
    {
        Status=status;
        Name=name;
    }
    internal UseEvaluationDisplayState? Status {get;}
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

/// <summary>用途排序方向选择项。</summary>
internal sealed class UseEvaluationSortOption : ObservableObject
{
    private bool selected;
    internal UseEvaluationSortOption(UseEvaluationSortDirection direction,string name)
    {
        Direction=direction;
        Name=name;
    }
    internal UseEvaluationSortDirection Direction {get;}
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

/// <summary>
/// 图鉴与种质资源库共用的用途筛选/排序选项面板：
/// 用途列表动态来源于当前有效规则集，第三方用途自动出现；规则移除用途时安全重置。
/// </summary>
internal sealed class UseEvaluationFilterPanel : ObservableObject
{
    private UseEvaluationUseOption[] useOptions=Array.Empty<UseEvaluationUseOption>();
    private UseEvaluationGradeOption[] gradeOptions=Array.Empty<UseEvaluationGradeOption>();
    private UseEvaluationStatusOption[] statusOptions=Array.Empty<UseEvaluationStatusOption>();
    private UseEvaluationSortOption[] sortOptions=Array.Empty<UseEvaluationSortOption>();
    private UseEvaluationFilterState state=UseEvaluationFilterState.Empty;

    internal UseEvaluationFilterState State=>state;
    internal bool HasUseOptions=>useOptions.Length>1;
    internal bool HasSelectedUse=>state.IsActive;
    internal IReadOnlyList<UseEvaluationUseOption> UseOptions=>useOptions;
    internal IReadOnlyList<UseEvaluationGradeOption> GradeOptions=>gradeOptions;
    internal IReadOnlyList<UseEvaluationStatusOption> StatusOptions=>statusOptions;
    internal IReadOnlyList<UseEvaluationSortOption> SortOptions=>sortOptions;

    /// <summary>按当前规则集重建选项；第三方合法用途自动加入，已移除用途重置为全部用途。</summary>
    internal void Rebuild(EvaluationRuleSet? ruleSet,GeneticsBrowserText browserText,bool enabled=true)
    {
        var ids=UseEvaluationPresenter.OrderedUseIds(ruleSet,null,false,browserText);
        var uses=new List<UseEvaluationUseOption>
        {
            new(null,browserText.Text("evaluation.filter.all-uses"))
        };
        foreach(var useId in ids)
            uses.Add(new UseEvaluationUseOption(useId,UseEvaluationPresenter.UseDisplayName(useId,browserText)));
        useOptions=uses.ToArray();
        gradeOptions=new[]
        {
            new UseEvaluationGradeOption(null,browserText.Text("evaluation.filter.any-grade")),
            new UseEvaluationGradeOption(EvaluationGrade.Unsuitable,
                UseEvaluationPresenter.GradeLabel(EvaluationGrade.Unsuitable,browserText)),
            new UseEvaluationGradeOption(EvaluationGrade.Ordinary,
                UseEvaluationPresenter.GradeLabel(EvaluationGrade.Ordinary,browserText)),
            new UseEvaluationGradeOption(EvaluationGrade.Good,
                UseEvaluationPresenter.GradeLabel(EvaluationGrade.Good,browserText)),
            new UseEvaluationGradeOption(EvaluationGrade.Excellent,
                UseEvaluationPresenter.GradeLabel(EvaluationGrade.Excellent,browserText)),
            new UseEvaluationGradeOption(EvaluationGrade.Outstanding,
                UseEvaluationPresenter.GradeLabel(EvaluationGrade.Outstanding,browserText))
        };
        statusOptions=new[]
        {
            new UseEvaluationStatusOption(null,browserText.Text("evaluation.filter.any-status")),
            new UseEvaluationStatusOption(UseEvaluationDisplayState.Evaluated,
                UseEvaluationPresenter.StatusLabel(UseEvaluationDisplayState.Evaluated,browserText)),
            new UseEvaluationStatusOption(UseEvaluationDisplayState.NotEvaluable,
                UseEvaluationPresenter.StatusLabel(UseEvaluationDisplayState.NotEvaluable,browserText)),
            new UseEvaluationStatusOption(UseEvaluationDisplayState.NotApplicable,
                UseEvaluationPresenter.StatusLabel(UseEvaluationDisplayState.NotApplicable,browserText)),
            new UseEvaluationStatusOption(UseEvaluationDisplayState.MissingTrustedInput,
                UseEvaluationPresenter.StatusLabel(UseEvaluationDisplayState.MissingTrustedInput,browserText)),
            new UseEvaluationStatusOption(UseEvaluationDisplayState.HiddenOrRestricted,
                UseEvaluationPresenter.StatusLabel(UseEvaluationDisplayState.HiddenOrRestricted,browserText))
        };
        sortOptions=new[]
        {
            new UseEvaluationSortOption(UseEvaluationSortDirection.None,
                browserText.Text("evaluation.sort.none")),
            new UseEvaluationSortOption(UseEvaluationSortDirection.Ascending,
                browserText.Text("evaluation.sort.ascending")),
            new UseEvaluationSortOption(UseEvaluationSortDirection.Descending,
                browserText.Text("evaluation.sort.descending"))
        };
        string? currentUse=state.UseId;
        if(!enabled||string.IsNullOrWhiteSpace(currentUse)||!ids.Contains(currentUse,StringComparer.Ordinal))
        {
            state=UseEvaluationFilterState.Empty;
        }
        else
        {
            bool gradeValid=state.MinGrade.HasValue&&Enum.IsDefined(typeof(EvaluationGrade),state.MinGrade.Value);
            bool statusValid=state.Status.HasValue&&Enum.IsDefined(typeof(UseEvaluationDisplayState),state.Status.Value);
            bool sortValid=Enum.IsDefined(typeof(UseEvaluationSortDirection),state.SortDirection);
            state=state with
            {
                MinGrade=gradeValid?state.MinGrade:null,
                Status=statusValid?state.Status:null,
                SortDirection=sortValid?state.SortDirection:UseEvaluationSortDirection.None
            };
        }
        SyncSelections();
    }

    internal void SelectUse(UseEvaluationUseOption? option)
    {
        if(option==null||!useOptions.Contains(option))return;
        if(state.UseId==option.UseId)return;
        state=option.UseId==null
            ?UseEvaluationFilterState.Empty
            :state with {UseId=option.UseId};
        SyncSelections();
    }

    internal void SelectMinGrade(UseEvaluationGradeOption? option)
    {
        if(option==null||!gradeOptions.Contains(option)||!state.IsActive)return;
        state=state with {MinGrade=option.Grade};
        SyncSelections();
    }

    internal void SelectStatus(UseEvaluationStatusOption? option)
    {
        if(option==null||!statusOptions.Contains(option)||!state.IsActive)return;
        state=state with {Status=option.Status};
        SyncSelections();
    }

    internal void SelectSort(UseEvaluationSortOption? option)
    {
        if(option==null||!sortOptions.Contains(option)||!state.IsActive)return;
        state=state with {SortDirection=option.Direction};
        SyncSelections();
    }

    internal void Clear()
    {
        state=UseEvaluationFilterState.Empty;
        SyncSelections();
    }

    private void SyncSelections()
    {
        foreach(var option in useOptions)option.Selected=option.UseId==state.UseId;
        foreach(var option in gradeOptions)option.Selected=option.Grade==state.MinGrade;
        foreach(var option in statusOptions)option.Selected=option.Status==state.Status;
        foreach(var option in sortOptions)option.Selected=option.Direction==state.SortDirection;
    }
}

/// <summary>
/// 图鉴与种质资源库共用的评价筛选/排序逻辑：
/// 只读取玩家可见投影中的状态与等级；相同等级保持输入顺序（已有稳定排序规则），
/// 从不使用隐藏分值或精确分值作为筛选/次级排序键。
/// </summary>
internal static class UseEvaluationFilterEngine
{
    /// <summary>按单一用途、最低可见等级与合法可见状态筛选。</summary>
    internal static IReadOnlyList<T> Filter<T>(
        IEnumerable<T> items,
        UseEvaluationFilterState filter,
        Func<T,UseEvaluationItem?> lookup)
    {
        if(items==null||lookup==null)return Array.Empty<T>();
        if(filter==null||!filter.IsActive)
        {
            var preserved=new List<T>();
            foreach(var item in items)preserved.Add(item);
            return preserved;
        }
        var result=new List<T>();
        foreach(var item in items)
        {
            var evaluation=lookup(item);
            if(evaluation==null)continue;
            if(filter.Status.HasValue&&evaluation.State!=filter.Status.Value)continue;
            if(filter.MinGrade.HasValue)
            {
                if(!evaluation.HasVisibleGrade||!evaluation.Grade.HasValue||
                    evaluation.Grade.Value<filter.MinGrade.Value)continue;
            }
            result.Add(item);
        }
        return result;
    }

    /// <summary>
    /// 对已按现有稳定规则排序的集合执行用途评价排序：
    /// ① 有合法可见等级的项目在前，按可见等级升/降序；
    /// ② 同等级且具有合法可见精确分值（来自 Evaluated 投影、非受限且 ShowScore）时按可见分值同向升/降序；
    /// ③ 同等级仅有等级权限/缺少可见分值时置于同等级可见分值项目之后并保持调用方稳定顺序（缺失分值不视为 0）；
    /// ④ 无可见等级的项目统一稳定后置且不按隐藏状态/分值重排。
    /// 采用多级整数排序键 + LINQ 稳定排序，保证确定性、传递性且完全受限时顺序不变。
    /// </summary>
    internal static IReadOnlyList<T> Sort<T>(
        IEnumerable<T> orderedItems,
        UseEvaluationFilterState filter,
        Func<T,UseEvaluationItem?> lookup)
    {
        if(orderedItems==null||lookup==null)return Array.Empty<T>();
        if(filter==null||!filter.IsActive||filter.SortDirection==UseEvaluationSortDirection.None)
        {
            var preserved=new List<T>();
            foreach(var item in orderedItems)preserved.Add(item);
            return preserved;
        }
        bool descending=filter.SortDirection==UseEvaluationSortDirection.Descending;
        return orderedItems
            .Select(item=>(Item:item,Key:BuildSortKey(lookup(item),descending)))
            .OrderBy(entry=>entry.Key.Group)
            .ThenBy(entry=>entry.Key.GradeRank)
            .ThenBy(entry=>entry.Key.ScoreAvailability)
            .ThenBy(entry=>entry.Key.ScoreRank)
            .Select(entry=>entry.Item)
            .ToArray();
    }

    private readonly record struct EvaluationSortKey(
        int Group,
        int GradeRank,
        int ScoreAvailability,
        int ScoreRank);

    private static EvaluationSortKey BuildSortKey(UseEvaluationItem? item,bool descending)
    {
        if(item==null||!item.HasVisibleGrade||!item.Grade.HasValue)
            return new EvaluationSortKey(1,0,0,0);
        int gradeRank=(int)item.Grade.Value;
        if(descending)gradeRank=4-gradeRank;
        bool hasVisibleExactScore=item.ShowScore&&item.VisibleScoreFixed.HasValue&&
            !item.Restricted&&item.State==UseEvaluationDisplayState.Evaluated;
        if(!hasVisibleExactScore)
            return new EvaluationSortKey(0,gradeRank,1,0);
        int score=item.VisibleScoreFixed!.Value;
        if(descending)score=-score;
        return new EvaluationSortKey(0,gradeRank,0,score);
    }
}
